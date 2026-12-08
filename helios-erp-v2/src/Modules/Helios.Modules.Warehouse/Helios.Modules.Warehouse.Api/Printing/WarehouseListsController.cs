using System.Globalization;
using FluentResults;
using Helios.Modules.Warehouse.Application.Printing;
using Helios.Shared.Api;
using Helios.Shared.Application.Errors;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Helios.Modules.Warehouse.Api.Printing;

/// <summary>
/// Listen und Buchungsbeleg der Maske «Lager» als PDF (Entwurf «Lager» 8.4 «L6»):
/// <c>POST api/v1/warehouse/lists/{kind}</c> mit den Angaben des Dialogs im Körper,
/// <c>GET api/v1/warehouse/lists/bookings/{bookingId}</c> und die Vorgaben des Dialogs. Lesen ohne
/// Wirkung; die Rechte prüfen die Abfragen. Die Anzahl Seiten steht in <see cref="PageCountHeader"/>.
/// </summary>
[Route("api/v1/warehouse/lists")]
public sealed class WarehouseListsController(ISender sender) : ApiController(sender)
{
    /// <summary>Kopfzeile mit der Anzahl Seiten (wie die Drucklisten der Disposition).</summary>
    public const string PageCountHeader = "X-Helios-Page-Count";

    /// <summary>Vorgaben des Dialogs «Drucken».</summary>
    [HttpGet("options", Name = "WarehouseLists.Options")]
    [ProducesResponseType<WarehouseListOptionsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetWarehouseListOptions(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Erzeugt die Liste.</summary>
    /// <param name="kind">Nummer der Liste (1 bis 6, <see cref="WarehouseListKind"/>).</param>
    /// <param name="filter">Die Angaben des Dialogs.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    [HttpPost("{kind:int}", Name = "WarehouseLists.Build")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> Build(int kind, [FromBody] WarehouseListFilter? filter, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(typeof(WarehouseListKind), kind))
        {
            return Failure(Result.Fail(new ValidationError("Kind", "Diese Liste gibt es nicht.")));
        }

        var result = await Sender.Send(new BuildWarehouseList((WarehouseListKind)kind, filter ?? new WarehouseListFilter()), cancellationToken);
        return result.IsSuccess ? Pdf(result.Value) : Failure(result);
    }

    /// <summary>Buchungsbeleg eines Vorgangs.</summary>
    /// <param name="bookingId">Der Vorgang.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    [HttpGet("bookings/{bookingId:guid}", Name = "WarehouseLists.BookingReceipt")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> BookingReceipt(Guid bookingId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new BuildBookingReceipt(bookingId), cancellationToken);
        return result.IsSuccess ? Pdf(result.Value) : Failure(result);
    }

    private FileContentResult Pdf(WarehouseListPdf pdf)
    {
        var disposition = new ContentDispositionHeaderValue("inline");
        disposition.SetHttpFileName(pdf.FileName);
        Response.Headers[HeaderNames.ContentDisposition] = disposition.ToString();
        Response.Headers[HeaderNames.CacheControl] = "no-store";
        Response.Headers[PageCountHeader] = pdf.PageCount.ToString(CultureInfo.InvariantCulture);
        return File(pdf.Content, "application/pdf");
    }
}
