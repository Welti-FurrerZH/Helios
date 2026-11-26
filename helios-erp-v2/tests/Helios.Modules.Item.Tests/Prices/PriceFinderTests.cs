using System.Globalization;
using FluentAssertions;
using Helios.Modules.Item.Domain.Prices;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Item.Tests.Prices;

/// <summary>
/// Regeln der Preisfindung (Altsystem: <c>udf_ITEM_GetItemPrice</c>) und der Rundung.
/// </summary>
public sealed class PriceFinderTests
{
    private static readonly PriceListId CustomerList = PriceListId.New();
    private static readonly PriceListId DefaultList = PriceListId.New();
    private static readonly PriceListId OtherList = PriceListId.New();

    private static readonly DateOnly Jan1 = new(2026, 1, 1);
    private static readonly DateOnly Dec31 = new(2026, 12, 31);
    private static readonly DateOnly Mid = new(2026, 6, 15);

    private static PriceCandidate Candidate(PriceListId list, DateOnly from, DateOnly to, decimal price, PriceListPeriodId? period = null) =>
        new(list, period ?? PriceListPeriodId.New(), from, to, price);

    private static PriceRequest Request(
        DateOnly date,
        PriceListId? list = null,
        PriceListId? fallback = null,
        decimal quantity = 1m,
        decimal? rate = null,
        DateOnly? fallbackDate = null) =>
        new()
        {
            Date = date,
            PriceListId = list,
            FallbackPriceListId = fallback,
            FallbackDate = fallbackDate,
            Quantity = quantity,
            ExchangeRate = rate,
        };

    private static decimal Dec(string text) => decimal.Parse(text, CultureInfo.InvariantCulture);

    // ----- Preisliste und Gültigkeit -------------------------------------------------------

    [Fact]
    public void Preis_stammt_aus_der_Periode_der_Preisliste_die_den_Stichtag_einschliesst()
    {
        var period = PriceListPeriodId.New();
        var candidates = new[]
        {
            Candidate(CustomerList, new DateOnly(2025, 1, 1), new DateOnly(2025, 12, 31), 90m),
            Candidate(CustomerList, Jan1, Dec31, 100m, period),
            Candidate(CustomerList, new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31), 110m),
        };

        var quote = PriceFinder.Find(Request(Mid, CustomerList, DefaultList), candidates);

