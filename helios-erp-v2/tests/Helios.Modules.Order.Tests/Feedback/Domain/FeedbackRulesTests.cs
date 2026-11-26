using FluentAssertions;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Tests.Feedback.Domain;

/// <summary>
/// Reine Regeln der Rückmeldung (Entwurf Rückmeldung 4.6): Statusfenster, Stundenvorschlag, Regeln
/// der Ist-Zeilen und der Amortisation. Die Pflicht-Testfälle der Tabelle in 4.6 stehen wörtlich.
/// </summary>
public sealed class FeedbackRulesTests
{
    private static readonly System.Globalization.CultureInfo Invariant = System.Globalization.CultureInfo.InvariantCulture;
    private static readonly Guid Resource = Guid.Parse("0193a5c0-0000-7000-8000-000000000012");
    private static readonly DateOnly Day = new(2026, 12, 1);

    // ---- FeedbackStatusWindow (RF-20, RF-47) -----------------------------------------------------

    [Theory]
    [InlineData(false, false, 25, 29)]
    [InlineData(true, false, 30, 40)]
    [InlineData(false, true, 15, 29)]
    [InlineData(true, true, 15, 29)]
    public void Statusfenster_folgt_den_beiden_Kaestchen(bool reported, bool notScheduled, int from, int to)
    {
        FeedbackStatusWindow.For(reported, notScheduled).Should().Be((from, to));
    }

    [Theory]
    [InlineData(14, false)]
    [InlineData(15, true)]
    [InlineData(25, true)]
    [InlineData(30, true)]
    [InlineData(34, true)]
    [InlineData(35, false)]
    [InlineData(99, false)]
    public void Rueckmelden_geht_von_15_bis_34_also_auch_ohne_Disposition(int status, bool expected)
    {
        FeedbackStatusWindow.IsReportable(status).Should().Be(expected);
        FeedbackStatusWindow.MaxReportableTaskStatus.Should().Be(34);
    }

    // ---- FeedbackHours (RF-32) -------------------------------------------------------------------

    [Theory]
    [InlineData("07:00", "16:30", "9.50")]
    [InlineData("22:00", "02:00", "4.00")]
    [InlineData("08:00", "08:00", "0.00")]
    [InlineData("08:00", "08:20", "0.33")]
    [InlineData("23:59", "00:00", "0.02")]
    public void Stunden_zwischen_zwei_Zeiten_ueber_Mitternacht_plus_24(string from, string to, string expected)
    {
        FeedbackHours.Between(TimeOnly.Parse(from, Invariant), TimeOnly.Parse(to, Invariant))
            .Should().Be(decimal.Parse(expected, Invariant));
    }

    // ---- TaskReportRules (RF-31, RF-33, RF-36, RF-45) --------------------------------------------

    /// <summary>
    /// Berichtigt F-Rm-04: Das Original verwirft jede Zeile mit 0 Stunden und verliert so ein
    /// Fahrzeug mit Kilometern ohne Stunden.
    /// </summary>
    [Theory]
    [InlineData("0", "12", true)]
    [InlineData("0", "0", false)]
    [InlineData("0.25", "0", true)]
    public void Eine_Zeile_zaehlt_mit_Stunden_oder_mit_Kilometern(string hours, string kilometres, bool expected)
    {
        TaskReportRules.CountsAsReported(decimal.Parse(hours, Invariant), decimal.Parse(kilometres, Invariant))
            .Should().Be(expected);
    }

    [Theory]
    [InlineData(OrderResourceKinds.Employee, false)]
    [InlineData(OrderResourceKinds.Vehicle, true)]
    [InlineData(OrderResourceKinds.AgencyEmployee, false)]
    [InlineData(OrderResourceKinds.AgencyVehicle, true)]
    public void Kilometer_gibt_es_nur_bei_Fahrzeugen(int kind, bool expected)
    {
        TaskReportRules.AllowsKilometres(kind).Should().Be(expected);
    }

