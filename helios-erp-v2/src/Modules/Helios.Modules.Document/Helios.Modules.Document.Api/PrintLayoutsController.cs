using Helios.Modules.Document.Application.PrintLayouts;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Helios.Modules.Document.Api;

/// <summary>Angaben eines Drucklayouts beim Anlegen (ohne Logo).</summary>
public sealed record PrintLayoutRequest(
    Guid? DepartmentId,
    string Name,
    bool IsDefault,
    string LogoPosition,
    decimal LogoWidthMm,
    string? SenderLine,
    string? HeaderText,
    string? FooterText,
    decimal MarginTopMm,
    decimal MarginRightMm,
    decimal MarginBottomMm,
    decimal MarginLeftMm,
    string AddressWindow,
    string FontName,
    decimal FontSizePt,
    bool ShowPageNumbers);

/// <summary>Angaben eines Drucklayouts beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdatePrintLayoutRequest(
    uint Version,
    Guid? DepartmentId,
    string Name,
    bool IsDefault,
    string LogoPosition,
    decimal LogoWidthMm,
    string? SenderLine,
    string? HeaderText,
    string? FooterText,
    decimal MarginTopMm,
    decimal MarginRightMm,
    decimal MarginBottomMm,
    decimal MarginLeftMm,
    string AddressWindow,
    string FontName,
    decimal FontSizePt,
    bool ShowPageNumbers);

/// <summary>
/// Entwurf eines Drucklayouts für die Vorschau, wie er im Formular steht. <c>Id</c>: gespeichertes
/// Layout, dessen Logo die Vorschau zeigt; ohne Angabe ohne Logo.
/// </summary>
public sealed record PrintLayoutPreviewRequest(
    Guid? Id,
    Guid? DepartmentId,
    string? Name,
    bool IsDefault,
    string LogoPosition,
    decimal LogoWidthMm,
    string? SenderLine,
    string? HeaderText,
    string? FooterText,
    decimal MarginTopMm,
    decimal MarginRightMm,
    decimal MarginBottomMm,
    decimal MarginLeftMm,
    string AddressWindow,
    string FontName,
    decimal FontSizePt,
    bool ShowPageNumbers);

/// <summary>Neues Logo: die Bytes der Datei (im JSON als Base64), dazu die Versionsmarke des gelesenen Stands.</summary>
public sealed record PrintLayoutLogoRequest(uint Version, byte[]? Content);

