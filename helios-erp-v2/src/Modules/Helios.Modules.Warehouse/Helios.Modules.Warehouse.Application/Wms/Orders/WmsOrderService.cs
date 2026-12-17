using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Orders.Portal;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Wms.Orders;

/// <summary>Kopf, Etappe 1, Adressen und Leistungspositionen eines Lagerauftrags (über den Port an den Auftrag).</summary>
/// <param name="Title">Titel.</param>
/// <param name="OrderDate">Auftragsdatum.</param>
/// <param name="CustomerReference">Kunden-Referenz.</param>
/// <param name="CustomerAddressId">Kundenadresse; leer = die des Kunden.</param>
/// <param name="CustomerContactId">Kontakt.</param>
/// <param name="Notes">Interne Bemerkung.</param>
/// <param name="Task">Etappe 1; «Datum von» ist das Ausführungsdatum (Monatsdossier, WR-55).</param>
/// <param name="Addresses">Adressen der Etappe.</param>
/// <param name="ServicePositions">Leistungspositionen (Auftragspositionen).</param>
public sealed record WmsOrderInput(
    string Title,
    DateOnly OrderDate,
    string CustomerReference,
    Guid? CustomerAddressId,
    Guid? CustomerContactId,
    string Notes,
    WmsTaskDraft Task,
    IReadOnlyList<WmsAddressDraft> Addresses,
    IReadOnlyList<WmsServicePositionDraft> ServicePositions);

/// <summary>Eine Kundenartikel-Zeile (WR-50).</summary>
public sealed record WmsLineInputDto(Guid ItemId, decimal Quantity, int LineTypeNumber, string Room, decimal UnitPrice, decimal? Duration);

/// <summary>Änderung einer Kundenartikel-Zeile: ohne <c>LineId</c> neu, mit <c>LineId</c> ändern bzw. mit <c>Remove</c> entfernen.</summary>
public sealed record WmsLineChangeDto(Guid? LineId, WmsLineInputDto? Line, bool Remove);

/// <summary>Ergebnis von <c>CreateWmsOrder</c>.</summary>
public sealed record WmsOrderCreatedDto(Guid WmsOrderId, Guid OrderId, Guid TaskId, int OrderNumber, int TaskNumber, Guid DossierId, bool WasCreated);

/// <summary>Regelnamen der Lageraufträge, die der Kern nicht kennt (Paket WA).</summary>
public static class WmsOrderRuleNames
{
    /// <summary>Lagerkunde inaktiv.</summary>
    public const string ClientInactive = "wms.order.client_inactive";

    /// <summary>Sparte gehört nicht zum Lagerkunden.</summary>
    public const string BranchNotOfClient = "wms.order.branch_not_of_client";

    /// <summary>Zuständige des Lagerkunden fehlen für das Monatsdossier.</summary>
    public const string ResponsiblesMissing = "wms.order.responsibles_missing";

    /// <summary>Zu viele Zeilen oder Änderungen.</summary>
    public const string TooManyLines = "wms.order.too_many_lines";

    /// <summary>Zeitraum ungültig.</summary>
    public const string PeriodInvalid = "wms.order.period_invalid";

    /// <summary>Das gewählte Dossier gehört nicht zum Kunden des Lagerkunden (WR-M31, Befund P4 der Prüfung OA).</summary>
    public const string DossierNotOfCustomer = "wms.order.dossier_not_of_customer";
}

/// <summary>Ein neuer Lagerauftrag (Ablauf «Lagerauftrag anlegen», WR-56).</summary>
/// <param name="PortalHeader">Portaldaten des Portals (Teil 4 B-4); ohne sie gelten die der Masken.</param>
public sealed record WmsOrderCreation(
    Guid RequestId,
    Guid ClientId,
    Guid? ClientBranchId,
    Guid? DossierId,
    Guid? ChecklistId,
    WmsOrderInput Order,
    IReadOnlyList<WmsLineInputDto> Lines,
    WmsOrderSource Source,
    Guid? PortalAccountId = null,
    WmsPortalOrderHeader? PortalHeader = null);

