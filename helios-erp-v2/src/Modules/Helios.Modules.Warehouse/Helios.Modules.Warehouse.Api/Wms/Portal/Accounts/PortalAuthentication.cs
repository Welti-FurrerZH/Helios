using System.Security.Claims;
using System.Text.Encodings.Web;
using Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Api;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Helios.Modules.Warehouse.Api.Wms.Portal.Accounts;

/// <summary>
/// Anmeldeschema, Cookie und Begrenzungen des Kundenportals (Entwurf «Kundenportal» 6.4, 6.6 V-P3; WR-P07, WR-P59).
/// Original: Bearer-Token ohne Ablauf im Speicher des Browsers (S5); hier ein Sitzungs-Cookie wie die interne Anmeldung,
/// mit eigenem Namen und eigenem Schema, das nur die Portalrouten annehmen.
/// </summary>
public static class PortalAuthentication
{
    /// <summary>Name des Schemas (nicht Vorgabe; die internen Routen nehmen es nie an).</summary>
    public const string SchemeName = "HeliosPortal";

    /// <summary>Name des Cookies über HTTPS (Präfix <c>__Host-</c>: sicher, ohne Domain, ganzer Pfad).</summary>
    public const string CookieName = "__Host-helios_portal";

    /// <summary>Name des Cookies in der lokalen Entwicklung (HTTP).</summary>
    public const string DevelopmentCookieName = "helios_portal";

    /// <summary>Begrenzung für Anmelden und Passwort ändern (WR-P06): 10 Versuche je Minute und Adresse.</summary>
    public const string SignInRateLimit = "portal-sign-in";

    /// <summary>
    /// Begrenzung für «Passwort vergessen», die Einmal-Links und «Einladung erneut senden» (WR-P08): 10 je Minute und
    /// Adresse.
    /// </summary>
    public const string PasswordResetRateLimit = "portal-password-reset";

    /// <summary>Anfang aller Portalrouten (WR-P59).</summary>
    public const string RoutePrefix = "api/portal/v1";

    /// <summary>Route, die die Oberfläche selbst abfragt; sie zählt nicht als Aktivität.</summary>
    public const string SessionPath = "/" + RoutePrefix + "/auth/session";

    /// <summary>Grösster Anfragekörper der Anmelde-, Konto- und Benutzerrouten (WR-P60).</summary>
    public const long MaxRequestBytes = 1024 * 1024;

    /// <summary>Wie die interne Anmeldung: ausserhalb der Entwicklung nur über HTTPS.</summary>
    public static bool UseSecureCookie(IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        return !environment.IsDevelopment();
    }

    public static string CookieNameFor(bool secure) => secure ? CookieName : DevelopmentCookieName;
}

/// <summary>
/// Das Sitzungs-Cookie des Portals: <c>HttpOnly</c>, <c>SameSite=Strict</c>, ohne Ablaufdatum (das Ende bestimmt der
/// Server, WR-P07). Muster <c>SessionCookie</c> der internen Anmeldung.
/// </summary>
public static class PortalCookie
{
    public static void Append(HttpResponse response, string token, bool secure)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentException.ThrowIfNullOrEmpty(token);
        response.Cookies.Append(PortalAuthentication.CookieNameFor(secure), token, Options(secure));
    }

    public static void Delete(HttpResponse response, bool secure)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Cookies.Delete(PortalAuthentication.CookieNameFor(secure), Options(secure));
    }

    public static string? Read(HttpRequest request, bool secure)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Cookies.TryGetValue(PortalAuthentication.CookieNameFor(secure), out var token) && !string.IsNullOrEmpty(token)
            ? token
            : null;
    }

    internal static CookieOptions Options(bool secure) => new()
    {
        HttpOnly = true,
        Secure = secure,
        SameSite = SameSiteMode.Strict,
        Path = "/",
        IsEssential = true,
    };
}

/// <summary>
/// Meldet eine Portalanfrage anhand des Portal-Cookies an und setzt den Portal-Kontext (<see cref="IPortalRequestContext"/>)
/// für die Dauer der Anfrage. Muster <c>SessionAuthenticationHandler</c> (SystemAdmin).
/// </summary>
public sealed class PortalAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IPortalSessionAuthenticator authenticator,
    IPortalRequestContext portalContext,
    IHostEnvironment environment)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = PortalCookie.Read(Request, PortalAuthentication.UseSecureCookie(environment));
        if (token is null)
        {
            return AuthenticateResult.NoResult();
        }

        // Die Abfrage der Sitzung stellt die Oberfläche von selbst; sie verlängert die Sitzung nicht.
        var countAsActivity = !Request.Path.Equals(PortalAuthentication.SessionPath, StringComparison.OrdinalIgnoreCase);
        var principal = await authenticator.AuthenticateAsync(token, countAsActivity, Context.RequestAborted);
        if (principal is null)
        {
            return AuthenticateResult.NoResult();
        }

        portalContext.Set(principal);
        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, principal.AccountId.Value.ToString("D")),
                new Claim(ClaimTypes.Name, PortalActors.ForAccount(principal.AccountId)),
            ],
            PortalAuthentication.SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), PortalAuthentication.SchemeName));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        WriteProblemAsync(StatusCodes.Status401Unauthorized, PortalErrors.Code(PortalResultCodes.SignInFailed), "Bitte im Portal anmelden.");

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties) =>
        WriteProblemAsync(StatusCodes.Status403Forbidden, PortalErrors.Code(PortalResultCodes.FunctionMissing), "Diese Funktion ist für Ihr Konto nicht freigegeben.");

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