        quote.HasPrice.Should().BeTrue();
        quote.Source.Should().Be(PriceSource.PriceList);
        quote.PriceListId.Should().Be(CustomerList);
        quote.PeriodId.Should().Be(period);
        quote.ValidFrom.Should().Be(Jan1);
        quote.ValidTo.Should().Be(Dec31);
        quote.UnitPrice.Should().Be(100m);
        quote.UnitPriceForeign.Should().Be(100m);
        quote.ExchangeRate.Should().Be(1m);
        quote.Amount.Should().Be(100m);
    }

    [Fact]
    public void Von_und_Bis_Datum_zaehlen_mit()
    {
        var candidates = new[] { Candidate(CustomerList, Jan1, Dec31, 100m) };

        PriceFinder.Find(Request(Jan1, CustomerList), candidates).UnitPrice.Should().Be(100m);
        PriceFinder.Find(Request(Dec31, CustomerList), candidates).UnitPrice.Should().Be(100m);
        PriceFinder.Find(Request(Jan1.AddDays(-1), CustomerList), candidates).HasPrice.Should().BeFalse();
        PriceFinder.Find(Request(Dec31.AddDays(1), CustomerList), candidates).HasPrice.Should().BeFalse();
    }

    [Fact]
    public void Periode_von_einem_Tag_gilt_an_diesem_Tag()
    {
        var candidates = new[] { Candidate(CustomerList, Mid, Mid, 12.5m) };

        PriceFinder.Find(Request(Mid, CustomerList), candidates).UnitPrice.Should().Be(12.5m);
    }

    [Fact]
    public void Preise_anderer_Preislisten_werden_nicht_beachtet()
    {
        var candidates = new[] { Candidate(OtherList, Jan1, Dec31, 77m) };

        var quote = PriceFinder.Find(Request(Mid, CustomerList, DefaultList), candidates);

        quote.HasPrice.Should().BeFalse();
        quote.Source.Should().Be(PriceSource.None);
    }

    [Fact]
    public void Ohne_Preis_sind_alle_Betraege_null_und_Menge_und_Kurs_bleiben_erhalten()
    {
        var quote = PriceFinder.Find(Request(Mid, CustomerList, DefaultList, quantity: 4m, rate: 0.95m), []);

        quote.HasPrice.Should().BeFalse();
        quote.PriceListId.Should().BeNull();
        quote.PeriodId.Should().BeNull();
        quote.ValidFrom.Should().BeNull();
        quote.UnitPrice.Should().Be(0m);
        quote.UnitPriceForeign.Should().Be(0m);
        quote.Amount.Should().Be(0m);
        quote.AmountForeign.Should().Be(0m);
        quote.Quantity.Should().Be(4m);
        quote.ExchangeRate.Should().Be(0.95m);
    }

    [Fact]
    public void Ohne_Preisliste_und_ohne_Standardpreisliste_gibt_es_keinen_Preis()
    {
        var candidates = new[] { Candidate(CustomerList, Jan1, Dec31, 100m) };

        PriceFinder.Find(Request(Mid), candidates).HasPrice.Should().BeFalse();
        PriceFinder.Find(Request(Mid, PriceListId.Empty, PriceListId.Empty), candidates).HasPrice.Should().BeFalse();
    }

    // ----- Standardpreisliste --------------------------------------------------------------

    [Fact]
    public void Fehlt_der_Preis_in_der_Preisliste_gilt_die_Standardpreisliste()
    {
        var candidates = new[] { Candidate(DefaultList, Jan1, Dec31, 80m) };

        var quote = PriceFinder.Find(Request(Mid, CustomerList, DefaultList), candidates);

        quote.Source.Should().Be(PriceSource.FallbackPriceList);
        quote.PriceListId.Should().Be(DefaultList);
        quote.UnitPrice.Should().Be(80m);
    }

    [Fact]
    public void Ein_Preis_von_null_gilt_wie_ein_fehlender_Preis()
    {
        var candidates = new[]
        {
            Candidate(CustomerList, Jan1, Dec31, 0m),
            Candidate(DefaultList, Jan1, Dec31, 80m),
        };

        var quote = PriceFinder.Find(Request(Mid, CustomerList, DefaultList), candidates);

        quote.Source.Should().Be(PriceSource.FallbackPriceList);
        quote.UnitPrice.Should().Be(80m);
    }

    [Fact]
    public void Kundenpreisliste_geht_der_Standardpreisliste_vor()
    {
        var candidates = new[]
        {
            Candidate(DefaultList, Jan1, Dec31, 80m),
            Candidate(CustomerList, Jan1, Dec31, 70m),
        };

        var quote = PriceFinder.Find(Request(Mid, CustomerList, DefaultList), candidates);

        quote.Source.Should().Be(PriceSource.PriceList);
        quote.UnitPrice.Should().Be(70m);
    }

    [Fact]
    public void Ohne_Preisliste_des_Belegs_gilt_die_Standardpreisliste()
    {
        var candidates = new[] { Candidate(DefaultList, Jan1, Dec31, 80m) };

        var quote = PriceFinder.Find(Request(Mid, fallback: DefaultList), candidates);

        quote.Source.Should().Be(PriceSource.FallbackPriceList);
        quote.UnitPrice.Should().Be(80m);
    }

    [Fact]
    public void Standardpreisliste_wird_am_Stichtag_gesucht_nicht_am_Tagesdatum()
    {
        // Die Standardpreisliste kennt den Artikel erst ab 2027; der Beleg ist von 2026.
        var candidates = new[] { Candidate(DefaultList, new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31), 80m) };

        PriceFinder.Find(Request(Mid, CustomerList, DefaultList), candidates).HasPrice.Should().BeFalse();
    }

    [Fact]
    public void Aufrufer_kann_fuer_die_Standardpreisliste_ein_anderes_Datum_vorgeben()
    {
        // Verhalten des Altsystems: dort gilt für die Standardpreisliste das Tagesdatum.
        var today = new DateOnly(2027, 3, 1);
        var candidates = new[] { Candidate(DefaultList, new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31), 80m) };

        var quote = PriceFinder.Find(Request(Mid, CustomerList, DefaultList, fallbackDate: today), candidates);

        quote.Source.Should().Be(PriceSource.FallbackPriceList);
        quote.UnitPrice.Should().Be(80m);
    }

    [Fact]
    public void Ist_die_Standardpreisliste_dieselbe_Liste_bleibt_es_bei_keinem_Preis()
    {
        var candidates = new[] { Candidate(CustomerList, Jan1, Dec31, 0m) };

        PriceFinder.Find(Request(Mid, CustomerList, CustomerList), candidates).HasPrice.Should().BeFalse();
    }

    [Fact]
    public void Ein_negativer_Preis_ist_ein_Preis()
    {
        var candidates = new[]
        {
            Candidate(CustomerList, Jan1, Dec31, -15m),
            Candidate(DefaultList, Jan1, Dec31, 80m),
        };

        var quote = PriceFinder.Find(Request(Mid, CustomerList, DefaultList, quantity: 2m), candidates);

        quote.Source.Should().Be(PriceSource.PriceList);
        quote.UnitPrice.Should().Be(-15m);
        quote.Amount.Should().Be(-30m);
    }

    // ----- Überschneidungen (berichtigt: eindeutig statt zufällig) ---------------------------

    [Fact]
    public void Bei_ueberschneidenden_Perioden_gewinnt_das_juengste_Von_Datum()
    {
        var candidates = new[]
        {
            Candidate(CustomerList, Jan1, Dec31, 100m),
            Candidate(CustomerList, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30), 85m),
            Candidate(CustomerList, new DateOnly(2026, 3, 1), Dec31, 95m),
        };

        PriceFinder.Find(Request(Mid, CustomerList), candidates).UnitPrice.Should().Be(85m);
        PriceFinder.Find(Request(Mid, CustomerList), Enumerable.Reverse(candidates)).UnitPrice.Should().Be(85m);
        PriceFinder.Find(Request(new DateOnly(2026, 4, 1), CustomerList), candidates).UnitPrice.Should().Be(95m);
        PriceFinder.Find(Request(new DateOnly(2026, 2, 1), CustomerList), candidates).UnitPrice.Should().Be(100m);
    }

    [Fact]
    public void Bei_gleichem_Von_Datum_gewinnt_das_fruehere_Bis_Datum_dann_die_kleinere_Id()
    {
        var first = PriceListPeriodId.From(new Guid("00000000-0000-0000-0000-000000000001"));
        var second = PriceListPeriodId.From(new Guid("00000000-0000-0000-0000-000000000002"));

        var differentEnd = new[]
        {
            Candidate(CustomerList, Jan1, Dec31, 100m),
            Candidate(CustomerList, Jan1, new DateOnly(2026, 6, 30), 60m),
        };
        var sameRange = new[]
        {
            Candidate(CustomerList, Jan1, Dec31, 20m, second),
            Candidate(CustomerList, Jan1, Dec31, 10m, first),
        };

        PriceFinder.Find(Request(Mid, CustomerList), differentEnd).UnitPrice.Should().Be(60m);
        PriceFinder.Find(Request(Mid, CustomerList), sameRange).UnitPrice.Should().Be(10m);
        PriceFinder.Find(Request(Mid, CustomerList), Enumerable.Reverse(sameRange)).UnitPrice.Should().Be(10m);
    }

    [Fact]
    public void Ein_Preis_von_null_in_der_juengeren_Periode_laesst_die_aeltere_gelten()
    {
        var candidates = new[]
        {
            Candidate(CustomerList, Jan1, Dec31, 100m),
            Candidate(CustomerList, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30), 0m),
        };

        PriceFinder.Find(Request(Mid, CustomerList, DefaultList), candidates).UnitPrice.Should().Be(100m);
    }

    // ----- Menge (keine Staffel) ------------------------------------------------------------

    [Fact]
    public void Die_Menge_aendert_den_Preis_je_Einheit_nicht()
    {
        var candidates = new[] { Candidate(CustomerList, Jan1, Dec31, 12.35m) };

        var one = PriceFinder.Find(Request(Mid, CustomerList, quantity: 1m), candidates);
        var many = PriceFinder.Find(Request(Mid, CustomerList, quantity: 1000m), candidates);

        one.UnitPrice.Should().Be(12.35m);
        many.UnitPrice.Should().Be(12.35m);
        many.Amount.Should().Be(12350m);
        many.Quantity.Should().Be(1000m);
    }

    [Theory]
    [InlineData("2.5", "0.05", "0.13")] // 0.125 wird aufgerundet, nicht zur geraden Zahl (0.12)
    [InlineData("0.5", "0.25", "0.13")]
    [InlineData("1.5", "0.15", "0.23")] // 0.225
    [InlineData("3", "19.99", "59.97")]
    [InlineData("0", "19.99", "0")]
    [InlineData("-2", "19.99", "-39.98")]
    [InlineData("0.333", "10.00", "3.33")]
    public void Zeilenbetrag_ist_Menge_mal_Preis_kaufmaennisch_gerundet(string quantity, string price, string expected)
    {
        var candidates = new[] { Candidate(CustomerList, Jan1, Dec31, Dec(price)) };

        var quote = PriceFinder.Find(Request(Mid, CustomerList, quantity: Dec(quantity)), candidates);

        quote.Amount.Should().Be(Dec(expected));
        quote.AmountForeign.Should().Be(Dec(expected));
    }

    // ----- Währung und Kurs ------------------------------------------------------------------

    [Fact]
    public void Preis_in_Fremdwaehrung_ist_Preis_geteilt_durch_Kurs()
    {
        var candidates = new[] { Candidate(CustomerList, Jan1, Dec31, 100m) };

        var quote = PriceFinder.Find(Request(Mid, CustomerList, quantity: 3m, rate: 0.95m), candidates);

        quote.UnitPrice.Should().Be(100m);
        quote.UnitPriceForeign.Should().Be(105.26m); // 105.2631…
        quote.Amount.Should().Be(300m);
        quote.AmountForeign.Should().Be(315.78m); // 3 × 105.26
        quote.ExchangeRate.Should().Be(0.95m);
    }

    [Fact]
    public void Kurs_wird_mit_allen_Nachkommastellen_verwendet()
    {
        // Das Altsystem hält den Kurs an einer Stelle in decimal(10,2): aus 1.0856 würde 1.09.
        var candidates = new[] { Candidate(CustomerList, Jan1, Dec31, 100m) };

        var quote = PriceFinder.Find(Request(Mid, CustomerList, rate: 1.0856m), candidates);

        quote.UnitPriceForeign.Should().Be(92.11m); // 92.1149…; mit 1.09 wären es 91.74
    }

    [Theory]
    [InlineData("1.00", "8", "0.13")] // 0.125
    [InlineData("-1.00", "8", "-0.13")]
    [InlineData("0.01", "4", "0.00")] // 0.0025
    [InlineData("0.02", "4", "0.01")] // 0.005
    [InlineData("10.00", "1", "10.00")]
    [InlineData("10.00", "0.5", "20.00")]
    public void Umrechnung_rundet_kaufmaennisch_auf_zwei_Stellen(string price, string rate, string expected)
    {
        var candidates = new[] { Candidate(CustomerList, Jan1, Dec31, Dec(price)) };

        PriceFinder.Find(Request(Mid, CustomerList, rate: Dec(rate)), candidates).UnitPriceForeign.Should().Be(Dec(expected));
    }

    [Fact]
    public void Ohne_Kurs_gilt_eins()
    {
        var candidates = new[] { Candidate(CustomerList, Jan1, Dec31, 42.4m) };

        var quote = PriceFinder.Find(Request(Mid, CustomerList), candidates);

        quote.ExchangeRate.Should().Be(1m);
        quote.UnitPriceForeign.Should().Be(42.4m);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1.2")]
    public void Kurs_muss_groesser_als_null_sein(string rate)
    {
        var candidates = new[] { Candidate(CustomerList, Jan1, Dec31, 100m) };

        var act = () => PriceFinder.Find(Request(Mid, CustomerList, rate: Dec(rate)), candidates);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("item.price.exchange_rate_invalid");
    }

    [Fact]
    public void Kurs_wird_auch_ohne_Preis_geprueft()
    {
        var act = () => PriceFinder.Find(Request(Mid, CustomerList, rate: 0m), []);

        act.Should().Throw<BusinessRuleViolationException>();
    }

    // ----- Rundung ---------------------------------------------------------------------------

    [Theory]
    [InlineData("2.345", "2.35")]
    [InlineData("2.335", "2.34")]
    [InlineData("2.344", "2.34")]
    [InlineData("-2.345", "-2.35")]
    [InlineData("0.005", "0.01")]
    [InlineData("1", "1")]
    public void Round_rundet_kaufmaennisch_auf_zwei_Stellen(string amount, string expected)
    {
        PriceRounding.Round(Dec(amount)).Should().Be(Dec(expected));
    }

    [Theory]
    [InlineData("10.00", "10.00")]
    [InlineData("10.02", "10.00")]
    [InlineData("10.024", "10.00")]
    [InlineData("10.025", "10.05")]
    [InlineData("10.03", "10.05")]
    [InlineData("10.07", "10.05")]
    [InlineData("10.075", "10.10")]
    [InlineData("10.08", "10.10")]
    [InlineData("10.99", "11.00")]
    [InlineData("0.02", "0.00")]
    [InlineData("-10.025", "-10.05")]
    [InlineData("-10.02", "-10.00")]
    public void RoundToFiveCentimes_rundet_auf_fuenf_Rappen(string amount, string expected)
    {
        PriceRounding.RoundToFiveCentimes(Dec(amount)).Should().Be(Dec(expected));
    }

    [Fact]
    public void ToForeignCurrency_teilt_durch_den_Kurs_und_lehnt_Kurs_null_ab()
    {
        PriceRounding.ToForeignCurrency(100m, 0.5m).Should().Be(200m);
        PriceRounding.ToForeignCurrency(100m, 3m).Should().Be(33.33m);

        var act = () => PriceRounding.ToForeignCurrency(100m, 0m);
        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("item.price.exchange_rate_invalid");
    }
}
