using Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Helios.Modules.Warehouse.Api.Wms.Portal.Accounts;

/// <summary>Eigene Kontodaten mit Versionsmarke.</summary>
public sealed record PortalMyAccountRequest(uint Version, PortalContactData? Contact);

/// <summary>Eigenes Passwort ändern.</summary>
public sealed record PortalChangePasswordRequest(string? CurrentPassword, string? NewPassword);

/// <summary>
/// «Mein Konto» (Entwurf «Kundenportal» 5.4, 6.4; Original <c>AC:261-290</c> Konto lesen, <c>AC:292-360</c> ändern): nur das
/// eigene Konto, Lagerkunde und Mandant aus der Sitzung (WR-P01).
/// </summary>
[Route(PortalAuthentication.RoutePrefix + "/me")]
[Authorize(AuthenticationSchemes = PortalAuthentication.SchemeName)]
[RequestSizeLimit(PortalAuthentication.MaxRequestBytes)]
public sealed class PortalMeController(ISender sender) : ApiController(sender)
{
    [HttpGet("", Name = "PortalMe.Get")]
    [ProducesResponseType<PortalUserDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetMyPortalAccount(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ändert die eigenen Kontodaten (WR-P10); E-Mail und Rolle bleiben.</summary>
    [HttpPut("", Name = "PortalMe.Update")]
    [ProducesResponseType<PortalUserDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update([FromBody] PortalMyAccountRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var updated = await Sender.Send(new UpdateMyPortalAccount(request.Version, request.Contact ?? PortalContactData.Empty), cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetMyPortalAccount(), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Die freigegebenen Funktionen des eigenen Kontos (für Menü und Schaltflächen).</summary>
    [HttpGet("permissions", Name = "PortalMe.Permissions")]
    [ProducesResponseType<IReadOnlyList<string>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Permissions(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetMyPortalPermissions(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ändert das eigene Passwort; andere Sitzungen enden (5.4).</summary>
    [HttpPost("password", Name = "PortalMe.ChangePassword")]
    [EnableRateLimiting(PortalAuthentication.SignInRateLimit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ChangePassword([FromBody] PortalChangePasswordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(
            new ChangeMyPortalPassword(request.CurrentPassword ?? string.Empty, request.NewPassword ?? string.Empty),
            cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }
}
