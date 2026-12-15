using FluentAssertions;
using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Tests.Application;

namespace Helios.Modules.SystemAdmin.Tests.Devices;

/// <summary>Sitzungen am Handgerät bei jeder Anfrage (WR-S05, WR-S06, A-013).</summary>
public sealed class DeviceSessionAuthenticatorTests
{
    private readonly DeviceWorld _world = new();

    [Fact]
    public async Task Geraetesitzung_endet_nach_60_Minuten_ohne_Aktivitaet()
    {
        var signedIn = await _world.SignInAsync();
        var authenticator = _world.CreateAuthenticator();

        _world.Clock.Advance(TimeSpan.FromMinutes(59));
        (await authenticator.AuthenticateAsync(signedIn.SessionToken, CancellationToken.None)).Should().NotBeNull();

        _world.Clock.Advance(TimeSpan.FromMinutes(60));
        var principal = await authenticator.AuthenticateAsync(signedIn.SessionToken, CancellationToken.None);

        principal.Should().BeNull();
        var session = _world.SessionOf(signedIn);
        session.EndReason.Should().Be(SessionEndReason.Expired);
    }

    [Fact]
    public async Task Geraetesitzung_endet_spaetestens_nach_12_Stunden()
    {
        var signedIn = await _world.SignInAsync();
        var authenticator = _world.CreateAuthenticator();

        for (var hour = 0; hour < 12; hour++)
        {
            _world.Clock.Advance(TimeSpan.FromMinutes(50));
            await authenticator.AuthenticateAsync(signedIn.SessionToken, CancellationToken.None);
            _world.Clock.Advance(TimeSpan.FromMinutes(10));
        }

        (await authenticator.AuthenticateAsync(signedIn.SessionToken, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task Sitzung_am_Arbeitsplatz_behaelt_ihre_Grenze()
    {
        var (_, token) = _world.Identity.OpenSession();
        _world.Clock.Advance(TimeSpan.FromMinutes(61));

        var principal = await _world.CreateAuthenticator().AuthenticateAsync(token, CancellationToken.None);

        principal.Should().NotBeNull();
        principal!.IsDeviceSession.Should().BeFalse();
        principal.Permissions.Should().Contain("systemadmin.users.view");
    }

    [Fact]
    public async Task Gesperrtes_Geraet_beendet_die_Sitzung_bei_der_naechsten_Anfrage()
    {
        var signedIn = await _world.SignInAsync();
        _world.Device.Block(_world.Clock.UtcNow);

        var principal = await _world.CreateAuthenticator().AuthenticateAsync(signedIn.SessionToken, CancellationToken.None);

        principal.Should().BeNull();
        _world.SessionOf(signedIn).EndReason.Should().Be(SessionEndReason.DeviceBlocked);
    }

    [Fact]
    public async Task Geraetesitzung_traegt_nur_die_Rechte_des_Handscanners_und_nie_Administrator()
    {
        _world.Identity.Membership.Change(_world.Identity.Role.Id, isAdministrator: true);
        var signedIn = await _world.SignInAsync();

        var principal = await _world.CreateAuthenticator().AuthenticateAsync(signedIn.SessionToken, CancellationToken.None);

        principal.Should().NotBeNull();
        principal!.IsDeviceSession.Should().BeTrue();
        principal.DeviceId.Should().Be(_world.Device.Id);
        principal.DeviceName.Should().Be(_world.Device.Name);
        principal.IsAdministrator.Should().BeFalse();
        principal.Permissions.Should().BeEquivalentTo("finance.currencies.view", "finance.currencies.edit", "finance.currencies.delete");
        principal.Permissions.Should().NotContain("system.administrator").And.NotContain("systemadmin.users.view");
        principal.ScreenAccess.Keys.Should().BeEquivalentTo(IdentityWorld.CurrencyScreen);
    }

    [Fact]
    public async Task Am_Arbeitsplatz_bleibt_das_Kennzeichen_Administrator()
    {
        _world.Identity.Membership.Change(_world.Identity.Role.Id, isAdministrator: true);
        var (_, token) = _world.Identity.OpenSession();

        var principal = await _world.CreateAuthenticator().AuthenticateAsync(token, CancellationToken.None);

        principal!.IsAdministrator.Should().BeTrue();
        principal.Permissions.Should().Contain("system.administrator");
    }

    [Fact]
    public async Task Geloeschte_PIN_beendet_die_Geraetesitzung()
    {
        var signedIn = await _world.SignInAsync();
        _world.User.ClearDevicePin();

        var principal = await _world.CreateAuthenticator().AuthenticateAsync(signedIn.SessionToken, CancellationToken.None);

        principal.Should().BeNull();
        _world.SessionOf(signedIn).EndReason.Should().Be(SessionEndReason.AccessRevoked);
    }

    [Fact]
    public async Task Gesperrter_Benutzer_beendet_die_Geraetesitzung()
    {
        var signedIn = await _world.SignInAsync();
        _world.User.Lock();

        (await _world.CreateAuthenticator().AuthenticateAsync(signedIn.SessionToken, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task Ohne_Datenzugriff_der_Geraete_gilt_eine_Geraetesitzung_als_beendet()
    {
        var signedIn = await _world.SignInAsync();
        var withoutDevices = new SessionAuthenticator(_world.Store, _world.Clock, _world.Options);

        (await withoutDevices.AuthenticateAsync(signedIn.SessionToken, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task Start_PIN_Sitzung_hat_keine_Rechte_und_keinen_Passwortwechsel()
    {
        _world.GivePin(_world.User, DeviceWorld.PersonnelNumber, mustChange: true);
        var signedIn = await _world.SignInAsync();

        var principal = await _world.CreateAuthenticator().AuthenticateAsync(signedIn.SessionToken, CancellationToken.None);

        principal!.MustChangeDevicePin.Should().BeTrue();
        principal.MustChangePassword.Should().BeFalse("am Gerät gilt die PIN, nicht das Passwort");
        principal.Permissions.Should().BeEmpty();
        principal.ScreenAccess.Should().BeEmpty();
        SessionInfoDto.From(principal, _world.Options).MustChangeDevicePin.Should().BeTrue();
    }

    [Fact]
    public void Bereiche_am_Geraet_sind_ohne_Einstellung_Handscanner_und_Tracking()
    {
        var options = new AuthOptions();

        // Teil 5 (WR-T70) erfasst das Tracking am Gerät mit warehouse.wms.tracking.edit.
        options.DevicePermissionPrefixesOrDefault().Should().Equal("warehouse.wms.scanner.", "warehouse.wms.tracking.");
        options.DeviceSessionIdleTimeout.Should().Be(TimeSpan.FromMinutes(60));
        options.DeviceSessionAbsoluteLifetime.Should().Be(TimeSpan.FromHours(12));

        options.DevicePermissionPrefixes = [];
        options.DevicePermissionPrefixesOrDefault().Should().Equal("warehouse.wms.scanner.", "warehouse.wms.tracking.");
    }

    [Fact]
    public void Eingestellte_Bereiche_ersetzen_die_Vorgabe_und_enden_mit_einem_Punkt()
    {
        var options = new AuthOptions { DevicePermissionPrefixes = [" warehouse.wms.scanner ", "", "warehouse.wms.scanner."] };

        options.DevicePermissionPrefixesOrDefault().Should().Equal(new[] { "warehouse.wms.scanner." }, "ohne Punkt träfe der Bereich auch warehouse.wms.scannersetup.");
    }

    [Fact]
    public async Task Geraetesitzung_traegt_die_Rechte_aller_eingestellten_Bereiche()
    {
        // Wie Handscanner und Tracking: zwei Bereiche, hier Currency und User der Testwelt.
        _world.Options.DevicePermissionPrefixes = [DeviceWorld.ScannerArea, "systemadmin.users."];
        _world.Identity.Membership.Change(_world.Identity.Role.Id, isAdministrator: true);
        var signedIn = await _world.SignInAsync();

        var principal = await _world.CreateAuthenticator().AuthenticateAsync(signedIn.SessionToken, CancellationToken.None);

        principal.Should().NotBeNull();
        principal!.Permissions.Should().BeEquivalentTo(
            "finance.currencies.view", "finance.currencies.edit", "finance.currencies.delete", "systemadmin.users.view");
        principal.Permissions.Should().NotContain("system.administrator");
        principal.ScreenAccess.Keys.Should().BeEquivalentTo(IdentityWorld.CurrencyScreen, IdentityWorld.UserScreen);
    }

    [Fact]
    public async Task Bereich_trifft_nur_ganze_Teile_des_Schluessels()
    {
        // «finance.currenc» wird zu «finance.currenc.» und trifft «finance.currencies.edit» nicht
        // (wie «warehouse.wms.scanner» nicht «warehouse.wms.scannersetup.edit»).
        _world.Options.DevicePermissionPrefixes = ["finance.currenc"];
        var signedIn = await _world.SignInAsync();

        var principal = await _world.CreateAuthenticator().AuthenticateAsync(signedIn.SessionToken, CancellationToken.None);

        principal!.Permissions.Should().BeEquivalentTo(new[] { "finance.currencies.view" }, "das Anmelderecht trägt die Sitzung immer");
        principal.ScreenAccess.Should().BeEmpty();
    }

    [Fact]
    public void Einstellungen_der_Handgeraete_werden_beim_Start_geprueft()
    {
        new AuthOptions().HasValidDeviceSettings().Should().BeTrue();
        new AuthOptions { DevicePermissionPrefixes = ["warehouse.wms.scanner"] }.HasValidDeviceSettings().Should().BeTrue();

        new AuthOptions { DeviceSessionIdleMinutes = 0 }.HasValidDeviceSettings().Should().BeFalse("sonst liefe jede Gerätesitzung sofort ab");
        new AuthOptions { DeviceSessionAbsoluteHours = 0 }.HasValidDeviceSettings().Should().BeFalse();
        new AuthOptions { DevicePinLength = 5 }.HasValidDeviceSettings().Should().BeFalse();
        new AuthOptions { DevicePinLength = 13 }.HasValidDeviceSettings().Should().BeFalse();
        new AuthOptions { StartPinValidDays = 0 }.HasValidDeviceSettings().Should().BeFalse();
        new AuthOptions { EnrollmentCodeMinutes = 0 }.HasValidDeviceSettings().Should().BeFalse();
        new AuthOptions { DeviceSignInPermission = " " }.HasValidDeviceSettings().Should().BeFalse();
        new AuthOptions { DevicePermissionPrefixes = ["warehouse.wms.scanner.", " "] }.HasValidDeviceSettings().Should().BeFalse();
        new AuthOptions { DevicePermissionPrefixes = ["."] }.HasValidDeviceSettings().Should().BeFalse();
    }
}
