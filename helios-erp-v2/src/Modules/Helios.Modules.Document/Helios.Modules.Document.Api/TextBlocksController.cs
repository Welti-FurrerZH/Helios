using Helios.Modules.Document.Application.TextBlocks;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Document.Api;

/// <summary>Ein Text in den vier Systemsprachen, wie die Maske ihn sendet.</summary>
public sealed record TextBlockTextsRequest(string? De, string? Fr, string? It, string? En);

/// <summary>Angaben einer Gruppe beim Anlegen.</summary>
public sealed record TextBlockGroupRequest(Guid? DepartmentId, int SortOrder, TextBlockTextsRequest? Name);

/// <summary>Angaben einer Gruppe beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateTextBlockGroupRequest(uint Version, Guid? DepartmentId, int SortOrder, TextBlockTextsRequest? Name);

/// <summary>
/// Angaben eines Textblocks beim Anlegen. Der Titel ist reiner Text, der Text formatierter Text
/// (<c>docs/druck/formatierte-texte.md</c>); der Server prüft ihn bei jedem Speichern.
/// </summary>
public sealed record TextBlockRequest(int SortOrder, TextBlockTextsRequest? Title, TextBlockTextsRequest? Text);

/// <summary>Angaben eines Textblocks beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateTextBlockRequest(uint Version, int SortOrder, TextBlockTextsRequest? Title, TextBlockTextsRequest? Text);

/// <summary>
/// Maske «Textblock»: Gruppen und ihre Textblöcke.
/// Schreibende Aufrufe liefern die Gruppe im Stand nach dem Speichern zurück.
/// </summary>
[Route("api/v1/document/text-blocks")]
public sealed class TextBlocksController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string GroupByIdRoute = "TextBlocks.GetById";

    /// <summary>Alle Gruppen mit ihren Textblöcken, sortiert nach der Sortierung. Verlangt das Recht auf die Maske.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<TextBlockGroupDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListTextBlockGroups(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Gruppen und Textblöcke für die Auswahl in anderen Masken (Offerte, Auftrag usw.), in einer
    /// Sprache. Verlangt nur eine Anmeldung. Je Textblock kommt der Text formatiert (<c>text</c>)
    /// und als reiner Text (<c>textPlain</c>).
    /// </summary>
    /// <param name="departmentId">Bereich des Dokuments; ohne Angabe die Gruppen aller Bereiche.</param>
    /// <param name="language">Sprache der Texte (de, fr, it, en); ohne Angabe Deutsch.</param>
    [HttpGet("options")]
    [ProducesResponseType<IReadOnlyList<TextBlockGroupOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options(
        [FromQuery] Guid? departmentId, [FromQuery] string? language, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListTextBlockOptions(departmentId, language), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = GroupByIdRoute)]
    [ProducesResponseType<TextBlockGroupDto>(StatusCodes.Status200OK)]
    public Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken) => Current(id, cancellationToken);

    [HttpPost]
    [ProducesResponseType<TextBlockGroupDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] TextBlockGroupRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(
            new CreateTextBlockGroup(body.DepartmentId, body.SortOrder, Texts(body.Name)), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetTextBlockGroup(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(GroupByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<TextBlockGroupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateTextBlockGroupRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateTextBlockGroup(id, body.Version, body.DepartmentId, body.SortOrder, Texts(body.Name)), cancellationToken);
        return updated.IsSuccess ? await Current(id, cancellationToken) : Failure(updated);
    }

    /// <summary>Löscht eine Gruppe mit ihren Textblöcken (Soft Delete).</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteTextBlockGroup(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    [HttpPost("{id:guid}/blocks")]
    [ProducesResponseType<TextBlockGroupDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> AddBlock(Guid id, [FromBody] TextBlockRequest body, CancellationToken cancellationToken)
    {
        var added = await Sender.Send(
            new AddTextBlock(id, body.SortOrder, Texts(body.Title), Texts(body.Text)), cancellationToken);
        if (added.IsFailed)
        {
            return Failure(added);
        }

        var current = await Sender.Send(new GetTextBlockGroup(id), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(GroupByIdRoute, new { id }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}/blocks/{blockId:guid}")]
    [ProducesResponseType<TextBlockGroupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateBlock(
        Guid id, Guid blockId, [FromBody] UpdateTextBlockRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateTextBlock(id, blockId, body.Version, body.SortOrder, Texts(body.Title), Texts(body.Text)), cancellationToken);
        return updated.IsSuccess ? await Current(id, cancellationToken) : Failure(updated);
    }

    /// <summary>Löscht einen Textblock. Er bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}/blocks/{blockId:guid}")]
    [ProducesResponseType<TextBlockGroupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteBlock(Guid id, Guid blockId, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteTextBlock(id, blockId, version), cancellationToken);
        return deleted.IsSuccess ? await Current(id, cancellationToken) : Failure(deleted);
    }

    private static TextBlockTextsDto Texts(TextBlockTextsRequest? texts) =>
        new(texts?.De, texts?.Fr, texts?.It, texts?.En);

    private async Task<IActionResult> Current(Guid id, CancellationToken cancellationToken)
    {
        var current = await Sender.Send(new GetTextBlockGroup(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }
}
