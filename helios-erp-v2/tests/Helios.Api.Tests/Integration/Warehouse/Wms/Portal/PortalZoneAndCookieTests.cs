using System.Reflection;
using FluentAssertions;
using Helios.Modules.Warehouse.Api.Wms.Portal.Accounts;
using Helios.Modules.Warehouse.Api.Wms.Portal.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Api.Tests.Integration.Warehouse.Wms.Portal;

/// <summary>
/// Portal-Zone (WR-P59), Sitzungs-Cookie (WR-P07; Original S5: Bearer-Token im Local Storage) und die Anmeldeschemen der
/// Controller (WR-P01: das interne Cookie gilt im Portal nicht).
/// </summary>
public sealed class PortalZoneAndCookieTests
{
    private const string PortalHost = "portal.example.test";

    private static HttpRequest Request(string host, string path, params string[] forwardedHosts)
    {
        var context = new DefaultHttpContext();
        context.Request.Host = new HostString(host);
        context.Request.Path = path;
        if (forwardedHosts.Length > 0)
        {
            context.Request.Headers[PortalApiRegistration.ForwardedHostHeader] = forwardedHosts;
        }

        return context.Request;
    }

    [Theory]
    [InlineData("portal.example.test", true)]
    [InlineData("PORTAL.example.test:443", true)]
    [InlineData("helios.intern.test", false)]
    [InlineData("portal.example.test.evil.test", false)]
    public void Portal_Host_wird_am_Host_erkannt(string host, bool expected) =>
        PortalApiRegistration.IsPortalHost(Request(host, "/"), PortalHost).Should().Be(expected);

    [Fact]
    public void Ein_weitergeleiteter_Portal_Host_schraenkt_ein_auch_neben_anderen_Eintraegen()
    {
        PortalApiRegistration.IsPortalHost(Request("10.0.0.5", "/", "portal.example.test"), PortalHost).Should().BeTrue();
        PortalApiRegistration.IsPortalHost(Request("helios.intern.test", "/", "andere.test, portal.example.test:443"), PortalHost).Should().BeTrue();
        PortalApiRegistration.IsPortalHost(Request("helios.intern.test", "/", "andere.test"), PortalHost).Should().BeFalse();
    }

    [Fact]
    public void Ohne_eingestellten_Portal_Host_ist_nichts_Portal()
    {
        PortalApiRegistration.IsPortalHost(Request("portal.example.test", "/"), " ").Should().BeFalse();
    }

    [Theory]
    [InlineData("/api/portal/v1/auth/sign-in", true)]
    [InlineData("/portal", true)]
    [InlineData("/portal/einladung", true)]
    [InlineData("/API/Portal/v1/me", true)]
    [InlineData("/portalx", false)]
    [InlineData("/api/v1/warehouse/wms/portal/access", false)]
    [InlineData("/api/v1/auth/login", false)]
    [InlineData("/", false)]
    public void Nur_Portalpfade_sind_ueber_den_Portal_Host_erreichbar(string path, bool expected) =>
        PortalApiRegistration.IsPortalPath(new PathString(path)).Should().Be(expected);

    [Fact]
    public async Task Die_Zone_beantwortet_interne_Pfade_ueber_den_Portal_Host_mit_404()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddWmsPortalApi(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Helios:Warehouse:Wms:Portal:PublicHost"] = PortalHost })
            .Build());
        using var provider = services.BuildServiceProvider();
        var app = new ApplicationBuilder(provider);
        var reached = new List<string>();
        app.UseWmsPortalZone();
        app.Run(context =>
        {
            reached.Add(context.Request.Path);
            return Task.CompletedTask;
        });
        var pipeline = app.Build();

        async Task<int> SendAsync(string host, string path)
        {
            var context = new DefaultHttpContext();
            context.Request.Host = new HostString(host);
            context.Request.Path = path;
            await pipeline(context);
            return context.Response.StatusCode;
        }

