#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;

namespace Helios.Modules.Warehouse.Tests.Rental.Import;

/// <summary>
/// Detailausgabe von «rent-period-check» (Option <c>--details</c>): Pfade und Prüfung von Lücken und
/// Überlappungen zwischen den alten Perioden einer Position. Alle Nummern sind frei erfunden.
/// </summary>
public sealed class RentPeriodCheckDetailsTests
{
    [Fact]
    public void Ohne_Option_gibt_es_keine_Detailausgabe()
    {
        RentPeriodCheck.DetailsPath(["rent-period-check", "--dir", "export", "--dry-run"]).Should().BeNull();
        RentPeriodCheck.DetailsPath(["rent-period-check", "--details"]).Should().BeNull();
    }

    [Fact]
    public void Die_Option_nennt_die_Datei_je_Periode_und_daneben_die_Datei_je_Position()
    {
        var path = RentPeriodCheck.DetailsPath(["rent-period-check", "--details", Path.Combine("pruefung", "perioden.csv"), "--dry-run"]);

        path.Should().Be(Path.GetFullPath(Path.Combine("pruefung", "perioden.csv")));
        RentPeriodCheckDetails.LinesPath(path!).Should().Be(Path.GetFullPath(Path.Combine("pruefung", "perioden-lines.csv")));
    }

    [Fact]
    public void Lueckenlose_Perioden_zaehlen_weder_Luecke_noch_Ueberlappung()
    {
        RentPeriodCheckDetails.Coverage([Row(1, "2025-01-01", "2025-01-31"), Row(2, "2025-02-01", "2025-02-28")])
            .Should().Be((0, 0));
    }

    [Fact]
    public void Ueberlappung_und_Luecke_werden_je_Folgeperiode_gezaehlt()
    {
        var rows = new[]
        {
            Row(1, "2025-01-01", "2025-01-31"),
            Row(2, "2025-01-16", "2025-02-15"),
            Row(3, "2025-04-01", "2025-04-30"),
        };

        RentPeriodCheckDetails.Coverage(rows).Should().Be((1, 1));
    }

    [Fact]
    public void Eine_ganz_umfasste_Periode_ist_eine_Ueberlappung_und_verschiebt_das_erreichte_Ende_nicht()
    {
        var rows = new[]
        {
            Row(1, "2025-01-01", "2025-12-31"),
            Row(2, "2025-03-01", "2025-03-31"),
            Row(3, "2026-01-01", "2026-01-31"),
        };

        RentPeriodCheckDetails.Coverage(rows).Should().Be((1, 0));
    }

    private static RentPeriodCheckDetails.PeriodRow Row(int id, string from, string to) =>
        new(
            new RentCheckedPeriod(id, DateOnly.Parse(from, System.Globalization.CultureInfo.InvariantCulture), DateOnly.Parse(to, System.Globalization.CultureInfo.InvariantCulture), 1m, 1m),
            Guid.Empty,
            false,
            Guid.Empty,
            new RentPeriodComparison(1m, 1m));
}
#endif
