using FluentAssertions;
using Helios.Modules.SystemAdmin.Application;
using Helios.Modules.SystemAdmin.Application.Identity.Devices;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Tests.Application;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.SystemAdmin.Tests.Devices;

/// <summary>PIN setzen, löschen und ändern (WR-S02, WR-S05, A-017).</summary>
public sealed class DevicePinCommandTests
{
    private const string NewPin = "502817";

    private readonly DeviceWorld _world = new();

    private DeviceAdminUser Administrator => _world.Admin(SystemAdminPermissions.Users.View, SystemAdminPermissions.Users.Edit, SystemAdminPermissions.Administrator);

    private SetStartDevicePinHandler SetHandler(DeviceAdminUser? actor = null) =>
        new(_world.Store, _world.Devices, _world.Hasher, actor ?? Administrator, _world.Clock, _world.Options);

    private ChangeDevicePinHandler ChangeHandler() =>
        new(_world.Store, _world.Devices, _world.Hasher, _world.Identity.SessionContext, _world.Clock, _world.Options);

    [Fact]
    public async Task Administrator_setzt_eine_Start_PIN_und_beendet_die_Sitzungen_am_Geraet()
    {
        var onDevice = await _world.SignInAsync();
        var (desktop, _) = _world.Identity.OpenSession();

        var result = await SetHandler().Handle(new SetStartDevicePin(_world.User.Id.Value, NewPin), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _world.User.DevicePinHash.Should().Be(FakePasswordHasher.Current(NewPin));
        _world.User.DevicePinMustChange.Should().BeTrue();
        _world.User.DevicePinSetAt.Should().Be(_world.Clock.UtcNow);
        _world.SessionOf(onDevice).EndReason.Should().Be(SessionEndReason.PinChanged);
        desktop.EndedAt.Should().BeNull("die PIN betrifft nur die Geräte");
    }

    [Fact]
    public async Task Start_PIN_verlangt_Administrator_und_nie_fuer_das_eigene_Konto()
    {
        var withoutAdministrator = _world.Admin(SystemAdminPermissions.Users.Edit);
        var self = new DeviceAdminUser(_world.Company.Id, _world.User.Id, SystemAdminPermissions.Users.Edit, SystemAdminPermissions.Administrator);

        var notAdmin = await SetHandler(withoutAdministrator).Handle(new SetStartDevicePin(_world.User.Id.Value, NewPin), CancellationToken.None);
        var own = await SetHandler(self).Handle(new SetStartDevicePin(_world.User.Id.Value, NewPin), CancellationToken.None);

        notAdmin.Errors[0].Should().BeOfType<ForbiddenError>();
        own.Errors[0].Should().BeOfType<ForbiddenError>();
        _world.User.DevicePinHash.Should().Be(FakePasswordHasher.Current(DeviceWorld.Pin));
    }

    [Fact]
    public async Task Start_PIN_nur_fuer_Benutzer_die_allein_der_eigenen_Firma_angehoeren()
    {
        var stranger = _world.Identity.AddUser("f.fremd");
        var shared = _world.Identity.AddUser("g.geteilt");
        _world.Identity.AddMembership(shared, _world.Company, _world.Identity.Role);
        var other = _world.Identity.AddCompany("Muster Logistik AG");
        _world.Identity.AddMembership(shared, other, _world.Identity.AddRole(other, "Lager"));
        _world.GivePin(shared, 900, mustChange: false);

        var unknown = await SetHandler().Handle(new SetStartDevicePin(stranger.Id.Value, NewPin), CancellationToken.None);
        var twoCompanies = await SetHandler().Handle(new SetStartDevicePin(shared.Id.Value, NewPin), CancellationToken.None);

        unknown.Errors[0].Should().BeOfType<NotFoundError>();
        twoCompanies.Errors[0].Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Ohne_oder_mit_doppelter_Personal_Nr_wird_keine_PIN_gesetzt()
    {
        var withoutNumber = _world.Identity.AddUser("o.ohne");
        _world.Identity.AddMembership(withoutNumber, _world.Company, _world.Identity.Role);
        var twin = _world.Identity.AddUser("z.zwilling");
        _world.Identity.AddMembership(twin, _world.Company, _world.Identity.Role);
        twin.ChangeEmployment(DeviceWorld.PersonnelNumber, null, null, null);

        var none = await SetHandler().Handle(new SetStartDevicePin(withoutNumber.Id.Value, NewPin), CancellationToken.None);
        var duplicate = await SetHandler().Handle(new SetStartDevicePin(twin.Id.Value, NewPin), CancellationToken.None);

        none.Errors[0].Should().BeOfType<ValidationError>().Which.Message.Should().Contain("Mitarbeiter-Nummer");
        duplicate.Errors[0].Should().BeOfType<ValidationError>().Which.Message.Should().Contain("m.muster");
        twin.HasDevicePin.Should().BeFalse();
    }

    [Fact]
    public async Task Gesperrtes_Konto_mit_derselben_Personal_Nr_hindert_die_Start_PIN_nicht()
    {
        // WR-S01: gesperrte Benutzer zählen bei der Anmeldung nicht mit, also auch hier nicht.
        var successor = _world.Identity.AddUser("n.nachfolger");
        _world.Identity.AddMembership(successor, _world.Company, _world.Identity.Role);
        successor.ChangeEmployment(DeviceWorld.PersonnelNumber, null, null, null);
        _world.User.Lock();

        var result = await SetHandler().Handle(new SetStartDevicePin(successor.Id.Value, NewPin), CancellationToken.None);
        var signIn = await _world.CreateSignInHandler().Handle(_world.SignInCommand(pin: NewPin), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        successor.DevicePinMustChange.Should().BeTrue();
        signIn.IsSuccess.Should().BeTrue("der aktive Benutzer ist der einzige mit dieser Nummer");
        signIn.Value.Session.UserName.Should().Be("n.nachfolger");
        signIn.Value.Session.MustChangeDevicePin.Should().BeTrue();
    }

    [Theory]
    [InlineData("123456")]
    [InlineData("004711")]
    [InlineData("99999")]
    public async Task Schwache_Start_PIN_wird_abgelehnt_ohne_sie_zu_nennen(string pin)
    {
        var result = await SetHandler().Handle(new SetStartDevicePin(_world.User.Id.Value, pin), CancellationToken.None);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>().Subject;
        error.PropertyName.Should().Be(nameof(SetStartDevicePin.NewPin));
        error.Message.Should().NotContain(pin);
        error.AttemptedValue.Should().BeNull();
    }

    [Fact]
    public async Task PIN_loeschen_beendet_die_Sitzungen_am_Geraet()
    {
        var onDevice = await _world.SignInAsync();

        var result = await new ClearDevicePinHandler(_world.Store, _world.Devices, Administrator, _world.Clock)
            .Handle(new ClearDevicePin(_world.User.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _world.User.HasDevicePin.Should().BeFalse();
        _world.SessionOf(onDevice).EndReason.Should().Be(SessionEndReason.PinChanged);
    }

    [Fact]
    public async Task Stand_der_PIN_zeigt_Start_PIN_und_Ablauf_nie_die_PIN()
    {
        _world.GivePin(_world.User, DeviceWorld.PersonnelNumber, mustChange: true);
        var handler = new GetDevicePinStatusHandler(_world.Store, Administrator, _world.Clock, _world.Options);

        var fresh = await handler.Handle(new GetDevicePinStatus(_world.User.Id.Value), CancellationToken.None);
        _world.Clock.Advance(TimeSpan.FromDays(8));
        var expired = await handler.Handle(new GetDevicePinStatus(_world.User.Id.Value), CancellationToken.None);

        fresh.Value.Should().Be(new DevicePinStatusDto(true, true, IdentityWorld.Start, false, DeviceWorld.PersonnelNumber));
        expired.Value.IsStartPinExpired.Should().BeTrue();
    }

    [Fact]
    public async Task Eigene_PIN_aendern_beendet_die_anderen_Geraetesitzungen()
    {
        var first = await _world.SignInAsync();
        var second = await _world.SignInAsync();
        _world.Identity.SessionContext.Set((await _world.CreateAuthenticator().AuthenticateAsync(second.SessionToken, CancellationToken.None))!);

        var result = await ChangeHandler().Handle(new ChangeDevicePin(DeviceWorld.Pin, NewPin), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _world.User.DevicePinHash.Should().Be(FakePasswordHasher.Current(NewPin));
        _world.User.DevicePinMustChange.Should().BeFalse();
        _world.SessionOf(first).EndReason.Should().Be(SessionEndReason.PinChanged);
        _world.SessionOf(second).EndedAt.Should().BeNull("die laufende Sitzung bleibt");
    }

    [Fact]
    public async Task Start_PIN_ersetzen_gibt_der_Sitzung_ihre_Rechte()
    {
        _world.GivePin(_world.User, DeviceWorld.PersonnelNumber, mustChange: true);
        var signedIn = await _world.SignInAsync();
        _world.Identity.SessionContext.Set((await _world.CreateAuthenticator().AuthenticateAsync(signedIn.SessionToken, CancellationToken.None))!);

        await ChangeHandler().Handle(new ChangeDevicePin(DeviceWorld.Pin, NewPin), CancellationToken.None);
        var principal = await _world.CreateAuthenticator().AuthenticateAsync(signedIn.SessionToken, CancellationToken.None);

        principal!.MustChangeDevicePin.Should().BeFalse();
        principal.Permissions.Should().Contain(DeviceWorld.ScannerPermission);
    }

    [Fact]
    public async Task Falsche_bisherige_PIN_zaehlt_als_Fehlversuch()
    {
        var signedIn = await _world.SignInAsync();
        _world.Identity.SessionContext.Set((await _world.CreateAuthenticator().AuthenticateAsync(signedIn.SessionToken, CancellationToken.None))!);

        var result = await ChangeHandler().Handle(new ChangeDevicePin("777123", NewPin), CancellationToken.None);

        result.Errors[0].Should().BeOfType<ValidationError>().Which.PropertyName.Should().Be(nameof(ChangeDevicePin.CurrentPin));
        _world.User.FailedSignInCount.Should().Be(1);
        _world.User.DevicePinHash.Should().Be(FakePasswordHasher.Current(DeviceWorld.Pin));
    }

    [Theory]
    [InlineData(DeviceWorld.Pin, "Die neue PIN muss sich von der bisherigen unterscheiden.")]
    [InlineData("111111", "Die PIN darf nicht aus lauter gleichen Ziffern bestehen.")]
    public async Task Neue_PIN_muss_den_Regeln_genuegen(string newPin, string message)
    {
        var signedIn = await _world.SignInAsync();
        _world.Identity.SessionContext.Set((await _world.CreateAuthenticator().AuthenticateAsync(signedIn.SessionToken, CancellationToken.None))!);

        var result = await ChangeHandler().Handle(new ChangeDevicePin(DeviceWorld.Pin, newPin), CancellationToken.None);

        result.Errors[0].Should().BeOfType<ValidationError>().Which.Message.Should().Be(message);
    }

    [Fact]
    public void Prueffolgen_halten_die_PIN_nicht_in_den_Fehlerangaben_fest()
    {
        var failures = new SetStartDevicePinValidator().Validate(new SetStartDevicePin(Guid.NewGuid(), new string('9', 200))).Errors;
        var signIn = new SignInWithPinValidator().Validate(new SignInWithPin(4711, new string('9', 200), null, null, null)).Errors;

        failures.Should().BeEmpty("Länge und Form prüft der Befehl, ohne den Wert festzuhalten");
        signIn.Should().BeEmpty();
    }
}
