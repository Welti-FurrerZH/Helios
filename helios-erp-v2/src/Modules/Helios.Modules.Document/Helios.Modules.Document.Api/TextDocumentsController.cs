using Helios.Modules.Document.Application.TextDocuments;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Document.Api;

/// <summary>Angaben einer Gruppe beim Anlegen.</summary>
public sealed record TextDocumentGroupRequest(Guid? DepartmentId, int SortOrder, string? Name);

/// <summary>Angaben einer Gruppe beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateTextDocumentGroupRequest(uint Version, Guid? DepartmentId, int SortOrder, string? Name);

/// <summary>Angaben eines Dokuments beim Anlegen.</summary>
public sealed record TextDocumentRequest(
    int SortOrder,
    string? Language,
    string? Description,
    string? PathPart,
    string? FileName,
    string? SourceDirectory,
    string? FirstPageTray,
    string? OtherPagesTray);

/// <summary>Angaben eines Dokuments beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateTextDocumentRequest(
    uint Version,
    int SortOrder,
    string? Language,
    string? Description,
    string? PathPart,
    string? FileName,
    string? SourceDirectory,
    string? FirstPageTray,
    string? OtherPagesTray);

/// <summary>
/// Maske «Dokumente»: Gruppen und ihre Dokumente (Verweise auf Word-Vorlagen).
/// Schreibende Aufrufe liefern die Gruppe im Stand nach dem Speichern zurück.
/// </summary>
[Route("api/v1/document/text-documents")]
public sealed class TextDocumentsController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string GroupByIdRoute = "TextDocuments.GetById";

    /// <summary>Alle Gruppen mit ihren Dokumenten, sortiert nach der Sortierung. Verlangt das Recht auf die Maske.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<TextDocumentGroupDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListTextDocumentGroups(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Gruppen und Dokumente für die Auswahl in anderen Masken (Offerte, Auftrag, Projekt usw.).
    /// Verlangt nur eine Anmeldung.
    /// </summary>
    /// <param name="departmentId">Bereich des Vorgangs; ohne Angabe die Gruppen aller Bereiche.</param>
    /// <param name="language">Sprache des Vorgangs (de, fr, it, en); ohne Angabe die Dokumente aller Sprachen.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    [HttpGet("options")]
    [ProducesResponseType<IReadOnlyList<TextDocumentGroupOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options(
        [FromQuery] Guid? departmentId, [FromQuery] string? language, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListTextDocumentOptions(departmentId, language), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Die Papierschächte, die für eine Vorlage hinterlegt sind (für den Druck). Verlangt nur
    /// eine Anmeldung.
    /// </summary>
    /// <param name="departmentId">Bereich, in dem gedruckt wird; ohne Angabe alle Bereiche.</param>
    /// <param name="fileName">Dateiname der Vorlage ohne Verzeichnis.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    [HttpGet("trays")]
    [ProducesResponseType<TextDocumentTraysDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Trays(
        [FromQuery] Guid? departmentId, [FromQuery] string? fileName, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new FindTextDocumentTrays(departmentId, fileName), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = GroupByIdRoute)]
    [ProducesResponseType<TextDocumentGroupDto>(StatusCodes.Status200OK)]
    public Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken) => Current(id, cancellationToken);

    [HttpPost]
    [ProducesResponseType<TextDocumentGroupDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] TextDocumentGroupRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(
            new CreateTextDocumentGroup(body.DepartmentId, body.SortOrder, body.Name), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetTextDocumentGroup(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(GroupByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<TextDocumentGroupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateTextDocumentGroupRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateTextDocumentGroup(id, body.Version, body.DepartmentId, body.SortOrder, body.Name), cancellationToken);
        return updated.IsSuccess ? await Current(id, cancellationToken) : Failure(updated);
    }

    /// <summary>Löscht eine Gruppe mit ihren Dokumenten (Soft Delete).</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteTextDocumentGroup(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    [HttpPost("{id:guid}/documents")]
    [ProducesResponseType<TextDocumentGroupDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> AddDocument(Guid id, [FromBody] TextDocumentRequest body, CancellationToken cancellationToken)
    {
        var fields = new TextDocumentFieldsDto(
            body.SortOrder,
            body.Language,
            body.Description,
            body.PathPart,
            body.FileName,
            body.SourceDirectory,
            body.FirstPageTray,
            body.OtherPagesTray);

        var added = await Sender.Send(new AddTextDocument(id, fields), cancellationToken);
        if (added.IsFailed)
        {
            return Failure(added);
        }

        var current = await Sender.Send(new GetTextDocumentGroup(id), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(GroupByIdRoute, new { id }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}/documents/{documentId:guid}")]
    [ProducesResponseType<TextDocumentGroupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateDocument(
        Guid id, Guid documentId, [FromBody] UpdateTextDocumentRequest body, CancellationToken cancellationToken)
    {
        var fields = new TextDocumentFieldsDto(
            body.SortOrder,
            body.Language,
            body.Description,
            body.PathPart,
            body.FileName,
            body.SourceDirectory,
            body.FirstPageTray,
            body.OtherPagesTray);

        var updated = await Sender.Send(new UpdateTextDocument(id, documentId, body.Version, fields), cancellationToken);
        return updated.IsSuccess ? await Current(id, cancellationToken) : Failure(updated);
    }

    /// <summary>Löscht ein Dokument. Es bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}/documents/{documentId:guid}")]
    [ProducesResponseType<TextDocumentGroupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteDocument(Guid id, Guid documentId, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteTextDocument(id, documentId, version), cancellationToken);
        return deleted.IsSuccess ? await Current(id, cancellationToken) : Failure(deleted);
    }

    private async Task<IActionResult> Current(Guid id, CancellationToken cancellationToken)
    {
        var current = await Sender.Send(new GetTextDocumentGroup(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }
}