    [Fact]
    public void Gesperrt_ist_eine_Zeile_mit_Rechnung_oder_Lohn_und_eine_Rueckmeldung_ab_35()
    {
        TaskReportRules.IsRowLocked(null, false).Should().BeFalse();
        TaskReportRules.IsRowLocked(Guid.Empty, false).Should().BeFalse("eine leere Id ist kein Verweis");
        TaskReportRules.IsRowLocked(Guid.NewGuid(), false).Should().BeTrue();
        TaskReportRules.IsRowLocked(null, true).Should().BeTrue();

        TaskReportRules.IsReportLocked(30).Should().BeFalse();
        TaskReportRules.IsReportLocked(35).Should().BeTrue();
        TaskReportRules.IsReportLocked(45).Should().BeTrue();
    }

    [Fact]
    public void Normalize_setzt_Datum_bis_nie_vor_Datum_von_und_rundet()
    {
        var clean = TaskReportRules.Normalize(Row(OrderResourceKinds.Vehicle) with
        {
            DateTo = Day.AddDays(-1),
            HoursWorked = 7.505m,
            Kilometres = 12.344m,
            FunctionId = Guid.Empty,
            AssignmentId = OrderTaskAssignmentId.Empty,
        });

        clean.DateTo.Should().Be(Day);
        clean.HoursWorked.Should().Be(7.51m);
        clean.Kilometres.Should().Be(12.34m);
        clean.FunctionId.Should().BeNull();
        clean.AssignmentId.Should().BeNull();

        TaskReportRules.Normalize(Row(OrderResourceKinds.Employee) with { DateTo = null }).DateTo.Should().Be(Day);
        TaskReportRules.Normalize(Row(OrderResourceKinds.Employee) with { DateTo = Day.AddDays(2) }).DateTo.Should().Be(Day.AddDays(2));
    }

    /// <summary>RF-31: Das Original prüft nichts (A-Rm-05); Ressource und Datum sind Pflicht.</summary>
    [Fact]
    public void Normalize_verlangt_Art_Ressource_und_Datum_von()
    {
        Rejects(() => TaskReportRules.Normalize(Row(0)), TaskReportRules.ResourceKindInvalidRule);
        Rejects(() => TaskReportRules.Normalize(Row(5)), TaskReportRules.ResourceKindInvalidRule);
        Rejects(() => TaskReportRules.Normalize(Row(1) with { ResourceId = Guid.Empty }), TaskReportRules.ResourceRequiredRule);
        Rejects(() => TaskReportRules.Normalize(Row(1) with { DateFrom = default }), TaskReportRules.DateFromRequiredRule);
    }

    [Fact]
    public void Normalize_haelt_Stunden_und_Kilometer_in_den_Grenzen()
    {
        Rejects(() => TaskReportRules.Normalize(Row(1) with { HoursWorked = -0.25m }), TaskReportRules.HoursInvalidRule);
        Rejects(() => TaskReportRules.Normalize(Row(1) with { HoursWorked = 100_000_000m }), TaskReportRules.HoursInvalidRule);
        Rejects(() => TaskReportRules.Normalize(Row(2) with { Kilometres = -1m }), TaskReportRules.KilometresInvalidRule);
        Rejects(() => TaskReportRules.Normalize(Row(2) with { Kilometres = 100_000_000m }), TaskReportRules.KilometresInvalidRule);

        TaskReportRules.Normalize(Row(2) with { HoursWorked = 99_999_999.99m, Kilometres = 99_999_999.99m })
            .Kilometres.Should().Be(TaskReportRules.MaxAmount);
    }

    [Fact]
    public void Normalize_lehnt_Kilometer_bei_Mitarbeitern_ab_ausser_bei_Altdaten()
    {
        Rejects(() => TaskReportRules.Normalize(Row(OrderResourceKinds.Employee) with { Kilometres = 5m }), TaskReportRules.KilometresNotAllowedRule);
        Rejects(() => TaskReportRules.Normalize(Row(OrderResourceKinds.AgencyEmployee) with { Kilometres = 5m }), TaskReportRules.KilometresNotAllowedRule);

        var imported = TaskReportRules.Normalize(Row(OrderResourceKinds.Employee) with { Kilometres = 5m, HoursWorked = -1m }, isImport: true);
        imported.Kilometres.Should().Be(5m);
        imported.HoursWorked.Should().Be(-1m, "Altdaten bleiben, wie sie sind");
    }

