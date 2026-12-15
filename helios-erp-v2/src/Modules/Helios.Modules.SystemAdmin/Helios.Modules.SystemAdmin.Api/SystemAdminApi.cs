using System.Threading.RateLimiting;
using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Shared.Api;
using Helios.Shared.Domain.Abstractions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Helios.Modules.SystemAdmin.Api;

public static class SystemAdminApi
{
    /// <summary>Name der Begrenzung für Anmeldeversuche.</summary>
    public const string SignInRateLimit = "sign-in";

    /// <summary>
    /// Kopfzeile, die jede ändernde Anfrage tragen muss. Eine fremde Website kann sie nicht
    /// setzen; zusammen mit <c>SameSite=Strict</c> schützt das vor untergeschobenen Anfragen (CSRF).
    /// </summary>
    public const string RequestHeader = "X-Helios-Request";

    private const int SignInAttemptsPerMinute = 10;

    /// <summary>Pfad der Sitzungsabfrage; sie zählt nicht als Aktivität.</summary>
    public const string SessionPath = "/api/v1/auth/session";

    /// <summary>Abschnitt mit den Adressen der vorgeschalteten Server (Reverse-Proxy).</summary>
    public const string ProxySectionName = "Helios:Proxy:KnownProxies";

    /// <summary>
    /// Ausserhalb der Entwicklung wird das Sitzungs-Cookie nur über HTTPS übertragen. In der
    /// Entwicklung läuft die Anwendung lokal über HTTP.
    /// </summary>
    public static bool UseSecureCookie(IHostEnvironment environment) => !environment.IsDevelopment();

    /// <summary>
    /// Registriert Anmeldung und Sitzung: jede Anfrage braucht eine gültige Sitzung, ausser
    /// der Endpunkt erlaubt ausdrücklich den anonymen Zugriff.
    /// </summary>
    public static IServiceCollection AddSystemAdminApi(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var options = new AuthOptions();
        configuration.GetSection(AuthOptions.SectionName).Bind(options);
        Validate(options);
        services.AddSingleton(options);

        // Hinter einem vorgeschalteten Server ist die Absender-Adresse sonst immer dessen Adresse:
        // alle Benutzer teilten sich die Begrenzung der Anmeldeversuche. Vertraut wird der
        // Kopfzeile X-Forwarded-For ausschliesslich von den hier genannten Servern; ohne
        // Eintrag bleibt sie unbeachtet, damit sich die Adresse nicht fälschen lässt.
        var knownProxies = configuration.GetSection(ProxySectionName).Get<string[]>() ?? [];
        services.Configure<ForwardedHeadersOptions>(forwarded =>
        {
            forwarded.ForwardedHeaders = knownProxies.Length > 0
                ? ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
                : ForwardedHeaders.None;
            forwarded.KnownNetworks.Clear();
            forwarded.KnownProxies.Clear();
            foreach (var proxy in knownProxies)
            {
                forwarded.KnownProxies.Add(IPAddress.Parse(proxy));
            }
        });

        services.AddScoped<SessionContext>();
        services.AddScoped<ICurrentUser, SessionCurrentUser>();
        services.AddScoped<SessionAuthenticator>();

        services
            .AddAuthentication(SessionAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, SessionAuthenticationHandler>(SessionAuthenticationHandler.SchemeName, null);

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.OnRejected = (context, cancellationToken) =>
                WriteProblemAsync(
                    context.HttpContext,
                    StatusCodes.Status429TooManyRequests,
                    "helios.security.too_many_attempts",
                    "Zu viele Anmeldeversuche. Bitte warten Sie eine Minute.",
                    cancellationToken);

            // Je Absender-Adresse; ergänzt die Sperre je Benutzer nach Fehlversuchen.
            limiter.AddPolicy(SignInRateLimit, httpContext => RateLimitPartition.GetFixedWindowLimiter(
                httpContext.Connection.RemoteIpAddress?.ToString() ?? "unbekannt",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = SignInAttemptsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
        });

        return services;
    }

    /// <summary>
    /// Lehnt ändernde API-Anfragen ohne die Kopfzeile <see cref="RequestHeader"/> ab.
    /// Gehört in der Pipeline vor Authentifizierung und Endpunkte.
    /// </summary>
    public static IApplicationBuilder UseRequestHeaderCheck(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        return app.Use(async (context, next) =>
        {
            var method = context.Request.Method;
            var changesState = !(HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method));

            if (changesState
                && context.Request.Path.StartsWithSegments("/api")
                && !context.Request.Headers.ContainsKey(RequestHeader))
            {
                await WriteProblemAsync(
                    context,
                    StatusCodes.Status400BadRequest,
                    "helios.security.request_header_missing",
                    $"Die Kopfzeile {RequestHeader} fehlt.",
                    context.RequestAborted);
                return;
            }

            await next(context);
        });
    }

    /// <summary>
    /// Setzt auf jede Antwort die Kopfzeilen, die der Browser für einen sicheren Umgang braucht:
    /// Antworten der API werden nicht zwischengespeichert, der Inhaltstyp wird nicht erraten,
    /// die Anwendung lässt sich nicht in fremde Seiten einbetten.
    /// </summary>
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        return app.Use(async (context, next) =>
        {
            var headers = context.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers.ContentSecurityPolicy = "frame-ancestors 'none'";
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                headers.CacheControl = "no-store";
            }

            await next(context);
        });
    }

    private static void Validate(AuthOptions options)
    {
        if (options.MaxFailedSignIns < 1
            || options.LockoutMinutes < 1
            || options.SessionIdleMinutes < 1
            || options.SessionAbsoluteDays < 1
            || options.StartPasswordValidDays < 1
            || options.PasswordMinLength < 8
            || options.PasswordMinLength > PasswordPolicy.MaxLength
            || !options.HasValidDeviceSettings())
        {
            throw new InvalidOperationException(
                $"Der Abschnitt '{AuthOptions.SectionName}' enthält unzulässige Werte (alle Grenzen mindestens 1, Passwortlänge mindestens 8; Handgeräte: Grenzen mindestens 1, PIN-Länge 6 bis 12, Bereiche nicht leer).");
        }
    }

    private static async ValueTask WriteProblemAsync(HttpContext context, int status, string code, string detail, CancellationToken cancellationToken)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = ResultProblem.TitleFor(status),
            Detail = detail,
            Instance = context.Request.Path,
        };
        problem.Extensions["code"] = code;

        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json", cancellationToken);
    }
}
