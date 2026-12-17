using Helios.Modules.Warehouse.Application.Wms.Devices.Info;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Helios.Modules.Warehouse.Api.Wms.Devices.Info;

/// <summary>
/// Lagerinformation der Scanner-App (Entwurf «Scanner-App» 5.10, 8.3, WR-S44, WR-S45; Paket S4). Drei Routen; Recht
/// <c>warehouse.wms.scanner.view</c> (WR-S06), geprüft in der Abfrage. Quellen: <c>WarehouseInfoViewModel.cs:116-149</c>,
/// <c>SP/usp_WMS_SD_WARE_GetItemInfo.sql</c>, <c>…GetBinInfo.sql</c>, <c>…GetItemPicture.sql</c>,
/// <c>ItemDetailPage</c> («Tipp → Artikeldetail»).
/// </summary>
[Route("api/v1/warehouse/wms/scanner")]
public sealed class ScannerInfoController(ISender sender) : ApiController(sender)
{
    /// <summary>Code (Seriennummer, Artikelcode) oder Lagerplatz nachschlagen.</summary>
    [HttpGet("info", Name = "WmsScanner.Info")]
    [ProducesResponseType<ScannerInfoDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Lookup([FromQuery] string? code, [FromQuery] string? symbology, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new LookupScannerInfo(code ?? string.Empty, symbology), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Karte eines Kundenartikels.</summary>
    [HttpGet("items/{itemId:guid}", Name = "WmsScanner.ItemCard")]
    [ProducesResponseType<ScannerItemCardDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ItemCard(Guid itemId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetScannerItemCard(itemId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Erstes Bild eines Kundenartikels; ohne Bild 404 (die App zeigt einen Platzhalter).</summary>
    [HttpGet("items/{itemId:guid}/picture", Name = "WmsScanner.ItemPicture")]
    [ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "image/jpeg", "image/png", "image/gif", "image/bmp")]
    public async Task<IActionResult> ItemPicture(Guid itemId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetScannerItemPicture(itemId), cancellationToken);
        if (result.IsFailed)
        {
            return Failure(result);
        }

        Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
        Response.Headers[HeaderNames.CacheControl] = "private, no-store";
        return File(result.Value.Content, result.Value.ContentType);
    }
}
