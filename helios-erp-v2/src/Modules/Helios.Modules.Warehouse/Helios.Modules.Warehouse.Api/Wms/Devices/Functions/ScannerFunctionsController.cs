using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Application.Wms.Devices.Functions;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Devices.Functions;

/// <summary>
/// Freie Funktionen der Scanner-App (Entwurf «Scanner-App» 5.6 bis 5.9, 8.3; Paket S4). Vier Routen; Recht
/// <c>warehouse.wms.scanner.edit</c> (WR-S06), geprüft in Abfrage bzw. Befehl. Quellen: Auswahllisten
/// <c>AddViewModel.cs:351-387</c> mit <c>SP/usp_WMS_SD_WARE_GetClientGroupItem.sql</c> (Typ 0 bis 2), Artikelwahl
/// <c>AddViewModel.cs:212-244</c>. Scans und Abschluss laufen über die Routen <c>drafts/…</c> von S1.
/// </summary>
/// <remarks>
/// Entfallen (C-097, ohne Fundstelle im Gerät): die Anzahl der eigenen offenen Umlagerungs-Ausgänge auf der Seite
/// «Eingang» (Entwurf WR-S43). <c>TransferInPage.cs:2787</c> bindet <c>itemList.Count</c> nur an den Hinweis
/// «Seriennummern scannen», die Prozeduren zählen keine Ausgänge je Benutzer.
/// </remarks>
[Route("api/v1/warehouse/wms/scanner")]
public sealed class ScannerFunctionsController(ISender sender) : ApiController(sender)
{
    /// <summary>Lagerkunden mit Kürzel («Mandant»).</summary>
    [HttpGet("clients", Name = "WmsScanner.Clients")]
    [ProducesResponseType<IReadOnlyList<ScannerOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Clients(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListScannerClients(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Gruppen eines Lagerkunden.</summary>
    [HttpGet("clients/{clientId:guid}/groups", Name = "WmsScanner.Groups")]
    [ProducesResponseType<IReadOnlyList<ScannerOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Groups(Guid clientId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListScannerGroups(clientId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Kundenartikel mit Seriennummern einer Gruppe, gesucht in Nummer und Name.</summary>
    [HttpGet("groups/{groupId:guid}/items", Name = "WmsScanner.Items")]
    [ProducesResponseType<IReadOnlyList<ScannerOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Items(Guid groupId, [FromQuery] string? search, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListScannerItems(groupId, search), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Lagerkunde und Artikel der Liste «Hinzufügen» (ohne Artikel nur der Lagerkunde); ein Wechsel leert die Liste.</summary>
    [HttpPut("drafts/{draftId:guid}/item", Name = "WmsScanner.SelectItem")]
    [ProducesResponseType<ScanDraftDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SelectItem(Guid draftId, [FromBody] SelectScannerItemRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new SelectScannerItem(draftId, body.ClientId, body.ItemId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}

/// <summary>Körper von <c>PUT drafts/{id}/item</c>.</summary>
/// <param name="ClientId">Lagerkunde.</param>
/// <param name="ItemId">Kundenartikel; leer = nur den Lagerkunden wählen (Artikel und Liste fallen weg).</param>
public sealed record SelectScannerItemRequest(Guid ClientId, Guid? ItemId);
