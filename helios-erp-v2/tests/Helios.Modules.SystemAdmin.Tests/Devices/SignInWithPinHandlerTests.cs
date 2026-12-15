using FluentAssertions;
using Helios.Modules.SystemAdmin.Application.Identity.Devices;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Tests.Application;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Security;

namespace Helios.Modules.SystemAdmin.Tests.Devices;

/// <summary>Anmeldung am Handgerät mit Personal-Nr. und PIN (WR-S01 bis WR-S06, C-095).</summary>
public sealed class SignInWithPinHandlerTests
{
    private readonly DeviceWorld _world = new();

    [Fact]
    public async Task Richtige_Personal_Nr_und_PIN_am_eingerichteten_Geraet_oeffnen_eine_Geraetesitzung()
    {
        var result = await _world.CreateSignInHandler().Handle(_world.SignInCommand(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        SessionTokens.HasValidFormat(result.Value.SessionToken).Should().BeTrue();
        result.Value.RefreshedDeviceSecret.Should().Be(_world.DeviceSecret, "das Geheimnis bleibt; das Cookie wird nur verlängert");

        var info = result.Value.Session;
        info.IsDeviceSession.Should().BeTrue();
        info.DeviceName.Should().Be("Scanner Lager 1");
        info.UserName.Should().Be(IdentityWorld.UserName);
        info.MustChangeDevicePin.Should().BeFalse();
        info.MustChangePassword.Should().BeFalse();
        info.IsAdministrator.Should().BeFalse();
        info.Permissions.Should().OnlyContain(permission => permission.StartsWith("finance.currencies.", StringComparison.Ordinal));
        info.ExpiresAt.Should().Be(_world.Clock.UtcNow.AddMinutes(60), "die Gerätesitzung endet nach 60 Minuten ohne Aktivität");

        var session = _world.SessionOf(result.Value);
        session.DeviceId.Should().Be(_world.Device.Id);
        session.TenantId.Should().Be(_world.Company.Id.Value);
        session.ExpiresAt.Should().Be(_world.Clock.UtcNow.AddHours(12));
        _world.Device.LastUserId.Should().Be(_world.User.Id);
        _world.Device.LastSeenAt.Should().Be(_world.Clock.UtcNow);
        _world.User.LastSignInAt.Should().Be(_world.Clock.UtcNow);
        _world.Store.SaveCount.Should().Be(1);
    }

    [Fact]
    public async Task Falsche_PIN_liefert_die_eine_Meldung_und_zaehlt_einen_Fehlversuch()
    {
        var result = await _world.CreateSignInHandler().Handle(_world.SignInCommand(pin: "502817"), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>()
            .Which.Message.Should().Be("Personal-Nr. oder PIN falsch.");
        _world.User.FailedSignInCount.Should().Be(1);
        _world.Store.Sessions.Should().BeEmpty();
    }

    [Fact]
    public async Task Fehlversuche_mit_PIN_sperren_auch_die_Anmeldung_mit_Passwort()
    {
        var handler = _world.CreateSignInHandler();
        for (var attempt = 0; attempt < _world.Options.MaxFailedSignIns; attempt++)
        {
            await handler.Handle(_world.SignInCommand(pin: "502817"), CancellationToken.None);
        }

        _world.User.IsLockedOut(_world.Clock.UtcNow).Should().BeTrue();

        var withPin = await handler.Handle(_world.SignInCommand(), CancellationToken.None);
        var withPassword = await _world.Identity.CreateSignInHandler().Handle(_world.Identity.SignInCommand(), CancellationToken.None);

        withPin.IsFailed.Should().BeTrue("auch die richtige PIN hilft während der Sperre nicht");
        withPassword.IsFailed.Should().BeTrue("die Fehlversuche zählen für Passwort und PIN zusammen (WR-S03)");

        _world.Clock.Advance(_world.Options.LockoutDuration);
        (await handler.Handle(_world.SignInCommand(), CancellationToken.None)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Fehlversuche_mit_Passwort_sperren_auch_die_Anmeldung_mit_PIN()
    {
        var passwordHandler = _world.Identity.CreateSignInHandler();
        for (var attempt = 0; attempt < _world.Options.MaxFailedSignIns; attempt++)
        {
            await passwordHandler.Handle(_world.Identity.SignInCommand(password: "falsch-falsch-falsch"), CancellationToken.None);
        }

        var result = await _world.CreateSignInHandler().Handle(_world.SignInCommand(), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors[0].Message.Should().Be(DeviceSignInMessages.SignInFailed);
    }

    [Fact]
    public async Task Ohne_Geraete_Cookie_wird_keine_PIN_geprueft()
    {
        var command = _world.SignInCommand() with { DeviceSecret = null };

        var result = await _world.CreateSignInHandler().Handle(command, CancellationToken.None);

        ShouldBeDeviceNotRegistered(result);
        _world.Hasher.VerifyCount.Should().Be(0);
        _world.Hasher.VerifyAgainstNothingCount.Should().Be(1, "die Antwortzeit verrät nichts");
        _world.User.FailedSignInCount.Should().Be(0);
    }

    [Fact]
    public async Task Unbekanntes_Geraete_Geheimnis_wird_wie_ein_fehlendes_behandelt()
    {
        var command = _world.SignInCommand() with { DeviceSecret = SessionTokens.Create().Token };

        var result = await _world.CreateSignInHandler().Handle(command, CancellationToken.None);

        ShouldBeDeviceNotRegistered(result);
    }

    [Fact]
    public async Task Gesperrtes_Geraet_meldet_sich_nicht_an()
    {
        _world.Device.Block(_world.Clock.UtcNow);

        var result = await _world.CreateSignInHandler().Handle(_world.SignInCommand(), CancellationToken.None);

        ShouldBeDeviceNotRegistered(result);
        _world.Store.Sessions.Should().BeEmpty();
    }

    [Fact]
    public async Task Doppelt_vergebene_Personal_Nr_in_der_Firma_laesst_niemanden_an()
    {
        var other = _world.Identity.AddUser("l.lager", firstName: "Lena", lastName: "Lager");
        _world.Identity.AddMembership(other, _world.Company, _world.Identity.Role);
        _world.GivePin(other, DeviceWorld.PersonnelNumber, pin: "502817");

        var result = await _world.CreateSignInHandler().Handle(_world.SignInCommand(), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors[0].Message.Should().Be(DeviceSignInMessages.SignInFailed);
        _world.Hasher.VerifyAgainstNothingCount.Should().Be(1);
        _world.User.FailedSignInCount.Should().Be(0);
    }

    [Fact]
    public async Task Gesperrtes_Altkonto_mit_derselben_Personal_Nr_sperrt_den_aktiven_Benutzer_nicht()
    {
        // WR-S01: genau ein nicht gelöschter, nicht gesperrter Benutzer. Übernommene Altkonten
        // können dieselbe Nummer tragen.
        var old = _world.Identity.AddUser("m.muster.alt", firstName: "Max", lastName: "Muster");
        _world.Identity.AddMembership(old, _world.Company, _world.Identity.Role);
        _world.GivePin(old, DeviceWorld.PersonnelNumber, pin: "502817");
        old.Lock();

        var result = await _world.CreateSignInHandler().Handle(_world.SignInCommand(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Session.UserName.Should().Be(IdentityWorld.UserName);
        old.FailedSignInCount.Should().Be(0);
    }

    [Fact]
    public async Task Nur_gesperrte_Benutzer_mit_der_Personal_Nr_lassen_niemanden_an()
    {
        _world.User.Lock();

        var result = await _world.CreateSignInHandler().Handle(_world.SignInCommand(), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors[0].Message.Should().Be(DeviceSignInMessages.SignInFailed);
        _world.Hasher.VerifyAgainstNothingCount.Should().Be(1, "die Antwortzeit verrät nicht, dass es den Benutzer gibt");
        _world.User.FailedSignInCount.Should().Be(0);
        _world.Store.Sessions.Should().BeEmpty();
    }

    [Fact]
    public async Task Dieselbe_Personal_Nr_in_einer_anderen_Firma_stoert_nicht()
    {
        var otherCompany = _world.Identity.AddCompany("Muster Logistik AG");
        var otherRole = _world.Identity.AddRole(otherCompany, "Lager");
        var other = _world.Identity.AddUser("l.lager", firstName: "Lena", lastName: "Lager");
        _world.Identity.AddMembership(other, otherCompany, otherRole);
        _world.GivePin(other, DeviceWorld.PersonnelNumber, pin: "502817");

        var result = await _world.CreateSignInHandler().Handle(_world.SignInCommand(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Session.UserName.Should().Be(IdentityWorld.UserName);
    }

    [Fact]
    public async Task Geraet_einer_anderen_Firma_kennt_den_Benutzer_nicht()
    {
        var otherCompany = _world.Identity.AddCompany("Muster Logistik AG");
        var (_, secret) = _world.AddEnrolledDevice("Scanner Logistik", otherCompany);

        var result = await _world.CreateSignInHandler().Handle(_world.SignInCommand() with { DeviceSecret = secret }, CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors[0].Message.Should().Be(DeviceSignInMessages.SignInFailed);
    }

    [Fact]
    public async Task Start_PIN_oeffnet_eine_Sitzung_ohne_Rechte_bis_sie_ersetzt_ist()
    {
        _world.GivePin(_world.User, DeviceWorld.PersonnelNumber, mustChange: true);

        var result = await _world.CreateSignInHandler().Handle(_world.SignInCommand(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Session.MustChangeDevicePin.Should().BeTrue();
        result.Value.Session.Permissions.Should().BeEmpty();
    }

    [Fact]
    public async Task Abgelaufene_Start_PIN_oeffnet_nichts()
    {
        _world.GivePin(_world.User, DeviceWorld.PersonnelNumber, mustChange: true);
        _world.Clock.Advance(TimeSpan.FromDays(_world.Options.StartPinValidDays).Add(TimeSpan.FromMinutes(1)));

        var result = await _world.CreateSignInHandler().Handle(_world.SignInCommand(), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors[0].Message.Should().Be(DeviceSignInMessages.SignInFailed);
        _world.User.FailedSignInCount.Should().Be(0, "eine abgelaufene Start-PIN ist kein Rateversuch");
    }

    [Fact]
    public async Task Ohne_Recht_des_Handscanners_keine_Anmeldung_am_Geraet()
    {
        // Voreinstellung: das Recht des Handscanners, das die Rolle der Testwelt nicht hat.
        _world.Options.DeviceSignInPermission = "warehouse.wms.scanner.view";

        var result = await _world.CreateSignInHandler().Handle(_world.SignInCommand(), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors[0].Message.Should().Be(DeviceSignInMessages.SignInFailed);
        _world.Store.Sessions.Should().BeEmpty();
    }

    [Fact]
    public async Task Gesperrter_Benutzer_und_Benutzer_ohne_PIN_kommen_nicht_an()
    {
        _world.User.Lock();
        var locked = await _world.CreateSignInHandler().Handle(_world.SignInCommand(), CancellationToken.None);

        _world.User.Unlock();
        _world.User.ClearDevicePin();
        var withoutPin = await _world.CreateSignInHandler().Handle(_world.SignInCommand(), CancellationToken.None);

        locked.IsFailed.Should().BeTrue();
        withoutPin.IsFailed.Should().BeTrue();
        withoutPin.Errors[0].Message.Should().Be(DeviceSignInMessages.SignInFailed);
    }

    [Fact]
    public async Task Benutzer_ohne_Passwort_meldet_sich_mit_PIN_an()
    {
        var scanner = _world.Identity.AddUser("s.scanner", password: null, "Sam", "Scanner");
        _world.Identity.AddMembership(scanner, _world.Company, _world.Identity.Role);
        _world.GivePin(scanner, 815);

        var result = await _world.CreateSignInHandler().Handle(_world.SignInCommand(personnelNumber: 815), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        scanner.FailedSignInCount.Should().Be(0);
    }

    [Fact]
    public async Task Veralteter_PIN_Hash_wird_ersetzt()
    {
        _world.User.SetDevicePin(FakePasswordHasher.Legacy(DeviceWorld.Pin), mustChange: false, _world.Clock.UtcNow);

        var result = await _world.CreateSignInHandler().Handle(_world.SignInCommand(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _world.User.DevicePinHash.Should().Be(FakePasswordHasher.Current(DeviceWorld.Pin));
    }

    private static void ShouldBeDeviceNotRegistered(FluentResults.Result<DeviceSignInResult> result)
    {
        result.IsFailed.Should().BeTrue();
        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>().Subject;
        error.Message.Should().Be(DeviceSignInMessages.DeviceNotRegistered);
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(DeviceSignInMessages.DeviceNotRegisteredRule);
    }
}
