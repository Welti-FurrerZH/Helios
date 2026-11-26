using Helios.Modules.Document.Application.PrintLayouts;
using Helios.Modules.Document.Application.Templates;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Helios.Modules.Document.Api;

/// <summary>
/// Ein Text einer Druckvorlage in den vier Systemsprachen, wie die Maske ihn sendet: formatierter
/// Text (<c>docs/druck/formatierte-texte.md</c>); der Server prüft ihn bei jedem Speichern.
/// </summary>
public sealed record TemplateTextsRequest(string? De, string? Fr, string? It, string? En);

/// <summary>
/// Angaben einer Druckvorlage beim Anlegen. <c>PrintLayoutId</c> (nachträglich angefügt):
/// Drucklayout oder <c>null</c> für die Vorgabe des Bereichs bzw. der Firma.
/// </summary>
public sealed record TemplateRequest(
    Guid? DepartmentId,
    string Name,
    string Usage,
    string? FileName,
    Guid? ContractId,
    Guid? ContractBlockId,
    Guid? MailTextId,
    Guid? MailTextBlockId,
    Guid? TextDocumentId,
    TemplateTextsRequest? Body,
    TemplateTextsRequest? Advertisement,
    TemplateTextsRequest? Footer,
    TemplateTextsRequest? Closing,
    Guid? PrintLayoutId = null);

/// <summary>Angaben einer Druckvorlage beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateTemplateRequest(
    uint Version,
    Guid? DepartmentId,
    string Name,
    string Usage,
    string? FileName,
    Guid? ContractId,
    Guid? ContractBlockId,
    Guid? MailTextId,
    Guid? MailTextBlockId,
    Guid? TextDocumentId,
    TemplateTextsRequest? Body,
    TemplateTextsRequest? Advertisement,
    TemplateTextsRequest? Footer,
    TemplateTextsRequest? Closing,
    Guid? PrintLayoutId = null);

/// <summary>
/// Entwurf einer Druckvorlage für die Vorschau, wie er im Formular steht; die Bezeichnung darf
/// noch fehlen. Vertrag, Mailtext und Dokument spielen für die Vorschau keine Rolle.
/// </summary>
public sealed record TemplatePreviewRequest(
    Guid? DepartmentId,
    string? Name,
    string Usage,
    TemplateTextsRequest? Body,
    TemplateTextsRequest? Advertisement,
    TemplateTextsRequest? Footer,
    TemplateTextsRequest? Closing,
    Guid? PrintLayoutId);

