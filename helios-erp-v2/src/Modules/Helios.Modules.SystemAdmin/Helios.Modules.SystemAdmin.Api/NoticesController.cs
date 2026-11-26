using Helios.Modules.SystemAdmin.Application.Notices;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.SystemAdmin.Api;

/// <summary>Angaben einer Mitteilung beim Anlegen. Der Text ist reiner Text.</summary>
public sealed record NoticeRequest(DateOnly IssueDate, string? Title, string? Text, int SortOrder, bool IsActive);

/// <summary>Angaben einer Mitteilung beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateNoticeRequest(uint Version, DateOnly IssueDate, string? Title, string? Text, int SortOrder, bool IsActive);

/// <summary>
/// Maske «Text Dashboard (interne Mitteilungen)»: Mitteilungen der Firma des angemeldeten
/// Benutzers. Schreibende Aufrufe liefern die Mitteilung im Stand nach dem Speichern zurück.
/// </summary>
[Route("api/v1/system/notices")]
public sealed class NoticesController(ISender sender) : ApiController(sender)
{
    /// <summary>
    /// Name der Route des Einzelabrufs. Routennamen gelten für die ganze Anwendung und
    /// müssen eindeutig sein; deshalb trägt er den Namen der Maske.
    /// </summary>
    private const string GetByIdRoute = "Notices.GetById";

    /// <summary>Alle Mitteilungen der Firma für die Pflege, die neuste zuerst.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<NoticeDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListNotices(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Die heute gültigen Mitteilungen für die Startseite, in der Reihenfolge «Sortierung».
    /// Jeder angemeldete Benutzer darf sie lesen.
    /// </summary>
    [HttpGet("current")]
    [ProducesResponseType<IReadOnlyList<CurrentNoticeDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListCurrent(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListCurrentNotices(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = GetByIdRoute)]
    [ProducesResponseType<NoticeDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetNotice(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPost]
    [ProducesResponseType<NoticeDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] NoticeRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(
            new CreateNotice(body.IssueDate, body.Title ?? string.Empty, body.Text, body.SortOrder, body.IsActive),
            cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetNotice(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(GetByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<NoticeDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateNoticeRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateNotice(id, body.Version, body.IssueDate, body.Title ?? string.Empty, body.Text, body.SortOrder, body.IsActive),
            cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetNotice(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht die Mitteilung. Die Zeile bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteNotice(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
