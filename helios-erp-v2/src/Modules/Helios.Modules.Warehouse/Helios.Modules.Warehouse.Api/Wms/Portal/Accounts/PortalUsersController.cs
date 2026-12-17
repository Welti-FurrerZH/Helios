using Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Helios.Modules.Warehouse.Api.Wms.Portal.Accounts;

/// <summary>Benutzer anlegen oder ändern (Einladung; das Passwort setzt der Eingeladene selbst, WR-P02).</summary>
public sealed record PortalUserRequest(string? Email, PortalContactData? Contact, Guid RoleId)
{
    public PortalUserInput ToInput() => new(Email ?? string.Empty, Contact ?? PortalContactData.Empty, RoleId);
}

/// <summary>Ändern mit Versionsmarke.</summary>
public sealed record PortalUserUpdateRequest(uint Version, string? Email, PortalContactData? Contact, Guid RoleId)
{
    public PortalUserInput ToInput() => new(Email ?? string.Empty, Contact ?? PortalContactData.Empty, RoleId);
}

/// <summary>Sperren und Entsperren mit Versionsmarke.</summary>
public sealed record PortalVersionRequest(uint Version);

/// <summary>
/// Benutzer des eigenen Lagerkunden im Portal (Entwurf «Kundenportal» 5.5, 6.4). Fundstellen im Original:
/// <c>api/Account/GetUsers</c> (<c>AC:362-430</c>), <c>Register</c> (<c>AC:203-259</c>), <c>UpdateUser</c>
/// (<c>AC:432-490</c>), <c>LockUser</c>/<c>UnlockUser</c> (<c>AC:492-544</c>), <c>GetRoles</c> (Rollen der Auswahl). Die
/// Funktionen prüfen die Handler (<c>users.*</c>, <c>roles.read</c>; WR-P14).
/// </summary>
[Route(PortalAuthentication.RoutePrefix)]
[Authorize(AuthenticationSchemes = PortalAuthentication.SchemeName)]
[RequestSizeLimit(PortalAuthentication.MaxRequestBytes)]
public sealed class PortalUsersController(ISender sender) : ApiController(sender)
{
    private const string UserByIdRoute = "PortalUsers.Get";

    /// <summary>Benutzer ohne Hauptkonto und ohne deaktivierte, gesucht in E-Mail und Name, geblättert (WR-P12).</summary>
    [HttpGet("users", Name = "PortalUsers.List")]
    [ProducesResponseType<PagedResult<PortalUserDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new ListPortalUsers(page ?? 1, pageSize ?? PortalAccountLimits.DefaultPageSize, search),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("users/{id:guid}", Name = UserByIdRoute)]
    [ProducesResponseType<PortalUserDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetPortalUser(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Lädt einen Benutzer ein (WR-P02, WR-P03).</summary>
    [HttpPost("users", Name = "PortalUsers.Invite")]
    [ProducesResponseType<PortalUserDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Invite([FromBody] PortalUserRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var created = await Sender.Send(new InvitePortalUser(request.ToInput()), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetPortalUser(created.Value), cancellationToken);
        return current.IsSuccess ? CreatedAtRoute(UserByIdRoute, new { id = created.Value }, current.Value) : Failure(current);
    }

    /// <summary>Ändert einen Benutzer (WR-P03, WR-P10); Hauptkonto und eigenes Konto sind geschützt.</summary>
    [HttpPut("users/{id:guid}", Name = "PortalUsers.Update")]
    [ProducesResponseType<PortalUserDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] PortalUserUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var updated = await Sender.Send(new UpdatePortalUser(id, request.Version, request.ToInput()), cancellationToken);
        return updated.IsSuccess ? await Current(id, cancellationToken) : Failure(updated);
    }

    /// <summary>Sperrt einen Benutzer (WR-P09).</summary>
    [HttpPost("users/{id:guid}/lock", Name = "PortalUsers.Lock")]
    [ProducesResponseType<PortalUserDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Lock(Guid id, [FromBody] PortalVersionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new LockPortalUser(id, request.Version), cancellationToken);
        return result.IsSuccess ? await Current(id, cancellationToken) : Failure(result);
    }

    /// <summary>Entsperrt einen Benutzer (WR-P09).</summary>
    [HttpPost("users/{id:guid}/unlock", Name = "PortalUsers.Unlock")]
    [ProducesResponseType<PortalUserDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Unlock(Guid id, [FromBody] PortalVersionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new UnlockPortalUser(id, request.Version), cancellationToken);
        return result.IsSuccess ? await Current(id, cancellationToken) : Failure(result);
    }

    /// <summary>
    /// Lädt erneut ein (neuer Link, der alte verfällt). Begrenzt je Adresse wie die Einmal-Links und je Konto im Handler
    /// (WR-P08).
    /// </summary>
    [HttpPost("users/{id:guid}/resend-invitation", Name = "PortalUsers.ResendInvitation")]
    [EnableRateLimiting(PortalAuthentication.PasswordResetRateLimit)]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> ResendInvitation(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ResendPortalInvitation(id), cancellationToken);
        return result.IsSuccess ? Accepted() : Failure(result);
    }

    /// <summary>Aktive Portalrollen für die Auswahl.</summary>
    [HttpGet("roles", Name = "PortalUsers.Roles")]
    [ProducesResponseType<IReadOnlyList<PortalRoleDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Roles(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListPortalRoles(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    private async Task<IActionResult> Current(Guid id, CancellationToken cancellationToken)
    {
        var current = await Sender.Send(new GetPortalUser(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }
}
