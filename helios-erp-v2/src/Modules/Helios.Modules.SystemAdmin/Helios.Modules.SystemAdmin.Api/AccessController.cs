using Helios.Modules.SystemAdmin.Application.Access;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.SystemAdmin.Api;

/// <summary>Die vier Schalter einer Maske, wie die Oberfläche sie sendet.</summary>
public sealed record AccessEntryRequest(string? ScreenKey, bool IsEnabled, bool IsVisible, bool IsReadOnly, bool CanDelete);

/// <summary>Geänderte Rechte einer Rolle, mit der Versionsmarke des gelesenen Stands.</summary>
/// <param name="Version">Versionsmarke der Rolle.</param>
/// <param name="Entries">Die geänderten Masken. Nicht genannte Masken bleiben unverändert.</param>
public sealed record UpdateRoleAccessRequest(uint Version, IReadOnlyList<AccessEntryRequest>? Entries);

/// <summary>
/// Maske «Zugriffsberechtigung»: Rechte der Rollen auf den Masken.
/// Der schreibende Aufruf liefert die Rolle im Stand nach dem Speichern zurück.
/// </summary>
[Route("api/v1/system/access")]
public sealed class AccessController(ISender sender) : ApiController(sender)
{
    /// <summary>Alle Masken in Menüreihenfolge und alle Rollen der Firma mit ihren Rechten.</summary>
    [HttpGet]
    [ProducesResponseType<AccessMatrixDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Matrix(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetAccessMatrix(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Setzt die genannten Rechte einer Rolle in einem Speichervorgang.</summary>
    [HttpPut("roles/{roleId:guid}")]
    [ProducesResponseType<AccessRoleDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateRole(Guid roleId, [FromBody] UpdateRoleAccessRequest body, CancellationToken cancellationToken)
    {
        // Fehlende Angaben werden zu leeren Schlüsseln; die Validierung des Befehls weist sie ab.
        IReadOnlyList<AccessEntryRequest?> requested = body.Entries ?? [];
        var entries = requested
            .Select(entry => new AccessEntryDto(
                entry?.ScreenKey ?? string.Empty,
                entry?.IsEnabled ?? false,
                entry?.IsVisible ?? false,
                entry?.IsReadOnly ?? false,
                entry?.CanDelete ?? false))
            .ToList();

        var updated = await Sender.Send(new UpdateRoleAccess(roleId, body.Version, entries), cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetRoleAccess(roleId), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }
}
