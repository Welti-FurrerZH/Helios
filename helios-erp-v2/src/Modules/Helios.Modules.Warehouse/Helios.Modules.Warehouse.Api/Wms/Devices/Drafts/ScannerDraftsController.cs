using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Devices.Drafts;

/// <summary>
/// Scanlisten der Scanner-App (Entwurf «Scanner-App» 6.6, 8.2; Paket S1). Acht Routen; die Rechte prüfen Befehl bzw.
/// Abfrage: <c>warehouse.wms.scanner.view</c> für Kontext und Ansicht, sonst das Recht der Funktion (WR-S06). Fundstellen:
/// Kontext <c>LoginViewModel.cs</c>/<c>AppShell.cs</c>, Listen und Scans <c>MoveInViewModel.cs</c>,
/// <c>MoveOutViewModel.cs</c>, <c>TransferOut/InViewModel.cs</c>, <c>AddViewModel.cs</c>, <c>OrderMoveOut/InViewModel.cs</c>.
/// Entfallen (C-097, ohne Fundstelle): «Menge ändern» als eigene Route (<c>ChangeAmountCommand</c> in keiner Seite
/// gebunden; die Menge ändert ein erneuter Scan, WR-S21) und die Übersicht der eigenen Listen (sie steht im Kontext).
/// </summary>
[Route("api/v1/warehouse/wms/scanner")]
public sealed class ScannerDraftsController(ISender sender) : ApiController(sender)
{
    /// <summary>Benutzer, Standort, Rechte am Gerät, Umgebung und offene Listen.</summary>
    [HttpGet("context", Name = "WmsScanner.Context")]
    [ProducesResponseType<ScannerContextDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Context(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetScannerContext(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Öffnet die Liste einer freien Funktion oder setzt die offene fort.</summary>
    [HttpPost("drafts", Name = "WmsScanner.OpenDraft")]
    [ProducesResponseType<ScanDraftDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Open([FromBody] OpenScanDraftRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new OpenScanDraft(body.Function), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Eine eigene Liste.</summary>
    [HttpGet("drafts/{draftId:guid}", Name = "WmsScanner.Draft")]
    [ProducesResponseType<ScanDraftDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid draftId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetScanDraft(draftId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ein Scan; die Antwort nennt das Urteil und den neuen Stand der Liste.</summary>
    [HttpPost("drafts/{draftId:guid}/scans", Name = "WmsScanner.Scan")]
    [ProducesResponseType<ScanResultDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Scan(Guid draftId, [FromBody] SubmitScanRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(
            new SubmitScan(draftId, body.ScanId, body.Text ?? string.Empty, body.Symbology, body.Quantity, body.Confirm, body.SourceLocationId),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Löscht eine Zeile.</summary>
    [HttpDelete("drafts/{draftId:guid}/lines/{lineId:guid}", Name = "WmsScanner.RemoveLine")]
    [ProducesResponseType<ScanDraftDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RemoveLine(Guid draftId, Guid lineId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new RemoveScanLine(draftId, lineId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Löscht alle Zeilen eines Artikels.</summary>
    [HttpDelete("drafts/{draftId:guid}/items/{itemId:guid}", Name = "WmsScanner.RemoveItem")]
    [ProducesResponseType<ScanDraftDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RemoveItem(Guid draftId, Guid itemId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new RemoveScanItem(draftId, itemId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Bucht die Liste (alles oder nichts); Meldungen je Zeile in <c>issues</c>.</summary>
    [HttpPost("drafts/{draftId:guid}/complete", Name = "WmsScanner.Complete")]
    [ProducesResponseType<ScanCompletionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Complete(Guid draftId, [FromBody] CompleteScanDraftRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new CompleteScanDraft(draftId, body.BookingId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Verwirft die Liste einer freien Funktion.</summary>
    [HttpDelete("drafts/{draftId:guid}", Name = "WmsScanner.Discard")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Discard(Guid draftId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new DiscardScanDraft(draftId), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }
}

/// <summary>Körper von <c>POST drafts</c>.</summary>
/// <param name="Function">Freie Funktion (1 bis 5).</param>
public sealed record OpenScanDraftRequest(ScanFunction Function);

/// <summary>Körper von <c>POST drafts/{id}/scans</c>.</summary>
/// <param name="ScanId">Kennung des Scans vom Gerät.</param>
/// <param name="Text">Roher Text.</param>
/// <param name="Symbology">Angabe des Geräts oder der Kamera.</param>
/// <param name="Quantity">Menge nach der Abfrage.</param>
/// <param name="Confirm">Bestätigte Rückfrage.</param>
/// <param name="SourceLocationId">Gewähltes Quellfach nach der Rückfrage «Aus welchem Fach?» (Fachwahl am Gerät, W6b).</param>
public sealed record SubmitScanRequest(
    Guid ScanId,
    string? Text,
    string? Symbology,
    decimal? Quantity,
    ScanConfirmation Confirm,
    Guid? SourceLocationId = null);

/// <summary>Körper von <c>POST drafts/{id}/complete</c>.</summary>
/// <param name="BookingId">Vorgangsschlüssel vom Gerät.</param>
public sealed record CompleteScanDraftRequest(Guid BookingId);