/// <summary>
/// Maske «Druckvorlage». Schreibende Aufrufe liefern die Vorlage im Stand nach dem Speichern
/// zurück.
/// </summary>
[Route("api/v1/document/templates")]
public sealed class TemplatesController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string TemplateByIdRoute = "Templates.GetById";

    /// <summary>Alle Druckvorlagen, sortiert nach Bezeichnung. Verlangt das Recht auf die Maske.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<TemplateDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListTemplates(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Druckvorlagen für die Auswahl in anderen Masken (Offerte, Auftrag, Rechnung), ohne Texte.
    /// Verlangt nur eine Anmeldung.
    /// </summary>
    /// <param name="usage">
    /// Dokument (quotation, order, invoice): die Vorlagen dieser Verwendung und jene für alle
    /// Dokumente; ohne Angabe alle Vorlagen.
    /// </param>
    /// <param name="departmentId">Bereich des Dokuments: seine Vorlagen und jene ohne Bereich; ohne Angabe alle Bereiche.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    [HttpGet("options")]
    [ProducesResponseType<IReadOnlyList<TemplateOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options(
        [FromQuery] string? usage, [FromQuery] Guid? departmentId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListTemplateOptions(usage, departmentId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = TemplateByIdRoute)]
    [ProducesResponseType<TemplateDto>(StatusCodes.Status200OK)]
    public Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken) => Current(id, cancellationToken);

    /// <summary>
    /// Inhalt einer Druckvorlage für den Druck eines Dokuments, in einer Sprache (de, fr, it, en;
    /// ohne Angabe Deutsch). Verlangt nur eine Anmeldung. Jeder der vier Texte kommt formatiert
    /// (<c>body</c> usw.) und als reiner Text (<c>bodyPlain</c> usw.).
    /// </summary>
    [HttpGet("{id:guid}/content")]
    [ProducesResponseType<TemplateContentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetContent(Guid id, [FromQuery] string? language, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetTemplateContent(id, language), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPost]
    [ProducesResponseType<TemplateDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] TemplateRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(
            new CreateTemplate(
                body.DepartmentId,
                body.Name,
                body.Usage,
                body.FileName,
                body.ContractId,
                body.ContractBlockId,
                body.MailTextId,
                body.MailTextBlockId,
                body.TextDocumentId,
                Texts(body.Body),
                Texts(body.Advertisement),
                Texts(body.Footer),
                Texts(body.Closing),
                body.PrintLayoutId),
            cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetTemplate(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(TemplateByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<TemplateDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateTemplateRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateTemplate(
                id,
                body.Version,
                body.DepartmentId,
                body.Name,
                body.Usage,
                body.FileName,
                body.ContractId,
                body.ContractBlockId,
                body.MailTextId,
                body.MailTextBlockId,
                body.TextDocumentId,
                Texts(body.Body),
                Texts(body.Advertisement),
                Texts(body.Footer),
                Texts(body.Closing),
                body.PrintLayoutId),
            cancellationToken);
        return updated.IsSuccess ? await Current(id, cancellationToken) : Failure(updated);
    }

    /// <summary>
    /// PDF-Vorschau der gespeicherten Vorlage mit ihrem wirksamen Drucklayout: Briefkopf,
    /// Musteradresse, Haupttext mit Musterwerten, Mustertabelle, Grussformel, Werbetext, Fusstext.
    /// Verlangt das Leserecht der Maske.
    /// </summary>
    /// <param name="id">Die Druckvorlage.</param>
    /// <param name="language">Sprache der Texte (de, fr, it, en; ersatzweise Deutsch); ohne Angabe Deutsch.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    [HttpGet("{id:guid}/preview")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> Preview(Guid id, [FromQuery] string? language, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetTemplatePreview(id, language), cancellationToken);
        return result.IsSuccess ? Pdf(result.Value) : Failure(result);
    }

    /// <summary>PDF-Vorschau eines Entwurfs, wie er im Formular steht; es wird nichts gespeichert.</summary>
    [HttpPost("preview")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "application/pdf")]
    public async Task<IActionResult> PreviewDraft(
        [FromBody] TemplatePreviewRequest body, [FromQuery] string? language, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new PreviewTemplateDraft(
                body.DepartmentId,
                body.Name ?? string.Empty,
                body.Usage,
                null,
                null,
                null,
                null,
                null,
                null,
                Texts(body.Body),
                Texts(body.Advertisement),
                Texts(body.Footer),
                Texts(body.Closing),
                body.PrintLayoutId,
                language),
            cancellationToken);
        return result.IsSuccess ? Pdf(result.Value) : Failure(result);
    }

    /// <summary>Löscht die Druckvorlage. Die Zeile bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteTemplate(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    private static TemplateTextsDto? Texts(TemplateTextsRequest? texts) =>
        texts is null ? null : new TemplateTextsDto(texts.De, texts.Fr, texts.It, texts.En);

    private FileContentResult Pdf(PrintPreviewDto preview)
    {
        // «inline»: Der Browser zeigt das PDF an, statt es herunterzuladen; der Name gilt beim Speichern.
        Response.Headers.ContentDisposition = new ContentDispositionHeaderValue("inline") { FileNameStar = preview.FileName }.ToString();
        return File(preview.Content, "application/pdf");
    }

    private async Task<IActionResult> Current(Guid id, CancellationToken cancellationToken)
    {
        var current = await Sender.Send(new GetTemplate(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }
}
