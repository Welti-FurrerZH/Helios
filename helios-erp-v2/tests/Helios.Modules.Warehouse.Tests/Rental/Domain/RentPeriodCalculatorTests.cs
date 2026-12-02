using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;

namespace Helios.Modules.Warehouse.Tests.Rental.Domain;

/// <summary>
/// F-08: eine Regel für Einzelrechnung und Serie (Entwurf Mietkonto 4.6, Pflichtfälle B1 bis B10).
/// Mietartikel, Lieferung 10 Stück, Valuta und Eingang 05.03.2026.
/// </summary>
public sealed class RentPeriodCalculatorTests
{
    private static readonly DateOnly Delivery = new(2026, 3, 5);

    private static RentMovement Deliver(decimal quantity, DateOnly day) => new(day, quantity, false);

    private static RentMovement Back(decimal quantity, DateOnly day) => new(day, -quantity, true);

    private static IReadOnlyList<RentPeriodSegment> Calculate(
        DateOnly periodEnd,
        DateOnly? billedThrough = null,
        RentGridKind grid = RentGridKind.HalfMonth,
        DateOnly? enteredOn = null,
        params RentMovement[] more) =>
        RentPeriodCalculator.Calculate(new RentPeriodInput(
            grid,
            enteredOn ?? Delivery,
            billedThrough,
            periodEnd,
            [Deliver(10m, enteredOn ?? Delivery), .. more]));

    private static RentPeriodSegment Segment(int fromMonth, int fromDay, int toMonth, int toDay, decimal quantity, decimal period, bool hasReturns = false, bool isFinal = false, int year = 2026) =>
        new(new DateOnly(year, fromMonth, fromDay), new DateOnly(year, toMonth, toDay), quantity, period, hasReturns, isFinal);

    [Fact]
    public void B1_Nie_fakturiert_Ende_31_03()
    {
        Calculate(new DateOnly(2026, 3, 31)).Should().Equal(Segment(3, 5, 3, 31, 10m, 1.0m));
    }

    [Fact]
    public void B2_Nie_fakturiert_Ende_20_03_nur_ganze_Zellen()
    {
        Calculate(new DateOnly(2026, 3, 20)).Should().Equal(Segment(3, 5, 3, 15, 10m, 0.5m));
    }

    [Fact]
    public void B3_Fakturiert_bis_31_03_Ende_30_04_Folgemonat_ohne_Bewegung_zaehlt()
    {
        Calculate(new DateOnly(2026, 4, 30), new DateOnly(2026, 3, 31)).Should().Equal(Segment(4, 1, 4, 30, 10m, 1.0m));
    }

    [Fact]
    public void B4_Fakturiert_bis_31_03_Ende_30_06()
    {
        Calculate(new DateOnly(2026, 6, 30), new DateOnly(2026, 3, 31)).Should().Equal(Segment(4, 1, 6, 30, 10m, 3.0m));
    }

    [Fact]
    public void B5_Teilruecknahme_trennt_die_Zeilen_und_zaehlt_den_hoechsten_Saldo()
    {
        var segments = Calculate(new DateOnly(2026, 4, 30), new DateOnly(2026, 3, 31), more: [Back(4m, new DateOnly(2026, 4, 10))]);

        segments.Should().Equal(
            Segment(4, 1, 4, 15, 10m, 0.5m, hasReturns: true),
            Segment(4, 16, 4, 30, 6m, 0.5m));
    }

    [Fact]
    public void B6_Ganze_Ruecknahme_ergibt_die_Abschlussrechnung_mit_der_Zelle_des_Mietendes()
    {
        var segments = Calculate(new DateOnly(2026, 4, 10), new DateOnly(2026, 3, 31), more: [Back(10m, new DateOnly(2026, 4, 8))]);

        segments.Should().Equal(Segment(4, 1, 4, 15, 10m, 0.5m, hasReturns: true, isFinal: true));
    }

    [Fact]
    public void B7_Lagermiete_in_Kalendermonaten()
    {
        var entered = new DateOnly(2026, 1, 20);

        Calculate(new DateOnly(2026, 3, 31), grid: RentGridKind.Month, enteredOn: entered)
            .Should().Equal(Segment(1, 20, 3, 31, 10m, 3.0m));
    }

    [Fact]
    public void B8_Schaltjahr()
    {
        Calculate(new DateOnly(2028, 2, 29), new DateOnly(2028, 2, 15))
            .Should().Equal(Segment(2, 16, 2, 29, 10m, 0.5m, year: 2028));
    }

    [Fact]
    public void B9_Ende_vor_Beginn_ergibt_nichts()
    {
        Calculate(new DateOnly(2026, 3, 31), new DateOnly(2026, 3, 31)).Should().BeEmpty();
        Calculate(new DateOnly(2026, 3, 4)).Should().BeEmpty();
    }

