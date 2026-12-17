using System.Collections.Frozen;
using System.Security.Cryptography;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Pricing;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Orders.Portal;

/// <summary>
/// Port <see cref="IWmsPortalOrderIntake"/> (Teil 4 B-4) über den Ablauf der Lageraufträge (<see cref="WmsOrderService"/>,
/// WR-55 bis WR-58): Monatsdossier, Auftrag mit Etappe 1 und Adressen über den Port, Kundenartikel-Zeilen mit Preis vom
/// Server (WR-P37), Anhänge als Art 2 (WR-P45), Portaldaten in <c>wms_order_portal_data</c>. Rechte prüft das Portal;
/// gespeichert wird im Befehl des Portals (eine Speicherung).
/// </summary>
/// <remarks>
/// Lagerkunde und Mandant kommen nur aus dem Aufruf (Sitzung des Portals), nie aus der Eingabe; fremde Aufträge sind
/// «unbekannt» (WR-P23, WR-P24). Wiederholung (WR-P42): <see cref="WmsOrderOrigin.OperationId"/> ist der Vorgangsschlüssel
/// der Anlage (<c>wms_orders.request_id</c>, eindeutig je Mandant; im Auftrag <c>order_warehouse_requests</c>): derselbe
/// Vorgang liefert denselben Auftrag und legt nichts doppelt an; gleichzeitige Wiederholungen scheitern beim Speichern am
/// eindeutigen Schlüssel. Status (WR-P40): gespeichert werden nur 14 und 15; 99 beim Ändern behält den Status.
/// Der Auftrag speichert über den Port selbst: alles, was danach scheitern könnte (Status, Zeilen, abgeschlossene oder
/// bearbeitete Etappe, Anhänge), wird vorher geprüft. Anhänge werden angehängt; ein erneut gesandter Anhang (gleicher
/// Dateiname, gleicher Inhalt) entsteht nicht doppelt, höchstens <see cref="WmsPortalOrderLimits.MaxDocumentsPerOrder"/>
/// je Auftrag (das Original ersetzte alle Dokumente der Etappe 1, <c>WP/usp_WEBAPI_ORDE_SaveOrder.sql:697-701</c>).
/// </remarks>
public sealed class WmsPortalOrderIntake(
    WmsOrderService service,
    IWmsOrderRepository orders,
    IWmsItemRepository items,
    IWmsPriceCalculator prices,
    IWmsTaskDocumentStore documents,
    IWmsOrderPortalDataStore portalData,
    IWmsOrderGateway orderGateway,
    IDateTimeProvider clock)
    : IWmsPortalOrderIntake
{
    /// <summary>
    /// Sperr-Regeln, die für das Portal «nicht mehr änderbar» bzw. «nicht löschbar» heissen (409, WR-P41): die des Kerns
    /// und die des Auftrags (Sperren R-33/R-34 <c>order.order.*</c>, Etappe nicht änderbar, nicht löschbar, verrechnet, ohne
    /// Etappe). Eingabefehler wie <c>order.wms.date_after_closing</c> bleiben, wie der Auftrag sie meldet.
    /// </summary>
    internal static readonly FrozenSet<string> LockRules = new[]
    {
        WmsRuleNames.OrderNotChangeable,
        WmsRuleNames.OrderNotDeletable,
        WmsRuleNames.TaskClosed,
        WmsRuleNames.TaskLocked,
        WmsRuleNames.TaskCompleted,
        WmsRuleNames.LineNotChangeable,
        "order.order.dossier_locked",
        "order.order.dossier_deleted",
        "order.order.customer_blocked",
        "order.order.not_deletable",
        "order.task.not_editable",
        "order.task.not_deletable",
        "order.position.invoiced",
        "order.wms.task_missing",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <inheritdoc />
    public async Task<Result<WmsOrderRef>> CreateAsync(Guid clientId, WmsPortalOrderInput input, WmsOrderOrigin origin, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(origin);
        if (Invalid(clientId, origin) is { } invalid)
        {
            return Result.Fail<WmsOrderRef>(invalid);
        }

        if (input.Status is not (WmsPortalOrderStatuses.Reservation or WmsPortalOrderStatuses.Entered))
        {
            return Result.Fail<WmsOrderRef>(StatusInvalid("Ein neuer Auftrag hat den Status 14 (Reservation) oder 15 (Auftrag)."));
        }

        // Wiederholung desselben Vorgangs: derselbe Auftrag, nichts neu (auch keine Anhänge).
        if (await orders.FindByRequestAsync(origin.OperationId, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            if (existing.ClientId.Value != clientId || existing.PortalAccountId != origin.PortalAccountId)
            {
                return Result.Fail<WmsOrderRef>(new ConflictError("Der Vorgangsschlüssel gehört zu einem anderen Auftrag."));
            }

            var known = await portalData.GetByOrderAsync(existing.OrderId, cancellationToken).ConfigureAwait(false);
            return Result.Ok(await RefAsync(existing, known?.TaskId ?? FirstTaskId(existing), known, cancellationToken).ConfigureAwait(false));
        }

        var lines = await LinesAsync(clientId, input, cancellationToken).ConfigureAwait(false);
        if (lines.IsFailed)
        {
            return lines.ToResult<WmsOrderRef>();
        }

        var attachments = await PlanDocumentsAsync(null, input.Documents, cancellationToken).ConfigureAwait(false);
        if (attachments.IsFailed)
        {
            return attachments.ToResult<WmsOrderRef>();
        }

        var created = await service.CreateOrderAsync(
            new WmsOrderCreation(
                origin.OperationId,
                clientId,
                null,
                null,
                null,
                WmsPortalOrderMapping.Order(input, input.Status, clock.Today),
                lines.Value,
                WmsOrderSource.Portal,
                origin.PortalAccountId,
                WmsPortalOrderMapping.Header(input, input.Status)),
            cancellationToken).ConfigureAwait(false);
        if (created.IsFailed)
        {
            return created.ToResult<WmsOrderRef>();
        }

        var (dto, order) = created.Value;
        var data = await portalData.GetByOrderAsync(dto.OrderId, cancellationToken).ConfigureAwait(false);
        if (dto.WasCreated)
        {
            var stored = await StoreDocumentsAsync(dto.OrderId, dto.TaskId, attachments.Value, cancellationToken).ConfigureAwait(false);
            if (stored.IsFailed)
            {
                return stored.ToResult<WmsOrderRef>();
            }
        }

        return Result.Ok(await RefAsync(order, dto.TaskId, data, cancellationToken, WmsPortalOrderMapping.Header(input, input.Status)).ConfigureAwait(false));
    }

    /// <inheritdoc />
    public async Task<Result<WmsOrderRef>> UpdateAsync(
        Guid clientId,
        Guid orderId,
        uint expectedVersion,
        WmsPortalOrderInput input,
        WmsOrderOrigin origin,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(origin);
        if (Invalid(clientId, origin) is { } invalid)
        {
            return Result.Fail<WmsOrderRef>(invalid);
        }

        var order = await orders.GetByOrderAsync(orderId, cancellationToken).ConfigureAwait(false);
        if (order is null || order.ClientId.Value != clientId)
        {
            return Result.Fail<WmsOrderRef>(WmsErrors.OrderNotFound(orderId));
        }

        if (Version(order) != expectedVersion)
        {
            return Result.Fail<WmsOrderRef>(WmsErrors.ConcurrentChange());
        }

        // Alles vor dem Port prüfen: der Auftrag speichert selbst, ein späterer Fehler liesse ihn geändert zurück.
        var data = await portalData.GetByOrderAsync(orderId, cancellationToken).ConfigureAwait(false);
        var taskId = data?.TaskId ?? FirstTaskId(order);
        if (Unchangeable(order, taskId) is { } locked)
        {
            return Result.Fail<WmsOrderRef>(locked);
        }

        var taskInfo = await TaskInfoAsync(taskId, cancellationToken).ConfigureAwait(false);
        var current = data?.RequestedStatus ?? WmsPortalOrderStatuses.Entered;
        var status = NextStatus(current, RequestedStatus(input.Status, current, taskInfo));
        if (status.IsFailed)
        {
            return status.ToResult<WmsOrderRef>();
        }

        var lines = await LinesAsync(clientId, input, cancellationToken).ConfigureAwait(false);
        if (lines.IsFailed)
        {
            return lines.ToResult<WmsOrderRef>();
        }

        // Was die Zeilen später ablehnen würden (Artikel, Auftragsart; Zeilen in Bearbeitung oder geliefert).
        var checkedLines = await service.CheckLinesAsync(clientId, lines.Value, cancellationToken).ConfigureAwait(false);
        if (checkedLines.IsFailed)
        {
            return checkedLines.ToResult<WmsOrderRef>();
        }

        var replaceLines = !SameLines(order, taskId, lines.Value);
        if (replaceLines && order.Lines.Any(line => line.TaskId == taskId && (line.ProcessingState != WmsProcessingState.Open || line.DeliveredQuantity != 0m)))
        {
            return Result.Fail<WmsOrderRef>(WmsErrors.Rule(
                WmsRuleNames.OrderNotChangeable,
                "Der Auftrag ist im Lager in Bearbeitung und lässt sich im Portal nicht mehr ändern."));
        }

        var attachments = await PlanDocumentsAsync(orderId, input.Documents, cancellationToken).ConfigureAwait(false);
        if (attachments.IsFailed)
        {
            return attachments.ToResult<WmsOrderRef>();
        }

        // Kontakt und Kostenstelle gehen mit dem Kopf in den Auftrag (K2); die Notiz nur bei Aufträgen aus dem Portal.
        var header = WmsPortalOrderMapping.Header(input, status.Value);
        var updated = await service.UpdateAsync(
                orderId,
                WmsPortalOrderMapping.Order(input, status.Value, clock.Today, taskInfo?.TaskName),
                WmsOrderSource.Portal,
                header,
                cancellationToken)
            .ConfigureAwait(false);
        if (updated.IsFailed)
        {
            return Refused(updated, WmsRuleNames.OrderNotChangeable).ToResult<WmsOrderRef>();
        }

        // Kundenartikel-Zeilen der Etappe 1 ersetzen (nur wenn sie sich ändern; WF-P10: andere Etappen bleiben).
        if (replaceLines)
        {
            var changes = order.Lines
                .Where(line => line.TaskId == taskId)
                .Select(line => new WmsLineChangeDto(line.Id.Value, null, true))
                .Concat(lines.Value.Select(line => new WmsLineChangeDto(null, line, false)))
                .ToList();
            var saved = await service.SaveLinesAsync(taskId, changes, cancellationToken).ConfigureAwait(false);
            if (saved.IsFailed)
            {
                return Refused(saved, WmsRuleNames.OrderNotChangeable).ToResult<WmsOrderRef>();
            }
        }

        // Neue Versionsmarke auch bei Änderungen nur am Auftrag (Zähler der Änderungen, Versionsmarke wechselt beim Speichern).
        order.ChangeBranch(order.ClientBranchId);
        orders.Update(order);

        if (data is null)
        {
            data = WmsOrderPortalData.Create(Guid.CreateVersion7(), orderId, taskId, order.ClientId, taskInfo?.OrderNumber ?? 0, taskInfo?.TaskNumber ?? 1, header);
            portalData.Add(data);
        }
        else
        {
            data.Apply(header);
        }

        var stored = await StoreDocumentsAsync(orderId, taskId, attachments.Value, cancellationToken).ConfigureAwait(false);
        if (stored.IsFailed)
        {
            return stored.ToResult<WmsOrderRef>();
        }

        return Result.Ok(await RefAsync(order, taskId, data, cancellationToken).ConfigureAwait(false));
    }

    /// <inheritdoc />
    public async Task<Result<WmsOrderRef>> DeleteAsync(Guid clientId, Guid orderId, WmsOrderOrigin origin, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(origin);
        if (Invalid(clientId, origin) is { } invalid)
        {
            return Result.Fail<WmsOrderRef>(invalid);
        }

        var order = await orders.GetByOrderAsync(orderId, cancellationToken).ConfigureAwait(false);
        if (order is null || order.ClientId.Value != clientId)
        {
            return Result.Fail<WmsOrderRef>(WmsErrors.OrderNotFound(orderId));
        }

        // Momentaufnahme vor dem Löschen (Löschmeldung des Portals).
        var data = await portalData.GetByOrderAsync(orderId, cancellationToken).ConfigureAwait(false);
        var reference = await RefAsync(order, data?.TaskId ?? FirstTaskId(order), data, cancellationToken).ConfigureAwait(false);

        var deleted = await service.DeleteAsync(orderId, cancellationToken).ConfigureAwait(false);
        if (deleted.IsFailed)
        {
            return Refused(deleted, WmsRuleNames.OrderNotDeletable).ToResult<WmsOrderRef>();
        }

        if (data is not null)
        {
            portalData.Remove(data);
        }

        return Result.Ok(reference);
    }

    /// <summary>
    /// Gewünschter Status beim Ändern (WR-P40): 99 heisst «nicht ändern». WP4 setzt für 99 den angezeigten Status ein
    /// (<c>PortalOrderStatusInput.ForUpdate</c>, Befund 2 der Nachprüfung WP4); auch der heisst «nicht ändern». Gespeichert
    /// wird nie 99 (<see cref="NextStatus"/>).
    /// </summary>
    internal static int RequestedStatus(int requested, int current, WmsTaskInfo? task) =>
        requested is WmsPortalOrderStatuses.Keep or WmsPortalOrderStatuses.Reservation or WmsPortalOrderStatuses.Entered || requested == current
            ? requested
            : task is not null && WmsPortalOrderStatuses.Of(task.Status, current) == requested ? WmsPortalOrderStatuses.Keep : requested;

    /// <summary>Status beim Ändern (WR-P40): 99 behält den Status; sonst nur derselbe oder 14 → 15. Gespeichert wird nie 99.</summary>
    internal static Result<int> NextStatus(int current, int requested)
    {
        if (requested == WmsPortalOrderStatuses.Keep || requested == current)
        {
            return Result.Ok(current);
        }

        return current == WmsPortalOrderStatuses.Reservation && requested == WmsPortalOrderStatuses.Entered
            ? Result.Ok(requested)
            : Result.Fail<int>(StatusInvalid($"Der Status {requested} ist beim Ändern nicht erlaubt (nur 99 = unverändert oder 14 → 15)."));
    }

    /// <summary>
    /// Lehnt der Auftrag mit einer Sperre ab (<see cref="LockRules"/>, z. B. Etappe schon disponiert, Dossier abgeschlossen,
    /// verrechnet), heisst das für das Portal «nicht mehr änderbar» bzw. «nicht löschbar» (409, WR-P41). Eingabefehler,
    /// fehlende Ports, unbekannte Einträge und Konflikte bleiben, wie der Auftrag sie meldet.
    /// </summary>
    internal static Result Refused(IResultBase failed, string rule)
    {
        var errors = failed.Errors.Select(error => error is BusinessRuleError business && IsLock(business) ? (IError)WmsErrors.Rule(rule, business.Message) : error);
        return Result.Fail(errors);
    }

    private static bool IsLock(BusinessRuleError error) =>
        error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var value) && value is string name && LockRules.Contains(name);

    /// <summary>
    /// Etappe 1 im Lager: fehlt sie oder ist sie abgeschlossen (WR-59), lässt sich der Auftrag im Portal nicht mehr ändern;
    /// geprüft vor dem Port (sonst bliebe der Auftrag geändert und der WMS-Teil nicht, Befund 6 der Nachprüfung WAP).
    /// </summary>
    internal static BusinessRuleError? Unchangeable(WmsOrder order, Guid taskId)
    {
        var task = taskId == Guid.Empty ? null : order.Tasks.FirstOrDefault(candidate => candidate.TaskId == taskId);
        if (task is null)
        {
            return WmsErrors.Rule(WmsRuleNames.OrderNotChangeable, "Der Auftrag hat im Lager keine Etappe und lässt sich im Portal nicht ändern.");
        }

        return task.ClosedAt is null
            ? null
            : WmsErrors.Rule(WmsRuleNames.OrderNotChangeable, "Der Lagerauftrag ist abgeschlossen und lässt sich im Portal nicht mehr ändern.");
    }

    private async Task<WmsTaskInfo?> TaskInfoAsync(Guid taskId, CancellationToken cancellationToken) =>
        taskId == Guid.Empty || !orderGateway.IsAvailable
            ? null
            : (await orderGateway.GetTasksAsync([taskId], cancellationToken).ConfigureAwait(false)).FirstOrDefault(info => info.TaskId == taskId);

    private static IError? Invalid(Guid clientId, WmsOrderOrigin origin) =>
        clientId == Guid.Empty || origin.PortalAccountId == Guid.Empty || origin.OperationId == Guid.Empty
            ? WmsErrors.Rule(WmsRuleNames.ValueInvalid, "Lagerkunde, Portalkonto und Vorgangsschlüssel sind Pflicht.")
            : null;

    private static BusinessRuleError StatusInvalid(string message) => WmsErrors.Rule(WmsPortalOrderRuleNames.StatusInvalid, message);

    private static uint Version(WmsOrder order) => unchecked((uint)order.Revision);

    private static Guid FirstTaskId(WmsOrder order) => order.Tasks.FirstOrDefault()?.TaskId ?? Guid.Empty;

    /// <summary>Gleiche Zeilen in gleicher Folge (Artikel, Menge, Auftragsart, Raum, Dauer, Preis).</summary>
    private static bool SameLines(WmsOrder order, Guid taskId, IReadOnlyList<WmsLineInputDto> lines)
    {
        var current = order.Lines.Where(line => line.TaskId == taskId).OrderBy(line => line.Sequence).ToList();
        return current.Count == lines.Count
            && current.Zip(lines).All(pair =>
                pair.First.ItemId.Value == pair.Second.ItemId
                && pair.First.Quantity == pair.Second.Quantity
                && pair.First.LineTypeNumber == pair.Second.LineTypeNumber
                && pair.First.Room == (pair.Second.Room ?? string.Empty)
                && pair.First.Duration == pair.Second.Duration
                && pair.First.UnitPrice == pair.Second.UnitPrice);
    }

    /// <summary>
    /// Zeilen des Portals (WR-P44): Kundenartikel über Id oder Artikel-Nr. des Lagerkunden, Menge &gt; 0, Dauer ≥ 0; Preis
    /// vom Server (WR-P37). Fremde Artikel lehnen Preisberechnung und <see cref="WmsOrderService.CheckLinesAsync"/> ab.
    /// </summary>
    private async Task<Result<IReadOnlyList<WmsLineInputDto>>> LinesAsync(Guid clientId, WmsPortalOrderInput input, CancellationToken cancellationToken)
    {
        var lines = (input.Lines ?? []).Where(line => line is not null).ToList();
        if (lines.Count == 0)
        {
            return Result.Ok<IReadOnlyList<WmsLineInputDto>>([]);
        }

        if (lines.Count > WmsOrderLimits.MaxLinesPerTask)
        {
            return Result.Fail<IReadOnlyList<WmsLineInputDto>>(WmsErrors.Rule(
                WmsOrderRuleNames.TooManyLines,
                $"Höchstens {WmsOrderLimits.MaxLinesPerTask} Zeilen je Etappe."));
        }

        var client = WmsClientId.From(clientId);
        var byNumber = new Dictionary<string, Guid>(StringComparer.Ordinal);
        var resolved = new List<(Guid ItemId, WmsPortalOrderLine Line)>(lines.Count);
        foreach (var line in lines)
        {
            if (line.Quantity <= 0m || line.Duration < 0m || line.OrderTypeNumber <= 0)
            {
                return Result.Fail<IReadOnlyList<WmsLineInputDto>>(WmsErrors.Rule(
                    WmsRuleNames.ValueInvalid,
                    "Jede Position braucht eine Menge über 0, eine Dauer ab 0 und eine Auftragsart."));
            }

            if (line.ItemId is { } itemId && itemId != Guid.Empty)
            {
                resolved.Add((itemId, line));
                continue;
            }

            var number = WmsValues.Clean(line.ItemNumber);
            if (!byNumber.TryGetValue(number, out var found))
            {
                var item = number.Length == 0 ? null : await items.FindByNumberAsync(client, number, cancellationToken).ConfigureAwait(false);
                if (item is null || item.IsDeleted || item.ClientId != client)
                {
                    return Result.Fail<IReadOnlyList<WmsLineInputDto>>(WmsErrors.Rule(
                        WmsRuleNames.ItemNotFound,
                        $"Der Kundenartikel «{number}» ist beim Lagerkunden unbekannt."));
                }

                found = item.Id.Value;
                byNumber[number] = found;
            }

            resolved.Add((found, line));
        }

        var priced = await PricesAsync(clientId, input.Addresses, resolved, cancellationToken).ConfigureAwait(false);
        if (priced.IsFailed)
        {
            return priced.ToResult<IReadOnlyList<WmsLineInputDto>>();
        }

        return Result.Ok<IReadOnlyList<WmsLineInputDto>>(resolved
            .Select((row, index) => new WmsLineInputDto(
                row.ItemId,
                row.Line.Quantity,
                row.Line.OrderTypeNumber,
                WmsValues.Clean(row.Line.Room),
                priced.Value[index],
                row.Line.Duration))
            .ToList());
    }

    /// <summary>Preis je Zeile nach dem Preismodell des Lagerkunden (WR-71), in Abschnitten der Preisberechnung.</summary>
    private async Task<Result<IReadOnlyList<decimal>>> PricesAsync(
        Guid clientId,
        IReadOnlyList<WmsPortalOrderAddress>? addresses,
        IReadOnlyList<(Guid ItemId, WmsPortalOrderLine Line)> lines,
        CancellationToken cancellationToken)
    {
        var from = PriceAddress(addresses, WmsPortalOrderLimits.FromAddressKind);
        var to = PriceAddress(addresses, WmsPortalOrderLimits.ToAddressKind);
        var result = new decimal[lines.Count];
        for (var offset = 0; offset < lines.Count; offset += WmsPricingLimits.MaxItems)
        {
            var positions = lines
                .Skip(offset)
                .Take(WmsPricingLimits.MaxItems)
                .Select((row, index) => new WmsPricePosition(offset + index + 1, row.ItemId, row.Line.Quantity, row.Line.OrderTypeNumber))
                .ToList();
            var calculated = await prices.CalculateAsync(clientId, new WmsPriceRequest(from, to, positions), cancellationToken).ConfigureAwait(false);
            if (calculated.IsFailed)
            {
                return calculated.ToResult<IReadOnlyList<decimal>>();
            }

            foreach (var line in calculated.Value)
            {
                if (line.Position >= 1 && line.Position <= lines.Count)
                {
                    result[line.Position - 1] = line.Price;
                }
            }
        }

        return Result.Ok<IReadOnlyList<decimal>>(result);
    }

    private static WmsPriceAddress PriceAddress(IReadOnlyList<WmsPortalOrderAddress>? addresses, int kind) =>
        (addresses ?? []).Where(address => address is not null && address.Kind == kind).OrderBy(address => address.SortOrder).FirstOrDefault() is { } found
            ? new WmsPriceAddress(WmsValues.Clean(found.Zip), WmsValues.Clean(found.City), WmsValues.Clean(found.AddressLine1))
            : new WmsPriceAddress(string.Empty, string.Empty, string.Empty);

    /// <summary>
    /// Plant die Anhänge (WR-P45) vor dem Port: Dateiname und Inhalt (höchstens <see cref="WmsOrderLimits.MaxDocumentBytes"/>)
    /// Pflicht; ein Anhang mit gleichem Dateinamen (ohne Gross-/Kleinschreibung) und gleichem Inhalt (SHA-256), der schon am
    /// Auftrag hängt oder in derselben Anfrage doppelt kommt, entfällt; mit den vorhandenen höchstens
    /// <see cref="WmsPortalOrderLimits.MaxDocumentsPerOrder"/>. Art und Grösse hat das Portal geprüft.
    /// </summary>
    /// <param name="orderId">Der bestehende Auftrag; <c>null</c> beim Anlegen.</param>
    /// <param name="list">Die Anhänge der Anfrage.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    internal async Task<Result<IReadOnlyList<WmsPortalOrderDocument>>> PlanDocumentsAsync(
        Guid? orderId,
        IReadOnlyList<WmsPortalOrderDocument>? list,
        CancellationToken cancellationToken)
    {
        var incoming = (list ?? []).Where(document => document is not null).ToList();
        if (incoming.Count == 0)
        {
            return Result.Ok<IReadOnlyList<WmsPortalOrderDocument>>([]);
        }

        if (incoming.Any(document => WmsValues.Clean(document.FileName).Length == 0
            || (document.Content?.Length ?? 0) == 0
            || document.Content!.Length > WmsOrderLimits.MaxDocumentBytes))
        {
            return Result.Fail<IReadOnlyList<WmsPortalOrderDocument>>(WmsErrors.Rule(
                WmsRuleNames.ValueInvalid,
                "Jeder Anhang braucht einen Dateinamen und einen Inhalt (höchstens 20 MB)."));
        }

        var existing = orderId is { } id
            ? await portalData.ListAttachmentKeysAsync(id, WmsPortalOrderLimits.MaxDocumentsPerOrder + 1, cancellationToken).ConfigureAwait(false)
            : [];
        var known = existing.Select(key => DocumentKey(key.FileName, key.Sha256)).ToHashSet(StringComparer.Ordinal);
        var planned = incoming
            .Where(document => known.Add(DocumentKey(document.FileName, Convert.ToHexStringLower(SHA256.HashData(document.Content!)))))
            .ToList();
        if (existing.Count + planned.Count > WmsPortalOrderLimits.MaxDocumentsPerOrder)
        {
            return Result.Fail<IReadOnlyList<WmsPortalOrderDocument>>(WmsErrors.Rule(
                WmsPortalOrderRuleNames.TooManyDocuments,
                $"Höchstens {WmsPortalOrderLimits.MaxDocumentsPerOrder} Anhänge je Auftrag."));
        }

        return Result.Ok<IReadOnlyList<WmsPortalOrderDocument>>(planned);
    }

    private static string DocumentKey(string? fileName, string sha256) =>
        WmsValues.Clean(fileName).ToUpperInvariant() + "|" + sha256;

    /// <summary>Anhänge des Portals (WR-P45) als Art 2 an Etappe 1, wie von <see cref="PlanDocumentsAsync"/> geplant.</summary>
    private async Task<Result> StoreDocumentsAsync(Guid orderId, Guid taskId, IReadOnlyList<WmsPortalOrderDocument> list, CancellationToken cancellationToken)
    {
        foreach (var document in list)
        {
            var stored = await documents.StoreAsync(
                orderId,
                taskId,
                WmsTaskDocumentKind.PortalAttachment,
                document.FileName,
                document.ContentType,
                document.Content ?? [],
                cancellationToken).ConfigureAwait(false);
            if (stored.IsFailed)
            {
                return stored.ToResult();
            }
        }

        return Result.Ok();
    }

    /// <summary>Rückgabe an das Portal: Nummern und Status aus dem Auftrag, Kontakt aus den Portaldaten.</summary>
    private async Task<WmsOrderRef> RefAsync(
        WmsOrder order,
        Guid taskId,
        WmsOrderPortalData? data,
        CancellationToken cancellationToken,
        WmsPortalOrderHeader? header = null)
    {
        var task = taskId == Guid.Empty || !orderGateway.IsAvailable
            ? null
            : (await orderGateway.GetTasksAsync([taskId], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        var head = orderGateway.IsAvailable
            ? (await orderGateway.GetOrderHeadsAsync([order.OrderId], cancellationToken).ConfigureAwait(false)).FirstOrDefault()
            : null;
        var requested = header?.RequestedStatus ?? data?.RequestedStatus;
        return new WmsOrderRef(
            order.OrderId,
            taskId,
            Version(order),
            WmsPortalOrderMapping.OrderNumber(task?.OrderNumber ?? head?.Number ?? data?.OrderNumber ?? 0),
            task?.TaskNumber ?? data?.TaskNumber ?? 0,
            task?.DossierNumber ?? head?.DossierNumber,
            task?.DossierId ?? head?.DossierId,
            head?.ResponsibleUserId,
            header?.Title ?? data?.Title ?? head?.Title ?? task?.OrderTitle ?? string.Empty,
            header?.ContactEmail ?? data?.ContactEmail ?? string.Empty,
            task?.DateFrom ?? header?.ExecutionDate ?? data?.ExecutionDate,
            WmsPortalOrderStatuses.Of(task?.Status, requested));
    }
}
