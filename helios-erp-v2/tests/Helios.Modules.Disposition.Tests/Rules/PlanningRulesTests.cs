using FluentAssertions;
using Helios.Modules.Disposition.Domain.Rules;

namespace Helios.Modules.Disposition.Tests.Rules;

/// <summary>Rechnungen der Planung (R-30 bis R-35) und Statusmodell der Agentur-Bestellung (3.2, R-43).</summary>
public sealed class PlanningRulesTests
{
    private static readonly Guid Packer = Guid.Parse("d1000000-0000-4000-8000-000000000001");
    private static readonly Guid Truck = Guid.Parse("d1000000-0000-4000-8000-000000000004");
    private static readonly DateOnly Monday = new(2026, 11, 30);

    private static TimeOnly T(int hour, int minute = 0) => new(hour, minute);

    [Fact]
    public void Eine_Etappe_ueberdeckt_den_Schritt_von_ihrem_Beginn_bis_vor_ihr_Ende()
    {
        var load = new CapacityLoad(Monday, null, T(8), T(12), 2m);

        CapacityCalculator.Covers(load, Monday, T(7, 45)).Should().BeFalse();
        CapacityCalculator.Covers(load, Monday, T(8)).Should().BeTrue();
        CapacityCalculator.Covers(load, Monday, T(11, 45)).Should().BeTrue();
        CapacityCalculator.Covers(load, Monday, T(12)).Should().BeFalse();
        CapacityCalculator.Covers(load, Monday.AddDays(1), T(9)).Should().BeFalse();
    }

    [Fact]
    public void Ohne_Ende_gilt_die_Menge_bis_Tagesende_ohne_Beginn_ab_Mitternacht_und_an_jedem_Tag_des_Zeitraums()
    {
        var openEnd = new CapacityLoad(Monday, Monday.AddDays(2), T(14), null, 1m);
        var wholeDay = new CapacityLoad(Monday, null, null, null, 1m);

        CapacityCalculator.Covers(openEnd, Monday.AddDays(2), T(23, 45)).Should().BeTrue();
        CapacityCalculator.Covers(openEnd, Monday.AddDays(1), T(13, 45)).Should().BeFalse();
        CapacityCalculator.Covers(openEnd, Monday.AddDays(3), T(15)).Should().BeFalse();
        CapacityCalculator.Covers(wholeDay, Monday, T(0)).Should().BeTrue();
        CapacityCalculator.Covers(wholeDay, Monday, T(23, 45)).Should().BeTrue();
    }

    [Fact]
    public void Der_Rest_ist_verfuegbar_minus_Bedarf_minus_Abzuege()
    {
        CapacityLoad[] demand = [new(Monday, null, T(8), T(12), 3m), new(Monday, null, T(10), T(16), 2m)];
        CapacityLoad[] deductions =
        [
            new(Monday, null, null, null, 1m),          // Absenz, ganzer Tag
            new(Monday, null, T(9), T(11), 1m),         // disponierter Einsatz
            new(Monday, null, T(6), T(18), -2m),        // zwei Agentur-Ressourcen
        ];

        CapacityCalculator.Remaining(10m, demand, deductions, Monday, T(5)).Should().Be(9m);
        CapacityCalculator.Remaining(10m, demand, deductions, Monday, T(8)).Should().Be(8m);
        CapacityCalculator.Remaining(10m, demand, deductions, Monday, T(10)).Should().Be(5m);
        CapacityCalculator.Remaining(10m, demand, deductions, Monday, T(11)).Should().Be(6m);
        CapacityCalculator.Remaining(10m, demand, deductions, Monday, T(12)).Should().Be(9m);
        CapacityCalculator.Remaining(10m, demand, deductions, Monday, T(18)).Should().Be(9m);
        CapacityCalculator.Remaining(10m, demand, deductions, Monday.AddDays(1), T(10)).Should().Be(10m);
    }

