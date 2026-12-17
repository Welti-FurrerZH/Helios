using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Serials;

/// <summary>Etikettennummern reservieren (WR-25).</summary>
public sealed record ReserveSerialLabelsRequest(Guid ClientId, int Count);

/// <summary>Eine Liste von Ids (Etiketten, «gedruckt»).</summary>
public sealed record WmsIdListRequest(IReadOnlyList<Guid> Ids);

/// <summary>Seriennummern an den Bestand angleichen (WR-97, C-097): die bestätigte Auswahl der Vorschau.</summary>
public sealed record AlignSerialStockRequest(Guid? ClientId, Guid BookingId, IReadOnlyList<SerialAlignCellInput> Cells);

/// <summary>
/// Seriennummern des WMS (Entwurf «WMS-Kern» 8.5, Paket WL): Suche, Einzelansicht mit Journal, «Wo ist…»,
/// Etiketten, Infoblatt, Abweichungen und Angleichung. Rechte prüfen die Befehle und Abfragen.
/// </summary>
[Route("api/v1/warehouse/wms/serials")]
public sealed class WmsSerialsController(ISender sender) : ApiController(sender)
{
    /// <summary>Seriennummern suchen; mindestens Lagerkunde, Kundenartikel, Nummer oder Fach.</summary>
    [HttpGet(Name = "WmsSerials.Search")]
    [ProducesResponseType<PagedResult<WmsSerialRowDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Search(
        [FromQuery] Guid? clientId,
        [FromQuery] Guid? itemId,
        [FromQuery] string? number,
        [FromQuery] SerialState? state,
        [FromQuery] Guid? locationId,
        [FromQuery] bool? isPrinted,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(
            new SearchSerialNumbers(new SerialSearch(clientId, itemId, number, state, locationId, isPrinted), page, pageSize),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Eine Seriennummer mit Journal.</summary>
    [HttpGet("{id:guid}", Name = "WmsSerials.Get")]
    [ProducesResponseType<WmsSerialDetailDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetSerialNumber(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Wo ist die Seriennummer?»: alle sichtbaren mit genau dieser Nummer.</summary>
    [HttpGet("where", Name = "WmsSerials.Where")]
    [ProducesResponseType<IReadOnlyList<WmsSerialRowDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Where([FromQuery] string number, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetSerialLocationInfo(number ?? string.Empty), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Etikettennummern reservieren (WR-25).</summary>
    [HttpPost("labels", Name = "WmsSerials.ReserveLabels")]
    [ProducesResponseType<IReadOnlyList<string>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ReserveLabels([FromBody] ReserveSerialLabelsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new ReserveSerialLabelNumbers(request.ClientId, request.Count), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Etikett gedruckt» setzen; Ergebnis = Zahl der geänderten.</summary>
    [HttpPost("printed", Name = "WmsSerials.MarkPrinted")]
    [ProducesResponseType<int>(StatusCodes.Status200OK)]
    public async Task<IActionResult> MarkPrinted([FromBody] WmsIdListRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new MarkSerialsPrinted(request.Ids ?? []), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Daten der Seriennummer-Etiketten.</summary>
    [HttpPost("labels/data", Name = "WmsSerials.LabelData")]
    [ProducesResponseType<IReadOnlyList<WmsSerialLabelDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> LabelData([FromBody] WmsIdListRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new ListSerialLabelData(request.Ids ?? []), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    // Die Route «item-labels/data» (Artikelnummer-Etikett, WR-M61) entfällt mit dem Etikett (OD, C-097; Nachzug W6).

    /// <summary>Daten des Infoblatts eines Kundenartikels.</summary>
    [HttpGet("items/{itemId:guid}/info-sheet", Name = "WmsSerials.InfoSheet")]
    [ProducesResponseType<WmsItemInfoSheetDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> InfoSheet(Guid itemId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetWmsItemInfoSheet(itemId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Abweichungen zwischen Bestand und Seriennummern (Administrator).</summary>
    [HttpGet("deviations", Name = "WmsSerials.Deviations")]
    [ProducesResponseType<IReadOnlyList<SerialStockDeviationDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Deviations([FromQuery] Guid? clientId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListSerialStockDeviations(clientId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Vorschau der Angleichung an den Bestand (Administrator, WR-97, C-097): bucht nichts, schlägt je Fach vor.
    /// Vorlage: usp_ITEM_SyncItemQtyWithSerialNo (Werkzeug ohne Aufrufer), umgekehrte Richtung.
    /// </summary>
    [HttpGet("align/preview", Name = "WmsSerials.AlignPreview")]
    [ProducesResponseType<SerialAlignPreviewDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> AlignPreview([FromQuery] Guid? clientId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new PreviewSerialStockAlignment(clientId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Seriennummern an den Bestand angleichen (Administrator, WR-97, C-097), mit genau der Auswahl der Vorschau.</summary>
    [HttpPost("align", Name = "WmsSerials.Align")]
    [ProducesResponseType<SerialAlignResult>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Align([FromBody] AlignSerialStockRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new AlignSerialStock(request.ClientId, request.BookingId, request.Cells ?? []), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}
