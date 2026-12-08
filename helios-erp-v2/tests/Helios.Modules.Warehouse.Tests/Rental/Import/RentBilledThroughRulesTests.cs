#if HELIOS_LEGACY_IMPORT
using System.Text.Json;
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Domain.Rental;

namespace Helios.Modules.Warehouse.Tests.Rental.Import;

/// <summary>
/// «Fakturiert bis» der Übernahme des Mietkontos (Paket MU; Prüfbericht Mietperioden, Abschnitt 4, Fehler A
/// bis C): Zellende mit Nachweis durch den Faktor der Rechnungszeile, unplausible Zukunft, Entwurf mit
/// späterem «bis» und die neuen Spalten des Exports. Alle Werte sind frei erfunden.
/// </summary>
public sealed class RentBilledThroughRulesTests
{
    private static readonly DateOnly _keyDate = new(2027, 2, 10);

    // ----- Zellende (Fehler B) -----

    [Theory]
    [InlineData("2027-05-31", RentGridKind.Month)]
    [InlineData("2027-05-31", RentGridKind.HalfMonth)]
    [InlineData("2027-05-15", RentGridKind.HalfMonth)]
    [InlineData("2028-02-29", RentGridKind.HalfMonth)]
    [InlineData("2028-02-29", RentGridKind.Month)]
    public void Ein_bis_auf_dem_Zellende_bleibt_ohne_Befund(string billed, RentGridKind grid)
    {
        var result = Evaluate(Source(billed), grid);

        result.Value.Should().Be(DateOnly.Parse(billed, System.Globalization.CultureInfo.InvariantCulture));
        result.IsMidCell.Should().BeFalse();
        result.MovedToCellEnd.Should().BeFalse();
    }

    [Fact]
    public void Der_15_ist_in_der_Lagermiete_kein_Zellende()
    {
        Evaluate(Source("2027-05-15"), RentGridKind.Month).IsMidCell.Should().BeTrue();
    }

    [Theory]
    [InlineData("2027-06-12", "2027-06-01", "1", RentGridKind.Month, "2027-06-30")]
    [InlineData("2027-06-12", "2027-05-13", "2", RentGridKind.Month, "2027-06-30")]
    [InlineData("2027-06-12", "2027-04-01", "3", RentGridKind.Month, "2027-06-30")]
    [InlineData("2027-07-04", "2027-07-01", "0.5", RentGridKind.HalfMonth, "2027-07-15")]
    [InlineData("2027-07-22", "2027-07-16", "0.5", RentGridKind.HalfMonth, "2027-07-31")]
    [InlineData("2027-07-22", "2027-07-01", "1", RentGridKind.HalfMonth, "2027-07-31")]
    [InlineData("2028-02-20", "2028-02-16", "0.5", RentGridKind.HalfMonth, "2028-02-29")]
    [InlineData("2027-06-12", "2027-06-01", "15", RentGridKind.HalfMonth, "2027-06-15")]
    public void Deckt_der_Faktor_der_Zeile_jede_Zelle_ab_gilt_das_Zellende(string billed, string from, string factor, RentGridKind grid, string expected)
    {
        var result = Evaluate(Source(billed, from, decimal.Parse(factor, System.Globalization.CultureInfo.InvariantCulture)), grid);

        result.Value.Should().Be(Date(expected));
        result.IsMidCell.Should().BeTrue();
        result.MovedToCellEnd.Should().BeTrue();
    }

    [Theory]
    [InlineData("2027-06-12", "2027-06-01", "0.5", RentGridKind.Month)]
    [InlineData("2027-06-12", "2027-05-13", "1", RentGridKind.Month)]
    [InlineData("2027-07-22", "2027-07-01", "0.5", RentGridKind.HalfMonth)]
    [InlineData("2027-07-04", "2027-07-01", "0", RentGridKind.HalfMonth)]
    [InlineData("2027-07-04", "2027-07-01", "-0.5", RentGridKind.HalfMonth)]
    [InlineData("2027-07-04", "2027-07-09", "1", RentGridKind.HalfMonth)]
    public void Ohne_Nachweis_bleibt_das_bis_des_Altsystems(string billed, string from, string factor, RentGridKind grid)
    {
        var result = Evaluate(Source(billed, from, decimal.Parse(factor, System.Globalization.CultureInfo.InvariantCulture)), grid);

        result.Value.Should().Be(Date(billed));
        result.IsMidCell.Should().BeTrue();
        result.MovedToCellEnd.Should().BeFalse();
    }

    [Fact]
    public void Ohne_von_oder_ohne_Faktor_ist_nichts_nachgewiesen()
    {
        Evaluate(Source("2027-07-04", null, 1m), RentGridKind.HalfMonth).Value.Should().Be(new DateOnly(2027, 7, 4));
        Evaluate(Source("2027-07-04", "2027-07-01", null), RentGridKind.HalfMonth).Value.Should().Be(new DateOnly(2027, 7, 4));
    }

    [Fact]
    public void Ohne_bis_bleibt_es_leer()
    {
        var result = Evaluate(Source(null), RentGridKind.Month);

        result.Value.Should().BeNull();
        result.IsMidCell.Should().BeFalse();
        result.IsFarFuture.Should().BeFalse();
        result.IsUnbookedLater.Should().BeFalse();
    }

