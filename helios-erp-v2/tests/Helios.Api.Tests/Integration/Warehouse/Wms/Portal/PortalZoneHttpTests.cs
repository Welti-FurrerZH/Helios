using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Helios.Modules.Warehouse.Api.Wms.Portal.Accounts;
using Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using NSubstitute;
using static Helios.Api.Tests.Integration.Warehouse.Wms.Portal.PortalHttpSamples;

namespace Helios.Api.Tests.Integration.Warehouse.Wms.Portal;

/// <summary>
/// Portal-Zone und Portal-Systembenutzer über HTTP (Abgleich T4; Entwurf «Kundenportal» 6.6 V-P2 und V-P4, WR-P59): Eine
/// Portalanfrage sieht in einem anderen Modul den Mandanten des Kontos und den Benutzer <c>portal:&lt;Nr.&gt;</c> mit den
/// Rechten aus <c>ModulePermissions</c>; über den Portal-Host ist nur <c>/api/portal/**</c> und <c>/portal/**</c> erreichbar.
/// </summary>
public sealed class PortalZoneHttpTests
{
    private const string InternalRoute = "api/v1/warehouse/wms/portal/notifications?clientId=0190c000-0000-7000-8000-0000000000c1";

    [Fact]
    public async Task Eine_Portalanfrage_sieht_den_Mandanten_des_Kontos_und_die_Laenderliste()
    {
        await using var host = await PortalHttpHost.StartAsync(settings =>
            settings.ModulePermissions = [" warehouse.wms.orders.view ", string.Empty, "project.dossiers.view"]);
        host.SignIn(PortalFunctions.AddressesRead);

        var response = await host.Client().GetAsync("api/portal/v1/countries");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var countries = await response.Content.ReadFromJsonAsync<List<PortalCountryDto>>(Json);
        countries.Should().Equal(
            new PortalCountryDto(PortalHttpHost.GermanyId, "DE", "Deutschland"),
            new PortalCountryDto(PortalHttpHost.SwitzerlandId, "CH", "Schweiz"));

        // Gesehen in der Länderabfrage des Moduls Adresse (über den Adapter P-WP3), nicht im Portal selbst.
        host.Observed.Calls.Should().Be(1);
        host.Observed.IsAuthenticated.Should().BeTrue();
        host.Observed.TenantId.Should().Be(PortalHttpHost.TenantId);
        host.Observed.UserName.Should().Be("portal:" + PortalHttpHost.ClientNumber);
        host.Observed.UserId.Should().Be(Guid.Empty, "das Portalkonto ist kein Benutzer der Systemverwaltung");
        host.Observed.Permissions.Should().BeEquivalentTo("warehouse.wms.orders.view", "project.dossiers.view");
        host.Observed.IsAdministrator.Should().BeFalse();
        await host.Sessions.Received(1).AuthenticateAsync(PortalHttpHost.SessionToken, true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ohne_Modulrechte_traegt_der_Portalbenutzer_keine_Rechte_und_bleibt_angemeldet()
    {
        await using var host = await PortalHttpHost.StartAsync(settings => settings.ModulePermissions = []);
        host.SignIn();

        var response = await host.Client().GetAsync("api/portal/v1/countries");

        response.StatusCode.Should().Be(HttpStatusCode.OK, "die Länderliste verlangt nur die Portal-Sitzung");
        host.Observed.IsAuthenticated.Should().BeTrue();
        host.Observed.Permissions.Should().BeEmpty();
        host.Observed.TenantId.Should().Be(PortalHttpHost.TenantId);
    }

    [Fact]
    public async Task Ohne_Portalsitzung_antwortet_die_Laenderliste_401_und_kein_Modul_wird_gefragt()
    {
        await using var host = await PortalHttpHost.StartAsync();

        var response = await host.Client().GetAsync("api/portal/v1/countries");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await response.ProblemCodeAsync()).Should().Be(PortalErrors.Code(PortalResultCodes.SignInFailed));
        host.Observed.Calls.Should().Be(0);
    }

    /// <summary>
    /// Jeder Pfad hat im Host ein Ziel (interner Controller oder Platzhalter, <see cref="PortalHttpHost.OutsidePlaceholderPaths"/>):
    /// Die Gegenprobe über den internen Host erreicht es; das 404 über den Portal-Host kommt also von der Portal-Zone.
    /// </summary>
    [Theory]
    [InlineData(InternalRoute, HttpStatusCode.Unauthorized)]
    [InlineData("api/v1/warehouse/wms/portal/access?clientId=0190c000-0000-7000-8000-0000000000c1", HttpStatusCode.Unauthorized)]
    [InlineData("api/v1/auth/session", HttpStatusCode.OK)]
    [InlineData("", HttpStatusCode.OK)]
    [InlineData("swagger/index.html", HttpStatusCode.OK)]
    [InlineData("portalx", HttpStatusCode.OK)]
    [InlineData("api/portalx/v1/countries", HttpStatusCode.OK)]
    public async Task Ueber_den_Portal_Host_ist_jeder_Pfad_ausserhalb_des_Portals_404(string path, HttpStatusCode withoutZone)
    {
        await using var host = await PortalHttpHost.StartAsync();
        host.SignIn(PortalFunctions.AddressesRead);

        var response = await host.Client().GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        await host.Sessions.DidNotReceiveWithAnyArgs().AuthenticateAsync(default!, default, default);

        var inside = await host.Client(PortalHttpHost.InternalHost).GetAsync(path);

        inside.StatusCode.Should().Be(withoutZone, "über den internen Host gilt die Zone nicht und der Pfad erreicht sein Ziel");
        if (withoutZone == HttpStatusCode.OK)
        {
            (await inside.Content.ReadAsStringAsync()).Should().Be(PortalHttpHost.PlaceholderText);
        }
    }

    [Fact]
    public async Task Ein_weitergeleiteter_Portal_Host_schraenkt_den_internen_Host_ebenso_ein()
    {
        await using var host = await PortalHttpHost.StartAsync();
        host.SignIn(PortalFunctions.AddressesRead);
        var client = host.Client(PortalHttpHost.InternalHost);

        using var request = new HttpRequestMessage(HttpMethod.Get, InternalRoute);
        request.Headers.TryAddWithoutValidation(PortalApiRegistration.ForwardedHostHeader, "andere.example.test, " + PortalHttpHost.PortalHost);
        var forwarded = await client.SendAsync(request);
        var portalRoute = await client.GetAsync("api/portal/v1/countries");

        forwarded.StatusCode.Should().Be(HttpStatusCode.NotFound);
        portalRoute.StatusCode.Should().Be(HttpStatusCode.OK, "Portalrouten bleiben auch über den internen Host erreichbar");
    }

    [Fact]
    public async Task Ueber_den_internen_Host_erreicht_eine_interne_Route_die_Anmeldung_statt_404()
    {
        await using var host = await PortalHttpHost.StartAsync();

        var response = await host.Client(PortalHttpHost.InternalHost, withCookie: false).GetAsync(InternalRoute);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Interne_Routen_nehmen_das_Portal_Cookie_nie_an()
    {
        // WR-P59: Das Portal-Cookie meldet nur Portalrouten an; die interne Rückfallregel verlangt die interne Sitzung.
        await using var host = await PortalHttpHost.StartAsync();
        host.SignIn(PortalFunctions.AddressesRead, PortalFunctions.OrdersRead);

        var response = await host.Client(PortalHttpHost.InternalHost).GetAsync(InternalRoute);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await host.Sessions.DidNotReceiveWithAnyArgs().AuthenticateAsync(default!, default, default);
        host.Observed.Calls.Should().Be(0);
    }

    [Fact]
    public async Task Die_Abfrage_der_Sitzung_zaehlt_nicht_als_Aktivitaet()
    {
        await using var host = await PortalHttpHost.StartAsync();
        host.SignIn(PortalFunctions.AddressesRead);

        await host.Client().GetAsync(PortalAuthentication.SessionPath.TrimStart('/'));

        await host.Sessions.Received().AuthenticateAsync(PortalHttpHost.SessionToken, false, Arg.Any<CancellationToken>());
        await host.Sessions.DidNotReceive().AuthenticateAsync(PortalHttpHost.SessionToken, true, Arg.Any<CancellationToken>());
    }
}
