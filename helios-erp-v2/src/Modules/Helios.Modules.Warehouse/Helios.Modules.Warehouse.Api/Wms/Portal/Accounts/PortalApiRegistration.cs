using System.Threading.RateLimiting;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Warehouse.Api.Wms.Portal.Accounts;

/// <summary>Name des Portal-Hosts für die Portal-Zone (V-P4); leer: keine Zone.</summary>
/// <param name="PublicHost">Hostname ohne Schema und Port, z. B. <c>portal.example.ch</c>.</param>
public sealed record PortalZoneOptions(string PublicHost);

/// <summary>
/// Registrierung des Anmeldeschemas und der Begrenzungen (V-P3) und die Portal-Zone (V-P4; Entwurf «Kundenportal» 6.6,
/// WR-P59). Aufrufe im Host (Zeilen im Bericht): <c>builder.Services.AddWmsPortalApi(builder.Configuration);</c> nach
/// <c>AddSystemAdminApi</c>, <c>app.UseWmsPortalZone();</c> nach <c>UseForwardedHeaders</c>.
/// </summary>
public static class PortalApiRegistration
{
    /// <summary>Versuche je Minute und Absender-Adresse (wie die interne Anmeldung).</summary>
    public const int AttemptsPerMinute = 10;

    /// <summary>Kopfzeile des vorgeschalteten Servers mit dem ursprünglichen Host.</summary>
    public const string ForwardedHostHeader = "X-Forwarded-Host";

    /// <summary>Pfade, die über den Portal-Host erreichbar sind: Portal-Schnittstelle und Portal-Oberfläche.</summary>
    public static readonly IReadOnlyList<PathString> PortalPaths = [new PathString("/api/portal"), new PathString("/portal")];

    /// <summary>
    /// Schema «HeliosPortal» (nicht Vorgabe: die Rückfallregel der internen Routen bleibt), Begrenzungen
    /// <see cref="PortalAuthentication.SignInRateLimit"/> und <see cref="PortalAuthentication.PasswordResetRateLimit"/>
    /// (Antwort 429 wie die interne Begrenzung), Name des Portal-Hosts für die Zone, Grösse der Portalanfragen
    /// (<see cref="PortalRequestLimitFilter"/>, 413).
    /// </summary>
    public static IServiceCollection AddWmsPortalApi(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var host = configuration.GetSection(PortalSettings.SectionName)[nameof(PortalSettings.PublicHost)];
        services.TryAddSingleton(new PortalZoneOptions(NormalizeHost(host)));

        services
            .AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, PortalAuthenticationHandler>(PortalAuthentication.SchemeName, null);

        // Ergänzt die Begrenzungen der Systemverwaltung; Statuscode und Antwort (429) setzt diese.
        services.AddRateLimiter(limiter =>
        {
            limiter.AddPolicy(PortalAuthentication.SignInRateLimit, PerAddress);
            limiter.AddPolicy(PortalAuthentication.PasswordResetRateLimit, PerAddress);
        });

        services.Configure<MvcOptions>(options =>
        {
            if (!options.Filters.OfType<PortalRequestLimitFilter>().Any())
            {
                options.Filters.Add(new PortalRequestLimitFilter());
            }
        });

        return services;
    }

    /// <summary>
    /// Anfragen über den Portal-Host (Host oder <c>X-Forwarded-Host</c>) erreichen nur <c>/api/portal/**</c> und
    /// <c>/portal/**</c>; alles andere ergibt 404 (WR-P59). Ohne eingestellten Portal-Host geschieht nichts.
    /// </summary>
    public static IApplicationBuilder UseWmsPortalZone(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var options = app.ApplicationServices.GetService<PortalZoneOptions>();
        if (options is null || options.PublicHost.Length == 0)
        {
            return app;
        }

        return app.Use(async (context, next) =>
        {
            if (IsPortalHost(context.Request, options.PublicHost) && !IsPortalPath(context.Request.Path))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            await next(context);
        });
    }

    /// <summary>
    /// Kommt die Anfrage über den Portal-Host? Geprüft werden der Host der Anfrage und jeder Eintrag von
    /// <c>X-Forwarded-Host</c>: ein zusätzlicher Eintrag kann den Zugriff nur einschränken, nie erweitern.
    /// </summary>
    public static bool IsPortalHost(HttpRequest request, string publicHost)
    {
        ArgumentNullException.ThrowIfNull(request);
        var wanted = NormalizeHost(publicHost);
        if (wanted.Length == 0)
        {
            return false;
        }

        if (string.Equals(request.Host.Host, wanted, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (var header in request.Headers[ForwardedHostHeader])
        {
            foreach (var entry in (header ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (string.Equals(NormalizeHost(entry), wanted, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Pfad unter <c>/api/portal</c> oder <c>/portal</c> (ganze Segmente: <c>/portalx</c> zählt nicht).</summary>
    public static bool IsPortalPath(PathString path) =>
        PortalPaths.Any(prefix => path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase));

    /// <summary>Hostname ohne Port, getrimmt; IPv6 in Klammern bleibt ganz.</summary>
    public static string NormalizeHost(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return string.Empty;
        }

        return HostString.FromUriComponent(text).Host;
    }

    private static RateLimitPartition<string> PerAddress(HttpContext httpContext) =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unbekannt",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = AttemptsPerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            });
}