    [Fact]
    public void Der_Tag_wird_zu_Laeufen_gleicher_Restmenge_zusammengefasst()
    {
        CapacityLoad[] demand = [new(Monday, null, T(8), T(12), 3m)];

        var steps = CapacityCalculator.RemainingByStep(2m, demand, [], Monday);
        var runs = CapacityCalculator.Runs(2m, demand, [], Monday);

        steps.Should().HaveCount(96);
        steps[31].Should().Be(2m);
        steps[32].Should().Be(-1m);
        steps[47].Should().Be(-1m);
        steps[48].Should().Be(2m);
        runs.Should().Equal(
            new CapacityRun(0, 480, 2m, 3),
            new CapacityRun(480, 720, -1m, 5),
            new CapacityRun(720, 1440, 2m, 3));
        runs[1].From.Should().Be(T(8));
        runs[1].To.Should().Be(T(12));
        runs[2].To.Should().Be(TimeOnly.MaxValue);
    }

    [Theory]
    [InlineData("25", 1)]
    [InlineData("11", 1)]
    [InlineData("10.99", 2)]
    [InlineData("6", 2)]
    [InlineData("5.5", 3)]
    [InlineData("1", 3)]
    [InlineData("0.99", 4)]
    [InlineData("0", 4)]
    [InlineData("-0.5", 5)]
    [InlineData("-5", 5)]
    [InlineData("-5.01", 6)]
    [InlineData("-10", 6)]
    [InlineData("-10.01", 7)]
    [InlineData("-40", 7)]
    public void Das_Farbband_hat_sieben_lueckenlose_Stufen(string rest, int expected)
    {
        CapacityBands.For(decimal.Parse(rest, System.Globalization.CultureInfo.InvariantCulture)).Should().Be(expected);
    }

    [Theory]
    [InlineData(0, 15)]
    [InlineData(1, 15)]
    [InlineData(2, 30)]
    [InlineData(3, 60)]
    [InlineData(4, 60)]
    [InlineData(5, 180)]
    [InlineData(92, 180)]
    public void Das_Startraster_folgt_der_Anzahl_Tage(int days, int expected)
    {
        PlanningGrid.StartUnit(days).Should().Be(expected);
    }

    [Fact]
    public void Der_Zeitraum_der_Planung_ist_begrenzt()
    {
        PlanningGrid.Days(Monday, Monday).Should().Be(1);
        PlanningGrid.Days(Monday, Monday.AddDays(6)).Should().Be(7);
        PlanningGrid.Days(Monday, Monday.AddDays(-1)).Should().Be(0);
        PlanningGrid.IsValidRange(Monday, Monday.AddDays(PlanningGrid.MaxRangeDays)).Should().BeTrue();
        PlanningGrid.IsValidRange(Monday, Monday.AddDays(PlanningGrid.MaxRangeDays + 1)).Should().BeFalse();
        PlanningGrid.IsValidRange(Monday, Monday.AddDays(-1)).Should().BeFalse();
    }

