using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Application.Wms.Devices.Orders;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Devices.Orders;

/// <summary>Richtung im Anfragekörper (1 = Auslagern, 2 = Einlagern).</summary>
public sealed record ScannerOrderDirectionRequest(WmsDirection Direction);

/// <summary>
/// Aufträge am Scanner (Entwurf «Scanner-App» 5.3 bis 5.5, 6.6; Paket S3): Auftragsliste, Positionen, Annehmen,
/// Abbrechen und Zwischenspeichern. Fünf Routen; die Rechte prüfen Befehl bzw. Abfrage (<c>.view</c> für Liste und
/// Positionen, <c>.edit</c> für die übrigen). Scans und Abschluss laufen über die Routen der Scanlisten (S1).
/// </summary>
[Route("api/v1/warehouse/wms/scanner")]
public sealed class ScannerOrdersController(ISender sender) : ApiController(sender)
{
    /// <summary>Auftragsliste einer Richtung (<c>?direction=issue</c> bzw. <c>receipt</c>), nach Datum und Nummer.</summary>
    [HttpGet("orders", Name = "WmsScanner.Orders")]
    [ProducesResponseType<IReadOnlyList<ScannerOrderDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Orders([FromQuery] WmsDirection direction, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListScannerOrders(direction), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Positionen einer Etappe zur Ansicht (ohne Annahme).</summary>
    [HttpGet("orders/{taskId:guid}/lines", Name = "WmsScanner.OrderLines")]
    [ProducesResponseType<ScannerOrderLinesDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Lines(Guid taskId, [FromQuery] WmsDirection direction, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetScannerOrderLines(taskId, direction), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Annehmen»: Sperre und Scanliste; eine eigene Annahme öffnet die bestehende Liste.</summary>
    [HttpPost("orders/{taskId:guid}/accept", Name = "WmsScanner.AcceptOrder")]
    [ProducesResponseType<ScanDraftDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Accept(Guid taskId, [FromBody] ScannerOrderDirectionRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new AcceptScannerOrder(taskId, body.Direction), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Löschen» (Abbrechen): Liste verwerfen, Sperre frei.</summary>
    [HttpPost("orders/{taskId:guid}/release", Name = "WmsScanner.ReleaseOrder")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Release(Guid taskId, [FromBody] ScannerOrderDirectionRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new ReleaseScannerOrder(taskId, body.Direction), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>«Zwischenspeichern» bei «Auftrag Einlagern»: offene Zeilen erhalten den gescannten Platz.</summary>
    [HttpPost("drafts/{draftId:guid}/batches", Name = "WmsScanner.CommitBatch")]
    [ProducesResponseType<ScanDraftDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CommitBatch(Guid draftId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new CommitReceiptBatch(draftId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}
