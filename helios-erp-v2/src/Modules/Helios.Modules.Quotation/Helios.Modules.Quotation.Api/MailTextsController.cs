using Helios.Modules.Quotation.Application.MailTexts;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Quotation.Api;

/// <summary>Angaben eines Mailtextes beim Anlegen.</summary>
/// <param name="Usage">Verwendung: <c>general</c> oder <c>quotationFollowUp</c>.</param>
/// <param name="Blocks">Die Textblöcke; ohne Angabe hat der Mailtext keine.</param>
public sealed record MailTextRequest(
    Guid? DepartmentId,
    int SortOrder,
    string Name,
    string Usage,
    int DaysBack,
    decimal DiscountPercent,
    IReadOnlyList<MailTextBlockInput>? Blocks);

/// <summary>Angaben eines Mailtextes beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
/// <param name="Blocks">
/// Alle Textblöcke, die der Mailtext danach hat: mit Id = ändern, ohne Id = neu; ein nicht
/// genannter Textblock wird gelöscht.
/// </param>
public sealed record UpdateMailTextRequest(
    uint Version,
    Guid? DepartmentId,
    int SortOrder,
    string Name,
    string Usage,
    int DaysBack,
    decimal DiscountPercent,
    IReadOnlyList<MailTextBlockInput>? Blocks);

/// <summary>
/// Maske «Mailtext». Schreibende Aufrufe liefern den Mailtext im Stand nach dem Speichern
/// zurück. Der Titel eines Textblocks ist reiner Text; der Text der Mail (<c>body</c>) ist
/// formatierter Text (<c>docs/druck/formatierte-texte.md</c>): Der Server prüft ihn bei jedem
/// Speichern und gibt den geprüften Text zurück. Platzhalter <c>[[Name]]</c> sind gewöhnlicher
/// Text und werden unverändert gespeichert.
/// </summary>
[Route("api/v1/quotation/mail-texts")]
public sealed class MailTextsController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string MailTextByIdRoute = "MailTexts.GetById";

    /// <summary>Alle Mailtexte mit ihren Textblöcken, sortiert nach Sortierung und Name.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<MailTextDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListMailTexts(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Auswahlliste der Textblöcke für andere Masken, mit den Texten in der gewünschten Sprache:
    /// <c>body</c> formatiert, <c>bodyPlain</c> als reiner Text. Verlangt nur eine Anmeldung.
    /// </summary>
    /// <param name="departmentId">Nur Mailtexte dieses Bereichs und solche ohne Bereich.</param>
    /// <param name="language">Sprache der Texte (de, fr, it, en); ohne Angabe Deutsch.</param>
    [HttpGet("options")]
    [ProducesResponseType<IReadOnlyList<MailTextOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options(
        [FromQuery] Guid? departmentId = null,
        [FromQuery] string? language = null,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new ListMailTextOptions(departmentId, language), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Die Platzhalter, die der Mailversand ersetzt. Verlangt nur eine Anmeldung.</summary>
    [HttpGet("placeholders")]
    [ProducesResponseType<IReadOnlyList<MailTextPlaceholderDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Placeholders(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListMailTextPlaceholders(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = MailTextByIdRoute)]
    [ProducesResponseType<MailTextDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetMailText(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPost]
    [ProducesResponseType<MailTextDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] MailTextRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(
            new CreateMailText(
                body.DepartmentId,
                body.SortOrder,
                body.Name,
                body.Usage,
                body.DaysBack,
                body.DiscountPercent,
                body.Blocks ?? []),
            cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetMailText(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(MailTextByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<MailTextDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateMailTextRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateMailText(
                id,
                body.Version,
                body.DepartmentId,
                body.SortOrder,
                body.Name,
                body.Usage,
                body.DaysBack,
                body.DiscountPercent,
                body.Blocks ?? []),
            cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetMailText(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht den Mailtext. Die Zeile bleibt mit ihren Textblöcken als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteMailText(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