    [Fact]
    public void Die_Uebersicht_summiert_den_Bedarf_je_Tagesabschnitt_fuer_Personen_Fahrzeuge_und_Funktionen()
    {
        DayPartDemand[] demands =
        [
            new(Monday, null, T(5), T(13), Packer, DemandKinds.Person, 2m),        // Nacht, Morgen, Nachmittag
            new(Monday, null, T(12), T(18), Truck, DemandKinds.Vehicle, 1m),       // nur Nachmittag (18:00 berührt)
            new(Monday, Monday.AddDays(1), null, null, null, DemandKinds.Person, 1m), // ohne Zeit, zwei Tage
            new(Monday.AddDays(5), null, T(8), T(9), Packer, DemandKinds.Person, 7m), // ausserhalb
        ];

        var days = DayPartTotals.Build(Monday, Monday.AddDays(1), demands);

        var packer = DayPartTotals.FunctionKey(Packer);
        var truck = DayPartTotals.FunctionKey(Truck);
        days.Should().HaveCount(2);
        days[0].Date.Should().Be(Monday);
        days[0].Columns.Should().Equal(
            new DayPartColumn(DayPartTotals.PersonsKey, 3m, 3m, 3m, 1m),
            new DayPartColumn(DayPartTotals.VehiclesKey, 0m, 0m, 1m, 0m),
            new DayPartColumn(packer, 2m, 2m, 2m, 0m),
            new DayPartColumn(truck, 0m, 0m, 1m, 0m));
        days[1].Columns.Should().Equal(
            new DayPartColumn(DayPartTotals.PersonsKey, 1m, 1m, 1m, 1m),
            new DayPartColumn(DayPartTotals.VehiclesKey, 0m, 0m, 0m, 0m),
            new DayPartColumn(packer, 0m, 0m, 0m, 0m),
            new DayPartColumn(truck, 0m, 0m, 0m, 0m));
    }

    [Fact]
    public void Die_Uebersicht_hat_ohne_Bedarf_nur_Personen_und_Fahrzeuge_und_ohne_Zeitraum_keinen_Tag()
    {
        var days = DayPartTotals.Build(Monday, Monday, []);

        days.Should().ContainSingle().Which.Columns.Select(column => column.Key)
            .Should().Equal(DayPartTotals.PersonsKey, DayPartTotals.VehiclesKey);
        DayPartTotals.Build(Monday, Monday.AddDays(-1), []).Should().BeEmpty();
    }

    [Fact]
    public void Ein_Zeitpunkt_zaehlt_im_Abschnitt_in_dem_er_liegt()
    {
        var days = DayPartTotals.Build(Monday, Monday, [new DayPartDemand(Monday, null, T(18), T(18), null, DemandKinds.Vehicle, 1m)]);

        days[0].Columns[1].Should().Be(new DayPartColumn(DayPartTotals.VehiclesKey, 0m, 0m, 0m, 1m));
    }

    [Theory]
    [InlineData(1, true, 54)]
    [InlineData(1, false, 9)]
    [InlineData(9, true, 54)]
    [InlineData(9, false, 9)]
    [InlineData(54, true, 54)]
    [InlineData(54, false, 9)]
    public void Der_Status_der_Agentur_Bestellung_folgt_dem_Versand(int current, bool succeeded, int expected)
    {
        AgencyOrderRules.NextStatus(current, succeeded).Should().Be(expected);
    }

    [Fact]
    public void Es_gibt_keinen_Rueckweg_auf_bereit_und_keinen_unbekannten_Status()
    {
        AgencyOrderRules.CanChange(AgencyOrderRules.Sent, AgencyOrderRules.Ready).Should().BeFalse();
        AgencyOrderRules.CanChange(AgencyOrderRules.Failed, AgencyOrderRules.Sent).Should().BeTrue();
        AgencyOrderRules.CanChange(7, AgencyOrderRules.Sent).Should().BeFalse();
        AgencyOrderRules.IsKnown(54).Should().BeTrue();
        AgencyOrderRules.IsKnown(25).Should().BeFalse();

        var unknown = () => AgencyOrderRules.NextStatus(25, true);
        unknown.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Der_Vermerk_nennt_Versandzeit_oder_Fehler()
    {
        AgencyOrderRules.SentNote(new DateTime(2026, 11, 26, 7, 5, 59)).Should().Be("Versendet am 26.11.2026 07:05");
        AgencyOrderRules.FailedNote("  Server nicht erreichbar: 'smtp' ").Should().Be("Fehler: Server nicht erreichbar: 'smtp'");
        AgencyOrderRules.FailedNote(null).Should().Be("Fehler: unbekannt");
        AgencyOrderRules.NotSentNote.Should().Be("noch nicht gesendet");
    }
}
