#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using static Helios.Modules.Warehouse.Tests.Rental.Import.RentPeriodCheckFixtures;

namespace Helios.Modules.Warehouse.Tests.Rental.Import;

/// <summary>
/// Reine Regeln der Messung von «rent-period-check» nach dem Bericht zur Regel C-078, Abschnitt 8 (Ende, Mindestmenge,
/// Saldo, Zellen, Franken, Lücken). Alle Werte sind frei erfunden.
/// </summary>
public sealed class RentPeriodCheckRulesTests
{
    [Fact]
    public void Rueckgabe_nach_bis_in_derselben_Zelle_verlaengert_das_Ende_bis_zur_Rueckgabe()
    {
        IReadOnlyList<RentMovement> movements = [new(Date("2025-03-01"), 10m, false), new(Date("2025-03-12"), -10m, true)];

        RentPeriodCheckRules.CheckEnd(Date("2025-03-10"), RentGridKind.HalfMonth, movements, isClosed: false, isFinal: true)
            .Should().Be((Date("2025-03-12"), RentCheckEndReason.ReturnInCell));
    }

    [Fact]
    public void Rueckgabe_in_einer_spaeteren_Zelle_verlaengert_nicht()
    {
        IReadOnlyList<RentMovement> movements = [new(Date("2025-03-01"), 10m, false), new(Date("2025-03-20"), -10m, true)];

        RentPeriodCheckRules.CheckEnd(Date("2025-03-10"), RentGridKind.HalfMonth, movements, isClosed: true, isFinal: true)
            .Should().Be((Date("2025-03-10"), RentCheckEndReason.None), "nicht pauschal das Spätere aus «bis» und Rückgabe");
    }

    [Fact]
    public void Abschluss_ohne_Rueckgabe_im_Journal_rechnet_bis_Zellende()
    {
        IReadOnlyList<RentMovement> movements = [new(Date("2025-01-01"), 4m, false)];

        RentPeriodCheckRules.CheckEnd(Date("2025-03-20"), RentGridKind.Month, movements, isClosed: true, isFinal: true)
            .Should().Be((Date("2025-03-31"), RentCheckEndReason.ClosedWithoutReturn));
        RentPeriodCheckRules.CheckEnd(Date("2025-03-20"), RentGridKind.Month, movements, isClosed: false, isFinal: true)
            .Should().Be((Date("2025-03-20"), RentCheckEndReason.None), "offene Position");
        RentPeriodCheckRules.CheckEnd(Date("2025-03-20"), RentGridKind.Month, movements, isClosed: true, isFinal: false)
            .Should().Be((Date("2025-03-20"), RentCheckEndReason.None), "keine Abschlussrechnung");
        RentPeriodCheckRules.CheckEnd(Date("2025-03-31"), RentGridKind.Month, movements, isClosed: true, isFinal: true)
            .Should().Be((Date("2025-03-31"), RentCheckEndReason.None), "«bis» ist schon Zellende");
    }

    [Fact]
    public void Die_Messung_zaehlt_die_Zelle_der_Rueckgabe_und_die_bisherige_nicht()
    {
        var position = Position(9201);
        Deliver(position, 1, 10m, Date("2025-03-01"));
        Return(position, 2, 10m, Date("2025-03-12"));
        var period = Period(1, "2025-03-01", "2025-03-10", 10m, 1m);
        var movements = RentPeriodComparer.Movements(position);

        var raw = RentPeriodComparer.Compare(period, RentGridKind.HalfMonth, Date("2025-01-01"), movements);
        var measure = RentPeriodCheckRules.Measure(period, RentGridKind.HalfMonth, Date("2025-01-01"), movements, isClosed: false, isFinal: true, minQuantity: 0m);

        raw.Rebuilt.Should().Be(0m, "die Zelle endet nach «bis», die Rückgabe auch");
        measure.CheckEnd.Should().Be(Date("2025-03-12"));
        measure.RebuiltEnd.Should().Be(5m);
        measure.RebuiltChecked.Should().Be(5m);
        measure.NegativeBalance.Should().BeFalse();
        measure.Cells.Should().Be(1);
    }