        (await SendAsync(PortalHost, "/api/v1/warehouse/wms/portal/access")).Should().Be(StatusCodes.Status404NotFound);
        (await SendAsync(PortalHost, "/api/portal/v1/auth/session")).Should().Be(StatusCodes.Status200OK);
        (await SendAsync("helios.intern.test", "/api/v1/warehouse/wms/portal/access")).Should().Be(StatusCodes.Status200OK);
        reached.Should().Equal("/api/portal/v1/auth/session", "/api/v1/warehouse/wms/portal/access");
    }

    [Fact]
    public void Das_Cookie_ist_HttpOnly_SameSite_Strict_und_ausserhalb_der_Entwicklung_Secure_mit_Host_Praefix()
    {
        var context = new DefaultHttpContext();

        PortalCookie.Append(context.Response, "token-wert", secure: true);

        var header = context.Response.Headers.SetCookie.ToString();
        header.Should().StartWith(PortalAuthentication.CookieName + "=token-wert");
        header.Should().Contain("path=/").And.Contain("secure").And.Contain("samesite=strict").And.Contain("httponly");
        header.Should().NotContain("domain=");
        PortalAuthentication.CookieNameFor(secure: false).Should().Be(PortalAuthentication.DevelopmentCookieName);
    }

    [Fact]
    public void Das_Cookie_wird_nur_unter_seinem_Namen_gelesen()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Cookie = $"helios_session=intern; {PortalAuthentication.CookieName}=portal-token";

        PortalCookie.Read(context.Request, secure: true).Should().Be("portal-token");
        PortalCookie.Read(context.Request, secure: false).Should().BeNull();
    }

    [Theory]
    [InlineData(typeof(PortalAuthController))]
    [InlineData(typeof(PortalMeController))]
    [InlineData(typeof(PortalUsersController))]
    public void Portal_Controller_melden_nur_mit_dem_Portal_Schema_an(Type controller)
    {
        var authorize = controller.GetCustomAttributes<AuthorizeAttribute>().Should().ContainSingle().Subject;
        authorize.AuthenticationSchemes.Should().Be(PortalAuthentication.SchemeName);
        controller.GetCustomAttribute<RouteAttribute>()!.Template.Should().StartWith(PortalAuthentication.RoutePrefix);
        controller.GetCustomAttribute<RequestSizeLimitAttribute>().Should().NotBeNull();
    }

    [Theory]
    [InlineData(nameof(PortalAuthController.Login), PortalAuthentication.SignInRateLimit)]
    [InlineData(nameof(PortalAuthController.PasswordReset), PortalAuthentication.PasswordResetRateLimit)]
    [InlineData(nameof(PortalAuthController.ConfirmPasswordReset), PortalAuthentication.PasswordResetRateLimit)]
    [InlineData(nameof(PortalAuthController.CheckInvitation), PortalAuthentication.PasswordResetRateLimit)]
    [InlineData(nameof(PortalAuthController.AcceptInvitation), PortalAuthentication.PasswordResetRateLimit)]
    public void Anonyme_Portalaktionen_sind_begrenzt(string action, string policy)
    {
        var method = typeof(PortalAuthController).GetMethod(action)!;

        method.GetCustomAttribute<AllowAnonymousAttribute>().Should().NotBeNull();
        method.GetCustomAttribute<EnableRateLimitingAttribute>()!.PolicyName.Should().Be(policy);
    }

    [Fact]
    public void Einladung_erneut_senden_ist_je_Adresse_begrenzt()
    {
        // WR-P08: jede Einladung ist eine Mail; zusätzlich zur Grenze je Konto im Handler.
        var method = typeof(PortalUsersController).GetMethod(nameof(PortalUsersController.ResendInvitation))!;

        method.GetCustomAttribute<AllowAnonymousAttribute>().Should().BeNull();
        method.GetCustomAttribute<EnableRateLimitingAttribute>()!.PolicyName.Should().Be(PortalAuthentication.PasswordResetRateLimit);
    }

    [Fact]
    public void Nur_die_Anmeldung_und_Links_sind_anonym()
    {
        var anonymous = new[] { typeof(PortalAuthController), typeof(PortalMeController), typeof(PortalUsersController) }
            .SelectMany(controller => controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(method => method.GetCustomAttribute<AllowAnonymousAttribute>() is not null)
            .Select(method => method.Name);

        anonymous.Should().BeEquivalentTo(
            nameof(PortalAuthController.Login),
            nameof(PortalAuthController.Logout),
            nameof(PortalAuthController.PasswordReset),
            nameof(PortalAuthController.ConfirmPasswordReset),
            nameof(PortalAuthController.CheckInvitation),
            nameof(PortalAuthController.AcceptInvitation));
    }

    [Theory]
    [InlineData(typeof(PortalAccessAdminController))]
    [InlineData(typeof(PortalClientSettingsController))]
    [InlineData(typeof(PortalAccountsAdminController))]
    public void Interne_Verwaltung_liegt_nicht_unter_dem_Portalpfad(Type controller)
    {
        var route = controller.GetCustomAttribute<RouteAttribute>()!.Template;

        route.Should().StartWith("api/v1/warehouse/wms/portal");
        PortalApiRegistration.IsPortalPath(new PathString("/" + route)).Should().BeFalse();
        controller.GetCustomAttributes<AuthorizeAttribute>().Should().NotContain(attribute => attribute.AuthenticationSchemes == PortalAuthentication.SchemeName);
    }
}
