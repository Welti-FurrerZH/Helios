using System.Globalization;
using FluentAssertions;
using Helios.Modules.Finance.Domain.Vat;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Finance.Tests.Vat;

public sealed class VatCodeTests
{
    private static readonly DateOnly Jan1 = new(2024, 1, 1);
    private static readonly DateOnly Dec31 = new(2024, 12, 31);
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    private static DateOnly Day(string iso) => DateOnly.ParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static VatCode Normal() => VatCode.Create(VatCodeId.New(), "Normalsatz", "USt81");

    [Fact]
    public void Create_normalisiert_Eingaben()
    {
        var code = VatCode.Create(VatCodeId.New(), "  Normalsatz ", " USt81 ", legacyId: 3);

        code.Name.Should().Be("Normalsatz");
        code.VatKey.Should().Be("USt81");
        code.LegacyId.Should().Be(3);
        code.Rates.Should().BeEmpty();
    }

    [Fact]
    public void Create_erlaubt_leere_Angaben_fuer_migrierte_Altdaten()
    {
        var code = VatCode.Create(VatCodeId.New(), null, null);

        code.Name.Should().BeEmpty();
        code.VatKey.Should().BeEmpty();
    }

    [Fact]
    public void Create_lehnt_leere_Id_ab()
    {
        var act = () => VatCode.Create(VatCodeId.Empty, "Normalsatz", "USt81");

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_lehnt_zu_lange_Angaben_ab()
    {
        var longName = () => VatCode.Create(VatCodeId.New(), new string('x', VatCode.NameMaxLength + 1), "USt81");
        var longKey = () => VatCode.Create(VatCodeId.New(), "Normalsatz", new string('x', VatCode.VatKeyMaxLength + 1));

        longName.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("finance.vat.name_too_long");
        longKey.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("finance.vat.vat_key_too_long");
    }

    [Fact]
    public void Change_aendert_die_Angaben_des_Codes()
    {
        var code = Normal();

        code.Change(" Normalsatz Inland ", " N81 ");

        code.Name.Should().Be("Normalsatz Inland");
        code.VatKey.Should().Be("N81");
    }

    [Fact]
    public void AddRate_fuegt_Satz_hinzu_und_rundet_auf_zwei_Stellen()
    {
        var code = Normal();

        var rate = code.AddRate(VatRateId.New(), " 8.1 % ", " USt81 ", 8.105m, Jan1, Dec31, legacyId: 14);

        code.Rates.Should().ContainSingle().Which.Should().BeSameAs(rate);
        rate.Label.Should().Be("8.1 %");
        rate.VatKey.Should().Be("USt81");
        rate.Percentage.Should().Be(8.11m, "kaufmännisch auf zwei Nachkommastellen gerundet");
        rate.ValidFrom.Should().Be(Jan1);
        rate.ValidTo.Should().Be(Dec31);
        rate.LegacyId.Should().Be(14);
        rate.IsDeleted.Should().BeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2.6)]
    [InlineData(100)]
    public void AddRate_erlaubt_Saetze_von_0_bis_100_Prozent(decimal percentage)
    {
        var code = Normal();

        var rate = code.AddRate(VatRateId.New(), null, null, percentage, Jan1, Dec31);

        rate.Percentage.Should().Be(percentage);
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(100.01)]
    [InlineData(-5)]
    public void AddRate_lehnt_Satz_ausserhalb_des_Bereichs_ab(decimal percentage)
    {
        var code = Normal();

        var act = () => code.AddRate(VatRateId.New(), null, null, percentage, Jan1, Dec31);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("finance.vat.percentage_out_of_range");
        code.Rates.Should().BeEmpty();
    }

