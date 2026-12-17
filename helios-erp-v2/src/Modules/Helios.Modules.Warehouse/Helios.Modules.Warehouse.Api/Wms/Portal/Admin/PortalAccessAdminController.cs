using Helios.Modules.Warehouse.Application.Wms.Portal.Access;
using Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Portal.Admin;

/// <summary>Geänderte Zellen der Rechte mit Versionsmarke (WR-P16).</summary>
public sealed record PortalAccessSaveRequest(uint? Version, IReadOnlyList<PortalAccessCell>? Changes);

/// <summary>Portalrolle anlegen oder ändern (WR-P20).</summary>
public sealed record PortalRoleRequest(uint? Version, int Number, string? Name, string? Description, bool IsActive);

/// <summary>
/// Maske «Zugriffsberechtigung Web» (Entwurf «Kundenportal» 5.7, 6.5; Original <c>WCTX/ContextAccessWeb</c>, Menü
/// <c>WCTX/Dispo:185-186</c>): Rechte je Lagerkunde, Rolle und Funktion, Portalrollen. Rechte
/// <c>warehouse.wms.portalaccess.*</c> prüfen die Handler (WR-P22).
/// </summary>
[Route("api/v1/warehouse/wms/portal")]
public sealed class PortalAccessAdminController(ISender sender) : ApiController(sender)
{
    /// <summary>Rechte eines Lagerkunden; Lesen schreibt nie (WR-P16, Original fügte fehlende Zeilen beim Lesen ein).</summary>
    [HttpGet("access", Name = "PortalAccessAdmin.Get")]
    [ProducesResponseType<PortalAccessMatrixDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get([FromQuery] Guid clientId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetPortalAccessMatrix(clientId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Speichert die geänderten Zellen; 409 bei gleichzeitiger Änderung.</summary>
    [HttpPut("access/{clientId:guid}", Name = "PortalAccessAdmin.Save")]
    [ProducesResponseType<PortalAccessMatrixDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Save(Guid clientId, [FromBody] PortalAccessSaveRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var saved = await Sender.Send(new SavePortalAccessMatrix(clientId, request.Version, request.Changes ?? []), cancellationToken);
        if (saved.IsFailed)
        {
            return Failure(saved);
        }

        var current = await Sender.Send(new GetPortalAccessMatrix(clientId), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Portalrollen nach Nummer, auf Wunsch ohne deaktivierte.</summary>
    [HttpGet("roles", Name = "PortalAccessAdmin.Roles")]
    [ProducesResponseType<IReadOnlyList<PortalRoleDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Roles([FromQuery] bool? includeInactive, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListPortalRolesAdmin(includeInactive ?? true), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Legt eine Portalrolle an.</summary>
    [HttpPost("roles", Name = "PortalAccessAdmin.CreateRole")]
    [ProducesResponseType<PortalRoleDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateRole([FromBody] PortalRoleRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var saved = await Sender.Send(
            new SavePortalRole(null, null, request.Number, request.Name ?? string.Empty, request.Description ?? string.Empty, request.IsActive),
            cancellationToken);
        return saved.IsSuccess ? await Role(saved.Value, StatusCodes.Status201Created, cancellationToken) : Failure(saved);
    }

    /// <summary>Ändert Name, Beschreibung und «aktiv» einer Rolle; die Nummer bleibt.</summary>
    [HttpPut("roles/{id:guid}", Name = "PortalAccessAdmin.UpdateRole")]
    [ProducesResponseType<PortalRoleDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateRole(Guid id, [FromBody] PortalRoleRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var saved = await Sender.Send(
            new SavePortalRole(id, request.Version, request.Number, request.Name ?? string.Empty, request.Description ?? string.Empty, request.IsActive),
            cancellationToken);
        return saved.IsSuccess ? await Role(saved.Value, StatusCodes.Status200OK, cancellationToken) : Failure(saved);
    }

    private async Task<IActionResult> Role(Guid id, int status, CancellationToken cancellationToken)
    {
        var roles = await Sender.Send(new ListPortalRolesAdmin(), cancellationToken);
        if (roles.IsFailed)
        {
            return Failure(roles);
        }

        var role = roles.Value.FirstOrDefault(entry => entry.Id == id);
        return role is null ? NotFound() : StatusCode(status, role);
    }
}
