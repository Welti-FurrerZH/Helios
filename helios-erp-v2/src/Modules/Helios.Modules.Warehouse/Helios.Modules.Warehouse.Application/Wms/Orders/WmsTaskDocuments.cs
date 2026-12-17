using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Warehouse.Application.Wms.Orders;

/// <summary>
/// Daten des Lieferscheins WMS (WR-60): Kopf über den Port, Texte des Lagerkunden (WR-05), Zeilen = Kundenartikel-Zeilen
/// (mit gelieferter Menge und Seriennummern) und Auftragspositionen der Gruppenarten 1 und 3 ohne Lagermiete; je Zeile
/// Buchstabe der Auftragsart.
/// </summary>
public sealed class WmsDeliveryNoteSource(
    IWmsTaskDirectory directory,
    IWmsOrderGateway orderGateway,
    IWmsClientDirectory clients,
    IWmsSerialReader serials)
    : IWmsDeliveryNoteData
{
    /// <inheritdoc />
    public async Task<Result<WmsDeliveryNoteData>> GetAsync(Guid taskId, string language, CancellationToken cancellationToken)
    {
        if (!orderGateway.IsAvailable)
        {
            return Result.Fail<WmsDeliveryNoteData>(IntegrationErrors.Unavailable(UnavailableWmsOrderGateway.PortName));
        }

        var task = await directory.GetTaskAsync(taskId, cancellationToken).ConfigureAwait(false);
        if (task is null || task.IsDeleted)
        {
            return Result.Fail<WmsDeliveryNoteData>(WmsErrors.NotFound("Etappe", taskId));
        }

        var positions = await orderGateway.ListDeliveryPositionsAsync(taskId, cancellationToken).ConfigureAwait(false);
        if (positions.IsFailed)
        {
            return positions.ToResult<WmsDeliveryNoteData>();
        }

        var head = (await orderGateway.GetOrderHeadsAsync([task.OrderId], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        var types = (await directory.ListLineTypesAsync(language, cancellationToken).ConfigureAwait(false)).ToDictionary(type => type.Number);
        var lines = await directory.ListLinesAsync(taskId, null, cancellationToken).ConfigureAwait(false);
        var numbers = await WmsLineSerials.ByLineAsync(serials, lines.Select(line => line.LineId).ToList(), cancellationToken).ConfigureAwait(false);
        var facts = await clients.GetPaperFactsAsync(task.ClientId, language, cancellationToken).ConfigureAwait(false);

        var noteLines = lines
            .Select(line => new WmsDeliveryNoteLine(
                line.ItemNumber,
                line.ItemName,
                line.Quantity,
                line.LineTypeNumber,
                Letter(types, line.LineTypeNumber),
                line.Room,
                0,
                false,
                line.DeliveredQuantity,
                IsClientItem: true,
                numbers.GetValueOrDefault(line.LineId) ?? []))
            .Concat(positions.Value
                .Where(position => !position.IsDeleted && !position.IsWarehouseRent && position.GroupTypeNumber is 1 or 3)
                .Select(position => new WmsDeliveryNoteLine(
                    position.ItemNumber,
                    position.ItemName,
                    position.Quantity,
                    position.OrderTypeNumber,
                    Letter(types, position.OrderTypeNumber),
                    position.Room,
                    position.GroupTypeNumber,
                    position.IsWarehouseRent,
                    position.DeliveredQuantity)))
            .ToList();

        return Result.Ok(new WmsDeliveryNoteData(
            task.TaskId,
            task.OrderId,
            task.OrderNumber,
            task.TaskNumber,
            task.OrderTitle,
            task.TaskName,
            task.DateFrom,
            task.DossierNumber,
            head?.CustomerReference ?? string.Empty,
            task.CustomerId,
            head?.CustomerAddressId,
            task.FirstDeliveryAddressName,
            language,
            task.ClientId,
            task.ClientName,
            facts,
            noteLines));
    }

    private static string Letter(IReadOnlyDictionary<int, WmsLineTypeView> types, int number) =>
        types.TryGetValue(number, out var type) ? type.Letter : string.Empty;
}

/// <summary>
/// Dokumente der Etappen: mit Anbieter über den Port <see cref="IWmsDocumentArchive"/> (6.1), sonst Ersatz-Ablage
/// <c>wms_task_documents</c> mit Inhalt in <see cref="IWmsFileStore"/>. Verfolgt, gespeichert wird im Befehl. Die Liste
/// liest Inhaltsart und Grösse über <see cref="IWmsOrderReader"/>, nie den Inhalt (bis 20 MB je Datei).
/// </summary>
/// <remarks>
/// Anhänge aus dem Portal (<see cref="WmsTaskDocumentKind.PortalAttachment"/>) bleiben immer in der Ersatz-Ablage: Liste
/// und Abruf des Portals lesen nur dort, und der Port der Ablage kennt die Art nicht (Befund 11 der Nachprüfung WAP).
/// </remarks>
public sealed class WmsTaskDocumentStore(IWmsDocumentArchive archive, IWmsFileStore files, IWmsOrderRepository orders, IWmsOrderReader reader)
    : IWmsTaskDocumentStore
{
    /// <summary>Höchstens so viele Dokumente je Auftrag in einer Liste.</summary>
    public const int MaxListed = 100;

    /// <inheritdoc />
    public async Task<Result<Guid>> StoreAsync(
        Guid orderId,
        Guid taskId,
        WmsTaskDocumentKind kind,
        string fileName,
        string contentType,
        byte[] content,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var name = WmsValues.Clean(fileName);
        if (orderId == Guid.Empty || taskId == Guid.Empty || name.Length == 0 || content.Length == 0 || content.Length > WmsOrderLimits.MaxDocumentBytes)
        {
            return Result.Fail<Guid>(WmsErrors.Rule(WmsRuleNames.ValueInvalid, "Auftrag, Etappe, Dateiname und Inhalt (höchstens 20 MB) sind Pflicht."));
        }

        if (archive.IsAvailable && kind != WmsTaskDocumentKind.PortalAttachment)
        {
            return await archive.StoreTaskDocumentAsync(orderId, taskId, name, contentType, content, cancellationToken).ConfigureAwait(false);
        }

        var fileId = await files.PutAsync(content, contentType, cancellationToken).ConfigureAwait(false);
        var document = WmsTaskDocument.Create(Guid.CreateVersion7(), orderId, taskId, kind, fileId, name);
        orders.AddDocument(document);
        return Result.Ok(document.Id);
    }

    /// <inheritdoc />
    public async Task<WmsTaskDocumentContent?> OpenAsync(Guid documentId, CancellationToken cancellationToken)
    {
        var document = await orders.GetDocumentAsync(documentId, cancellationToken).ConfigureAwait(false);
        if (document is null || document.IsDeleted)
        {
            return null;
        }

        var file = await files.GetAsync(document.FileId, cancellationToken).ConfigureAwait(false);
        return file is { } found ? new WmsTaskDocumentContent(document.FileName, found.ContentType, found.Content) : null;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<WmsTaskDocumentInfo>> ListAsync(Guid orderId, CancellationToken cancellationToken) =>
        reader.ListDocumentsAsync(orderId, MaxListed, cancellationToken);
}
