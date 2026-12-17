using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Portal.Rules;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Orders.Portal;

/// <summary>
/// Port <see cref="IWmsPortalOrderDirectory"/> (Teil 4 B-5): Aufträge des Lagerkunden aus den Portaldaten
/// (<c>wms_order_portal_data</c>), Status, Nummern, Dossier, Titel, Ausführungsdatum und Beschreibung aus dem Auftrag über
/// den Port, Kundenartikel-Zeilen und Anhänge aus dem WMS. Nur Aufträge des übergebenen Lagerkunden (WR-P23, WR-P24).
/// </summary>
/// <remarks>
/// Gefiltert und sortiert wird in der Datenbank über die Portaldaten (wie das Original über die Kopie in der WMS-Datenbank,
/// <c>WP/usp_WEBAPI_ORDE_GetOrder.sql:178-213</c>); nur der Status steht im Auftrag: mit Status-Filter werden höchstens
/// <see cref="WmsPortalOrderLimits.MaxStatusScan"/> schmale Zeilen (Auftrag, Etappe, gewünschter Status) über den Port
/// geprüft, ganz gelesen werden nur die Aufträge der Seite. Das Abschlussdatum des Dossiers kommt über
/// <see cref="IWarehouseNames"/> (je Dossier einmal); liegt es vor heute, zeigt das Portal 99 «erledigt» wie
/// <c>usp_WEBAPI_ORDE_GetOrder.sql:310-354</c> (<c>dtmFirstWorkingDate</c>); der Filter 14 findet Reservationen auch in
/// abgeschlossenen Dossiers (WR-P39). Ohne Port (Ersatz-Umsetzung) bleibt der Status der Etappe.
/// </remarks>
public sealed class WmsPortalOrderDirectory(
    IWmsOrderPortalDataStore store,
    IWmsOrderGateway orderGateway,
    IWmsTaskDocumentStore documents,
    IDateTimeProvider clock,
    IWarehouseNames? names = null)
    : IWmsPortalOrderDirectory
{
    private static readonly WmsPortalOrderFilter NoFilter = new(null, null, null, null, null, null, null, null, null, null, null, null);

    /// <inheritdoc />
    public async Task<WmsPortalOrderPage> SearchAsync(
        Guid clientId,
        WmsPortalOrderFilter filter,
        int page,
        int pageSize,
        WmsPortalOrderSort sort,
        bool descending,
        CancellationToken cancellationToken)
    {
        if (clientId == Guid.Empty)
        {
            return new WmsPortalOrderPage([], 0);
        }

        filter ??= NoFilter;
        var size = Math.Clamp(pageSize, 1, WmsPortalOrderLimits.MaxPageSize);
        var skip = (long)(Math.Max(page, 1) - 1) * size;
        if (filter.PortalStatus is not { } wanted)
        {
            var found = await store.SearchAsync(clientId, filter, sort, descending, (int)Math.Min(skip, int.MaxValue), size, cancellationToken)
                .ConfigureAwait(false);
            var tasks = await TasksAsync(found.Items.Select(entry => entry.Data.TaskId), cancellationToken).ConfigureAwait(false);
            var shown = found.Items.Where(entry => Visible(entry.Data.TaskId, tasks)).ToList();
            var closing = await ClosingDatesAsync(tasks.Values, cancellationToken).ConfigureAwait(false);
            var views = await ViewsAsync(shown, tasks, closing, cancellationToken).ConfigureAwait(false);
            return new WmsPortalOrderPage(views, Math.Max(0, found.TotalCount - (found.Items.Count - shown.Count)));
        }

        // Status nur im Auftrag: schmale Kandidaten in der Folge der Suche, Status über den Port, ganz gelesen nur die Seite.
        var candidates = await store.ListStatusCandidatesAsync(clientId, filter with { PortalStatus = null }, sort, descending, WmsPortalOrderLimits.MaxStatusScan, cancellationToken)
            .ConfigureAwait(false);
        var candidateTasks = await TasksAsync(candidates.Select(candidate => candidate.TaskId), cancellationToken).ConfigureAwait(false);
        var candidateClosing = await ClosingDatesAsync(candidateTasks.Values, cancellationToken).ConfigureAwait(false);
        var today = clock.Today;
        var matching = candidates
            .Where(candidate => Visible(candidate.TaskId, candidateTasks)
                && MatchesStatus(wanted, candidate.TaskId, candidate.RequestedStatus, candidateTasks, candidateClosing, today))
            .ToList();
        var slice = matching.Skip((int)Math.Min(skip, int.MaxValue)).Take(size).ToList();
        var entries = slice.Count == 0
            ? new Dictionary<Guid, WmsOrderPortalEntry>()
            : (await store.FindManyAsync(clientId, slice.Select(candidate => candidate.OrderId).ToList(), cancellationToken).ConfigureAwait(false))
                .ToDictionary(entry => entry.Data.OrderId);
        var pageItems = slice
            .Select(candidate => entries.GetValueOrDefault(candidate.OrderId))
            .OfType<WmsOrderPortalEntry>()
            .ToList();
        return new WmsPortalOrderPage(await ViewsAsync(pageItems, candidateTasks, candidateClosing, cancellationToken).ConfigureAwait(false), matching.Count);
    }

    /// <inheritdoc />
    public async Task<WmsPortalOrderView?> GetAsync(Guid clientId, Guid orderId, CancellationToken cancellationToken)
    {
        if (clientId == Guid.Empty || orderId == Guid.Empty)
        {
            return null;
        }

        var entry = await store.FindAsync(clientId, orderId, cancellationToken).ConfigureAwait(false);
        if (entry is null)
        {
            return null;
        }

        var tasks = await TasksAsync([entry.Data.TaskId], cancellationToken).ConfigureAwait(false);
        if (!Visible(entry.Data.TaskId, tasks))
        {
            return null;
        }

        var closing = await ClosingDatesAsync(tasks.Values, cancellationToken).ConfigureAwait(false);
        return (await ViewsAsync([entry], tasks, closing, cancellationToken).ConfigureAwait(false)).FirstOrDefault();
    }

    /// <inheritdoc />
    public async Task<WmsDocumentContent?> OpenDocumentAsync(Guid clientId, Guid orderId, Guid documentId, CancellationToken cancellationToken)
    {
        if (clientId == Guid.Empty || orderId == Guid.Empty || documentId == Guid.Empty
            || await store.FindAsync(clientId, orderId, cancellationToken).ConfigureAwait(false) is null)
        {
            return null;
        }

        // Nur Anhänge dieses Auftrags (WR-P24): die Id allein genügt nicht.
        var attachments = await store.ListAttachmentsAsync([orderId], WmsPortalOrderLimits.MaxDocumentsPerOrder, cancellationToken).ConfigureAwait(false);
        if (attachments.All(attachment => attachment.Id != documentId))
        {
            return null;
        }

        var content = await documents.OpenAsync(documentId, cancellationToken).ConfigureAwait(false);
        return content is null ? null : new WmsDocumentContent(content.FileName, content.ContentType, new MemoryStream(content.Content, writable: false));
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> ListCostCentersAsync(Guid clientId, CancellationToken cancellationToken) =>
        clientId == Guid.Empty
            ? Task.FromResult<IReadOnlyList<string>>([])
            : store.ListCostCentersAsync(clientId, WmsPortalOrderLimits.MaxCostCenters, cancellationToken);

    /// <summary>Status für das Portal (WR-P38): aus dem Auftrag, 14 aus den Portaldaten (der Auftrag kennt 14 nicht).</summary>
    internal static int TaskStatus(WmsOrderPortalData data, WmsTaskInfo? task) =>
        WmsPortalOrderStatuses.Of(task?.Status, data.RequestedStatus);

    /// <summary>
    /// Status-Filter nach WR-P39: verglichen wird mit dem angezeigten Status (99 bei Abschlussdatum vor heute), nur der
    /// Filter 14 sieht vom Abschlussdatum ab und findet auch Reservationen abgeschlossener Dossiers (sie erscheinen mit 99).
    /// So das Original seit dem 06.01.2025: <c>usp_WEBAPI_ORDE_GetOrder.sql:324-327</c> «check for reservation then no
    /// filter»; «bestätigt» (in der Disposition angezeigt) bleibt auch dort 21 (<c>:188</c>).
    /// </summary>
    private static bool MatchesStatus(
        int wanted,
        Guid taskId,
        int requestedStatus,
        IReadOnlyDictionary<Guid, WmsTaskInfo> tasks,
        IReadOnlyDictionary<Guid, DateOnly> closingDates,
        DateOnly today)
    {
        var task = tasks.GetValueOrDefault(taskId);
        var closing = wanted == PortalOrderStatus.Reservation ? null : ClosingDate(task, closingDates);
        return PortalOrderStatus.From(
            WmsPortalOrderStatuses.Of(task?.Status, requestedStatus), task?.ShowInScheduling ?? false, closing, today) == wanted;
    }

    /// <summary>Abschlussdatum des Dossiers der Etappe; <c>null</c> ohne Etappe, Dossier oder Datum.</summary>
    private static DateOnly? ClosingDate(WmsTaskInfo? task, IReadOnlyDictionary<Guid, DateOnly> closingDates) =>
        task?.DossierId is { } dossierId && closingDates.TryGetValue(dossierId, out var closing) ? closing : null;

    /// <summary>Im Auftrag gelöschte Etappen erscheinen nicht; ohne Antwort des Ports gilt die Zeile der Portaldaten.</summary>
    private static bool Visible(Guid taskId, IReadOnlyDictionary<Guid, WmsTaskInfo> tasks) =>
        !tasks.TryGetValue(taskId, out var task) || !task.IsDeleted;

    private async Task<IReadOnlyDictionary<Guid, WmsTaskInfo>> TasksAsync(IEnumerable<Guid> taskIds, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, WmsTaskInfo>();
        var ids = taskIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0 || !orderGateway.IsAvailable)
        {
            return result;
        }

        foreach (var chunk in ids.Chunk(WmsOrderLimits.MaxPortIds))
        {
            foreach (var task in await orderGateway.GetTasksAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                result[task.TaskId] = task;
            }
        }

        return result;
    }

    /// <summary>
    /// Abschlussdaten der Dossiers der Etappen (nur Dossiers mit Datum), je Dossier einmal in Gruppen zu höchstens
    /// <see cref="WmsOrderLimits.MaxPortIds"/>. Die Lageraufträge liegen in Monatsdossiers je Lagerkunde: auch bei der
    /// Status-Suche sind es wenige Dossiers.
    /// </summary>
    private async Task<IReadOnlyDictionary<Guid, DateOnly>> ClosingDatesAsync(IEnumerable<WmsTaskInfo> tasks, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, DateOnly>();
        if (names is not { IsAvailable: true })
        {
            return result;
        }

        var dossierIds = tasks.Select(task => task.DossierId).OfType<Guid>().Where(id => id != Guid.Empty).Distinct().ToList();
        foreach (var chunk in dossierIds.Chunk(WmsOrderLimits.MaxPortIds))
        {
            foreach (var dossier in await names.GetDossiersAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                if (dossier.ClosingDate is { } closing)
                {
                    result[dossier.Id] = closing;
                }
            }
        }

        return result;
    }

    private async Task<IReadOnlyList<WmsPortalOrderView>> ViewsAsync(
        IReadOnlyList<WmsOrderPortalEntry> entries,
        IReadOnlyDictionary<Guid, WmsTaskInfo> tasks,
        IReadOnlyDictionary<Guid, DateOnly> closingDates,
        CancellationToken cancellationToken)
    {
        if (entries.Count == 0)
        {
            return [];
        }

        var lines = (await store.ListLinesAsync(entries.Select(entry => entry.Data.TaskId).ToList(), WmsPortalOrderLimits.MaxListLines, cancellationToken)
                .ConfigureAwait(false))
            .ToLookup(line => line.TaskId);
        var attachments = (await store.ListAttachmentsAsync(entries.Select(entry => entry.Data.OrderId).ToList(), WmsPortalOrderLimits.MaxListDocuments, cancellationToken)
                .ConfigureAwait(false))
            .ToLookup(document => document.OrderId);
        return entries.Select(entry =>
        {
            var task = tasks.GetValueOrDefault(entry.Data.TaskId);
            return View(entry, task, lines[entry.Data.TaskId], attachments[entry.Data.OrderId], ClosingDate(task, closingDates));
        }).ToList();
    }

    /// <summary>
    /// Eine Ansicht: Kopf aus den Portaldaten, aus dem Auftrag was dort geändert werden kann; das Abschlussdatum des Dossiers
    /// für den Status 99 (<see cref="PortalOrderStatus.From"/>).
    /// </summary>
    internal static WmsPortalOrderView View(
        WmsOrderPortalEntry entry,
        WmsTaskInfo? task,
        IEnumerable<WmsPortalLineRow> lines,
        IEnumerable<WmsTaskDocumentInfo> attachments,
        DateOnly? dossierClosingDate = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var data = entry.Data;
        return new WmsPortalOrderView(
            data.OrderId,
            data.TaskId,
            entry.Version,
            WmsPortalOrderMapping.OrderNumber(task?.OrderNumber ?? data.OrderNumber),
            task?.TaskNumber ?? data.TaskNumber,
            0,
            task is { OrderTitle.Length: > 0 } ? task.OrderTitle : data.Title,
            data.OrderDate,
            TaskStatus(data, task),
            task?.ShowInScheduling ?? false,
            dossierClosingDate,
            task?.DossierNumber,
            data.CustomerReference,
            data.CostCenter,
            data.ContactPerson,
            data.ContactPhone,
            data.ContactMobile,
            data.ContactEmail,
            task?.DateFrom ?? data.ExecutionDate,
            data.ExecutionTime,
            task?.Instructions ?? data.Description,
            data.Remarks,
            entry.PortalAccountId ?? Guid.Empty,
            data.Addresses(),
            lines.Select(line => new WmsPortalOrderLineView(
                line.LineId,
                line.ItemId,
                line.ItemNumber,
                line.ItemName,
                line.Quantity,
                line.Duration ?? 0m,
                line.LineTypeNumber,
                line.Room,
                line.UnitPrice,
                Math.Round(line.UnitPrice * line.Quantity, 2, MidpointRounding.AwayFromZero))).ToList(),
            attachments.Select(document => new WmsDocumentInfo(document.Id, document.FileName, document.FileName, document.ContentType, document.Size)).ToList(),
            entry.LegacyOrderUserId);
    }
}