    /// <summary>
    /// Berichtigt F-Rm-07: Das Original vergleicht nur die Nummer der Ressource; ein Mitarbeiter und
    /// ein Fahrzeug mit gleicher Nummer verdrängen sich. Hier zählen Art und Id (RF-36).
    /// </summary>
    [Fact]
    public void Doppelt_ist_nur_dieselbe_Art_und_Ressource_am_selben_Tag()
    {
        var employee = Row(OrderResourceKinds.Employee);
        var vehicleWithSameKey = Row(OrderResourceKinds.Vehicle);
        var nextDay = Row(OrderResourceKinds.Employee) with { DateFrom = Day.AddDays(1) };

        TaskReportRules.FindDuplicate([employee, vehicleWithSameKey, nextDay]).Should().BeNull();

        var again = Row(OrderResourceKinds.Employee) with { HoursWorked = 2m };
        TaskReportRules.FindDuplicate([employee, vehicleWithSameKey, again]).Should().BeSameAs(again);
        TaskReportRules.Key(1, Resource, Day).Should().NotBe(TaskReportRules.Key(2, Resource, Day));
    }

    // ---- AmortizationRules (RF-02, RF-03, RF-08, RF-10) ------------------------------------------

    [Theory]
    [InlineData(3, "5", "5", "0")]
    [InlineData(1, "10", "0", "10")]
    [InlineData(1, "10", "8", "8")]
    public void Vorgabe_Menge_Amort(int groupType, string quantity, string delivered, string expected)
    {
        AmortizationRules.DefaultQuantity(groupType, decimal.Parse(quantity, Invariant), decimal.Parse(delivered, Invariant))
            .Should().Be(decimal.Parse(expected, Invariant));
    }

    /// <summary>RF-10; berichtigt F-Rm-14: Der Betrag ist immer Menge × Preis, kaufmännisch gerundet.</summary>
    [Theory]
    [InlineData("1.5", "2.35", "3.53")]
    [InlineData("2.5", "4.10", "10.25")]
    [InlineData("0", "9.90", "0.00")]
    [InlineData("0.5", "0.05", "0.03")]
    public void Gesamt_ist_Menge_mal_Preis_kaufmaennisch_gerundet(string quantity, string price, string expected)
    {
        AmortizationRules.Amount(decimal.Parse(quantity, Invariant), decimal.Parse(price, Invariant))
            .Should().Be(decimal.Parse(expected, Invariant));
    }

    [Theory]
    [InlineData(1, false, true)]
    [InlineData(3, false, true)]
    [InlineData(1, true, false)]
    [InlineData(3, true, false)]
    [InlineData(2, false, false)]
    [InlineData(4, false, false)]
    public void Material_ist_Verkauf_oder_Miete_ohne_Lagermiete(int groupType, bool isWarehouseRent, bool expected)
    {
        AmortizationRules.IsMaterial(groupType, isWarehouseRent).Should().Be(expected);
    }

    [Theory]
    [InlineData(1, true, "(V)")]
    [InlineData(3, true, "(M)")]
    [InlineData(2, false, "")]
    [InlineData(0, false, "")]
    public void Waehlbar_sind_die_Arten_1_und_3_mit_Zusatz_V_bzw_M(int groupType, bool selectable, string suffix)
    {
        AmortizationRules.IsSelectableItem(groupType).Should().Be(selectable);
        AmortizationRules.TypeSuffix(groupType).Should().Be(suffix);
    }

    private static TaskReportResourceData Row(int kind) => new()
    {
        ResourceKind = kind,
        ResourceId = Resource,
        DateFrom = Day,
        DateTo = Day,
        HoursWorked = 1m,
    };

    private static void Rejects(Action action, string rule) =>
        action.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(rule);
}
