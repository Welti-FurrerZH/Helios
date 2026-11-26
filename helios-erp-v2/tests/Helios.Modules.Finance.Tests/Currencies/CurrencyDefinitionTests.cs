using FluentAssertions;
using Helios.Modules.Finance.Domain.Currencies;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Finance.Tests.Currencies;

public sealed class CurrencyDefinitionTests
{
    private static readonly DateOnly Jan1 = new(2026, 1, 1);
    private static readonly DateOnly Dec31 = new(2026, 12, 31);
    private static readonly DateTimeOffset Now = new(2026, 11, 11, 10, 0, 0, TimeSpan.Zero);

    private static CurrencyDefinition Euro() =>
        CurrencyDefinition.Create(CurrencyDefinitionId.New(), "Euro", "eur", "€", false, 0.9428m, Jan1, Dec31);

    [Fact]
    public void Create_normalisiert_Eingaben()
    {
        var currency = CurrencyDefinition.Create(
            CurrencyDefinitionId.New(), "  Euro ", " eur ", " € ", false, 0.94285m, Jan1, Dec31, legacyId: 2);

        currency.Name.Should().Be("Euro");
        currency.IsoCode.Should().Be("EUR");
        currency.Symbol.Should().Be("€");
        currency.Rate.Should().Be(0.9429m, "kaufmännisch auf vier Nachkommastellen gerundet");
        currency.LegacyId.Should().Be(2);
        currency.Rates.Should().BeEmpty();
    }

