using Helios.Modules.SystemAdmin.Application.Replacements;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.SystemAdmin.Api;

/// <summary>Angaben beim Hinzufügen einer Stellvertretung.</summary>
/// <param name="UserId">Der Stellvertreter oder Gruppenleiter.</param>
/// <param name="RepresentedUserId">Der Benutzer, dessen Vorgänge er zusätzlich sieht.</param>
public sealed record ReplacementRequest(Guid UserId, Guid RepresentedUserId);

/// <summary>
/// Maske «Benutzer Stellvertreter / Gruppenleiter»: je Benutzer der eigenen Firma die Benutzer,
/// die er vertritt. Hinzufügen und Entfernen wirken sofort.
/// </summary>
[Route("api/v1/system/replacements")]
public sealed class ReplacementsController(ISender sender) : ApiController(sender)
{
    /// <summary>Routenname des Einzelabrufs. Routennamen gelten für die ganze Anwendung und müssen eindeutig sein.</summary>
    private const string GetByIdRoute = "Replacements.GetById";

    /// <summary>Die Benutzer der eigenen Firma mit der Anzahl der Benutzer, die sie vertreten.</summary>
    [HttpGet("users")]
    [ProducesResponseType<IReadOnlyList<ReplacementUserDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListUsers(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListReplacementUsers(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ein Benutzer mit allen Benutzern, die er vertritt.</summary>
    [HttpGet("users/{userId:guid}")]
    [ProducesResponseType<UserReplacementsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetForUser(Guid userId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetUserReplacements(userId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = GetByIdRoute)]
    [ProducesResponseType<ReplacementDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetReplacement(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPost]
    [ProducesResponseType<ReplacementDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Add([FromBody] ReplacementRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new AddReplacement(body.UserId, body.RepresentedUserId), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetReplacement(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(GetByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    /// <summary>Entfernt die Stellvertretung. Die Zeile bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Remove(Guid id, CancellationToken cancellationToken)
    {
        var removed = await Sender.Send(new RemoveReplacement(id), cancellationToken);
        return removed.IsSuccess ? NoContent() : Failure(removed);
    }
}
