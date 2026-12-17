using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Domain;

/// <summary>Zustände eines Portalkontos (Entwurf «Kundenportal» 3.6); alle Werte erfunden.</summary>
public sealed class PortalAccountTests
{
    private const string FakeHash = "pbkdf2-test-hash";

    private static readonly DateTimeOffset Now = new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid ClientId = Guid.Parse("0193e2a0-0000-7000-8000-000000000001");
    private static readonly PortalRoleId RoleId = PortalRoleId.From(Guid.Parse("0193e2a0-0000-7000-8000-0000000000a1"));

    private static PortalContactData Contact(string firstName = "Anna") =>
        PortalContactData.Empty with { FirstName = firstName, LastName = "Muster", City = "Zürich", Language = "de" };

    private static PortalAccount Invited(string email = " Anna.Muster@Example.COM ") =>
        PortalAccount.Invite(ClientId, RoleId, email, Contact(), isMainAccount: false, Now, "portal:test");

    private static PortalAccount Active()
    {
        var account = Invited();
        account.SetPassword(FakeHash, Now).IsSuccess.Should().BeTrue();
        return account;
    }

    [Fact]
    public void Einladung_legt_ein_Konto_ohne_Passwort_an_WR_P02()
    {
        var account = Invited();

        account.Status.Should().Be(PortalAccountStatus.Invited);
        account.PasswordHash.Should().BeNull();
        account.Email.Should().Be("Anna.Muster@Example.COM");
        account.NormalizedEmail.Should().Be("anna.muster@example.com");
        account.InvitedAt.Should().Be(Now);
        account.CanSignIn(Now).Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("ohne-at")]
    [InlineData("zwei@@example.com")]
    [InlineData("leer zeichen@example.com")]
    [InlineData("anna@localhost")]
    public void Einladung_verlangt_eine_gueltige_E_Mail(string email)
    {
        var invite = () => Invited(email);

        invite.Should().Throw<BusinessRuleViolationException>();
    }

    [Fact]
    public void Passwort_setzen_aktiviert_das_Konto()
    {
        var account = Active();

        account.Status.Should().Be(PortalAccountStatus.Active);
        account.PasswordChangedAt.Should().Be(Now);
        account.CanSignIn(Now).Should().BeTrue();
    }

    [Fact]
    public void Gesperrtes_oder_deaktiviertes_Konto_erhaelt_kein_Passwort()
    {
        var locked = Active();
        locked.Lock();
        var deactivated = Active();
        deactivated.Deactivate();

        locked.SetPassword(FakeHash, Now).Code.Should().Be(PortalResultCodes.StatusInvalid);
        deactivated.SetPassword(FakeHash, Now).Code.Should().Be(PortalResultCodes.StatusInvalid);
    }

    [Fact]
    public void Fuenf_Fehlversuche_sperren_15_Minuten_waehrend_der_Sperre_zaehlt_nichts_WR_P06()
    {
        var account = Active();
        var lockout = TimeSpan.FromMinutes(15);

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            account.RecordFailedSignIn(Now, 5, lockout).Should().BeFalse();
        }

        account.FailedSignIns.Should().Be(4);
        account.RecordFailedSignIn(Now, 5, lockout).Should().BeTrue();
        account.LockedOutUntil.Should().Be(Now.AddMinutes(15));
        account.FailedSignIns.Should().Be(0);
        account.CanSignIn(Now.AddMinutes(14)).Should().BeFalse();
        account.RecordFailedSignIn(Now.AddMinutes(1), 5, lockout).Should().BeFalse();
        account.LockedOutUntil.Should().Be(Now.AddMinutes(15), "eine laufende Sperre verlängert sich nicht");
        account.CanSignIn(Now.AddMinutes(15)).Should().BeTrue();