/// <summary>Ergebnis von <see cref="WmsOrderService.CreateOrderAsync"/>: Rückgabe und WMS-Teil (neu oder bestehend, verfolgt).</summary>
public sealed record WmsOrderCreatedResult(WmsOrderCreatedDto Created, WmsOrder Order);

/// <summary>
/// Ablauf der Lageraufträge über die Ports (WR-55 bis WR-58), gemeinsam für die Befehle und das Portal. Rechte prüft der
/// Aufrufer; gespeichert wird im Befehl (eigene Zeilen zuletzt, `V` S-1, S-6).
/// </summary>
/// <remarks>
/// Berichtigt: wiederholbar statt zwei Datenbanken ohne Transaktion (F-WK-21), Monatsdossier nach Monat und Jahr nur
/// unter Lagerdossiers (F-WK-17, F-WK-18; Suche im Dossier-Modul, <c>EnsureWarehouseMonthDossier</c>). Ein gewähltes Dossier
/// muss zum Kunden des Lagerkunden gehören (WR-M31). Neu angelegte Aufträge erhalten Portaldaten (Teil 4 B-5), damit das
/// Portal wie im Original alle Aufträge des Lagerkunden zeigt. <paramref name="names"/> und <paramref name="portalData"/>
/// liefert der Container immer; fehlen sie (nur ältere Tests), entfallen Dossierprüfung und Portaldaten.
/// </remarks>
public sealed class WmsOrderService(
    IWmsOrderRepository orders,
    IWmsClientRepository clients,
    IWmsItemReader items,
    IWmsOrderGateway orderGateway,
    IWmsDossierGateway dossierGateway,
    WmsSettings settings,
    IWarehouseNames? names = null,
    IWmsOrderPortalDataStore? portalData = null)
{
    /// <summary>Kurzname von <see cref="IWarehouseNames"/> in <c>IntegrationErrors.Unavailable</c>.</summary>
    public const string NamesPort = "warehouse_names";

    /// <summary>Legt den Lagerauftrag an oder vollendet einen früheren Aufruf mit derselben <c>RequestId</c>.</summary>
    public async Task<Result<WmsOrderCreatedDto>> CreateAsync(WmsOrderCreation request, CancellationToken cancellationToken)
    {
        var created = await CreateOrderAsync(request, cancellationToken).ConfigureAwait(false);
        return created.IsFailed ? created.ToResult<WmsOrderCreatedDto>() : Result.Ok(created.Value.Created);
    }

    /// <summary>Wie <see cref="CreateAsync"/>, mit dem WMS-Teil (für die Versionsmarke und die Etappe, Teil 4 B-4).</summary>
    public async Task<Result<WmsOrderCreatedResult>> CreateOrderAsync(WmsOrderCreation request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // (1) Schon vollständig angelegt → derselbe Auftrag (WR-56).
        if (await orders.FindByRequestAsync(request.RequestId, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            return await ExistingAsync(existing, request.ClientId, cancellationToken).ConfigureAwait(false);
        }

        // (2) Lagerkunde, Sparte, Zeilen.
        var client = await clients.GetAsync(WmsClientId.From(request.ClientId), cancellationToken).ConfigureAwait(false);
        if (client is null || client.IsDeleted)
        {
            return Result.Fail<WmsOrderCreatedResult>(WmsErrors.ClientNotFound(request.ClientId));
        }

        if (!client.IsActive)
        {
            return Result.Fail<WmsOrderCreatedResult>(WmsErrors.Rule(WmsOrderRuleNames.ClientInactive, "Der Lagerkunde ist inaktiv."));
        }

        WmsClientBranchId? branchId = null;
        if (request.ClientBranchId is { } branch && branch != Guid.Empty)
        {
            if (client.Branches.All(candidate => candidate.Id.Value != branch))
            {
                return Result.Fail<WmsOrderCreatedResult>(WmsErrors.Rule(WmsOrderRuleNames.BranchNotOfClient, "Die Sparte gehört nicht zum Lagerkunden."));
            }

            branchId = WmsClientBranchId.From(branch);
        }

        var lines = await CheckLinesAsync(request.ClientId, request.Lines, cancellationToken).ConfigureAwait(false);
        if (lines.IsFailed)
        {
            return lines.ToResult<WmsOrderCreatedResult>();
        }

        if (Unavailable() is { } unavailable)
        {
            return Result.Fail<WmsOrderCreatedResult>(unavailable);
        }

        // (3) Dossier gegeben (Kunde des Lagerkunden, WR-M31) oder Monatsdossier (WR-55).
        var dossierId = request.DossierId is { } chosen && chosen != Guid.Empty ? chosen : Guid.Empty;
        if (dossierId != Guid.Empty)
        {
            if (await CheckDossierAsync(dossierId, client.CustomerId, cancellationToken).ConfigureAwait(false) is { } dossierProblem)
            {
                return Result.Fail<WmsOrderCreatedResult>(dossierProblem);
            }
        }
        else
        {
            if (client.ResponsibleUserId is not { } responsible || client.ConsultantUserId is not { } consultant || client.SalesUserId is not { } sales)
            {
                return Result.Fail<WmsOrderCreatedResult>(WmsErrors.Rule(
                    WmsOrderRuleNames.ResponsiblesMissing,
                    "Für das Monatsdossier braucht der Lagerkunde Verantwortlichen, Berater und Verkauf."));
            }

            var key = MonthDossierKey.Of(request.Order.Task.DateFrom);
            var dossier = await dossierGateway.EnsureMonthDossierAsync(
                new WmsMonthDossierRequest(
                    client.CustomerId,
                    client.DepartmentId,
                    client.BranchId,
                    key.Year,
                    key.Month,
                    MonthDossierName.Format(key.Year, key.Month, WmsValues.DefaultLanguage, settings.MonthDossierName),
                    responsible,
                    consultant,
                    sales),
                cancellationToken).ConfigureAwait(false);
            if (dossier.IsFailed)
            {
                return dossier.ToResult<WmsOrderCreatedResult>();
            }

            dossierId = dossier.Value;
        }

        // (4) Auftrag (wiederholbar über RequestId).
        var created = await orderGateway.CreateOrderAsync(Draft(request.RequestId, dossierId, request.Order, request.PortalHeader), cancellationToken).ConfigureAwait(false);
        if (created.IsFailed)
        {
            return created.ToResult<WmsOrderCreatedResult>();
        }

        // (5) Verknüpfung mit Checkliste: gewählt, sonst die des Lagerkunden, sonst die erste der Sparte (WR-56).
        var checklistId = request.ChecklistId is { } list && list != Guid.Empty
            ? list
            : client.OrderChecklistId ?? await dossierGateway.GetDefaultOrderChecklistAsync(client.BranchId, cancellationToken).ConfigureAwait(false);
        var link = await dossierGateway.EnsureOrderLinkAsync(dossierId, created.Value.OrderId, checklistId, cancellationToken).ConfigureAwait(false);
        if (link.IsFailed)
        {
            return link.ToResult<WmsOrderCreatedResult>();
        }

        // (6) Eigene Zeilen; ein früherer Aufruf kann sie schon über den Auftrag angelegt haben.
        if (await orders.GetByOrderAsync(created.Value.OrderId, cancellationToken).ConfigureAwait(false) is { } partial)
        {
            return Result.Ok(new WmsOrderCreatedResult(Dto(partial, created.Value, dossierId, wasCreated: false), partial));
        }

        try
        {
            var order = WmsOrder.Create(
                WmsOrderId.New(),
                created.Value.OrderId,
                client.Id,
                branchId,
                request.Source,
                request.RequestId,
                request.PortalAccountId);
            order.AddTask(created.Value.TaskId);
            foreach (var line in lines.Value)
            {
                order.AddLine(created.Value.TaskId, line);
            }

            orders.Add(order);
            portalData?.Add(WmsOrderPortalData.Create(
                Guid.CreateVersion7(),
                created.Value.OrderId,
                created.Value.TaskId,
                client.Id,
                created.Value.OrderNumber,
                created.Value.TaskNumber,
                request.PortalHeader ?? WmsPortalOrderMapping.Header(request.Order)));
            return Result.Ok(new WmsOrderCreatedResult(Dto(order, created.Value, dossierId, wasCreated: true), order));
        }
        catch (DomainException exception)
        {
            return Result.Fail<WmsOrderCreatedResult>(WmsErrors.FromException(exception));
        }
    }

    /// <summary>Ändert Kopf, Etappe 1, Adressen und Leistungspositionen über den Port (WR-57).</summary>
    public Task<Result<WmsOrder>> UpdateAsync(Guid orderId, WmsOrderInput input, WmsOrderSource source, CancellationToken cancellationToken) =>
        UpdateAsync(orderId, input, source, null, cancellationToken);

    /// <summary>
    /// Ändert Kopf, Etappe 1, Adressen und Leistungspositionen über den Port (WR-57). Aus dem Portal mit dessen Kopf
    /// (<paramref name="portalHeader"/>): Kontakt und Kostenstelle gehen in den Auftrag, die Kontaktperson der Kundenadresse
    /// bleibt, und die interne Notiz wird nur bei Aufträgen aus dem Portal zu den Bemerkungen
    /// (<c>usp_WMS_ORDE_SaveOrder.sql:745-749</c>); bei Aufträgen aus Masken und Übernahme bleibt sie.
    /// </summary>
    public async Task<Result<WmsOrder>> UpdateAsync(
        Guid orderId,
        WmsOrderInput input,
        WmsOrderSource source,
        WmsPortalOrderHeader? portalHeader,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var order = await orders.GetByOrderAsync(orderId, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return Result.Fail<WmsOrder>(WmsErrors.OrderNotFound(orderId));
        }

        if (Unavailable() is { } unavailable)
        {
            return Result.Fail<WmsOrder>(unavailable);
        }

        if (source == WmsOrderSource.Portal)
        {
            // WR-57: aus dem Portal nur, solange Etappe 1 nicht «in Disposition zeigen» ist.
            var first = await FirstTaskAsync(order, cancellationToken).ConfigureAwait(false);
            if (first is null || first.IsDeleted || first.ShowInScheduling)
            {
                return Result.Fail<WmsOrder>(WmsErrors.Rule(
                    WmsRuleNames.OrderNotChangeable,
                    "Der Auftrag ist schon in der Disposition und lässt sich im Portal nicht mehr ändern."));
            }
        }

        var draft = source == WmsOrderSource.Portal && portalHeader is not null
            ? PortalUpdateDraft(order, input, portalHeader)
            : Draft(order.RequestId ?? Guid.Empty, Guid.Empty, input);
        var updated = await orderGateway.UpdateOrderAsync(orderId, draft, cancellationToken).ConfigureAwait(false);
        if (updated.IsFailed)
        {
            return updated.ToResult<WmsOrder>();
        }

        // Portaldaten der Masken nachführen; die des Portals schreibt das Portal selbst (Kontakt, Kostenstelle, Status).
        if (source != WmsOrderSource.Portal
            && portalData is not null
            && await portalData.GetByOrderAsync(orderId, cancellationToken).ConfigureAwait(false) is { } data)
        {
            data.ApplyOrderFields(WmsPortalOrderMapping.Header(input));
        }

        return Result.Ok(order);
    }

    /// <summary>Löscht den Lagerauftrag: nur ohne gelieferte Menge und ohne Sperre; zuerst der Auftrag (WR-58).</summary>
    public async Task<Result<WmsOrder>> DeleteAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var order = await orders.GetByOrderAsync(orderId, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return Result.Fail<WmsOrder>(WmsErrors.OrderNotFound(orderId));
        }

        if (order.Lines.Any(line => line.DeliveredQuantity > 0m) || order.Tasks.Any(task => task.LockedByUserId is not null))
        {
            return Result.Fail<WmsOrder>(WmsErrors.Rule(
                WmsRuleNames.OrderNotDeletable,
                "Der Auftrag ist in Bearbeitung oder schon (teilweise) geliefert und lässt sich nicht löschen."));
        }

        if (!orderGateway.IsAvailable)
        {
            return Result.Fail<WmsOrder>(IntegrationErrors.Unavailable(UnavailableWmsOrderGateway.PortName));
        }

        var deleted = await orderGateway.DeleteOrderAsync(orderId, cancellationToken).ConfigureAwait(false);
        if (deleted.IsFailed)
        {
            return deleted.ToResult<WmsOrder>();
        }

        orders.Remove(order);
        return Result.Ok(order);
    }

    /// <summary>Ändert die Kundenartikel-Zeilen einer Etappe (WR-50).</summary>
    public async Task<Result<WmsOrder>> SaveLinesAsync(Guid taskId, IReadOnlyList<WmsLineChangeDto> changes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var order = await orders.GetByTaskAsync(taskId, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return Result.Fail<WmsOrder>(WmsErrors.NotFound("Etappe", taskId));
        }

        if (order.GetTask(taskId).ClosedAt is not null)
        {
            return Result.Fail<WmsOrder>(WmsErrors.Rule(WmsRuleNames.TaskClosed, "Der Lagerauftrag ist abgeschlossen."));
        }

        var inputs = changes.Where(change => !change.Remove && change.Line is not null).Select(change => change.Line!).ToList();
        var checkedLines = await CheckLinesAsync(order.ClientId.Value, inputs, cancellationToken).ConfigureAwait(false);
        if (checkedLines.IsFailed)
        {
            return checkedLines.ToResult<WmsOrder>();
        }

        if (LineCountAfter(order, taskId, changes) > WmsOrderLimits.MaxLinesPerTask)
        {
            return Result.Fail<WmsOrder>(WmsErrors.Rule(WmsOrderRuleNames.TooManyLines, $"Höchstens {WmsOrderLimits.MaxLinesPerTask} Zeilen je Etappe."));
        }

        var index = 0;
        try
        {
            foreach (var change in changes)
            {
                if (change.Remove)
                {
                    order.RemoveLine(WmsOrderLineId.From(change.LineId!.Value));
                    continue;
                }

                var input = checkedLines.Value[index++];
                if (change.LineId is { } lineId)
                {
                    order.UpdateLine(WmsOrderLineId.From(lineId), input);
                }
                else
                {
                    order.AddLine(taskId, input);
                }
            }
        }
        catch (DomainException exception)
        {
            return Result.Fail<WmsOrder>(WmsErrors.FromException(exception));
        }

        orders.Update(order);
        return Result.Ok(order);
    }

    /// <summary>Prüft die Zeilen (WR-50): Kundenartikel des Lagerkunden, Auftragsart bekannt; liefert sie für die Domäne.</summary>
    public async Task<Result<IReadOnlyList<WmsLineInput>>> CheckLinesAsync(Guid clientId, IReadOnlyList<WmsLineInputDto> lines, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count == 0)
        {
            return Result.Ok<IReadOnlyList<WmsLineInput>>([]);
        }

        if (lines.Count > WmsOrderLimits.MaxLinesPerTask)
        {
            return Result.Fail<IReadOnlyList<WmsLineInput>>(WmsErrors.Rule(WmsOrderRuleNames.TooManyLines, $"Höchstens {WmsOrderLimits.MaxLinesPerTask} Zeilen je Etappe."));
        }

        var found = new Dictionary<Guid, WmsItemSummary>();
        foreach (var chunk in lines.Select(line => line.ItemId).Distinct().Chunk(WmsOrderLimits.MaxPortIds))
        {
            foreach (var item in await items.GetManyAsync(chunk, WmsValues.DefaultLanguage, cancellationToken).ConfigureAwait(false))
            {
                found[item.ItemId] = item;
            }
        }

        var types = (await orders.ListLineTypesAsync(cancellationToken).ConfigureAwait(false)).Select(type => type.Number).ToHashSet();
        var result = new List<WmsLineInput>(lines.Count);
        foreach (var line in lines)
        {
            if (!found.TryGetValue(line.ItemId, out var item) || item.IsDeleted)
            {
                return Result.Fail<IReadOnlyList<WmsLineInput>>(WmsErrors.Rule(WmsRuleNames.ItemNotFound, "Der Kundenartikel ist unbekannt oder gelöscht."));
            }

            if (item.ClientId != clientId)
            {
                return Result.Fail<IReadOnlyList<WmsLineInput>>(WmsErrors.Rule(
                    WmsRuleNames.LineWrongClient,
                    $"Der Kundenartikel {item.Number} gehört nicht zum Lagerkunden des Auftrags."));
            }

            if (!types.Contains(line.LineTypeNumber))
            {
                return Result.Fail<IReadOnlyList<WmsLineInput>>(WmsErrors.Rule(WmsRuleNames.LineTypeUnknown, "Die Auftragsart ist unbekannt."));
            }

            result.Add(new WmsLineInput(WmsItemId.From(line.ItemId), line.Quantity, line.LineTypeNumber, line.Room ?? string.Empty, line.UnitPrice, line.Duration));
        }

        return Result.Ok<IReadOnlyList<WmsLineInput>>(result);
    }

    /// <summary>
    /// Zahl der Zeilen der Etappe nach den Änderungen: bestehende + neue (ohne <c>LineId</c>) − entfernte bestehende.
    /// Geänderte Zeilen zählen nicht doppelt.
    /// </summary>
    internal static int LineCountAfter(WmsOrder order, Guid taskId, IReadOnlyList<WmsLineChangeDto> changes)
    {
        var existing = order.Lines.Where(line => line.TaskId == taskId).Select(line => line.Id.Value).ToHashSet();
        var added = changes.Count(change => !change.Remove && change.LineId is null && change.Line is not null);
        var removed = changes
            .Where(change => change.Remove && change.LineId is { } id && existing.Contains(id))
            .Select(change => change.LineId!.Value)
            .Distinct()
            .Count();
        return existing.Count + added - removed;
    }

    /// <summary>
    /// Der Entwurf für den Port (Feld für Feld). Mit dem Kopf des Portals gehen Kontakt und Kostenstelle mit; ohne ihn bleiben
    /// sie im Auftrag unverändert (die Masken führen sie in der Maske «Auftrag»).
    /// </summary>
    internal static WmsOrderDraft Draft(Guid requestId, Guid dossierId, WmsOrderInput input, WmsPortalOrderHeader? portalHeader = null) =>
        new(
            requestId,
            dossierId,
            input.Title ?? string.Empty,
            input.OrderDate,
            input.CustomerReference ?? string.Empty,
            input.CustomerAddressId,
            input.CustomerContactId,
            input.Notes ?? string.Empty,
            input.Task,
            input.Addresses ?? [],
            input.ServicePositions ?? [],
            portalHeader?.ContactPerson,
            portalHeader?.ContactPhone,
            portalHeader?.ContactMobile,
            portalHeader?.ContactEmail,
            portalHeader?.CostCenter);

    /// <summary>
    /// Entwurf beim Ändern aus dem Portal: Kontakt und Kostenstelle aus dem Portal, Kontaktperson der Kundenadresse bleibt
    /// (Original lässt <c>intAddrDID</c> stehen); die Notiz wird nur bei Aufträgen aus dem Portal zu den Bemerkungen
    /// (berichtigt: das Original überschrieb auch die interne Notiz eines Auftrags aus den Masken).
    /// </summary>
    internal static WmsOrderDraft PortalUpdateDraft(WmsOrder order, WmsOrderInput input, WmsPortalOrderHeader portalHeader) =>
        Draft(order.RequestId ?? Guid.Empty, Guid.Empty, input, portalHeader) with
        {
            Notes = order.Source == WmsOrderSource.Portal ? input.Notes ?? string.Empty : null,
            KeepCustomerContact = true,
        };

    private static WmsOrderCreatedDto Dto(WmsOrder order, WmsOrderCreated created, Guid dossierId, bool wasCreated) =>
        new(order.Id.Value, created.OrderId, created.TaskId, created.OrderNumber, created.TaskNumber, dossierId, wasCreated);

    private async Task<Result<WmsOrderCreatedResult>> ExistingAsync(WmsOrder existing, Guid clientId, CancellationToken cancellationToken)
    {
        if (existing.ClientId.Value != clientId)
        {
            return Result.Fail<WmsOrderCreatedResult>(new ConflictError("Die Id der Anfrage gehört zu einem Auftrag eines anderen Lagerkunden."));
        }

        var first = await FirstTaskAsync(existing, cancellationToken).ConfigureAwait(false);
        var head = orderGateway.IsAvailable
            ? (await orderGateway.GetOrderHeadsAsync([existing.OrderId], cancellationToken).ConfigureAwait(false)).FirstOrDefault()
            : null;
        return Result.Ok(new WmsOrderCreatedResult(
            new WmsOrderCreatedDto(
                existing.Id.Value,
                existing.OrderId,
                first?.TaskId ?? existing.Tasks.FirstOrDefault()?.TaskId ?? Guid.Empty,
                first?.OrderNumber ?? head?.Number ?? 0,
                first?.TaskNumber ?? 0,
                head?.DossierId ?? Guid.Empty,
                false),
            existing));
    }

    /// <summary>
    /// Prüft ein gewähltes Dossier (WR-M31, Befund P4 der Prüfung OA): bekannt, nicht gelöscht und vom Kunden des
    /// Lagerkunden. Ohne Leser (nur ältere Tests) entfällt die Prüfung.
    /// </summary>
    private async Task<IError?> CheckDossierAsync(Guid dossierId, Guid customerId, CancellationToken cancellationToken)
    {
        if (names is null)
        {
            return null;
        }

        if (!names.IsAvailable)
        {
            return IntegrationErrors.Unavailable(NamesPort);
        }

        var dossier = (await names.GetDossiersAsync([dossierId], cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(candidate => candidate.Id == dossierId);
        if (dossier is null || dossier.IsDeleted)
        {
            return WmsErrors.NotFound("Dossier", dossierId);
        }

        return dossier.CustomerId == customerId
            ? null
            : WmsErrors.Rule(WmsOrderRuleNames.DossierNotOfCustomer, "Das Dossier gehört nicht zum Kunden des Lagerkunden.");
    }

    private async Task<WmsTaskInfo?> FirstTaskAsync(WmsOrder order, CancellationToken cancellationToken)
    {
        if (!orderGateway.IsAvailable || order.Tasks.Count == 0)
        {
            return null;
        }

        var infos = await orderGateway.GetTasksAsync(order.Tasks.Select(task => task.TaskId).ToList(), cancellationToken).ConfigureAwait(false);
        return infos.Where(info => !info.IsDeleted).OrderBy(info => info.TaskNumber).FirstOrDefault()
            ?? infos.OrderBy(info => info.TaskNumber).FirstOrDefault();
    }

    private BusinessRuleError? Unavailable() =>
        !orderGateway.IsAvailable ? IntegrationErrors.Unavailable(UnavailableWmsOrderGateway.PortName)
        : !dossierGateway.IsAvailable ? IntegrationErrors.Unavailable(UnavailableWmsDossierGateway.PortName)
        : null;
}