/// <summary>
/// Maske «Drucklayout». Schreibende Aufrufe liefern das Layout im Stand nach dem Speichern zurück;
/// die Vorschau liefert ein PDF (<c>application/pdf</c>), das Logo die Bilddatei.
/// </summary>
[Route("api/v1/document/print-layouts")]
public sealed class PrintLayoutsController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string PrintLayoutByIdRoute = "PrintLayouts.GetById";

    /// <summary>Höchste Grösse der Anfrage beim Hochladen des Logos: 1 MB als Base64 samt Rahmen.</summary>
    private const long LogoRequestLimitBytes = 2 * 1024 * 1024;

    private const string PdfContentType = "application/pdf";

    /// <summary>Alle Drucklayouts, sortiert nach Bezeichnung. Verlangt das Recht auf die Maske.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<PrintLayoutDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListPrintLayouts(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Drucklayouts für die Auswahl in der Druckvorlage. Verlangt nur eine Anmeldung.
    /// </summary>
    /// <param name="departmentId">Bereich der Vorlage: seine Layouts und jene ohne Bereich; ohne Angabe alle.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    [HttpGet("options")]
    [ProducesResponseType<IReadOnlyList<PrintLayoutOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options([FromQuery] Guid? departmentId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListPrintLayoutOptions(departmentId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = PrintLayoutByIdRoute)]
    [ProducesResponseType<PrintLayoutDto>(StatusCodes.Status200OK)]
    public Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken) => Current(id, cancellationToken);

    [HttpPost]
    [ProducesResponseType<PrintLayoutDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] PrintLayoutRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(
            new CreatePrintLayout(
                body.DepartmentId,
                body.Name,
                body.IsDefault,
                body.LogoPosition,
                body.LogoWidthMm,
                body.SenderLine,
                body.HeaderText,
                body.FooterText,
                body.MarginTopMm,
                body.MarginRightMm,
                body.MarginBottomMm,
                body.MarginLeftMm,
                body.AddressWindow,
                body.FontName,
                body.FontSizePt,
                body.ShowPageNumbers),
            cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetPrintLayout(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(PrintLayoutByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<PrintLayoutDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdatePrintLayoutRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdatePrintLayout(
                id,
                body.Version,
                body.DepartmentId,
                body.Name,
                body.IsDefault,
                body.LogoPosition,
                body.LogoWidthMm,
                body.SenderLine,
                body.HeaderText,
                body.FooterText,
                body.MarginTopMm,
                body.MarginRightMm,
                body.MarginBottomMm,
                body.MarginLeftMm,
                body.AddressWindow,
                body.FontName,
                body.FontSizePt,
                body.ShowPageNumbers),
            cancellationToken);
        return updated.IsSuccess ? await Current(id, cancellationToken) : Failure(updated);
    }

    /// <summary>Löscht das Drucklayout. Die Zeile bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeletePrintLayout(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    /// <summary>Das Logo als Bilddatei (<c>image/png</c> oder <c>image/jpeg</c>). Verlangt das Leserecht der Maske.</summary>
    [HttpGet("{id:guid}/logo")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, "image/png", "image/jpeg")]
    public async Task<IActionResult> GetLogo(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetPrintLayoutLogo(id), cancellationToken);
        return result.IsSuccess ? File(result.Value.Content, result.Value.ContentType) : Failure(result);
    }

    /// <summary>
    /// Ersetzt das Logo: PNG oder JPEG, höchstens 1 MB; die Art wird an den ersten Bytes erkannt.
    /// Liefert das Layout mit neuer Versionsmarke.
    /// </summary>
    [HttpPut("{id:guid}/logo")]
    [RequestSizeLimit(LogoRequestLimitBytes)]
    [ProducesResponseType<PrintLayoutDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetLogo(Guid id, [FromBody] PrintLayoutLogoRequest body, CancellationToken cancellationToken)
    {
        var changed = await Sender.Send(new SetPrintLayoutLogo(id, body.Version, body.Content), cancellationToken);
        return changed.IsSuccess ? await Current(id, cancellationToken) : Failure(changed);
    }

    /// <summary>Entfernt das Logo. Liefert das Layout mit neuer Versionsmarke.</summary>
    [HttpDelete("{id:guid}/logo")]
    [ProducesResponseType<PrintLayoutDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RemoveLogo(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var changed = await Sender.Send(new RemovePrintLayoutLogo(id, version), cancellationToken);
        return changed.IsSuccess ? await Current(id, cancellationToken) : Failure(changed);
    }

    /// <summary>PDF-Vorschau des gespeicherten Layouts mit Musteradresse, Mustertext und Mustertabelle.</summary>
    /// <param name="id">Das Layout.</param>
    /// <param name="language">Sprache der Mustertexte (de, fr, it, en); ohne Angabe Deutsch.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    [HttpGet("{id:guid}/preview")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, PdfContentType)]
    public async Task<IActionResult> Preview(Guid id, [FromQuery] string? language, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetPrintLayoutPreview(id, language), cancellationToken);
        return result.IsSuccess ? Pdf(result.Value) : Failure(result);
    }

    /// <summary>PDF-Vorschau eines Entwurfs, wie er im Formular steht; es wird nichts gespeichert.</summary>
    [HttpPost("preview")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK, PdfContentType)]
    public async Task<IActionResult> PreviewDraft(
        [FromBody] PrintLayoutPreviewRequest body, [FromQuery] string? language, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new PreviewPrintLayoutDraft(
                body.Id,
                body.DepartmentId,
                body.Name ?? string.Empty,
                body.IsDefault,
                body.LogoPosition,
                body.LogoWidthMm,
                body.SenderLine,
                body.HeaderText,
                body.FooterText,
                body.MarginTopMm,
                body.MarginRightMm,
                body.MarginBottomMm,
                body.MarginLeftMm,
                body.AddressWindow,
                body.FontName,
                body.FontSizePt,
                body.ShowPageNumbers,
                language),
            cancellationToken);
        return result.IsSuccess ? Pdf(result.Value) : Failure(result);
    }

    private FileContentResult Pdf(PrintPreviewDto preview)
    {
        // «inline»: Der Browser zeigt das PDF an, statt es herunterzuladen; der Name gilt beim Speichern.
        Response.Headers.ContentDisposition = new ContentDispositionHeaderValue("inline") { FileNameStar = preview.FileName }.ToString();
        return File(preview.Content, PdfContentType);
    }

    private async Task<IActionResult> Current(Guid id, CancellationToken cancellationToken)
    {
        var current = await Sender.Send(new GetPrintLayout(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }
}