    [Fact]
    public void Die_Abdeckung_zaehlt_jede_angebrochene_Zelle_ganz()
    {
        RentBilledThroughRules.CoversCell(Date("2026-01-20"), Date("2026-03-10"), 3m, RentGridKind.Month).Should().BeTrue();
        RentBilledThroughRules.CoversCell(Date("2026-01-20"), Date("2026-03-10"), 2.99m, RentGridKind.Month).Should().BeFalse();
        RentBilledThroughRules.CoversCell(Date("2026-01-14"), Date("2026-02-03"), 1.5m, RentGridKind.HalfMonth).Should().BeTrue();
        RentBilledThroughRules.CoversCell(Date("2026-01-14"), Date("2026-02-03"), 1m, RentGridKind.HalfMonth).Should().BeFalse();
        RentBilledThroughRules.CoversCell(Date("1901-01-01"), Date("2026-02-03"), 1m, RentGridKind.HalfMonth).Should().BeFalse("bricht ab, sobald der Faktor nicht reicht");
    }

    // ----- Zukunft und Entwurf (Fehler C) -----

    [Theory]
    [InlineData("2029-02-10", false)]
    [InlineData("2029-02-11", true)]
    [InlineData("2039-06-30", true)]
    public void Ein_bis_mehr_als_24_Monate_nach_dem_Stichtag_ist_unplausibel_und_bleibt(string billed, bool farFuture)
    {
        var result = Evaluate(Source(billed), RentGridKind.HalfMonth);

        result.IsFarFuture.Should().Be(farFuture);
        result.Value.Should().Be(Date(billed));
    }

    [Theory]
    [InlineData("2026-10-31", "2039-06-30", true)]
    [InlineData(null, "2027-04-30", true)]
    [InlineData("2027-05-31", "2027-05-31", false)]
    [InlineData("2027-05-31", "2027-03-31", false)]
    [InlineData("2027-05-31", null, false)]
    public void Ein_Entwurf_mit_spaeterem_bis_faellt_auf(string? billed, string? unbooked, bool later)
    {
        var source = Source(billed) with { UnbookedLastDateTo = unbooked is null ? null : Date(unbooked) };

        Evaluate(source, RentGridKind.Month).IsUnbookedLater.Should().Be(later);
    }

    [Fact]
    public void Der_Entwurf_wird_gegen_das_berichtigte_bis_verglichen()
    {
        var source = Source("2027-07-04", "2027-07-01", 0.5m) with { UnbookedLastDateTo = Date("2027-07-15") };

        var result = Evaluate(source, RentGridKind.HalfMonth);

        result.Value.Should().Be(Date("2027-07-15"));
        result.IsUnbookedLater.Should().BeFalse();
    }

    // ----- Spalten des Exports -----

    [Fact]
    public void Die_Zeile_liest_die_Spalten_zu_fakturiert_bis()
    {
        using var json = JsonDocument.Parse("""
            {"intRentAccountDID": 9301, "intCompanyID": 1, "intRentAccountID": 10, "dtmLastDateTo": "2027-06-12T00:00:00",
             "IsLastDateToFallback": 1, "intUndatedPeriodCount": 2, "dtmLastLineDateFrom": "2027-06-01T00:00:00",
             "decLastLineFactor": "1.00", "dtmUnbookedLastDateTo": "2027-10-31T00:00:00", "intOtherCompanyPeriodCount": 4,
             "IsLastInvoice": 0, "dbStatus": "A"}
            """);

        var row = LegacyRentAccountLineRow.Parse(json.RootElement);

        row.IsLastDateToFallback.Should().BeTrue();
        row.UndatedPeriodCount.Should().Be(2);
        row.LastLineFactor.Should().Be(1m);
        row.OtherCompanyPeriodCount.Should().Be(4);
        row.BilledThroughSource.Should().Be(new RentBilledThroughSource(Date("2027-06-12"), Date("2027-06-01"), 1m, Date("2027-10-31")));
    }

    [Fact]
    public void Leere_Spalten_ergeben_leere_Angaben()
    {
        using var json = JsonDocument.Parse("""
            {"intRentAccountDID": 9302, "dtmLastDateTo": "1900-01-01T00:00:00", "decLastLineFactor": null, "dbStatus": "A"}
            """);

        var row = LegacyRentAccountLineRow.Parse(json.RootElement);

        row.IsLastDateToFallback.Should().BeFalse();
        row.UndatedPeriodCount.Should().Be(0);
        row.LastLineFactor.Should().BeNull();
        row.OtherCompanyPeriodCount.Should().Be(0);
        row.BilledThroughSource.Should().Be(new RentBilledThroughSource(null, null, null, null));
    }

    // ----- Hilfen -----

    private static RentBilledThroughResult Evaluate(RentBilledThroughSource source, RentGridKind grid) =>
        RentBilledThroughRules.Evaluate(source, grid, _keyDate);

    private static RentBilledThroughSource Source(string? billed, string? from = null, decimal? factor = null) =>
        new(billed is null ? null : Date(billed), from is null ? null : Date(from), factor, null);

    private static DateOnly Date(string value) => DateOnly.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
}
#endif
