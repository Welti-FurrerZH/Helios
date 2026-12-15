using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Modules.SystemAdmin.Application.Identity.Devices;
using Helios.Shared.Api;
using Helios.Shared.Domain.Abstractions;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Hosting;

namespace Helios.Modules.SystemAdmin.Api;

/// <summary>Einmalcode, mit dem die Verwaltung ein Handgerät einrichten lässt.</summary>
public sealed record EnrollDeviceRequest(string? Code);

/// <summary>Anmeldung am Handgerät (C-095).</summary>
/// <param name="PersonnelNumber">Personal-Nr. (Feld «Mitarb.-Nr.»).</param>
/// <param name="Pin">Die PIN; geht nur im Körper der Anfrage, nie in der Adresse.</param>
public sealed record DeviceSignInRequest(int PersonnelNumber, string? Pin);

public sealed record ChangeDevicePinRequest(string? CurrentPin, string? NewPin);

/// <summary>Angaben nach dem Einrichten eines Handgeräts. Das Geheimnis geht nur als Cookie hinaus.</summary>
public sealed record DeviceEnrollmentResponse(string DeviceName, string CompanyName, string EnvironmentLabel);

/// <summary>
/// Einrichten eines Handgeräts, Anmelden mit Personal-Nr. und PIN, eigene PIN ändern. Abmelden
/// geht über <c>POST api/v1/auth/logout</c> wie am Arbeitsplatz; das Geräte-Cookie bleibt dabei.
/// </summary>
/// <remarks>Antworten werden nie zwischengespeichert (6.6).</remarks>
[Route("api/v1/auth/device")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class DeviceAuthController(ISender sender, IHostEnvironment environment, IDateTimeProvider clock) : ApiController(sender)
{
    private bool SecureCookie => SystemAdminApi.UseSecureCookie(environment);

    /// <summary>Richtet den Browser des Geräts ein und setzt das Geräte-Cookie (400 Tage).</summary>
    [HttpPost("enroll")]
    [AllowAnonymous]
    [EnableRateLimiting(SystemAdminApi.SignInRateLimit)]
    [ProducesResponseType<DeviceEnrollmentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Enroll([FromBody] EnrollDeviceRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new EnrollSignInDevice(request.Code ?? string.Empty, Request.Headers.UserAgent.ToString()),
            cancellationToken);
        if (result.IsFailed)
        {
            return Failure(result);
        }

        DeviceCookie.Append(Response, result.Value.DeviceSecret, SecureCookie);
        return Ok(new DeviceEnrollmentResponse(result.Value.DeviceName, result.Value.CompanyName, result.Value.EnvironmentLabel));
    }

    /// <summary>Meldet mit Personal-Nr. und PIN an; setzt das Sitzungs-Cookie und verlängert das Geräte-Cookie.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(SystemAdminApi.SignInRateLimit)]
    [ProducesResponseType<SessionInfoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login([FromBody] DeviceSignInRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new SignInWithPin(
                request.PersonnelNumber,
                request.Pin ?? string.Empty,
                DeviceCookie.Read(Request, SecureCookie),
                HttpContext.Connection.RemoteIpAddress?.ToString(),
                Request.Headers.UserAgent.ToString()),
            cancellationToken);
        if (result.IsFailed)
        {
            return Failure(result);
        }

        SessionCookie.Append(Response, result.Value.SessionToken, SecureCookie);
        DeviceCookie.Append(Response, result.Value.RefreshedDeviceSecret, SecureCookie);
        var session = result.Value.Session;
        return Ok(session with { ExpiresInSeconds = (int)Math.Max(0, (session.ExpiresAt - clock.UtcNow).TotalSeconds) });
    }

    /// <summary>Ersetzt die eigene PIN; die anderen Sitzungen des Benutzers an Geräten enden.</summary>
    [HttpPost("pin")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ChangePin([FromBody] ChangeDevicePinRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new ChangeDevicePin(request.CurrentPin ?? string.Empty, request.NewPin ?? string.Empty),
            cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }
}