    [Fact]
    public void Eine_Folgeperiode_bis_zum_verlaengerten_Ende_verhindert_die_Verlaengerung()
    {
        IReadOnlyList<RentMovement> returned = [new(Date("2025-09-01"), 9m, false), new(Date("2025-09-20"), -9m, true)];
        IReadOnlyList<RentMovement> open = [new(Date("2025-01-01"), 4m, false)];

        RentPeriodCheckRules.CheckEnd(Date("2025-09-10"), RentGridKind.Month, returned, isClosed: false, isFinal: false, followedFrom: Date("2025-09-11"))
            .Should().Be((Date("2025-09-10"), RentCheckEndReason.FollowedInCell));
        RentPeriodCheckRules.CheckEnd(Date("2025-09-10"), RentGridKind.Month, returned, isClosed: false, isFinal: false, followedFrom: Date("2025-09-20"))
            .Should().Be((Date("2025-09-10"), RentCheckEndReason.FollowedInCell), "die Folgeperiode beginnt am Tag der Rückgabe");
        RentPeriodCheckRules.CheckEnd(Date("2025-09-10"), RentGridKind.Month, returned, isClosed: false, isFinal: false, followedFrom: Date("2025-09-21"))
            .Should().Be((Date("2025-09-20"), RentCheckEndReason.ReturnInCell), "die Folgeperiode beginnt erst nach der Rückgabe");
        RentPeriodCheckRules.CheckEnd(Date("2025-03-20"), RentGridKind.Month, open, isClosed: true, isFinal: true, followedFrom: Date("2025-03-25"))
            .Should().Be((Date("2025-03-20"), RentCheckEndReason.FollowedInCell), "auch beim Abschluss ohne Rückgabe");
        RentPeriodCheckRules.CheckEnd(Date("2025-03-31"), RentGridKind.Month, open, isClosed: true, isFinal: true, followedFrom: Date("2025-03-25"))
            .Should().Be((Date("2025-03-31"), RentCheckEndReason.None), "ohne Verlängerung bleibt es bei «bis»");
    }

    [Fact]
    public void Die_Folgeperiode_ist_die_frueheste_weitere_Periode_die_ueber_bis_hinausreicht()
    {
        var period = Period(1, "2025-09-01", "2025-09-10", 9m, 1m);
        RentCheckedPeriod[] periods =
        [
            period,
            Period(2, "2025-09-15", "2025-09-30", 9m, 1m),
            Period(3, "2025-09-05", "2025-09-12", 9m, 1m),
            Period(4, "2025-08-01", "2025-08-31", 9m, 1m),
        ];

        RentPeriodCheckRules.FollowedFrom(period, periods).Should().Be(Date("2025-09-05"), "auch eine überlappende Periode, die über «bis» hinausreicht");
        RentPeriodCheckRules.FollowedFrom(periods[1], periods).Should().BeNull("die letzte Periode der Position");
        RentPeriodCheckRules.FollowedFrom(period, [period]).Should().BeNull();
    }

    [Fact]
    public void Die_Einzelrechnung_rechnet_die_Mindestmenge_ueber_die_ganze_Zeile_und_die_Serie_je_Periodenzeile()
    {
        var segments = new[]
        {
            new RentPeriodSegment(Date("2025-01-01"), Date("2025-01-31"), 3m, 1m, false, false),
            new RentPeriodSegment(Date("2025-02-01"), Date("2025-02-28"), 10m, 1m, false, false),
        };

        RentPeriodCheckRules.SingleInvoiceValue(segments, 5m).Should().Be(13m, "Menge max(10, 5) × Faktor 13 ÷ 10");
        RentPeriodCheckRules.Value(segments, 5m).Should().Be(15m, "Serie: max(3, 5) + max(10, 5)");
        RentPeriodCheckRules.SingleInvoiceValue(segments, 20m).Should().Be(26m, "Menge 20 × Faktor 1.3");
        RentPeriodCheckRules.SingleInvoiceValue([segments[0]], 0m).Should().Be(3m);
        RentPeriodCheckRules.SingleInvoiceValue([], 5m).Should().Be(0m);
    }

    [Fact]
    public void Die_Mindestmenge_gilt_je_Periodenzeile()
    {
        var segments = new[]
        {
            new RentPeriodSegment(Date("2025-01-01"), Date("2025-01-31"), 3m, 1m, false, false),
            new RentPeriodSegment(Date("2025-02-01"), Date("2025-02-15"), 8m, 0.5m, false, false),
        };

        RentPeriodCheckRules.Value(segments, 5m).Should().Be(9m);
        RentPeriodCheckRules.Value(segments, 0m).Should().Be(7m);
    }

    [Fact]
    public void Der_tiefste_Saldo_zeigt_einen_negativen_Saldo_im_Zeitraum()
    {
        IReadOnlyList<RentMovement> movements = [new(Date("2025-01-01"), 5m, false), new(Date("2025-02-10"), -7m, true)];

        RentPeriodCheckRules.Lowest(movements, Date("2025-02-01"), Date("2025-02-28")).Should().Be(-2m);
        RentPeriodCheckRules.Lowest(movements, Date("2025-01-02"), Date("2025-01-31")).Should().Be(5m);
    }

    [Fact]
    public void Zellen_zaehlen_jede_beruehrte_Zelle()
    {
        RentPeriodCheckRules.Cells(Date("2025-03-10"), Date("2025-04-02"), RentGridKind.HalfMonth).Should().Be(3);
        RentPeriodCheckRules.Cells(Date("2025-01-15"), Date("2025-01-15"), RentGridKind.Month).Should().Be(1);
        RentPeriodCheckRules.Cells(Date("2025-02-01"), Date("2025-01-31"), RentGridKind.Month).Should().Be(0);
    }

