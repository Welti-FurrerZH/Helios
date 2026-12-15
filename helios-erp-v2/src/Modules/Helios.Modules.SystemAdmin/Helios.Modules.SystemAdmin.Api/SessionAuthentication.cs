using System.Security.Claims;
using System.Text.Encodings.Web;
using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Shared.Api;
using Helios.Shared.Application.Errors;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Helios.Modules.SystemAdmin.Api;

/// <summary>
/// Das Sitzungs-Cookie. Der Browser schickt es bei jeder Anfrage mit; Skripte der Seite
/// können es nicht lesen (<c>HttpOnly</c>), und andere Websites lösen damit keine Anfragen
/// aus (<c>SameSite=Strict</c>).
/// </summary>
public static class SessionCookie
{
    /// <summary>Name in der lokalen Entwicklung (HTTP).</summary>
    public const string DevelopmentName = "helios_session";

    /// <summary>
    /// Name über HTTPS. Das Präfix <c>__Host-</c> lässt der Browser nur zu, wenn das Cookie
    /// sicher, ohne Domain und für den ganzen Pfad gesetzt ist; eine andere Subdomain kann
    /// damit kein Sitzungs-Cookie unterschieben.
    /// </summary>
    public const string SecureName = "__Host-helios_session";

    public static string Name(bool secure) => secure ? SecureName : DevelopmentName;

    public static void Append(HttpResponse response, string token, bool secure)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Cookies.Append(Name(secure), token, Options(secure));
    }

    public static void Delete(HttpResponse response, bool secure)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Cookies.Delete(Name(secure), Options(secure));
    }

    /// <summary>
    /// Ohne Ablaufdatum: das Cookie endet mit dem Browser, wie die Sitzung des Originals mit
    /// dem Programm. Das Ende der Sitzung selbst bestimmt allein der Server.
    /// </summary>
    private static CookieOptions Options(bool secure) => new()
    {
        HttpOnly = true,
        Secure = secure,
        SameSite = SameSiteMode.Strict,
        Path = "/",
        IsEssential = true,
    };
}

/// <summary>
/// Das Geräte-Cookie eines eingerichteten Handgeräts (WR-S04). Es trägt das Geheimnis des Geräts,
/// das der Server nur als Hash kennt; Skripte der Seite können es nicht lesen (<c>HttpOnly</c>).
/// Es gilt 400 Tage (die Höchstdauer der Browser) und wird bei jeder Anmeldung am Gerät verlängert.
/// </summary>
public static class DeviceCookie
{
    /// <summary>Name in der lokalen Entwicklung (HTTP).</summary>
    public const string DevelopmentName = "helios_device";

    /// <summary>Name über HTTPS, mit dem Präfix <c>__Host-</c> wie das Sitzungs-Cookie.</summary>
    public const string SecureName = "__Host-helios_device";

    /// <summary>Gültigkeit ab dem letzten Setzen.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(400);

    public static string Name(bool secure) => secure ? SecureName : DevelopmentName;

    public static void Append(HttpResponse response, string secret, bool secure)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentException.ThrowIfNullOrEmpty(secret);
        var options = Options(secure);
        options.MaxAge = Lifetime;
        response.Cookies.Append(Name(secure), secret, options);
    }

    public static string? Read(HttpRequest request, bool secure)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Cookies.TryGetValue(Name(secure), out var secret) && !string.IsNullOrEmpty(secret) ? secret : null;
    }

    private static CookieOptions Options(bool secure) => new()
    {
        HttpOnly = true,
        Secure = secure,
        SameSite = SameSiteMode.Strict,
        Path = "/",
        IsEssential = true,
    };
}

/// <summary>
/// Meldet eine Anfrage anhand des Sitzungs-Cookies an und stellt die Sitzung für die
/// Dauer der Anfrage bereit (<see cref="SessionContext"/>).
/// </summary>
public sealed class SessionAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    SessionAuthenticator authenticator,
    SessionContext sessionContext,
    IHostEnvironment environment)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "HeliosSession";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var cookieName = SessionCookie.Name(SystemAdminApi.UseSecureCookie(environment));
        if (!Request.Cookies.TryGetValue(cookieName, out var token) || string.IsNullOrEmpty(token))
        {
            return AuthenticateResult.NoResult();
        }

        // Die Abfrage der Sitzung stellt die Oberfläche von selbst; sie zählt nicht als Aktivität.
        var countAsActivity = !Request.Path.Equals(SystemAdminApi.SessionPath, StringComparison.OrdinalIgnoreCase);
        var principal = await authenticator.AuthenticateAsync(token, Context.RequestAborted, countAsActivity);
        if (principal is null)
        {
            return AuthenticateResult.NoResult();
        }

        sessionContext.Set(principal);

        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, principal.UserId.Value.ToString()),
                new Claim(ClaimTypes.Name, principal.UserName),
            ],
            SchemeName);

        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        WriteProblemAsync(StatusCodes.Status401Unauthorized, ErrorCodes.Security.Unauthorized, "Bitte melden Sie sich an.");

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        WriteProblemAsync(StatusCodes.Status403Forbidden, ErrorCodes.Security.Forbidden, "Dafür fehlt die Berechtigung.");

    private Task WriteProblemAsync(int status, string code, string detail)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = ResultProblem.TitleFor(status),
            Detail = detail,
            Instance = Request.Path,
        };
        problem.Extensions["code"] = code;

        Response.StatusCode = status;
        return Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json", Context.RequestAborted);
    }
}