    [Fact]
    public void B10_Negativer_Saldo_aus_Altdaten_ergibt_nichts()
    {
        var segments = Calculate(new DateOnly(2026, 4, 30), new DateOnly(2026, 3, 31), more: [Back(12m, new DateOnly(2026, 3, 20))]);

        segments.Should().BeEmpty();
    }

    [Fact]
    public void R32_Ohne_Fakturierung_beginnt_die_Rechnung_mit_dem_Frueheren_aus_erster_Valuta_und_Eingang()
    {
        var input = new RentPeriodInput(RentGridKind.HalfMonth, new DateOnly(2026, 3, 10), null, new DateOnly(2026, 3, 31), [Deliver(2m, new DateOnly(2026, 3, 7))]);

        RentPeriodCalculator.StartOf(input, input.Movements).Should().Be(new DateOnly(2026, 3, 7));
        RentPeriodCalculator.Calculate(input).Should().Equal(Segment(3, 7, 3, 31, 2m, 1.0m));
    }

    [Fact]
    public void R35_Zellen_ohne_Saldo_trennen_die_Zeilen()
    {
        var input = new RentPeriodInput(
            RentGridKind.HalfMonth,
            Delivery,
            null,
            new DateOnly(2026, 4, 30),
            [Deliver(5m, Delivery), Back(5m, new DateOnly(2026, 3, 10)), Deliver(5m, new DateOnly(2026, 4, 20))]);

        RentPeriodCalculator.Calculate(input).Should().Equal(
            Segment(3, 5, 3, 15, 5m, 0.5m, hasReturns: true),
            Segment(4, 16, 4, 30, 5m, 0.5m));
    }

    [Fact]
    public void R38_Gleicher_Stand_gleiches_Ergebnis_und_bis_ist_immer_ein_Zellende()
    {
        var input = new RentPeriodInput(RentGridKind.HalfMonth, Delivery, null, new DateOnly(2026, 5, 7), [Deliver(1m, Delivery)]);

        var first = RentPeriodCalculator.Calculate(input);
        var second = RentPeriodCalculator.Calculate(input);

        first.Should().Equal(second);
        first.Select(segment => segment.DateTo).Should().OnlyContain(day => day.Day == 15 || day.AddDays(1).Day == 1);
        first[^1].DateTo.Should().Be(new DateOnly(2026, 4, 30));
    }

    [Theory]
    [InlineData(2026, 3, 1, 2026, 3, 1, 2026, 3, 15)]
    [InlineData(2026, 3, 15, 2026, 3, 1, 2026, 3, 15)]
    [InlineData(2026, 3, 16, 2026, 3, 16, 2026, 3, 31)]
    [InlineData(2026, 2, 20, 2026, 2, 16, 2026, 2, 28)]
    [InlineData(2028, 2, 29, 2028, 2, 16, 2028, 2, 29)]
    public void R33_Halbmonate(int y, int m, int d, int sy, int sm, int sd, int ey, int em, int ed)
    {
        RentGrid.CellOf(new DateOnly(y, m, d), RentGridKind.HalfMonth)
            .Should().Be((new DateOnly(sy, sm, sd), new DateOnly(ey, em, ed)));
    }

    [Fact]
    public void R33_Monate_und_Einheiten()
    {
        RentGrid.CellOf(new DateOnly(2026, 2, 10), RentGridKind.Month).Should().Be((new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28)));
        RentGrid.UnitOf(RentGridKind.HalfMonth).Should().Be(0.5m);
        RentGrid.UnitOf(RentGridKind.Month).Should().Be(1m);
    }

    [Fact]
    public void RentBalance_rechnet_Saldo_hoechsten_Saldo_und_letzte_Rueckgabe()
    {
        IReadOnlyList<RentMovement> movements =
        [
            Deliver(10m, new DateOnly(2026, 3, 5)),
            Back(4m, new DateOnly(2026, 3, 10)),
            Deliver(1m, new DateOnly(2026, 3, 12)),
        ];

        RentBalance.Before(movements, new DateOnly(2026, 3, 10)).Should().Be(10m);
        RentBalance.At(movements, new DateOnly(2026, 3, 10)).Should().Be(6m);
        RentBalance.Highest(movements, new DateOnly(2026, 3, 11), new DateOnly(2026, 3, 31)).Should().Be(7m);
        RentBalance.LastReturn(movements).Should().Be(new DateOnly(2026, 3, 10));
        RentBalance.Total(movements).Should().Be(7m);
    }

    [Fact]
    public void RentBalance_liest_das_Journal_der_Position()
    {
        var line = RentSamples.Delivered(10m, new DateOnly(2026, 3, 5));
        RentSamples.Return(line, 10m, new DateOnly(2026, 3, 20));

        var movements = RentBalance.MovementsOf(line.Entries);

        movements.Should().Equal(Deliver(10m, new DateOnly(2026, 3, 5)), Back(10m, new DateOnly(2026, 3, 20)));
        RentBalance.LatestValueDate(line.Entries).Should().Be(new DateOnly(2026, 3, 20));
    }
}
