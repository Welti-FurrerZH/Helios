using System.Text.Json;
using Helios.Modules.Quotation.Application.OfferPrinting;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Helios.Modules.Quotation.Api;

/// <summary>
/// Druck der Offerte (Paket 4, Stufen 1 und 2): Vorlagen zur Auswahl, PDF-Vorschau mit Briefkopf,
/// Vertrag als zweites PDF und der Katalog der Marken. Routen unter <c>api/v1/quotation/offers</c>
/// (Entwurf «Offerte» 8.4).
/// </summary>
[Route("api/v1/quotation/offers")]
public sealed class OfferPrintController(ISender sender) : ApiController(sender)
{
    /// <summary>Kopfzeile mit den nicht ersetzten Marken als JSON-Liste.</summary>
    public const string UnresolvedHeader = "X-Helios-Unresolved";

    /// <summary>Kopfzeile mit den Hinweisen als JSON-Liste.</summary>
    public const string WarningsHeader = "X-Helios-Warnings";

    /// <summary>Kopfzeile mit der Anzahl Seiten.</summary>
    public const string PageCountHeader = "X-Helios-Page-Count";

    /// <summary>
    /// Kopfzeilen tragen nur ASCII: Der Standard von <c>System.Text.Json</c> schreibt Umlaute und
    /// alle übrigen Zeichen ausserhalb von ASCII als <c>\uXXXX</c>; der Browser liest sie mit
    /// <c>JSON.parse</c> zurück.
    /// </summary>
    private static readonly JsonSerializerOptions _headerJson = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Die Druckvorlagen, mit denen sich die Offerte drucken lässt (Verwendung «Offerte» oder «alle
    /// Dokumente», Bereich der Offerte oder ohne Bereich), nach Bezeichnung.
    /// </summary>
    [HttpGet("{id:guid}/print-templates", Name = "OfferPrint.Templates")]
    [ProducesResponseType<OfferPrintTemplatesDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Templates(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListOfferPrintTemplates(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Das PDF der Offerte zur Anzeige im Browser (<c>Content-Disposition: inline</c>). Die nicht
    /// ersetzten Marken und die Hinweise stehen als JSON-Listen in den Kopfzeilen
    /// <see cref="UnresolvedHeader"/> und <see cref="WarningsHeader"/>.
    /// </summary>
    /// <param name="id">Die Offerte.</param>
    /// <param name="templateId">Die Druckvorlage.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    [HttpGet("{id:guid}/pdf", Name = "OfferPrint.Pdf")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> Pdf(Guid id, [FromQuery] Guid templateId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetOfferPdf(id, templateId), cancellationToken);
        return result.IsSuccess ? PdfFile(result.Value) : Failure(result);
    }

    /// <summary>
    /// Der Vertrag der Druckvorlage als zweites PDF zur Offerte (Stufe 2), zur Anzeige im Browser;
    /// Kopfzeilen wie bei <see cref="Pdf"/>. Nennt die Vorlage keinen Vertrag, antwortet die Route
    /// mit einem Fehler der Regel <c>quotation.offer_print.no_contract</c>.
    /// </summary>
    /// <param name="id">Die Offerte.</param>
    /// <param name="templateId">Die Druckvorlage.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    [HttpGet("{id:guid}/contract-pdf", Name = "OfferPrint.ContractPdf")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> ContractPdf(Guid id, [FromQuery] Guid templateId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetOfferContractPdf(id, templateId), cancellationToken);
        return result.IsSuccess ? PdfFile(result.Value) : Failure(result);
    }

    /// <summary>Die Marken, die der Offertdruck kennt (für die Maske «Druckvorlage»). Verlangt nur eine Anmeldung.</summary>
    [HttpGet("placeholders", Name = "OfferPrint.Placeholders")]
    [ProducesResponseType<IReadOnlyList<OfferPlaceholderDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Placeholders(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListOfferPlaceholders(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Das PDF als Datei zur Anzeige (<c>inline</c>) mit Dateiname, Marken, Hinweisen und Seitenzahl in den Kopfzeilen.</summary>
    private FileContentResult PdfFile(OfferPdf pdf)
    {
        var disposition = new ContentDispositionHeaderValue("inline");
        disposition.SetHttpFileName(pdf.FileName);
        Response.Headers[HeaderNames.ContentDisposition] = disposition.ToString();
        Response.Headers[HeaderNames.CacheControl] = "no-store";
        Response.Headers[UnresolvedHeader] = JsonSerializer.Serialize(pdf.Unresolved, _headerJson);
        Response.Headers[WarningsHeader] = JsonSerializer.Serialize(pdf.Warnings, _headerJson);
        Response.Headers[PageCountHeader] = pdf.PageCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return File(pdf.Content, "application/pdf");
    }
}
