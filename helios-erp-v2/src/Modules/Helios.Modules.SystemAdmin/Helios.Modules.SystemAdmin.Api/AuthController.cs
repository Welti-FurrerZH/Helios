using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Modules.SystemAdmin.Application.Navigation;
using Helios.Shared.Api;
using Helios.Shared.Domain.Abstractions;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Hosting;

namespace Helios.Modules.SystemAdmin.Api;

/// <summary>Angaben der Anmeldung (Altsystem: Login-Dialog mit Firma, Benutzer, Passwort).</summary>
public sealed record SignInRequest(string? UserName, string? Password, Guid CompanyId);

public sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);

/// <param name="NewPassword">Passwort für die erste Anmeldung; der Benutzer muss es danach durch ein eigenes ersetzen.</param>
public sealed record SetPasswordRequest(string? NewPassword);

/// <summary>Anmelden, Abmelden, Sitzung und eigenes Passwort.</summary>
[Route("api/v1/auth")]
public sealed class AuthController(ISender sender, IHostEnvironment environment, IDateTimeProvider clock) : ApiController(sender)
{
    /// <summary>
    /// Ausserhalb der Entwicklung wird das Cookie nur über HTTPS übertragen. In der
    /// Entwicklung läuft die Anwendung lokal über HTTP.
    /// </summary>
    private bool SecureCookie => SystemAdminApi.UseSecureCookie(environment);

    private SessionInfoDto WithRemainingTime(SessionInfoDto session) =>
        session with { ExpiresInSeconds = (int)Math.Max(0, (session.ExpiresAt - clock.UtcNow).TotalSeconds) };

    /// <summary>Firmen für die Auswahl in der Anmeldung.</summary>
    [HttpGet("companies")]
    [AllowAnonymous]
    [ProducesResponseType<IReadOnlyList<LoginCompanyDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Companies(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetLoginCompanies(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Meldet an und setzt das Sitzungs-Cookie.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(SystemAdminApi.SignInRateLimit)]
    [ProducesResponseType<SessionInfoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login([FromBody] SignInRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new SignIn(
                request.UserName ?? string.Empty,
                request.Password ?? string.Empty,
                request.CompanyId,
                HttpContext.Connection.RemoteIpAddress?.ToString(),
                Request.Headers.UserAgent.ToString()),
            cancellationToken);

        if (result.IsFailed)
        {
            return Failure(result);
        }

        SessionCookie.Append(Response, result.Value.Token, SecureCookie);
        return Ok(WithRemainingTime(result.Value.Session));
    }

    /// <summary>Beendet die Sitzung und löscht das Cookie. Gelingt auch ohne gültige Sitzung.</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new SignOut(), cancellationToken);
        SessionCookie.Delete(Response, SecureCookie);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>Angaben zur laufenden Sitzung; 401 ohne Anmeldung.</summary>
    [HttpGet("session")]
    [ProducesResponseType<SessionInfoDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Session(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetSessionInfo(), cancellationToken);
        return result.IsSuccess ? Ok(WithRemainingTime(result.Value)) : Failure(result);
    }

    /// <summary>Ändert das eigene Passwort (Altsystem: Maske «Anpassen»).</summary>
    [HttpPost("change-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new ChangeOwnPassword(request.CurrentPassword ?? string.Empty, request.NewPassword ?? string.Empty),
            cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }
}

/// <summary>Hauptmenü des angemeldeten Benutzers.</summary>
[Route("api/v1/navigation")]
public sealed class NavigationController(ISender sender) : ApiController(sender)
{
    [HttpGet("menu")]
    [ProducesResponseType<MenuDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Menu(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetMenu(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}

/// <summary>Setzen eines Startpassworts; die übrigen Funktionen der Maske «Benutzer» stehen im <c>UserAdminController</c>.</summary>
[Route("api/v1/system/users")]
public sealed class UsersController(ISender sender) : ApiController(sender)
{
    /// <summary>Setzt das Passwort eines Benutzers der eigenen Firma (Altsystem: Schaltfläche «Passwort»).</summary>
    [HttpPut("{id:guid}/password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SetPassword(Guid id, [FromBody] SetPasswordRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new SetUserPassword(id, request.NewPassword ?? string.Empty), cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }
}