        account.RecordSignIn(Now.AddMinutes(16));
        account.LastSignInAt.Should().Be(Now.AddMinutes(16));
        account.LockedOutUntil.Should().BeNull();
    }

    [Fact]
    public void Neue_E_Mail_ist_ein_neuer_Anmeldename_und_verlangt_eine_neue_Einladung_WF_P13()
    {
        var account = Active();

        account.ChangeEmail("neu.muster@example.com", Now.AddDays(1)).IsSuccess.Should().BeTrue();

        account.NormalizedEmail.Should().Be("neu.muster@example.com", "im Original blieb der Anmeldename die alte Adresse");
        account.PasswordHash.Should().BeNull();
        account.Status.Should().Be(PortalAccountStatus.Invited);
        account.InvitedAt.Should().Be(Now.AddDays(1));
    }

    [Fact]
    public void Andere_Schreibweise_derselben_E_Mail_behaelt_das_Passwort()
    {
        var account = Active();

        account.ChangeEmail("ANNA.muster@example.com", Now.AddDays(1)).IsSuccess.Should().BeTrue();

        account.Email.Should().Be("ANNA.muster@example.com");
        account.Status.Should().Be(PortalAccountStatus.Active);
        account.PasswordHash.Should().Be(FakeHash);
    }

    [Fact]
    public void Gesperrtes_Konto_bleibt_beim_E_Mail_Wechsel_gesperrt()
    {
        var account = Active();
        account.Lock();

        account.ChangeEmail("neu.muster@example.com", Now).IsSuccess.Should().BeTrue();

        account.Status.Should().Be(PortalAccountStatus.Locked);
        account.Unlock().IsSuccess.Should().BeTrue();
        account.Status.Should().Be(PortalAccountStatus.Invited, "ohne Passwort gibt es kein aktives Konto");
    }

    [Fact]
    public void Entsperren_hebt_auch_die_zeitliche_Sperre_auf()
    {
        var account = Active();
        account.RecordFailedSignIn(Now, 1, TimeSpan.FromMinutes(15));
        account.Lock();

        account.Unlock().IsSuccess.Should().BeTrue();

        account.Status.Should().Be(PortalAccountStatus.Active);
        account.LockedOutUntil.Should().BeNull();
        account.CanSignIn(Now).Should().BeTrue();
    }

    [Fact]
    public void Deaktiviertes_Konto_laesst_sich_nicht_aendern_nur_intern_wieder_aktivieren_WR_P13()
    {
        var account = Active();
        account.Deactivate().IsSuccess.Should().BeTrue();
        account.Deactivate().IsSuccess.Should().BeTrue();

        account.ChangeContact(Contact("Berta")).Code.Should().Be(PortalResultCodes.StatusInvalid);
        account.ChangeRole(PortalRoleId.New()).Code.Should().Be(PortalResultCodes.StatusInvalid);
        account.ChangeEmail("berta@example.com", Now).Code.Should().Be(PortalResultCodes.StatusInvalid);
        account.Lock().Code.Should().Be(PortalResultCodes.StatusInvalid);
        account.Unlock().Code.Should().Be(PortalResultCodes.StatusInvalid);
        account.ResetInvitation(Now, "portal:test").Code.Should().Be(PortalResultCodes.StatusInvalid);

        account.Reactivate(Now.AddDays(2)).IsSuccess.Should().BeTrue();
        account.Status.Should().Be(PortalAccountStatus.Invited);
        account.PasswordHash.Should().BeNull();
        account.Reactivate(Now).Code.Should().Be(PortalResultCodes.StatusInvalid);
    }

    [Fact]
    public void Kontodaten_werden_geprueft_und_die_Sprache_faellt_auf_Deutsch_zurueck()
    {
        var account = Invited();

        account.ChangeContact(Contact() with { Language = "" }).IsSuccess.Should().BeTrue();
        account.Language.Should().Be("de");

        var tooLong = () => account.ChangeContact(Contact(new string('x', PortalLimits.PersonNameMaxLength + 1)));
        var badLanguage = () => account.ChangeContact(Contact() with { Language = "es" });
        tooLong.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(PortalRuleNames.TextTooLong);
        badLanguage.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(PortalRuleNames.LanguageInvalid);
    }

    [Fact]
    public void Uebernahme_kennt_kein_aktives_Konto_ohne_Passwort_und_ist_wiederholbar()
    {
        var active = () => PortalAccount.Import(
            ClientId, RoleId, "anna@example.com", Contact(), PortalAccountStatus.Active, false, "legacy-1", 7);
        active.Should().Throw<ArgumentOutOfRangeException>();

        var account = PortalAccount.Import(ClientId, RoleId, "anna@example.com", Contact(), PortalAccountStatus.Locked, true, "legacy-1", 7);
        account.Status.Should().Be(PortalAccountStatus.Locked);
        account.LegacyIdentityId.Should().Be("legacy-1");
        account.PasswordHash.Should().BeNull();

        var otherRole = PortalRoleId.New();
        account.ApplyImport(ClientId, otherRole, Contact("Berta"), isMainAccount: false, legacyUserId: 8);
        account.RoleId.Should().Be(otherRole);
        account.FirstName.Should().Be("Berta");
        account.LegacyUserId.Should().Be(8);
        account.Status.Should().Be(PortalAccountStatus.Locked);
    }

    [Fact]
    public void Erneute_Einladung_nur_fuer_eingeladene_Konten()
    {
        Invited().ResetInvitation(Now.AddHours(1), "portal:test").IsSuccess.Should().BeTrue();
        Active().ResetInvitation(Now, "portal:test").Code.Should().Be(PortalResultCodes.StatusInvalid);
    }
}
