using FluentAssertions;
using Helios.Modules.SystemAdmin.Application.Identity.Devices;

namespace Helios.Modules.SystemAdmin.Tests.Devices;

/// <summary>WR-S02: Regeln der PIN. Alle PINs sind erfunden.</summary>
public sealed class DevicePinPolicyTests
{
    [Theory]
    [InlineData("381946")]
    [InlineData("024680")]
    [InlineData("112233")]
    [InlineData("123457")]
    public void Gueltige_PIN_hat_keinen_Einwand(string pin) =>
        DevicePinPolicy.Validate(pin, 6, personnelNumber: 4711).Should().BeNull();

    [Theory]
    [InlineData("")]
    [InlineData("38194")]
    [InlineData("3819467")]
    public void Falsche_Laenge_wird_abgelehnt(string pin) =>
        DevicePinPolicy.Validate(pin, 6, null).Should().Be(DevicePinPolicy.RuleLength);

    [Theory]
    [InlineData("38a946")]
    [InlineData("38 946")]
    [InlineData("\x0663\x0668\x0661\x0669\x0664\x0666")]
    public void Nur_Ziffern_0_bis_9(string pin) =>
        DevicePinPolicy.Validate(pin, 6, null).Should().Be(DevicePinPolicy.RuleDigitsOnly);

    [Theory]
    [InlineData("000000")]
    [InlineData("777777")]
    public void Lauter_gleiche_Ziffern_werden_abgelehnt(string pin) =>
        DevicePinPolicy.Validate(pin, 6, null).Should().Be(DevicePinPolicy.RuleRepeated);

    [Theory]
    [InlineData("123456")]
    [InlineData("456789")]
    [InlineData("654321")]
    [InlineData("890123")]
    [InlineData("210987")]
    public void Auf_oder_absteigende_Folge_wird_abgelehnt(string pin) =>
        DevicePinPolicy.Validate(pin, 6, null).Should().Be(DevicePinPolicy.RuleSequence);

    [Theory]
    [InlineData("004711", 4711)]
    [InlineData("471108", 471108)]
    public void Die_Personal_Nr_ist_keine_PIN_auch_nicht_mit_fuehrenden_Nullen(string pin, int personnelNumber) =>
        DevicePinPolicy.Validate(pin, 6, personnelNumber).Should().Be(DevicePinPolicy.RulePersonnelNumber);

    [Fact]
    public void Ohne_Personal_Nr_gilt_nur_der_Rest_der_Regeln() =>
        DevicePinPolicy.Validate("004711", 6, null).Should().BeNull();

    [Fact]
    public void Eingestellte_Laenge_gilt_zwischen_6_und_12_Ziffern()
    {
        DevicePinPolicy.Validate("38194602", 8, null).Should().BeNull();
        DevicePinPolicy.Validate("381946", 8, null).Should().Be(DevicePinPolicy.RuleLength);

        // Weniger als sechs Ziffern lässt die Regel nicht zu, auch wenn so eingestellt.
        DevicePinPolicy.Validate("3819", 4, null).Should().Be(DevicePinPolicy.RuleLength);
        DevicePinPolicy.Validate("381946", 4, null).Should().BeNull();
    }

    [Fact]
    public void Meldungen_nennen_die_Regel_aber_nie_die_PIN()
    {
        DevicePinPolicy.MessageFor(DevicePinPolicy.RuleLength, 6).Should().Be("Die PIN muss aus genau 6 Ziffern bestehen.");
        DevicePinPolicy.MessageFor(DevicePinPolicy.RuleSequence, 6).Should().Contain("Folge");
        DevicePinPolicy.MessageFor(DevicePinPolicy.RulePersonnelNumber, 6).Should().Be("Die PIN darf nicht die Personal-Nr. sein.");
    }
}
