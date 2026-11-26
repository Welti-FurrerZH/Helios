using FluentAssertions;
using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Application;

public sealed class PasswordPolicyTests
{
    private static readonly AuthOptions Options = new() { PasswordMinLength = 12 };

    private static User UserNamed(string userName) => User.Create(UserId.New(), userName, "Max", "Muster", null);

    // ---- Länge -----------------------------------------------------------

    [Theory]
    [InlineData(1, false)]
    [InlineData(11, false)]
    [InlineData(12, true)]
    [InlineData(13, true)]
    public void Check_verlangt_die_Mindestlaenge(int length, bool accepted)
    {
        var complaint = PasswordPolicy.Check(new string('x', length), UserNamed("m.muster"), Options);

        (complaint is null).Should().Be(accepted);
    }

    [Fact]
    public void Check_nennt_in_der_Beanstandung_die_verlangte_Mindestlaenge()
    {
        var complaint = PasswordPolicy.Check("zu kurz", UserNamed("m.muster"), Options);

        complaint.Should().Contain("mindestens 12 Zeichen");
    }

    [Theory]
    [InlineData(7, false)]
    [InlineData(8, true)]
    public void Check_nimmt_die_Mindestlaenge_aus_den_Einstellungen(int length, bool accepted)
    {
        var options = new AuthOptions { PasswordMinLength = 8 };

        var complaint = PasswordPolicy.Check(new string('x', length), UserNamed("m.muster"), options);

        (complaint is null).Should().Be(accepted);
    }

    [Theory]
    [InlineData(127, true)]
    [InlineData(128, true)]
    [InlineData(129, false)]
    public void Check_laesst_hoechstens_128_Zeichen_zu(int length, bool accepted)
    {
        PasswordPolicy.MaxLength.Should().Be(128);

        var complaint = PasswordPolicy.Check(new string('x', length), UserNamed("m.muster"), Options);

        (complaint is null).Should().Be(accepted);
    }

    [Fact]
    public void Check_nennt_in_der_Beanstandung_die_Hoechstlaenge()
    {
        var complaint = PasswordPolicy.Check(new string('x', 129), UserNamed("m.muster"), Options);

        complaint.Should().Contain("höchstens 128 Zeichen");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("                ")]
    public void Check_lehnt_fehlendes_oder_leeres_Passwort_ab(string? password)
    {
        var complaint = PasswordPolicy.Check(password, UserNamed("m.muster"), Options);

        complaint.Should().NotBeNull();
    }

    // ---- Benutzername im Passwort ----------------------------------------

    [Theory]
    [InlineData("Xy-m.muster-2026")]
    [InlineData("Xy-M.MUSTER-2026")]
    [InlineData("m.Muster-2026-Xy")]
    [InlineData("2026-Xy-M.mUsTeR")]
    public void Check_lehnt_Passwort_mit_dem_Benutzernamen_ohne_Ruecksicht_auf_Gross_und_Kleinschreibung_ab(string password)
    {
        var complaint = PasswordPolicy.Check(password, UserNamed("m.muster"), Options);

        complaint.Should().Be("Das Passwort darf den Benutzernamen nicht enthalten.");
    }

    [Fact]
    public void Check_vergleicht_mit_dem_Benutzernamen_auch_wenn_dieser_gross_geschrieben_ist()
    {
        var complaint = PasswordPolicy.Check("xy-m.muster-2026", UserNamed("M.Muster"), Options);

        complaint.Should().NotBeNull();
    }

    [Theory]
    [InlineData("Xy-m_muster-2026")]
    [InlineData("Xy-muster.m-2026")]
    public void Check_laesst_Passwort_ohne_den_Benutzernamen_zu(string password)
    {
        var complaint = PasswordPolicy.Check(password, UserNamed("m.muster"), Options);

        complaint.Should().BeNull();
    }

    [Theory]
    [InlineData("a", "a-a-a-a-a-a-a")]
    [InlineData("ab", "ab-ab-ab-ab-ab")]
    [InlineData("AB", "ab-ab-ab-ab-ab")]
    public void Check_wendet_die_Regel_zum_Benutzernamen_bei_weniger_als_drei_Zeichen_nicht_an(string userName, string password)
    {
        var complaint = PasswordPolicy.Check(password, UserNamed(userName), Options);

        complaint.Should().BeNull("ein so kurzer Name käme in fast jedem Passwort vor");
    }

    [Theory]
    [InlineData("abc", "abc-abc-abc-abc")]
    [InlineData("abc", "ABC-ABC-ABC-ABC")]
    [InlineData("ABC", "xyz-xyz-xyz-abc")]
    public void Check_wendet_die_Regel_zum_Benutzernamen_ab_drei_Zeichen_an(string userName, string password)
    {
        var complaint = PasswordPolicy.Check(password, UserNamed(userName), Options);

        complaint.Should().Be("Das Passwort darf den Benutzernamen nicht enthalten.");
    }

    // ---- Reihenfolge der Prüfungen ---------------------------------------

    [Fact]
    public void Check_beanstandet_zuerst_die_Laenge_und_erst_dann_den_Benutzernamen()
    {
        var complaint = PasswordPolicy.Check("m.muster", UserNamed("m.muster"), Options);

        complaint.Should().Contain("mindestens 12 Zeichen");
    }
}
