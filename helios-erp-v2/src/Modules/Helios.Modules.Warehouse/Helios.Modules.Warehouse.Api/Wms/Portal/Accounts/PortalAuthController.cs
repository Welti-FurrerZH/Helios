using Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Hosting;

namespace Helios.Modules.Warehouse.Api.Wms.Portal.Accounts;

/// <summary>Anmeldung im Portal.</summary>
public sealed record PortalSignInRequest(string? Email, string? Password);

/// <summary>«Passwort vergessen».</summary>
public sealed record PortalPasswordResetRequest(string? Email);

/// <summary>Neues Passwort über einen Einmal-Link (Passwort zurücksetzen oder Einladung annehmen).</summary>
public sealed record PortalTokenPasswordRequest(string? Token, string? NewPassword);

/// <summary>Einmal-Link prüfen.</summary>
public sealed record PortalTokenRequest(string? Token);

/// <summary>
/// Anmelden, Abmelden, Sitzung, «Passwort vergessen» und Einladung (Entwurf «Kundenportal» 6.4). Fundstellen im Original:
/// <c>api/Authentication/Login</c> (<c>AU:58-126</c>), <c>ForgotPassword</c> (<c>AC:134-162</c>), <c>ResetPassword</c>
/// (<c>AC:164-201</c>). Das Token steht nur im Cookie, nie in der Antwort (S3, S5).
/// </summary>
[Route(PortalAuthentication.RoutePrefix + "/auth")]
[Authorize(AuthenticationSchemes = PortalAuthentication.SchemeName)]
[RequestSizeLimit(PortalAuthentication.MaxRequestBytes)]
public sealed class PortalAuthController(ISender sender, IHostEnvironment environment) : ApiController(sender)
{
    private bool SecureCookie => PortalAuthentication.UseSecureCookie(environment);

    /// <summary>Meldet an und setzt das Portal-Cookie (WR-P06); jedes Scheitern ergibt dieselbe Antwort 401.</summary>
    [HttpPost("sign-in", Name = "PortalAuth.SignIn")]
    [AllowAnonymous]
    [EnableRateLimiting(PortalAuthentication.SignInRateLimit)]
    [ProducesResponseType<PortalSessionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login([FromBody] PortalSignInRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(
            new SignInPortal(request.Email ?? string.Empty, request.Password ?? string.Empty, ClientAddress, UserAgent),
            cancellationToken);
        if (result.IsFailed)
        {
            return Failure(result);
        }

        PortalCookie.Append(Response, result.Value.SessionToken, SecureCookie);
        return Ok(result.Value.Session);
    }

    /// <summary>Beendet die Sitzung und löscht das Cookie; gelingt auch ohne Sitzung.</summary>
    [HttpPost("sign-out", Name = "PortalAuth.SignOut")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new SignOutPortal(), cancellationToken);
        PortalCookie.Delete(Response, SecureCookie);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>Angaben der laufenden Sitzung; zählt nicht als Aktivität.</summary>
    [HttpGet("session", Name = "PortalAuth.Session")]
    [ProducesResponseType<PortalSessionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Session(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetPortalSession(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Passwort vergessen»: immer 202, ob es das Konto gibt oder nicht (WR-P08, WF-P19).</summary>
    [HttpPost("password-reset", Name = "PortalAuth.PasswordReset")]
    [AllowAnonymous]
    [EnableRateLimiting(PortalAuthentication.PasswordResetRateLimit)]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> PasswordReset([FromBody] PortalPasswordResetRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new RequestPortalPasswordReset(request.Email ?? string.Empty), cancellationToken);
        return result.IsSuccess ? Accepted() : Failure(result);
    }

    /// <summary>Setzt das Passwort über den Link aus der Mail (WR-P04, WR-P05).</summary>
    [HttpPost("password-reset/confirm", Name = "PortalAuth.PasswordResetConfirm")]
    [AllowAnonymous]
    [EnableRateLimiting(PortalAuthentication.PasswordResetRateLimit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ConfirmPasswordReset([FromBody] PortalTokenPasswordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(
            new ConfirmPortalPasswordReset(request.Token ?? string.Empty, request.NewPassword ?? string.Empty),
            cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>Prüft einen Einladungslink (Seite «Passwort festlegen»).</summary>
    [HttpPost("invitation/check", Name = "PortalAuth.InvitationCheck")]
    [AllowAnonymous]
    [EnableRateLimiting(PortalAuthentication.PasswordResetRateLimit)]
    [ProducesResponseType<PortalInvitationDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CheckInvitation([FromBody] PortalTokenRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new CheckPortalInvitation(request.Token ?? string.Empty), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Nimmt die Einladung an: Passwort setzen und anmelden (WR-P02).</summary>
    [HttpPost("invitation/accept", Name = "PortalAuth.InvitationAccept")]
    [AllowAnonymous]
    [EnableRateLimiting(PortalAuthentication.PasswordResetRateLimit)]
    [ProducesResponseType<PortalSessionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> AcceptInvitation([FromBody] PortalTokenPasswordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(
            new AcceptPortalInvitation(request.Token ?? string.Empty, request.NewPassword ?? string.Empty, ClientAddress, UserAgent),
            cancellationToken);
        if (result.IsFailed)
        {
            return Failure(result);
        }

        PortalCookie.Append(Response, result.Value.SessionToken, SecureCookie);
        return Ok(result.Value.Session);
    }

    private string ClientAddress => HttpContext.Connection.RemoteIpAddress?.ToString() ?? string.Empty;

    private string UserAgent => Request.Headers.UserAgent.ToString();
}
