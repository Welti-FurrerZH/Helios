using FluentAssertions;
using FluentResults;
using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.SystemAdmin.Tests.Application;

public sealed class ChangeOwnPasswordHandlerTests
{
    private const string NewPassword = "Herbst-2026-Basel";
    private const string WrongPassword = "Winter-2025-Chur";

    private static readonly string OldHash = FakePasswordHasher.Current(IdentityWorld.Password);

    private readonly IdentityWorld _world = new();

    private ChangeOwnPasswordHandler Handler() =>
        new(_world.Store, _world.Hasher, _world.SessionContext, _world.Clock, _world.Options);

    private static void ShouldBeInvalid(Result result, string propertyName)
    {
        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>()
            .Which.PropertyName.Should().Be(propertyName);
    }

    // ---- Abgelehnte Änderung ---------------------------------------------

    [Fact]
    public async Task ChangeOwnPassword_ohne_Sitzung_wird_abgelehnt()
    {
        var result = await Handler().Handle(new ChangeOwnPassword(IdentityWorld.Password, NewPassword), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        _world.User.PasswordHash.Should().Be(OldHash);
        _world.Store.Calls.Should().Be(0);
    }

    [Fact]
    public async Task ChangeOwnPassword_mit_falschem_bisherigem_Passwort_zaehlt_als_Fehlversuch_und_wird_gespeichert()
    {
        await _world.EnterSessionAsync();

        var result = await Handler().Handle(new ChangeOwnPassword(WrongPassword, NewPassword), default);

        ShouldBeInvalid(result, nameof(ChangeOwnPassword.CurrentPassword));
        _world.User.FailedSignInCount.Should().Be(1);
        _world.Store.SaveCount.Should().Be(1, "der Fehlversuch muss gezählt sein, obwohl der Befehl scheitert");
        _world.User.PasswordHash.Should().Be(OldHash);
    }

    [Fact]
    public async Task ChangeOwnPassword_sperrt_nach_zu_vielen_falschen_bisherigen_Passwoertern()
    {
        await _world.EnterSessionAsync();
        for (var attempt = 1; attempt <= _world.Options.MaxFailedSignIns; attempt++)
        {
            ShouldBeInvalid(
                await Handler().Handle(new ChangeOwnPassword(WrongPassword, NewPassword), default),
                nameof(ChangeOwnPassword.CurrentPassword));
        }

        var result = await Handler().Handle(new ChangeOwnPassword(IdentityWorld.Password, NewPassword), default);

        _world.User.IsLockedOut(_world.Clock.UtcNow).Should().BeTrue();
        // Die Sitzung bleibt gültig; gemeldet wird die Sperre, nicht «nicht angemeldet».
        ShouldBeInvalid(result, nameof(ChangeOwnPassword.CurrentPassword));
        _world.User.PasswordHash.Should().Be(OldHash, "während der Sperre lässt sich das Passwort nicht weiter raten");
    }

    [Fact]
    public async Task ChangeOwnPassword_fuer_inzwischen_gesperrten_Benutzer_wird_abgelehnt()
    {
        await _world.EnterSessionAsync();
        _world.User.Lock();

        var result = await Handler().Handle(new ChangeOwnPassword(IdentityWorld.Password, NewPassword), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        _world.User.PasswordHash.Should().Be(OldHash);
    }

    [Fact]
    public async Task ChangeOwnPassword_lehnt_ein_neues_Passwort_ab_das_dem_bisherigen_gleicht()
    {
        await _world.EnterSessionAsync();

        var result = await Handler().Handle(new ChangeOwnPassword(IdentityWorld.Password, IdentityWorld.Password), default);

        ShouldBeInvalid(result, nameof(ChangeOwnPassword.NewPassword));
        _world.User.FailedSignInCount.Should().Be(0);
        _world.Store.SaveCount.Should().Be(0);
    }

    [Fact]
    public async Task ChangeOwnPassword_lehnt_ein_zu_kurzes_neues_Passwort_ab()
    {
        await _world.EnterSessionAsync();
        var tooShort = new string('k', _world.Options.PasswordMinLength - 1);

        var result = await Handler().Handle(new ChangeOwnPassword(IdentityWorld.Password, tooShort), default);

        ShouldBeInvalid(result, nameof(ChangeOwnPassword.NewPassword));
        _world.User.PasswordHash.Should().Be(OldHash);
    }

    [Fact]
    public async Task ChangeOwnPassword_nimmt_ein_neues_Passwort_mit_genau_der_Mindestlaenge_an()
    {
        await _world.EnterSessionAsync();
        var justLongEnough = new string('k', _world.Options.PasswordMinLength);

        var result = await Handler().Handle(new ChangeOwnPassword(IdentityWorld.Password, justLongEnough), default);

        result.IsSuccess.Should().BeTrue();
        _world.User.PasswordHash.Should().Be(FakePasswordHasher.Current(justLongEnough));
    }

    [Fact]
    public async Task ChangeOwnPassword_lehnt_ein_neues_Passwort_ab_das_den_Benutzernamen_enthaelt()
    {
        await _world.EnterSessionAsync();

        var result = await Handler().Handle(new ChangeOwnPassword(IdentityWorld.Password, "Neu-M.Muster-2026"), default);

        ShouldBeInvalid(result, nameof(ChangeOwnPassword.NewPassword));
        _world.User.PasswordHash.Should().Be(OldHash);
    }

    [Fact]
    public async Task ChangeOwnPassword_laesst_bei_abgelehntem_neuem_Passwort_alle_Sitzungen_offen()
    {
        var (other, _) = _world.OpenSession();
        var (current, _) = await _world.EnterSessionAsync();

        var result = await Handler().Handle(new ChangeOwnPassword(IdentityWorld.Password, "kurz"), default);

        result.IsFailed.Should().BeTrue();
        other.EndedAt.Should().BeNull();
        current.EndedAt.Should().BeNull();
    }

    // ---- Erfolgreiche Änderung -------------------------------------------

    [Fact]
    public async Task ChangeOwnPassword_setzt_den_neuen_Hash_und_hebt_die_Pflicht_zum_Wechsel_auf()
    {
        _world.User.SetPassword(OldHash, mustChange: true, IdentityWorld.Start);
        await _world.EnterSessionAsync();
        _world.Clock.Advance(TimeSpan.FromMinutes(3));

        var result = await Handler().Handle(new ChangeOwnPassword(IdentityWorld.Password, NewPassword), default);

        result.IsSuccess.Should().BeTrue();
        _world.User.PasswordHash.Should().Be(FakePasswordHasher.Current(NewPassword));
        _world.User.MustChangePassword.Should().BeFalse();
        _world.User.PasswordChangedAt.Should().Be(_world.Clock.UtcNow);
    }

    [Fact]
    public async Task ChangeOwnPassword_beendet_die_anderen_offenen_Sitzungen_des_Benutzers_und_behaelt_die_laufende()
    {
        var (otherOpen, _) = _world.OpenSession();
        var (alreadyEnded, _) = _world.OpenSession();
        alreadyEnded.End(IdentityWorld.Start.AddMinutes(1), SessionEndReason.SignedOut);
        var colleague = _world.AddUser("a.kollege");
        _world.AddMembership(colleague, _world.Company, _world.Role);
        var (foreign, _) = _world.OpenSession(colleague);
        var (current, _) = await _world.EnterSessionAsync();
        _world.Clock.Advance(TimeSpan.FromMinutes(3));

        var result = await Handler().Handle(new ChangeOwnPassword(IdentityWorld.Password, NewPassword), default);

        result.IsSuccess.Should().BeTrue();
        otherOpen.EndedAt.Should().Be(_world.Clock.UtcNow);
        otherOpen.EndReason.Should().Be(SessionEndReason.PasswordChanged);
        current.EndedAt.Should().BeNull("die laufende Sitzung bleibt bestehen");
        alreadyEnded.EndReason.Should().Be(SessionEndReason.SignedOut, "eine beendete Sitzung behält ihren Grund");
        foreign.EndedAt.Should().BeNull("Sitzungen anderer Benutzer sind nicht betroffen");
    }

    [Fact]
    public async Task ChangeOwnPassword_beendet_auch_Sitzungen_des_Benutzers_in_anderen_Firmen()
    {
        var secondCompany = _world.AddCompany("Muster Lager AG");
        var secondRole = _world.AddRole(secondCompany, "Lager", (IdentityWorld.UserScreen, AccessRights.Full));
        _world.AddMembership(_world.User, secondCompany, secondRole);
        var (inSecondCompany, _) = _world.OpenSession(company: secondCompany);
        await _world.EnterSessionAsync();

        var result = await Handler().Handle(new ChangeOwnPassword(IdentityWorld.Password, NewPassword), default);

        result.IsSuccess.Should().BeTrue();
        inSecondCompany.EndReason.Should().Be(SessionEndReason.PasswordChanged, "das Passwort gilt über alle Firmen");
    }

    [Fact]
    public async Task Nach_ChangeOwnPassword_gilt_bei_der_Anmeldung_nur_noch_das_neue_Passwort()
    {
        await _world.EnterSessionAsync();
        await Handler().Handle(new ChangeOwnPassword(IdentityWorld.Password, NewPassword), default);
        var signIn = _world.CreateSignInHandler();

        var withOld = await signIn.Handle(_world.SignInCommand(), default);
        var withNew = await signIn.Handle(_world.SignInCommand(password: NewPassword), default);

        withOld.IsFailed.Should().BeTrue();
        withNew.IsSuccess.Should().BeTrue();
    }

    // ---- Validierung -----------------------------------------------------

    [Fact]
    public void Validator_verlangt_beide_Passwoerter_und_begrenzt_ihre_Laenge()
    {
        var validator = new ChangeOwnPasswordValidator();
        var tooLong = new string('x', PasswordPolicy.MaxLength + 1);

        validator.Validate(new ChangeOwnPassword("alt", "neu")).IsValid.Should().BeTrue();
        validator.Validate(new ChangeOwnPassword(string.Empty, "neu"))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(ChangeOwnPassword.CurrentPassword));
        validator.Validate(new ChangeOwnPassword("alt", string.Empty))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(ChangeOwnPassword.NewPassword));
        validator.Validate(new ChangeOwnPassword(tooLong, "neu"))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(ChangeOwnPassword.CurrentPassword));
        validator.Validate(new ChangeOwnPassword("alt", tooLong))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(ChangeOwnPassword.NewPassword));
    }
}