    [Fact]
    public void AddRate_lehnt_Bis_vor_Von_ab()
    {
        var code = Normal();

        var act = () => code.AddRate(VatRateId.New(), null, null, 8.1m, Dec31, Jan1);

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void AddRate_lehnt_dieselbe_Id_zweimal_ab()
    {
        var code = Normal();
        var id = VatRateId.New();
        code.AddRate(id, null, null, 7.7m, new DateOnly(2018, 1, 1), new DateOnly(2023, 12, 31));

        var act = () => code.AddRate(id, null, null, 8.1m, Jan1, Dec31);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("finance.vat.rate_duplicate");
    }

    [Theory]
    [InlineData("2024-06-01", "2025-06-30")]
    [InlineData("2023-06-01", "2024-01-01")]
    [InlineData("2024-12-31", "2025-12-31")]
    [InlineData("2023-01-01", "2025-12-31")]
    [InlineData("2024-03-01", "2024-03-01")]
    public void AddRate_lehnt_ueberschneidende_Gueltigkeit_ab(string from, string to)
    {
        var code = Normal();
        code.AddRate(VatRateId.New(), null, null, 8.1m, Jan1, Dec31);

        var act = () => code.AddRate(VatRateId.New(), null, null, 7.7m, Day(from), Day(to));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("finance.vat.rate_period_overlap");
        code.Rates.Should().ContainSingle();
    }

    [Fact]
    public void AddRate_erlaubt_direkt_anschliessende_Gueltigkeit()
    {
        var code = Normal();
        code.AddRate(VatRateId.New(), null, null, 7.7m, new DateOnly(2018, 1, 1), new DateOnly(2023, 12, 31));

        code.AddRate(VatRateId.New(), null, null, 8.1m, Jan1, Dec31);

        code.ActiveRates.Should().HaveCount(2);
    }

    [Fact]
    public void Geloeschter_Satz_blockiert_keinen_neuen_Satz()
    {
        var code = Normal();
        var old = code.AddRate(VatRateId.New(), null, null, 7.7m, Jan1, Dec31);
        code.RemoveRate(old.Id, Now, "anna");

        code.AddRate(VatRateId.New(), null, null, 8.1m, Jan1, Dec31);

        code.ActiveRates.Should().ContainSingle().Which.Percentage.Should().Be(8.1m);
        code.Rates.Should().HaveCount(2, "der gelöschte Satz bleibt als Historie erhalten");
    }

    [Fact]
    public void ChangeRate_prueft_Ueberschneidung_ohne_den_Satz_selbst()
    {
        var code = Normal();
        var first = code.AddRate(VatRateId.New(), null, null, 7.7m, new DateOnly(2018, 1, 1), new DateOnly(2023, 12, 31));
        var second = code.AddRate(VatRateId.New(), null, null, 8.1m, Jan1, Dec31);

        code.ChangeRate(second.Id, "neu", "K", 8.2m, Jan1, new DateOnly(2025, 12, 31));
        var act = () => code.ChangeRate(second.Id, "neu", "K", 8.2m, new DateOnly(2023, 12, 31), Dec31);

        second.Percentage.Should().Be(8.2m);
        second.Label.Should().Be("neu");
        second.VatKey.Should().Be("K");
        second.ValidTo.Should().Be(new DateOnly(2025, 12, 31));
        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("finance.vat.rate_period_overlap");
        first.ValidTo.Should().Be(new DateOnly(2023, 12, 31));
    }

    [Fact]
    public void RateOn_liefert_den_am_Stichtag_gueltigen_Satz_einschliesslich_erstem_und_letztem_Tag()
    {
        var code = Normal();
        code.AddRate(VatRateId.New(), null, null, 7.7m, new DateOnly(2018, 1, 1), new DateOnly(2023, 12, 31));
        code.AddRate(VatRateId.New(), null, null, 8.1m, Jan1, Dec31);

        code.RateOn(new DateOnly(2023, 12, 31))!.Percentage.Should().Be(7.7m, "der letzte Tag gehört zur Gültigkeit");
        code.RateOn(Jan1)!.Percentage.Should().Be(8.1m, "der erste Tag gehört zur Gültigkeit");
        code.RateOn(new DateOnly(2024, 7, 15))!.Percentage.Should().Be(8.1m);
        code.RateOn(new DateOnly(2017, 12, 31)).Should().BeNull();
        code.RateOn(new DateOnly(2025, 1, 1)).Should().BeNull();
    }

    [Fact]
    public void RateOn_ignoriert_geloeschte_Saetze()
    {
        var code = Normal();
        var rate = code.AddRate(VatRateId.New(), null, null, 8.1m, Jan1, Dec31);
        code.RemoveRate(rate.Id, Now, "anna");

        code.RateOn(new DateOnly(2024, 7, 15)).Should().BeNull();
    }

    [Fact]
    public void RemoveRate_lehnt_unbekannten_oder_bereits_geloeschten_Satz_ab()
    {
        var code = Normal();
        var rate = code.AddRate(VatRateId.New(), null, null, 8.1m, Jan1, Dec31);
        code.RemoveRate(rate.Id, Now, "anna");

        var again = () => code.RemoveRate(rate.Id, Now, "anna");
        var unknown = () => code.RemoveRate(VatRateId.New(), Now, "anna");

        again.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("finance.vat.rate_not_found");
        unknown.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("finance.vat.rate_not_found");
        rate.DeletedAt.Should().Be(Now);
        rate.DeletedBy.Should().Be("anna");
    }

    [Fact]
    public void RemoveAllRates_loescht_alle_aktiven_Saetze()
    {
        var code = Normal();
        code.AddRate(VatRateId.New(), null, null, 7.7m, new DateOnly(2018, 1, 1), new DateOnly(2023, 12, 31));
        code.AddRate(VatRateId.New(), null, null, 8.1m, Jan1, Dec31);

        code.RemoveAllRates(Now, "anna");

        code.ActiveRates.Should().BeEmpty();
        code.Rates.Should().HaveCount(2).And.OnlyContain(rate => rate.IsDeleted && rate.DeletedBy == "anna");
    }
}
