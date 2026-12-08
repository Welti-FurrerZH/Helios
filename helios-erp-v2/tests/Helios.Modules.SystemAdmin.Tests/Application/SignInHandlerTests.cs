using System.Reflection;
using FluentAssertions;
using FluentResults;
using Helios.Modules.SystemAdmin.Application;
using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Security;

namespace Helios.Modules.SystemAdmin.Tests.Application;

public sealed class SignInHandlerTests
{
    private const string WrongPassword = "Winter-2025-Chur";

    private readonly IdentityWorld _world = new();
    private readonly SignInHandler _handler;

    public SignInHandlerTests()
    {
        _handler = _world.CreateSignInHandler();
    }

    private static void ShouldBeRejected(Result<SignInResult> result)
    {
        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>()
            .Which.Message.Should().Be(SignInHandler.FailureMessage);
    }

    /// <summary>Alle Zeichenketten, die ein Objekt in seinen Feldern hält, auch den geerbten und privaten.</summary>
    private static List<string> StoredStringsOf(object instance)
    {
        var texts = new List<string>();
        for (Type? type = instance.GetType(); type is not null; type = type.BaseType)
        {
            var fields = type.GetFields(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            foreach (var field in fields)
            {
                if (field.GetValue(instance) is string text)
                {
                    texts.Add(text);
                }
            }
        }

        return texts;
    }

    // ---- Erfolgreiche Anmeldung ------------------------------------------

    [Fact]
    public async Task SignIn_legt_genau_eine_Sitzung_an_und_liefert_ihr_Token()
    {
        var result = await _handler.Handle(_world.SignInCommand(), default);

        result.IsSuccess.Should().BeTrue();
        var session = _world.Store.Sessions.Should().ContainSingle().Subject;
        var token = result.Value.Token;
        token.Should().HaveLength(SessionTokens.TokenLength);
        SessionTokens.HasValidFormat(token).Should().BeTrue();
        session.TokenHash.Should().Be(SessionTokens.Hash(token), "gespeichert wird der Hash des Tokens");
        session.UserId.Should().Be(_world.User.Id);
        session.TenantId.Should().Be(_world.Company.Id.Value);
        session.CreatedAt.Should().Be(IdentityWorld.Start);
        session.EndedAt.Should().BeNull();
        session.ClientAddress.Should().Be(IdentityWorld.ClientAddress);
        session.UserAgent.Should().Be(IdentityWorld.UserAgent);
        session.ExpiresAt.Should().Be(IdentityWorld.Start.Add(_world.Options.SessionAbsoluteLifetime));
        result.Value.ExpiresAt.Should().Be(session.ExpiresAt);
    }

    [Fact]
    public async Task SignIn_speichert_das_Token_selbst_nirgends_in_der_Sitzung()
    {
        var result = await _handler.Handle(_world.SignInCommand(), default);

        var token = result.Value.Token;
        var session = _world.Store.Sessions.Should().ContainSingle().Subject;
        var stored = StoredStringsOf(session);
        stored.Should().Contain(session.TokenHash, "die Prüfung muss die Felder der Sitzung tatsächlich erreichen");
        stored.Should().NotContain(text => text.Contains(token, StringComparison.Ordinal));
    }

    [Fact]
    public async Task SignIn_liefert_die_Angaben_zur_Sitzung_fuer_die_Oberflaeche()
    {
        var result = await _handler.Handle(_world.SignInCommand(), default);

        var info = result.Value.Session;
        info.UserName.Should().Be(IdentityWorld.UserName);
        info.DisplayName.Should().Be("Max Muster");
        info.CompanyId.Should().Be(_world.Company.Id.Value);
        info.CompanyName.Should().Be(IdentityWorld.CompanyName);
        info.RoleName.Should().Be(IdentityWorld.RoleName);
        info.IsAdministrator.Should().BeFalse();
        info.MustChangePassword.Should().BeFalse();
        info.PasswordMinLength.Should().Be(_world.Options.PasswordMinLength);
        info.ExpiresAt.Should().Be(
            IdentityWorld.Start.Add(_world.Options.SessionIdleTimeout),
            "ohne weitere Aktivität endet die Sitzung nach der Leerlaufzeit");
    }

    [Theory]
    [InlineData("M.MUSTER")]
    [InlineData("M.Muster")]
    [InlineData("  m.muster  ")]
    [InlineData("\tM.mUsTeR ")]
    public async Task SignIn_beachtet_beim_Benutzernamen_weder_Gross_und_Kleinschreibung_noch_Leerzeichen_am_Rand(string userName)
    {
        var result = await _handler.Handle(_world.SignInCommand(userName: userName), default);

        result.IsSuccess.Should().BeTrue();
        _world.Store.Sessions.Should().ContainSingle().Which.UserId.Should().Be(_world.User.Id);
    }

    [Fact]
    public async Task SignIn_setzt_die_Fehlversuche_zurueck_und_vermerkt_den_Zeitpunkt_der_Anmeldung()
    {
        ShouldBeRejected(await _handler.Handle(_world.SignInCommand(password: WrongPassword), default));
        _world.User.FailedSignInCount.Should().Be(1);
        _world.Clock.Advance(TimeSpan.FromMinutes(2));

        var result = await _handler.Handle(_world.SignInCommand(), default);

        result.IsSuccess.Should().BeTrue();
        _world.User.FailedSignInCount.Should().Be(0);
        _world.User.LockoutEnd.Should().BeNull();
        _world.User.LastSignInAt.Should().Be(_world.Clock.UtcNow);
    }

    // ---- Abgelehnte Anmeldung --------------------------------------------

    [Fact]
    public async Task SignIn_mit_falschem_Passwort_scheitert_und_haelt_den_Fehlversuch_fest()
    {
        var result = await _handler.Handle(_world.SignInCommand(password: WrongPassword), default);

        ShouldBeRejected(result);
        _world.User.FailedSignInCount.Should().Be(1);
        _world.Store.SaveCount.Should().Be(1, "der Fehlversuch muss gezählt sein, obwohl der Befehl scheitert");
        _world.Store.Sessions.Should().BeEmpty();
        _world.User.LastSignInAt.Should().BeNull();
    }

    [Fact]
    public async Task SignIn_mit_unbekanntem_Benutzer_scheitert_mit_derselben_Meldung_und_rechnet_trotzdem()
    {
        var result = await _handler.Handle(_world.SignInCommand(userName: "n.iemand"), default);

        ShouldBeRejected(result);
        _world.Hasher.VerifyAgainstNothingCount.Should().Be(1, "die Antwortzeit darf nicht verraten, ob es den Namen gibt");
        _world.Hasher.VerifyCount.Should().Be(0);
        _world.Store.SaveCount.Should().Be(0);
        _world.Store.Sessions.Should().BeEmpty();
    }

    [Fact]
    public async Task SignIn_fuer_Benutzer_ohne_Passwort_scheitert_wie_bei_unbekanntem_Benutzer()
    {
        var user = _world.AddUser("o.passwort", password: null);
        _world.AddMembership(user, _world.Company, _world.Role);

        var result = await _handler.Handle(_world.SignInCommand(userName: "o.passwort", password: string.Empty), default);
        var guessed = await _handler.Handle(_world.SignInCommand(userName: "o.passwort"), default);

        ShouldBeRejected(result);
        ShouldBeRejected(guessed);
        _world.Hasher.VerifyAgainstNothingCount.Should().Be(2);
        _world.Hasher.VerifyCount.Should().Be(0);
        user.FailedSignInCount.Should().Be(0);
        _world.Store.Sessions.Should().BeEmpty();
    }

    [Fact]
    public async Task SignIn_fuer_gesperrten_Benutzer_scheitert_mit_derselben_Meldung_ohne_Fehlversuche_zu_zaehlen()
    {
        _world.User.Lock();

        var withCorrectPassword = await _handler.Handle(_world.SignInCommand(), default);
        var withWrongPassword = await _handler.Handle(_world.SignInCommand(password: WrongPassword), default);

        ShouldBeRejected(withCorrectPassword);
        ShouldBeRejected(withWrongPassword);
        _world.User.FailedSignInCount.Should().Be(0);
        _world.User.LockoutEnd.Should().BeNull();
        _world.Store.SaveCount.Should().Be(0);
        _world.Store.Sessions.Should().BeEmpty();
        _world.Hasher.VerifyCount.Should().Be(2, "geprüft wird trotzdem, damit die Antwortzeit nichts verrät");
    }

    [Fact]
    public async Task SignIn_sperrt_nach_zu_vielen_Fehlversuchen_voruebergehend_auch_das_richtige_Passwort()
    {
        for (var attempt = 1; attempt <= _world.Options.MaxFailedSignIns; attempt++)
        {
            ShouldBeRejected(await _handler.Handle(_world.SignInCommand(password: WrongPassword), default));
        }

        _world.User.IsLockedOut(_world.Clock.UtcNow).Should().BeTrue();
        _world.User.LockoutEnd.Should().Be(IdentityWorld.Start.Add(_world.Options.LockoutDuration));

        // Während der Sperre nützt auch das richtige Passwort nichts.
        ShouldBeRejected(await _handler.Handle(_world.SignInCommand(), default));

        _world.Clock.UtcNow = IdentityWorld.Start.AddMinutes(_world.Options.LockoutMinutes).AddSeconds(-1);
        ShouldBeRejected(await _handler.Handle(_world.SignInCommand(), default));
        _world.Store.Sessions.Should().BeEmpty();

        // Nach Ablauf der Sperre gelingt die Anmeldung wieder.
        _world.Clock.UtcNow = IdentityWorld.Start.AddMinutes(_world.Options.LockoutMinutes).AddSeconds(1);
        var result = await _handler.Handle(_world.SignInCommand(), default);

        result.IsSuccess.Should().BeTrue();
        _world.Store.Sessions.Should().ContainSingle();
        _world.User.LockoutEnd.Should().BeNull();
    }

    [Fact]
    public async Task SignIn_sperrt_noch_nicht_vor_dem_letzten_erlaubten_Fehlversuch()
    {
        for (var attempt = 1; attempt < _world.Options.MaxFailedSignIns; attempt++)
        {
            ShouldBeRejected(await _handler.Handle(_world.SignInCommand(password: WrongPassword), default));
        }

        var result = await _handler.Handle(_world.SignInCommand(), default);

        result.IsSuccess.Should().BeTrue();
        _world.User.FailedSignInCount.Should().Be(0);
    }

    [Fact]
    public async Task SignIn_zaehlt_waehrend_der_Sperre_keine_weiteren_Fehlversuche()
    {
        for (var attempt = 1; attempt <= _world.Options.MaxFailedSignIns; attempt++)
        {
            await _handler.Handle(_world.SignInCommand(password: WrongPassword), default);
        }

        var lockoutEnd = _world.User.LockoutEnd;
        var saves = _world.Store.SaveCount;
        _world.Clock.Advance(TimeSpan.FromMinutes(1));

        ShouldBeRejected(await _handler.Handle(_world.SignInCommand(password: WrongPassword), default));

        _world.User.FailedSignInCount.Should().Be(0);
        _world.User.LockoutEnd.Should().Be(lockoutEnd, "weitere Versuche verlängern die Sperre nicht");
        _world.Store.SaveCount.Should().Be(saves);
    }

    // ---- Firma, Zuordnung und Rolle --------------------------------------

    [Fact]
    public async Task SignIn_ohne_Zuordnung_zur_gewaehlten_Firma_scheitert_trotz_richtigem_Passwort()
    {
        var otherCompany = _world.AddCompany("Fremde Spedition AG");
        _world.AddRole(otherCompany, "Disposition", (IdentityWorld.CurrencyScreen, AccessRights.Full));

        var result = await _handler.Handle(_world.SignInCommand(companyId: otherCompany.Id.Value), default);

        ShouldBeRejected(result);
        _world.Store.Sessions.Should().BeEmpty();
        _world.User.LastSignInAt.Should().BeNull();
    }

    [Fact]
    public async Task SignIn_in_Firma_ohne_erlaubte_Anmeldung_scheitert()
    {
        _world.Company.Change(IdentityWorld.CompanyName, isLoginAllowed: false);

        var result = await _handler.Handle(_world.SignInCommand(), default);

        ShouldBeRejected(result);
        _world.Store.Sessions.Should().BeEmpty();
    }

    [Fact]
    public async Task SignIn_mit_unbekannter_Firma_scheitert()
    {
        var result = await _handler.Handle(_world.SignInCommand(companyId: Guid.NewGuid()), default);

        ShouldBeRejected(result);
        _world.Store.Sessions.Should().BeEmpty();
    }

    [Fact]
    public async Task SignIn_scheitert_wenn_die_Rolle_der_Zuordnung_fehlt()
    {
        _world.Membership.Change(RoleId.New(), isAdministrator: false);

        var result = await _handler.Handle(_world.SignInCommand(), default);

        ShouldBeRejected(result);
        _world.Store.Sessions.Should().BeEmpty();
    }

    [Fact]
    public async Task SignIn_scheitert_wenn_die_Rolle_der_Zuordnung_einer_anderen_Firma_gehoert()
    {
        var otherCompany = _world.AddCompany("Fremde Spedition AG");
        var foreignRole = _world.AddRole(otherCompany, "Fremde Rolle", (IdentityWorld.CurrencyScreen, AccessRights.Full));
        _world.Membership.Change(foreignRole.Id, isAdministrator: false);

        var result = await _handler.Handle(_world.SignInCommand(), default);

        ShouldBeRejected(result);
        _world.Store.Sessions.Should().BeEmpty();
    }

    [Fact]
    public async Task SignIn_verwendet_Rolle_und_Rechte_der_gewaehlten_Firma()
    {
        var secondCompany = _world.AddCompany("Muster Lager AG");
        var secondRole = _world.AddRole(secondCompany, "Lager", (IdentityWorld.UserScreen, AccessRights.Full));
        _world.AddMembership(_world.User, secondCompany, secondRole);

        var result = await _handler.Handle(_world.SignInCommand(companyId: secondCompany.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Session.CompanyName.Should().Be("Muster Lager AG");
        result.Value.Session.RoleName.Should().Be("Lager");
        string[] expected =
        [
            SystemAdminPermissions.Users.View,
            SystemAdminPermissions.Users.Edit,
            SystemAdminPermissions.Users.Delete,
        ];
        result.Value.Session.Permissions.Should().BeEquivalentTo(expected);
        _world.Store.Sessions.Should().ContainSingle().Which.TenantId.Should().Be(secondCompany.Id.Value);
    }

    // ---- Passwort-Hash ---------------------------------------------------

    [Fact]
    public async Task SignIn_mit_veraltetem_Hash_gelingt_und_ersetzt_den_Hash_durch_den_aktuellen()
    {
        _world.User.SetPassword(FakePasswordHasher.Legacy(IdentityWorld.Password), mustChange: false, IdentityWorld.Start);

        var result = await _handler.Handle(_world.SignInCommand(), default);

        result.IsSuccess.Should().BeTrue();
        _world.User.PasswordHash.Should().Be(FakePasswordHasher.Current(IdentityWorld.Password));
    }

    [Fact]
    public async Task SignIn_mit_aktuellem_Hash_laesst_den_Hash_unveraendert()
    {
        var result = await _handler.Handle(_world.SignInCommand(), default);

        result.IsSuccess.Should().BeTrue();
        _world.User.PasswordHash.Should().Be(FakePasswordHasher.Current(IdentityWorld.Password));
        _world.User.PasswordChangedAt.Should().Be(IdentityWorld.Start);
    }

    // ---- Berechtigungen --------------------------------------------------

    [Fact]
    public async Task SignIn_mit_Pflicht_zum_Passwortwechsel_gelingt_aber_gibt_keine_Berechtigungen()
    {
        _world.User.SetPassword(FakePasswordHasher.Current(IdentityWorld.Password), mustChange: true, IdentityWorld.Start);
        _world.Membership.Change(_world.Role.Id, isAdministrator: true);

        var result = await _handler.Handle(_world.SignInCommand(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Session.MustChangePassword.Should().BeTrue();
        result.Value.Session.Permissions.Should().BeEmpty("bis zum Passwortwechsel gibt es keine Rechte");
        _world.Store.Sessions.Should().ContainSingle();
    }

    [Fact]
    public async Task SignIn_leitet_die_Berechtigungen_aus_den_Rechten_der_Rolle_ab()
    {
        var result = await _handler.Handle(_world.SignInCommand(), default);

        // Voller Zugriff auf «Currency», nur Lesen auf «User».
        string[] expected =
        [
            "finance.currencies.view",
            "finance.currencies.edit",
            "finance.currencies.delete",
            "systemadmin.users.view",
        ];
        result.Value.Session.Permissions.Should().BeEquivalentTo(expected);
        result.Value.Session.Permissions.Should().NotContain(SystemAdminPermissions.Administrator);
        result.Value.Session.IsAdministrator.Should().BeFalse();
    }

    [Fact]
    public async Task SignIn_als_Administrator_der_Firma_ergaenzt_die_Berechtigung_system_administrator()
    {
        _world.Membership.Change(_world.Role.Id, isAdministrator: true);

        var result = await _handler.Handle(_world.SignInCommand(), default);

        result.Value.Session.IsAdministrator.Should().BeTrue();
        result.Value.Session.Permissions.Should().Contain("system.administrator");
        result.Value.Session.Permissions.Should().Contain("finance.currencies.edit", "das Kennzeichen ersetzt die Rechte der Rolle nicht");
        result.Value.Session.Permissions.Should().NotContain("systemadmin.users.edit", "das Kennzeichen erweitert die Rechte der Rolle nicht");
    }

    // ---- Validierung -----------------------------------------------------

    [Fact]
    public void Validator_verlangt_Benutzername_Passwort_und_Firma()
    {
        var validator = new SignInValidator();
        var company = Guid.NewGuid();

        validator.Validate(new SignIn("m.muster", "x", company, null, null)).IsValid.Should().BeTrue();
        validator.Validate(new SignIn(" ", "x", company, null, null))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(SignIn.UserName));
        validator.Validate(new SignIn("m.muster", string.Empty, company, null, null))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(SignIn.Password));
        validator.Validate(new SignIn("m.muster", "x", Guid.Empty, null, null))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(SignIn.CompanyId));
    }

    [Fact]
    public void Validator_begrenzt_die_Laenge_von_Benutzername_und_Passwort()
    {
        var validator = new SignInValidator();
        var company = Guid.NewGuid();

        validator.Validate(new SignIn(new string('a', User.UserNameMaxLength), new string('x', PasswordPolicy.MaxLength), company, null, null))
            .IsValid.Should().BeTrue();
        validator.Validate(new SignIn(new string('a', User.UserNameMaxLength + 1), "x", company, null, null))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(SignIn.UserName));
        validator.Validate(new SignIn("m.muster", new string('x', PasswordPolicy.MaxLength + 1), company, null, null))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(SignIn.Password));
    }
}
