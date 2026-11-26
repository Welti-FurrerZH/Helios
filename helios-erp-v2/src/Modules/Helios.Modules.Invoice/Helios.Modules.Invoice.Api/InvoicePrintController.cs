using System.Globalization;
using System.Text.Json;
using Helios.Modules.Invoice.Application.Mailing;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Helios.Modules.Invoice.Api;

/// <summary>Die Mail einer Rechnung, wie der Benutzer sie im Dialog «Mailen» abschickt.</summary>
/// <param name="TemplateId">Druckvorlage; <c>null</c> = ohne.</param>
/// <param name="To">Empfänger.</param>
/// <param name="Subject">Betreff.</param>
/// <param name="Body">Text (formatierter Text).</param>
public sealed record SendInvoiceMailRequest(Guid? TemplateId, IReadOnlyList<string>? To, string? Subject, string? Body)
{
    /// <summary>Nur die Anzahl: Adressen, Betreff und Text gehören in kein Protokoll.</summary>
    public override string ToString() => $"{nameof(SendInvoiceMailRequest)} {{ Empfänger = {To?.Count ?? 0} }}";
}

/// <summary>
/// Druck und Mail der Rechnung (Paket R4; Entwurf «Rechnung» 5.7, 5.8 und 8.4). Routen unter
/// <c>api/v1/invoice/invoices</c>, Routennamen <c>InvoicePrint.*</c>.
/// </summary>
[Route("api/v1/invoice/invoices")]
public sealed class InvoicePrintController(ISender sender) : ApiController(sender)
{
    /// <summary>Kopfzeile mit den Hinweisen als JSON-Liste.</summary>
    public const string WarningsHeader = "X-Helios-Warnings";

    /// <summary>Kopfzeile mit der Anzahl Seiten (0 = nicht bekannt, PDF aus der Ablage).</summary>
    public const string PageCountHeader = "X-Helios-Page-Count";

    /// <summary>
    /// Kopfzeilen tragen nur ASCII: Der Standard von <c>System.Text.Json</c> schreibt Umlaute und
    /// alle übrigen Zeichen ausserhalb von ASCII maskiert; der Browser liest sie mit
    /// <c>JSON.parse</c> zurück.
    /// </summary>
    private static readonly JsonSerializerOptions _headerJson = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Die Druckvorlagen, mit denen sich die Rechnung drucken lässt (Verwendung «Rechnung» oder «alle
    /// Dokumente», Bereich der Rechnung oder ohne Bereich), dazu ob Zahlteil und Ablage zur Verfügung stehen.
    /// </summary>
    [HttpGet("{id:guid}/print-templates", Name = "InvoicePrint.Templates")]
    [ProducesResponseType<InvoicePrintTemplatesDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Templates(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListInvoicePrintTemplates(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Das PDF der Rechnung zur Anzeige im Browser (<c>Content-Disposition: inline</c>). Die Hinweise
    /// stehen als JSON-Liste in der Kopfzeile <see cref="WarningsHeader"/>. Bei einer definitiven
    /// Rechnung hält das Journal den Druck fest (je Benutzer einmal am Tag); die Vorschau eines
    /// Entwurfs hat keine Wirkung.
    /// </summary>
    /// <param name="id">Die Rechnung.</param>
    /// <param name="templateId">Die Druckvorlage; ohne gilt das Drucklayout des Bereichs.</param>
    /// <param name="asCopy">Neu erzeugen mit dem Zusatz «Kopie».</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    [HttpGet("{id:guid}/pdf", Name = "InvoicePrint.Pdf")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> Pdf(Guid id, [FromQuery] Guid? templateId, [FromQuery] bool asCopy = false, CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new GetInvoicePdf(id, templateId, asCopy), cancellationToken);
        if (result.IsFailed)
        {
            return Failure(result);
        }

        // Das Journal «gedruckt» ist eine Nebenwirkung: Scheitert sie, wird das PDF trotzdem geliefert.
        await Sender.Send(new RecordInvoicePrinted(id, asCopy), cancellationToken);
        return PdfFile(result.Value);
    }

    /// <summary>Vorschlag der Mail der definitiven Rechnung (Empfänger, Betreff, Mailtext der Vorlage, Absender, Anhang).</summary>
    [HttpGet("{id:guid}/mail-proposal", Name = "InvoicePrint.MailProposal")]
    [ProducesResponseType<InvoiceMailProposalDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> MailProposal(Guid id, [FromQuery] Guid? templateId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetInvoiceMailProposal(id, templateId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Sendet die Mail mit dem Beleg der Rechnung als PDF-Anhang und schreibt das Journal.</summary>
    [HttpPost("{id:guid}/mail", Name = "InvoicePrint.Mail")]
    [ProducesResponseType<InvoiceMailSentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Mail(Guid id, [FromBody] SendInvoiceMailRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(
            new SendInvoiceMail(id, body.TemplateId, body.To ?? [], body.Subject ?? string.Empty, body.Body ?? string.Empty),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Das PDF als Datei zur Anzeige (<c>inline</c>) mit Dateiname, Hinweisen und Seitenzahl in den Kopfzeilen.</summary>
    private FileContentResult PdfFile(InvoicePdf pdf)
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