    [Fact]
    public void Franken_je_Einheit_mit_dem_Rabatt_der_Zeile()
    {
        RentPeriodCheckRules.ChfPerUnit(20m, 10m).Should().Be(18m);
        RentPeriodCheckRules.ChfPerUnit(20m, 0m).Should().Be(20m);
    }

    [Fact]
    public void Franken_je_Einheit_aus_dem_Total_der_Zeile_mit_allen_Rabattstufen()
    {
        var invoice = InvoiceLineOf(5701, 4m, 0.5m, unitPrice: 20m) with { DiscountPercent = 10m, TotalAmount = 30m, ExchangeRate = 1.25m };

        RentPeriodCheckRules.ChfPerUnit(invoice).Should().Be(15m, "Total 30 nach den Rabatten der Zeile und des Kopfs ÷ (4 × 0.5), ohne Kurs");
        RentPeriodCheckRules.ChfPerUnit(invoice with { LineFactor = 0m }).Should().Be(18m, "ohne Menge × Faktor Einzelpreis × (1 − Rabatt der Zeile)");
    }

    [Fact]
    public void Die_Tage_werden_in_gedeckte_und_ungedeckte_Abschnitte_geteilt()
    {
        RentCheckedPeriod[] cover =
        [
            Period(1, "2025-02-01", "2025-02-10", 1m, 1m),
            Period(2, "2025-02-11", "2025-02-15", 1m, 1m),
            Period(3, "2025-02-12", "2025-02-13", 1m, 1m),
            Period(4, "2025-02-25", "2025-03-10", 1m, 1m),
            Period(5, "2025-01-01", "2025-01-20", 1m, 1m),
        ];

        RentPeriodCheckRules.Split(Date("2025-01-25"), Date("2025-02-28"), cover).Should().Equal(
            (Date("2025-01-25"), Date("2025-01-31"), false),
            (Date("2025-02-01"), Date("2025-02-15"), true),
            (Date("2025-02-16"), Date("2025-02-24"), false),
            (Date("2025-02-25"), Date("2025-02-28"), true));
        RentPeriodCheckRules.Split(Date("2025-02-01"), Date("2025-02-05"), []).Should().Equal((Date("2025-02-01"), Date("2025-02-05"), false));
        RentPeriodCheckRules.Split(Date("2025-02-02"), Date("2025-02-04"), cover).Should().Equal((Date("2025-02-02"), Date("2025-02-04"), true));
    }

    [Fact]
    public void Luecken_liegen_zwischen_dem_erreichten_Ende_und_dem_naechsten_von()
    {
        var periods = new[]
        {
            Period(1, "2025-01-01", "2025-01-31", 1m, 1m),
            Period(2, "2025-02-01", "2025-02-28", 1m, 1m),
            Period(3, "2025-04-01", "2025-04-30", 1m, 1m),
        };

        RentPeriodCheckRules.Gaps(periods).Should().Equal((Date("2025-03-01"), Date("2025-03-31"), 1, 2));
        RentPeriodCheckRules.Gaps([Period(1, "2025-01-01", "2025-12-31", 1m, 1m), Period(2, "2025-03-01", "2025-03-31", 1m, 1m)])
            .Should().BeEmpty();
        RentPeriodCheckRules.Gaps([]).Should().BeEmpty();
    }

    [Fact]
    public void Ohne_Datum_heisst_von_oder_bis_fehlt_oder_ist_der_Leerwert()
    {
        RentPeriodCheckExport.IsUndated(null, new DateTime(2025, 1, 31)).Should().BeTrue();
        RentPeriodCheckExport.IsUndated(new DateTime(1900, 1, 1), new DateTime(1900, 1, 1)).Should().BeTrue();
        RentPeriodCheckExport.IsUndated(new DateTime(2025, 1, 1), null).Should().BeTrue();
        RentPeriodCheckExport.IsUndated(new DateTime(2025, 1, 1), new DateTime(2025, 1, 31)).Should().BeFalse();
    }

    [Fact]
    public async Task Die_Perioden_ohne_Datum_kommen_aus_dem_Export_im_Ordner()
    {
        var directory = Path.Combine(Path.GetTempPath(), "helios-rpc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            (await RentPeriodCheckExport.UndatedPeriodsAsync(directory, CancellationToken.None)).Should().BeNull("der Export fehlt");

            await File.WriteAllTextAsync(
                Path.Combine(directory, InvoiceImport.PeriodFile),
                """
                [
                  {"intInvoiceItemPeriodID": 101, "dtmDateFrom": null, "dtmDateTo": "2025-01-31T00:00:00"},
                  {"intInvoiceItemPeriodID": 102, "dtmDateFrom": "1900-01-01T00:00:00", "dtmDateTo": "1900-01-01T00:00:00"},
                  {"intInvoiceItemPeriodID": 103, "dtmDateFrom": "2025-01-01T00:00:00", "dtmDateTo": "2025-01-31T00:00:00"}
                ]
                """);

            (await RentPeriodCheckExport.UndatedPeriodsAsync(directory, CancellationToken.None)).Should().BeEquivalentTo(new[] { 101, 102 });
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
#endif
