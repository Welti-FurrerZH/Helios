using FluentAssertions;
using Helios.Modules.SystemAdmin.Application.Identity.Devices;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Domain.Identity.Devices;
using Helios.Shared.Application.Security;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Devices;

/// <summary>Gerät, PIN des Benutzers und Sitzung am Gerät in der Domäne.</summary>
public sealed class SignInDeviceDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 7, 0, 0, TimeSpan.Zero);
    private static readonly string CodeHash = SessionTokens.Hash("ABCD2345");
    private static readonly string SecretHash = SessionTokens.Create().Hash;

    private static SignInDevice NewDevice() => SignInDevice.Create(SignInDeviceId.New(), " Scanner Lager 1 ", "TC52", "SN-1", null);

    [Fact]
    public void Neues_Geraet_ist_weder_eingerichtet_noch_gesperrt()
    {
        var device = NewDevice();

        device.Name.Should().Be("Scanner Lager 1");
        device.Note.Should().BeEmpty();
        device.IsEnrolled.Should().BeFalse();
        device.IsBlocked.Should().BeFalse();
        device.CanEnroll(CodeHash, Now).Should().BeFalse();
    }

    [Fact]
    public void Name_ist_erforderlich()
    {
        var act = () => SignInDevice.Create(SignInDeviceId.New(), "  ", null, null, null);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.device.name_invalid");
    }

    [Fact]
    public void Einmalcode_richtet_das_Geraet_einmal_ein()
    {
        var device = NewDevice();
        device.IssueEnrollmentCode(CodeHash, Now.AddMinutes(15));

        device.CanEnroll(CodeHash, Now.AddMinutes(14)).Should().BeTrue();
        device.Enroll(SecretHash, Now.AddMinutes(1));

        device.IsEnrolled.Should().BeTrue();
        device.SecretHash.Should().Be(SecretHash);
        device.EnrolledAt.Should().Be(Now.AddMinutes(1));
        device.EnrollmentCodeHash.Should().BeNull("der Code ist verbraucht");
        device.CanEnroll(CodeHash, Now.AddMinutes(2)).Should().BeFalse();
        var again = () => device.Enroll(SessionTokens.Create().Hash, Now.AddMinutes(2));
        again.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.device.enrollment_invalid");
    }

    [Fact]
    public void Abgelaufener_Einmalcode_richtet_nichts_ein()
    {
        var device = NewDevice();
        device.IssueEnrollmentCode(CodeHash, Now.AddMinutes(15));

        device.CanEnroll(CodeHash, Now.AddMinutes(15)).Should().BeFalse();
        var act = () => device.Enroll(SecretHash, Now.AddMinutes(15));

        act.Should().Throw<BusinessRuleViolationException>();
        device.IsEnrolled.Should().BeFalse();
    }

    [Fact]
    public void Neuer_Einmalcode_ersetzt_den_offenen_aber_nicht_das_Geheimnis()
    {
        var device = NewDevice();
        device.IssueEnrollmentCode(CodeHash, Now.AddMinutes(15));
        device.Enroll(SecretHash, Now);
        var newCode = SessionTokens.Hash("WXYZ6789");

        device.IssueEnrollmentCode(newCode, Now.AddMinutes(30));

        device.SecretHash.Should().Be(SecretHash, "das bisherige Geheimnis gilt, bis das Gerät neu eingerichtet ist");
        device.CanEnroll(CodeHash, Now.AddMinutes(1)).Should().BeFalse();
        device.CanEnroll(newCode, Now.AddMinutes(1)).Should().BeTrue();
    }

    [Fact]
    public void Gesperrtes_Geraet_erhaelt_keinen_Code_und_ein_offener_verfaellt()
    {
        var device = NewDevice();
        device.IssueEnrollmentCode(CodeHash, Now.AddMinutes(15));

        device.Block(Now);

        device.IsBlocked.Should().BeTrue();
        device.BlockedAt.Should().Be(Now);
        device.CanEnroll(CodeHash, Now).Should().BeFalse();
        var act = () => device.IssueEnrollmentCode(CodeHash, Now.AddMinutes(15));
        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.device.blocked");

        device.Unblock();
        device.IsBlocked.Should().BeFalse();
        device.BlockedAt.Should().BeNull();
    }

    [Fact]
    public void Hash_falscher_Laenge_wird_abgelehnt()
    {
        var device = NewDevice();

        var act = () => device.IssueEnrollmentCode("abc", Now);

        act.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("codeHash");
    }

    [Fact]
    public void Anmeldung_am_Geraet_wird_vermerkt()
    {
        var device = NewDevice();
        var userId = UserId.New();

        device.RecordSignIn(userId, Now);

        device.LastUserId.Should().Be(userId);
        device.LastSeenAt.Should().Be(Now);
    }

    [Fact]
    public void Start_PIN_gilt_nur_bis_zum_Ablauf()
    {
        var user = User.Create(UserId.New(), "l.lager", "Lena", "Lager", null);
        var validity = TimeSpan.FromDays(7);
        user.MaySignInWithPin(Now, validity).Should().BeFalse("ohne PIN");

        user.SetDevicePin("v2:381946", mustChange: true, Now);

        user.HasDevicePin.Should().BeTrue();
        user.MaySignInWithPin(Now.AddDays(7), validity).Should().BeTrue();
        user.IsStartPinExpired(Now.AddDays(7).AddMinutes(1), validity).Should().BeTrue();
        user.MaySignInWithPin(Now.AddDays(7).AddMinutes(1), validity).Should().BeFalse();

        // Eine selbst gewählte PIN läuft nicht ab.
        user.SetDevicePin("v2:381946", mustChange: false, Now);
        user.MaySignInWithPin(Now.AddDays(400), validity).Should().BeTrue();
    }

    [Fact]
    public void Gesperrter_Benutzer_darf_sich_nicht_mit_PIN_anmelden_und_ein_Erfolg_wird_abgelehnt()
    {
        var user = User.Create(UserId.New(), "l.lager", "Lena", "Lager", null);
        user.SetDevicePin("v2:381946", mustChange: false, Now);
        user.Lock();

        user.MaySignInWithPin(Now, TimeSpan.FromDays(7)).Should().BeFalse();
        var act = () => user.RegisterSuccessfulDeviceSignIn(Now, TimeSpan.FromDays(7));
        act.Should().Throw<BusinessRuleViolationException>();
    }

    [Fact]
    public void Erfolgreiche_Anmeldung_mit_PIN_setzt_die_Fehlversuche_zurueck_ohne_Passwort()
    {
        var user = User.Create(UserId.New(), "l.lager", "Lena", "Lager", null);
        user.SetDevicePin("v2:381946", mustChange: false, Now);
        user.RegisterFailedSignIn(Now, 5, TimeSpan.FromMinutes(15));

        user.RegisterSuccessfulDeviceSignIn(Now, TimeSpan.FromDays(7));

        user.HasPassword.Should().BeFalse();
        user.FailedSignInCount.Should().Be(0);
        user.LastSignInAt.Should().Be(Now);
    }

    [Fact]
    public void PIN_loeschen_entfernt_Hash_und_Start_Kennzeichen()
    {
        var user = User.Create(UserId.New(), "l.lager", "Lena", "Lager", null);
        user.SetDevicePin("v2:381946", mustChange: true, Now);

        user.ClearDevicePin();

        user.HasDevicePin.Should().BeFalse();
        user.DevicePinSetAt.Should().BeNull();
        user.DevicePinMustChange.Should().BeFalse();
    }

    [Fact]
    public void Sitzung_am_Geraet_traegt_das_Geraet()
    {
        var deviceId = SignInDeviceId.New();

        var session = Session.StartOnDevice(
            SessionId.New(), UserId.New(), TenantId.New(), SecretHash, Now, TimeSpan.FromHours(12), deviceId, "10.0.0.5", "Scanner");

        session.DeviceId.Should().Be(deviceId);
        session.IsDeviceSession.Should().BeTrue();
        session.ExpiresAt.Should().Be(Now.AddHours(12));

        var withoutDevice = () => Session.StartOnDevice(
            SessionId.New(), UserId.New(), TenantId.New(), SecretHash, Now, TimeSpan.FromHours(12), SignInDeviceId.Empty, null, null);
        withoutDevice.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("deviceId");
    }

    [Fact]
    public void Einmalcode_hat_acht_Zeichen_und_wird_grosszuegig_gelesen()
    {
        var (code, hash) = EnrollmentCodes.Create();

        code.Should().MatchRegex("^[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}$");
        EnrollmentCodes.HashOfInput(code).Should().Be(hash);
        EnrollmentCodes.HashOfInput(" " + code.ToLowerInvariant().Replace("-", " ", StringComparison.Ordinal) + " ").Should().Be(hash);
        EnrollmentCodes.Normalize("abcd-ef0l").Should().Be("ABCDEF01");
        EnrollmentCodes.Normalize("OIL2-3456").Should().Be("0112" + "3456");
        EnrollmentCodes.Normalize("ABCD-EFGU").Should().BeNull("U kommt nicht vor");
        EnrollmentCodes.Normalize("ABCD-EFG").Should().BeNull();
        EnrollmentCodes.Normalize(null).Should().BeNull();
    }
}
