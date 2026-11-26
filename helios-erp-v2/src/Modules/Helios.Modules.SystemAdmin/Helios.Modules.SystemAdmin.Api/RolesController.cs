using Helios.Modules.SystemAdmin.Application.Roles;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.SystemAdmin.Api;

/// <summary>Angaben einer Rolle beim Anlegen.</summary>
public sealed record RoleRequest(string? Name, string? Description);

/// <summary>Angaben einer Rolle beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateRoleRequest(uint Version, string? Name, string? Description);

/// <summary>
/// Maske «Rolle»: Rollen der Firma des angemeldeten Benutzers.
/// Schreibende Aufrufe liefern die Rolle im Stand nach dem Speichern zurück.
/// </summary>
[Route("api/v1/system/roles")]
public sealed class RolesController(ISender sender) : ApiController(sender)
{
    /// <summary>
    /// Name der Route des Einzelabrufs. Routennamen gelten für die ganze Anwendung und
    /// müssen eindeutig sein; deshalb trägt er den Namen der Maske.
    /// </summary>
    private const string GetByIdRoute = "Roles.GetById";

    /// <summary>Alle Rollen der Firma mit der Anzahl ihrer Benutzer, sortiert nach Name.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<RoleDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListRoles(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = GetByIdRoute)]
    [ProducesResponseType<RoleDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetRole(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Legt eine Rolle an. Sie hat noch keine Rechte (Maske «Zugriffsberechtigung»).</summary>
    [HttpPost]
    [ProducesResponseType<RoleDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] RoleRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new CreateRole(body.Name ?? string.Empty, body.Description), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetRole(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(GetByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<RoleDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateRoleRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateRole(id, body.Version, body.Name ?? string.Empty, body.Description),
            cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetRole(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>
    /// Löscht die Rolle. Abgelehnt wird das Löschen, solange ihr Benutzer zugeordnet sind.
    /// Die Zeile bleibt mit ihren Rechte-Einträgen als Historie erhalten.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteRole(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
