using FluentAssertions;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests;

public sealed class UserTests
{
    private const int MaxAttempts = 5;
    private const string PasswordHash = "hash-eines-passworts";

    private static readonly DateTimeOffset Now = new(2026, 11, 11, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    private static User NewUser() =>
        User.Create(UserId.New(), "m.muster", "Max", "Muster", "max.muster@example.ch");

    private static User UserWithPassword()
    {
        var user = NewUser();
        user.SetPassword(PasswordHash, mustChange: false, Now);
        return user;
    }

    private static void FailSignIn(User user, int times, DateTimeOffset at)
    {
        for (var attempt = 0; attempt < times; attempt++)
        {
            user.RegisterFailedSignIn(at, MaxAttempts, LockoutDuration);
        }
    }

    [Fact]
    public void Create_normalisiert_den_Anmeldenamen()
    {
        var user = User.Create(UserId.New(), "  M.Muster ", "Max", "Muster", null);

        user.UserName.Should().Be("M.Muster", "die Schreibweise des Benutzers bleibt erhalten");
        user.NormalizedUserName.Should().Be("m.muster", "Suche und Eindeutigkeit arbeiten mit Kleinbuchstaben");
    }

    [Fact]
    public void Create_uebernimmt_die_Angaben_des_Profils()
    {
        var id = UserId.New();

        var user = User.Create(id, "m.muster", " Max ", " Muster ", " max.muster@example.ch ", legacyId: 42);

        user.Id.Should().Be(id);
        user.FirstName.Should().Be("Max");
        user.LastName.Should().Be("Muster");
        user.Email.Should().Be("max.muster@example.ch");
        user.LegacyId.Should().Be(42);
    }

    [Fact]
    public void Create_lehnt_leere_Id_ab()
    {
        var act = () => User.Create(UserId.Empty, "m.muster", null, null, null);

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_lehnt_leeren_Anmeldenamen_ab(string? userName)
    {
        var act = () => User.Create(UserId.New(), userName, "Max", "Muster", null);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.user.user_name_invalid");
    }

    [Fact]
    public void Create_lehnt_zu_langen_Anmeldenamen_ab()
    {
        var act = () => User.Create(UserId.New(), new string('a', User.UserNameMaxLength + 1), null, null, null);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.user.user_name_invalid");
    }

    [Fact]
    public void Create_erlaubt_Anmeldenamen_mit_der_Hoechstlaenge()
    {
        var userName = new string('a', User.UserNameMaxLength);

        var user = User.Create(UserId.New(), userName, null, null, null);

        user.UserName.Should().Be(userName);
    }

    [Fact]
    public void Rename_aendert_beide_Schreibweisen()
    {
        var user = NewUser();

        user.Rename(" Max.Muster ");

        user.UserName.Should().Be("Max.Muster");
        user.NormalizedUserName.Should().Be("max.muster");
    }

    [Fact]
    public void Rename_laesst_den_Namen_bei_ungueltiger_Eingabe_unveraendert()
    {
        var user = NewUser();

        var act = () => user.Rename("  ");

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.user.user_name_invalid");
        user.UserName.Should().Be("m.muster");
        user.NormalizedUserName.Should().Be("m.muster");
    }

    [Fact]
    public void Normalize_entfernt_Leerraum_und_wandelt_in_Kleinbuchstaben()
    {
        User.Normalize("  Ä.Müller ").Should().Be("ä.müller");
        User.Normalize(null).Should().BeEmpty();
    }

    [Fact]
    public void DisplayName_besteht_aus_Vor_und_Nachname()
    {
        var user = NewUser();

        user.DisplayName.Should().Be("Max Muster");
    }

    [Fact]
    public void DisplayName_faellt_ohne_Namen_auf_den_Anmeldenamen_zurueck()
    {
        var user = User.Create(UserId.New(), "M.Muster", null, "  ", null);

        user.DisplayName.Should().Be("M.Muster", "ersatzweise gilt der Anmeldename in der Schreibweise des Benutzers");
    }

    [Fact]
    public void DisplayName_kommt_mit_nur_einem_Namensteil_aus()
    {
        var onlyLastName = User.Create(UserId.New(), "m.muster", null, "Muster", null);
        var onlyFirstName = User.Create(UserId.New(), "m.muster", "Max", null, null);

        onlyLastName.DisplayName.Should().Be("Muster");
        onlyFirstName.DisplayName.Should().Be("Max");
    }

    [Fact]
    public void Standardsprache_ist_de_CH()
    {
        User.DefaultLanguageCode.Should().Be("de-CH");

        var user = NewUser();

        user.LanguageCode.Should().Be("de-CH");
        user.WorkLanguageCode.Should().Be("de-CH");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Leerer_Sprachcode_ergibt_die_Standardsprache(string? languageCode)
    {
        var user = User.Create(UserId.New(), "m.muster", null, null, null, languageCode, languageCode);

        user.LanguageCode.Should().Be("de-CH");
        user.WorkLanguageCode.Should().Be("de-CH");
    }

    [Fact]
    public void Create_uebernimmt_angegebene_Sprachen()
    {
        var user = User.Create(UserId.New(), "m.muster", null, null, null, " fr-CH ", "it-CH");

        user.LanguageCode.Should().Be("fr-CH");
        user.WorkLanguageCode.Should().Be("it-CH");
    }

    [Fact]
    public void Neuer_Benutzer_hat_kein_Passwort_und_darf_sich_nicht_anmelden()
    {
        var user = NewUser();

        user.HasPassword.Should().BeFalse();
        user.PasswordHash.Should().BeNull();
        user.PasswordChangedAt.Should().BeNull();
        user.IsLocked.Should().BeFalse();
        user.FailedSignInCount.Should().Be(0);
        user.LockoutEnd.Should().BeNull();
        user.LastSignInAt.Should().BeNull();
        user.MaySignIn(Now).Should().BeFalse("ohne Passwort gibt es keine Anmeldung");
    }

    [Fact]
    public void SetPassword_erlaubt_die_Anmeldung()
    {
        var user = NewUser();

        user.SetPassword(PasswordHash, mustChange: true, Now);

        user.HasPassword.Should().BeTrue();
        user.PasswordHash.Should().Be(PasswordHash);
        user.PasswordChangedAt.Should().Be(Now);
        user.MustChangePassword.Should().BeTrue();
        user.MaySignIn(Now).Should().BeTrue();
    }

    [Fact]
    public void SetPassword_setzt_Fehlversuche_und_Sperrfrist_zurueck()
    {
        var user = UserWithPassword();
        FailSignIn(user, MaxAttempts, Now);
        FailSignIn(user, 2, Now);
        user.LockoutEnd.Should().NotBeNull();
        user.FailedSignInCount.Should().Be(2);

        user.SetPassword("neuer-hash", mustChange: false, Now.AddMinutes(1));

        user.FailedSignInCount.Should().Be(0);
        user.LockoutEnd.Should().BeNull();
        user.PasswordChangedAt.Should().Be(Now.AddMinutes(1));
        user.MaySignIn(Now.AddMinutes(1)).Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void SetPassword_lehnt_leeren_Hash_ab(string passwordHash)
    {
        var user = NewUser();

        var act = () => user.SetPassword(passwordHash, mustChange: false, Now);

        act.Should().Throw<ArgumentException>();
        user.HasPassword.Should().BeFalse();
    }

    [Fact]
    public void Fehlversuche_unter_der_Grenze_sperren_nicht()
    {
        var user = UserWithPassword();

        FailSignIn(user, MaxAttempts - 1, Now);

        user.FailedSignInCount.Should().Be(MaxAttempts - 1);
        user.LockoutEnd.Should().BeNull();
        user.IsLockedOut(Now).Should().BeFalse();
        user.MaySignIn(Now).Should().BeTrue();
    }

    [Fact]
    public void Erreichen_der_Grenze_setzt_die_Sperrfrist_und_den_Zaehler_zurueck()
    {
        var user = UserWithPassword();

        FailSignIn(user, MaxAttempts, Now);

        user.LockoutEnd.Should().Be(Now.Add(LockoutDuration));
        user.FailedSignInCount.Should().Be(0, "nach der Sperrfrist beginnt die Zählung von vorn");
        user.IsLockedOut(Now).Should().BeTrue();
        user.MaySignIn(Now).Should().BeFalse();
    }

    [Fact]
    public void Nach_Ablauf_der_Sperrfrist_ist_die_Anmeldung_wieder_moeglich()
    {
        var user = UserWithPassword();
        FailSignIn(user, MaxAttempts, Now);
        var lockoutEnd = Now.Add(LockoutDuration);

        user.MaySignIn(lockoutEnd.AddSeconds(-1)).Should().BeFalse("die Sperrfrist läuft noch");
        user.MaySignIn(lockoutEnd).Should().BeTrue("das Ende der Sperrfrist gehört nicht mehr zur Sperre");
        user.MaySignIn(lockoutEnd.AddSeconds(1)).Should().BeTrue();
    }

    [Fact]
    public void Erfolgreiche_Anmeldung_nach_der_Sperrfrist_loescht_die_Sperrfrist()
    {
        var user = UserWithPassword();
        FailSignIn(user, MaxAttempts, Now);
        var later = Now.Add(LockoutDuration).AddMinutes(1);

        user.RegisterSuccessfulSignIn(later);

        user.LockoutEnd.Should().BeNull();
        user.LastSignInAt.Should().Be(later);
    }

    [Fact]
    public void RegisterFailedSignIn_lehnt_Grenze_unter_eins_ab()
    {
        var user = UserWithPassword();

        var act = () => user.RegisterFailedSignIn(Now, 0, LockoutDuration);

        act.Should().Throw<ArgumentOutOfRangeException>();
        user.FailedSignInCount.Should().Be(0);
    }

    [Fact]
    public void Lock_sperrt_die_Anmeldung()
    {
        var user = UserWithPassword();

        user.Lock();

        user.IsLocked.Should().BeTrue();
        user.MaySignIn(Now).Should().BeFalse();
    }

    [Fact]
    public void Unlock_hebt_Sperre_und_Sperrfrist_auf()
    {
        var user = UserWithPassword();
        user.Lock();
        FailSignIn(user, MaxAttempts, Now);
        FailSignIn(user, 1, Now);

        user.Unlock();

        user.IsLocked.Should().BeFalse();
        user.LockoutEnd.Should().BeNull();
        user.FailedSignInCount.Should().Be(0);
        user.MaySignIn(Now).Should().BeTrue();
    }

    [Fact]
    public void RegisterSuccessfulSignIn_setzt_LastSignInAt_und_den_Zaehler_zurueck()
    {
        var user = UserWithPassword();
        FailSignIn(user, 2, Now);

        user.RegisterSuccessfulSignIn(Now.AddMinutes(1));

        user.LastSignInAt.Should().Be(Now.AddMinutes(1));
        user.FailedSignInCount.Should().Be(0);
        user.LockoutEnd.Should().BeNull();
    }

    [Fact]
    public void RegisterSuccessfulSignIn_wirft_wenn_der_Benutzer_sich_nicht_anmelden_darf()
    {
        var withoutPassword = NewUser();
        var locked = UserWithPassword();
        locked.Lock();
        var lockedOut = UserWithPassword();
        FailSignIn(lockedOut, MaxAttempts, Now);

        var noPassword = () => withoutPassword.RegisterSuccessfulSignIn(Now);
        var isLocked = () => locked.RegisterSuccessfulSignIn(Now);
        var isLockedOut = () => lockedOut.RegisterSuccessfulSignIn(Now);

        noPassword.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.user.sign_in_not_allowed");
        isLocked.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.user.sign_in_not_allowed");
        isLockedOut.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.user.sign_in_not_allowed");
        withoutPassword.LastSignInAt.Should().BeNull();
        locked.LastSignInAt.Should().BeNull();
        lockedOut.LastSignInAt.Should().BeNull();
        lockedOut.LockoutEnd.Should().Be(Now.Add(LockoutDuration), "ein abgelehnter Versuch hebt die Sperrfrist nicht auf");
    }

    [Fact]
    public void Geloeschter_Benutzer_darf_sich_nicht_anmelden()
    {
        var user = UserWithPassword();

        user.MarkDeleted(Now, "tester");

        user.MaySignIn(Now).Should().BeFalse();
    }
}
