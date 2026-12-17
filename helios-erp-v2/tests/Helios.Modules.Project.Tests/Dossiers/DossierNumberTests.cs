using FluentAssertions;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Project.Tests.Dossiers;

/// <summary>Aufbau, Grenzen und Darstellung der Dossiernummer (Entwurf 3.6, 4.6).</summary>
public sealed class DossierNumberTests
{
    [Fact]
    public void Beispiel_des_Entwurfs_14_11_2026_Sparte_4_dritte_Vergabe()
    {
        var prefix = DossierNumber.Prefix(new DateOnly(2026, 11, 14), 4);

        prefix.Should().Be(2_261_104);
        DossierNumber.Compose(prefix, 3).Should().Be(2_261_104_003);
        DossierNumber.Format(2_261_104_003).Should().Be("226.11.04.003");
    }

    [Theory]
    [InlineData(2009, 1, 0, 2_090_100)]
    [InlineData(2026, 12, 99, 2_261_299)]
    [InlineData(2030, 5, 7, 2_300_507)]
    [InlineData(2100, 2, 10, 2_000_210)]
    public void Der_Nummernkreis_ist_2_Jahr_Monat_Sparte(int year, int month, int branch, long expected)
    {
        DossierNumber.Prefix(new DateOnly(year, month, 28), branch).Should().Be(expected);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(99)]
    public void Sparten_0_und_99_passen_in_die_Nummer(int branch)
    {
        var act = () => DossierNumber.Prefix(new DateOnly(2026, 11, 1), branch);

        act.Should().NotThrow();
    }

    [Theory]
    [InlineData(100)]
    [InlineData(-1)]
    public void Sparten_ausserhalb_0_bis_99_sind_eine_Regelverletzung(int branch)
    {
        var act = () => DossierNumber.Prefix(new DateOnly(2026, 11, 1), branch);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(DossierNumber.BranchNumberOutOfRangeRule);
    }

    [Fact]
    public void Laufnummer_999_ist_die_letzte_des_Kreises()
    {
        DossierNumber.Compose(2_261_104, 999).Should().Be(2_261_104_999);
        DossierNumber.Compose(2_261_104, 1).Should().Be(2_261_104_001);
    }

    [Fact]
    public void Laufnummer_1000_meldet_den_vollen_Nummernkreis()
    {
        var act = () => DossierNumber.Compose(2_261_104, 1000);

        var exception = act.Should().Throw<BusinessRuleViolationException>().Which;
        exception.Rule.Should().Be(DossierNumber.NumberRangeExhaustedRule);
        exception.Message.Should().Contain("226.11.04");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Laufnummern_unter_1_sind_ungueltig(int serial)
    {
        var act = () => DossierNumber.Compose(2_261_104, serial);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(DossierNumber.NumberInvalidRule);
    }

    [Theory]
    [InlineData(1_999_999)]
    [InlineData(3_000_000)]
    public void Ein_Nummernkreis_ausserhalb_2000000_bis_2999999_ist_ungueltig(long prefix)
    {
        var compose = () => DossierNumber.Compose(prefix, 1);
        var range = () => DossierNumber.Range(prefix);

        compose.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(DossierNumber.NumberInvalidRule);
        range.Should().Throw<BusinessRuleViolationException>();
    }

    [Fact]
    public void Der_Kreis_reicht_wie_im_Original_von_000_bis_999()
    {
        DossierNumber.Range(2_261_104).Should().Be((2_261_104_000L, 2_261_104_999L));
    }

    [Theory]
    [InlineData(2_261_104_003L, "226.11.04.003")]
    [InlineData(2_090_100_012L, "209.01.00.012")]
    [InlineData(12345L, "12345")]
    [InlineData(7L, "7")]
    [InlineData(123456L, "123.45.6")]
    [InlineData(1234567L, "123.45.67")]
    [InlineData(2026303L, "202.63.03")]
    [InlineData(12345678L, "123.45.67.8")]
    [InlineData(30020261878L, "300.20.26.1878")]
    [InlineData(0L, "")]
    [InlineData(-3L, "")]
    public void Darstellung_wie_udf_PROJ_FormatProjectNo(long number, string expected)
    {
        DossierNumber.Format(number).Should().Be(expected);
    }

    [Theory]
    [InlineData(123456L)]
    [InlineData(1234567L)]
    public void Kuerzere_Nummern_enden_ohne_Punkt_wie_formatDossierNumber_A137(long number)
    {
        // Das Original (udf_PROJ_FormatProjectNo) hängt den Punkt vor dem leeren Rest an («123.45.67.»);
        // Helios lässt leere Teile weg, wie die Oberfläche.
        DossierNumber.Format(number).Should().NotEndWith(".");
    }

    [Fact]
    public void Ohne_Nummer_ist_die_Darstellung_leer()
    {
        DossierNumber.Format((long?)null).Should().BeEmpty();
        DossierNumber.Format((long?)2_261_104_003).Should().Be("226.11.04.003");
    }
}