    [Fact]
    public void Create_erlaubt_leere_Bezeichnung_fuer_migrierte_Altdaten()
    {
        var currency = CurrencyDefinition.Create(CurrencyDefinitionId.New(), null, null, null, false, 1m, Jan1, Jan1);

        currency.Name.Should().BeEmpty();
        currency.IsoCode.Should().BeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.00004)]
    [InlineData(-1)]
    [InlineData(1_000_000)]
    public void Create_lehnt_Kurs_ausserhalb_des_Bereichs_ab(decimal rate)
    {
        var act = () => CurrencyDefinition.Create(CurrencyDefinitionId.New(), "Euro", "EUR", "€", false, rate, Jan1, Dec31);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("finance.currency.rate_out_of_range");
    }

    [Fact]
    public void Create_lehnt_Bis_vor_Von_ab()
    {
        var act = () => CurrencyDefinition.Create(CurrencyDefinitionId.New(), "Euro", "EUR", "€", false, 1m, Dec31, Jan1);

        act.Should().Throw<InvalidValueObjectException>();
    }

    [Fact]
    public void Create_lehnt_zu_langen_ISO_Code_ab()
    {
        var act = () => CurrencyDefinition.Create(CurrencyDefinitionId.New(), "Euro", "EURO", "€", false, 1m, Jan1, Dec31);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("finance.currency.iso_code_too_long");
    }

    [Fact]
    public void AddRate_fuegt_Periode_hinzu()
    {
        var currency = Euro();

        var rate = currency.AddRate(ExchangeRateId.New(), "EUR", 0.95m, Jan1, new DateOnly(2026, 6, 30), legacyId: 14);

        currency.Rates.Should().ContainSingle().Which.Should().BeSameAs(rate);
        rate.Rate.Should().Be(0.95m);
        rate.LegacyId.Should().Be(14);
        rate.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public void AddRate_lehnt_ueberschneidende_Periode_ab()
    {
        var currency = Euro();
        currency.AddRate(ExchangeRateId.New(), "EUR", 0.95m, Jan1, new DateOnly(2026, 6, 30));

        var act = () => currency.AddRate(ExchangeRateId.New(), "EUR", 0.96m, new DateOnly(2026, 6, 30), Dec31);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("finance.currency.rate_period_overlap");
    }

    [Fact]
    public void AddRate_erlaubt_direkt_anschliessende_Periode()
    {
        var currency = Euro();
        currency.AddRate(ExchangeRateId.New(), "EUR", 0.95m, Jan1, new DateOnly(2026, 6, 30));

        currency.AddRate(ExchangeRateId.New(), "EUR", 0.96m, new DateOnly(2026, 7, 1), Dec31);

        currency.ActiveRates.Should().HaveCount(2);
    }

    [Fact]
    public void Geloeschte_Periode_blockiert_keine_neue_Periode()
    {
        var currency = Euro();
        var old = currency.AddRate(ExchangeRateId.New(), "EUR", 0.95m, Jan1, Dec31);
        currency.RemoveRate(old.Id, Now, "tester");

        currency.AddRate(ExchangeRateId.New(), "EUR", 0.96m, Jan1, Dec31);

        currency.Rates.Should().HaveCount(2, "die gelöschte Periode bleibt als Historie erhalten");
        currency.ActiveRates.Should().ContainSingle().Which.Rate.Should().Be(0.96m);
    }

    [Fact]
    public void ChangeRate_prueft_Ueberschneidung_ohne_die_Periode_selbst()
    {
        var currency = Euro();
        var first = currency.AddRate(ExchangeRateId.New(), "EUR", 0.95m, Jan1, new DateOnly(2026, 6, 30));
        currency.AddRate(ExchangeRateId.New(), "EUR", 0.96m, new DateOnly(2026, 7, 1), Dec31);

        currency.ChangeRate(first.Id, "EUR", 0.97m, Jan1, new DateOnly(2026, 5, 31));
        first.Rate.Should().Be(0.97m);
        first.ValidTo.Should().Be(new DateOnly(2026, 5, 31));

        var act = () => currency.ChangeRate(first.Id, "EUR", 0.97m, Jan1, new DateOnly(2026, 7, 1));
        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("finance.currency.rate_period_overlap");
    }

    [Fact]
    public void RateOn_liefert_Kurs_der_am_Stichtag_gueltigen_Periode()
    {
        var currency = Euro();
        currency.AddRate(ExchangeRateId.New(), "EUR", 0.95m, Jan1, new DateOnly(2026, 6, 30));
        currency.AddRate(ExchangeRateId.New(), "EUR", 0.96m, new DateOnly(2026, 7, 1), Dec31);

        currency.RateOn(Jan1).Should().Be(0.95m, "der erste Tag gehört zur Periode");
        currency.RateOn(new DateOnly(2026, 6, 30)).Should().Be(0.95m, "der letzte Tag gehört zur Periode");
        currency.RateOn(new DateOnly(2026, 7, 1)).Should().Be(0.96m);
        currency.RateOn(new DateOnly(2027, 1, 1)).Should().BeNull("keine Periode deckt den Stichtag ab");
    }

    [Fact]
    public void RateOn_ignoriert_geloeschte_Perioden_und_den_eigenen_Kurs_der_Waehrung()
    {
        var currency = Euro();
        var rate = currency.AddRate(ExchangeRateId.New(), "EUR", 0.95m, Jan1, Dec31);
        currency.RemoveRate(rate.Id, Now, "tester");

        currency.RateOn(Jan1).Should().BeNull();
        rate.IsDeleted.Should().BeTrue();
        rate.DeletedBy.Should().Be("tester");
        rate.DeletedAt.Should().Be(Now);
    }

    [Fact]
    public void RemoveRate_lehnt_unbekannte_oder_bereits_geloeschte_Periode_ab()
    {
        var currency = Euro();
        var rate = currency.AddRate(ExchangeRateId.New(), "EUR", 0.95m, Jan1, Dec31);
        currency.RemoveRate(rate.Id, Now, "tester");

        var again = () => currency.RemoveRate(rate.Id, Now, "tester");
        var unknown = () => currency.RemoveRate(ExchangeRateId.New(), Now, "tester");

        again.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("finance.currency.rate_not_found");
        unknown.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("finance.currency.rate_not_found");
    }

    [Fact]
    public void RemoveAllRates_loescht_alle_aktiven_Perioden()
    {
        var currency = Euro();
        currency.AddRate(ExchangeRateId.New(), "EUR", 0.95m, Jan1, new DateOnly(2026, 6, 30));
        currency.AddRate(ExchangeRateId.New(), "EUR", 0.96m, new DateOnly(2026, 7, 1), Dec31);

        currency.RemoveAllRates(Now, "tester");

        currency.ActiveRates.Should().BeEmpty();
        currency.Rates.Should().HaveCount(2).And.OnlyContain(rate => rate.IsDeleted);
    }

    [Fact]
    public void Change_aendert_die_Angaben_der_Waehrung()
    {
        var currency = Euro();

        currency.Change("Euro (neu)", "eur", "EUR", true, 1.05m, Jan1, Dec31);

        currency.Name.Should().Be("Euro (neu)");
        currency.Symbol.Should().Be("EUR");
        currency.IsBaseCurrency.Should().BeTrue();
        currency.Rate.Should().Be(1.05m);
    }

    // ---- Genau eine Hauswährung (Entscheid C-005) -------------------------

    [Fact]
    public void Change_kann_das_Kennzeichen_Hauswaehrung_nicht_abwaehlen()
    {
        var currency = CurrencyDefinition.Create(CurrencyDefinitionId.New(), "Schweizer Franken", "CHF", "Fr.", true, 1m, Jan1, Dec31);

        var act = () => currency.Change("Franken", "CHF", "Fr.", false, 1m, Jan1, Dec31);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(CurrencyDefinition.BaseCurrencyRequiredRule);
        currency.IsBaseCurrency.Should().BeTrue();
        currency.Name.Should().Be("Schweizer Franken", "die Währung bleibt unverändert");
    }

    [Fact]
    public void ReleaseBaseCurrency_gibt_das_Kennzeichen_ab()
    {
        var currency = CurrencyDefinition.Create(CurrencyDefinitionId.New(), "Schweizer Franken", "CHF", "Fr.", true, 1m, Jan1, Dec31);

        currency.ReleaseBaseCurrency();

        currency.IsBaseCurrency.Should().BeFalse();
        currency.Name.Should().Be("Schweizer Franken");
    }

    [Fact]
    public void EnsureCanBeDeleted_lehnt_nur_die_Hauswaehrung_ab()
    {
        var franc = CurrencyDefinition.Create(CurrencyDefinitionId.New(), "Schweizer Franken", "CHF", "Fr.", true, 1m, Jan1, Dec31);
        var euro = Euro();

        var act = () => franc.EnsureCanBeDeleted();

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(CurrencyDefinition.BaseCurrencyNotDeletableRule);
        euro.Invoking(currency => currency.EnsureCanBeDeleted()).Should().NotThrow();
    }
}
