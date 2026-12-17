using System.Globalization;
using System.Text.Json;
using Helios.Modules.Warehouse.Application.Wms.Printing;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Helios.Modules.Warehouse.Api.Wms.Printing;

/// <summary>Lieferschein WMS einer Etappe.</summary>
public sealed record PrintWmsDeliveryNoteRequest(Guid OrderId, Guid TaskId, bool StoreAtTask);

/// <summary>Seriennummer-Etiketten.</summary>
public sealed record PrintWmsSerialLabelsRequest(IReadOnlyList<Guid>? SerialNumberIds, bool MarkPrinted)
{
    /// <inheritdoc />
    public override string ToString() => $"{nameof(PrintWmsSerialLabelsRequest)} {{ Anzahl = {SerialNumberIds?.Count ?? 0}, MarkPrinted = {MarkPrinted} }}";
}

/// <summary>Infoblätter eines Lagerkunden.</summary>
public sealed record PrintWmsItemInfoSheetsRequest(Guid ClientId, Guid? GroupId, Guid? ItemId, bool? WithSerialNumbers);

/// <summary>Lagerplatz-Etiketten eines Lagerorts und aller Fächer darunter.</summary>
public sealed record PrintWmsBinLabelsRequest(Guid LocationId);

/// <summary>
/// Druck der WMS-Masken als PDF zum Öffnen oder Speichern (WR-M64; Muster <c>InvoicePrintController</c>): Kopfzeilen
/// <c>X-Helios-Warnings</c> (JSON-Liste), <c>X-Helios-Page-Count</c> und beim abgelegten Lieferschein
/// <c>X-Helios-Document-Id</c>.
/// </summary>
[Route("api/v1/warehouse/wms")]
public sealed class WmsPrintController(ISender sender) : ApiController(sender)
{
    /// <summary>Hinweise als JSON-Liste.</summary>
    public const string WarningsHeader = "X-Helios-Warnings";

    /// <summary>Seitenzahl.</summary>
    public const string PageCountHeader = "X-Helios-Page-Count";

    /// <summary>Id des abgelegten Dokuments.</summary>
    public const string DocumentIdHeader = "X-Helios-Document-Id";

    private static readonly JsonSerializerOptions _headerJson = new(JsonSerializerDefaults.Web);

    /// <summary>Lieferschein WMS (Recht <c>order.orders.view</c>).</summary>
    [HttpPost("print/delivery-notes", Name = "WmsPrint.DeliveryNote")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> DeliveryNote([FromBody] PrintWmsDeliveryNoteRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new PrintWmsDeliveryNote(body.OrderId, body.TaskId, body.StoreAtTask), cancellationToken);
        if (result.IsFailed)
        {
            return Failure(result);
        }

        if (result.Value.DocumentId is { } documentId)
        {
            Response.Headers[DocumentIdHeader] = documentId.ToString("D", CultureInfo.InvariantCulture);
        }

        return PdfFile(result.Value.Pdf);
    }

    /// <summary>Seriennummer-Etiketten (Recht <c>warehouse.wms.items.view</c>, mit «gedruckt setzen» auch <c>.edit</c>).</summary>
    [HttpPost("print/serial-labels", Name = "WmsPrint.SerialLabels")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> SerialLabels([FromBody] PrintWmsSerialLabelsRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new PrintWmsSerialLabels(body.SerialNumberIds ?? [], body.MarkPrinted), cancellationToken);
        return result.IsSuccess ? PdfFile(result.Value) : Failure(result);
    }

    /// <summary>Infoblätter (Recht <c>warehouse.wms.items.view</c>).</summary>
    [HttpPost("print/item-info-sheets", Name = "WmsPrint.ItemInfoSheets")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> ItemInfoSheets([FromBody] PrintWmsItemInfoSheetsRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new PrintWmsItemInfoSheets(body.ClientId, body.GroupId, body.ItemId, body.WithSerialNumbers), cancellationToken);
        return result.IsSuccess ? PdfFile(result.Value) : Failure(result);
    }

    /// <summary>Lagerplatz-Etiketten (Recht <c>warehouse.stock.view</c>).</summary>
    [HttpPost("print/bin-labels", Name = "WmsPrint.BinLabels")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> BinLabels([FromBody] PrintWmsBinLabelsRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new PrintWmsBinLabels(body.LocationId), cancellationToken);
        return result.IsSuccess ? PdfFile(result.Value) : Failure(result);
    }

    /// <summary>Was der Druck kann (nur Anmeldung).</summary>
    [HttpGet("desk/capabilities", Name = "WmsPrint.Capabilities")]
    [ProducesResponseType<WmsDeskCapabilitiesDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Capabilities(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetWmsDeskCapabilities(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    private FileContentResult PdfFile(WmsPrintPdf pdf)
    {
        var disposition = new ContentDispositionHeaderValue("inline");
        disposition.SetHttpFileName(pdf.FileName);
        Response.Headers[HeaderNames.ContentDisposition] = disposition.ToString();
        Response.Headers[HeaderNames.CacheControl] = "no-store";
        Response.Headers[WarningsHeader] = JsonSerializer.Serialize(pdf.Warnings, _headerJson);
        Response.Headers[PageCountHeader] = pdf.PageCount.ToString(CultureInfo.InvariantCulture);
        return File(pdf.Content, "application/pdf");
    }
}
