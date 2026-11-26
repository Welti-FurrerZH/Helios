using FluentAssertions;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Modules.Tablet.Domain.Returns;

namespace Helios.Modules.Tablet.Tests.Domain.Returns;

/// <summary>
/// Doppel in der Rückdatei (Schlussprüfung Welle 8, Befund 4): erkannt über Art, Ressource und Tag der
/// Zuteilung (sonst der Etappe), echte Doppel zusammengezählt wie im Auftrag (<c>ApplyTabletReturn</c>, RF-36).
/// Dazu der Name eines gelieferten Dokuments nach XR-30 (Befund 12).
/// </summary>
public sealed class ReturnPlannerDayTests
{
    private const string OrderId = "300-00017-A2";
    private static readonly Guid TaskId = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Person = Guid.Parse("00000000-0000-0000-0000-000000004711");
    private static readonly Guid Agency = Guid.Parse("00000000-0000-0000-0000-0000000000e3");
    private static readonly Guid Truck = Guid.Parse("00000000-0000-0000-0000-0000000000f1");
    private static readonly Guid Monday = Guid.Parse("00000000-0000-0000-0000-000000001001");
    private static readonly Guid Tuesday = Guid.Parse("00000000-0000-0000-0000-000000001002");
    private static readonly Guid TruckMonday = Guid.Parse("00000000-0000-0000-0000-000000001003");
    private static readonly Guid Function = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    private static readonly DateOnly Day1 = new(2026, 11, 23);
    private static readonly DateOnly Day2 = new(2026, 11, 24);

    [Fact]
    public void Zweitaegige_Etappe_Person_4711_am_Montag_und_Dienstag_ergibt_zwei_Zeilen_mit_allen_Stunden()
    {
        var plan = Plan(
            Position(2, "1001", "4711", 8.5m, 0.5m, new TimeOnly(7, 0), new TimeOnly(16, 0)),
            Position(2, "1002", "4711", 6m, 0.25m, new TimeOnly(8, 0), new TimeOnly(14, 15)));

        plan.Resources.Select(row => (row.AssignmentId, row.DateFrom, row.DateTo, row.Hours, row.BreakHours)).Should().Equal(
            ((Guid?)Monday, Day1, Day1, (decimal?)8.5m, (decimal?)0.5m),
            ((Guid?)Tuesday, Day2, Day2, (decimal?)6m, (decimal?)0.25m));
        plan.Positions.Should().OnlyContain(position => position.State == TabletInboundPositionStates.Booked);
        plan.Warnings.Should().NotContain(TabletRules.ReturnDuplicateResource).And.NotContain(TabletReturnRules.ResourceMerged);
    }

    [Fact]
    public void Dieselbe_Zuteilung_zweimal_Stunden_und_Pause_zusammen_Beginn_und_Ende_umfassen_beide()
    {
        var plan = Plan(
            Position(2, "1001", "4711", 4m, 0.25m, new TimeOnly(7, 0), new TimeOnly(11, 15)),
            Position(2, "1001", "4711", 3.5m, 0.25m, new TimeOnly(12, 0), new TimeOnly(15, 45)));

        var row = plan.Resources.Should().ContainSingle().Subject;
        row.Should().Be(new TabletPlannedResource(1, Monday, TabletResourceKinds.Employee, Person, Function, Day1, Day1, new TimeOnly(7, 0), new TimeOnly(15, 45), 7.5m, null, 0.5m));
        plan.Positions.Should().Equal(
            new TabletPlannedPosition(1, TabletInboundPositionStates.Booked, null),
            new TabletPlannedPosition(2, TabletInboundPositionStates.Booked, TabletReturnRules.ResourceMerged));
        plan.Warnings.Should().Contain(TabletReturnRules.ResourceMerged);
    }

    [Fact]
    public void Ohne_Zuteilung_gilt_die_Zuteilung_derselben_Ressource_und_ihr_Tag()
    {
        var plan = Plan(
            Position(2, "1001", "4711", 4m),
            Position(2, "", "4711", 1.25m));

        var row = plan.Resources.Should().ContainSingle().Subject;
        row.AssignmentId.Should().Be(Monday);
        row.Hours.Should().Be(5.25m);
        row.BreakHours.Should().BeNull("keine Position nennt eine Pause");
    }

    [Fact]
    public void Agenturmitarbeiter_ohne_Zuteilung_zweimal_am_Tag_der_Etappe_wird_zusammengezaehlt()
    {
        var plan = Plan(Position(2, "", "8800", 2m), Position(2, "", "8800", 3m));

        var row = plan.Resources.Should().ContainSingle().Subject;
        row.ResourceKind.Should().Be(TabletResourceKinds.AgencyEmployee);
        row.AssignmentId.Should().BeNull();
        row.DateFrom.Should().Be(Day1);
        row.Hours.Should().Be(5m);
    }

    [Fact]
    public void Fahrzeug_zweimal_am_selben_Tag_Kilometer_zusammen_ohne_Stunden()
    {
        var plan = Plan(Position(3, "1003", "17", 40m), Position(3, "", "17", 35.5m));

        var row = plan.Resources.Should().ContainSingle().Subject;
        row.AssignmentId.Should().Be(TruckMonday);
        row.Kilometres.Should().Be(75.5m);
        row.Hours.Should().BeNull("XF-16");
        row.BreakHours.Should().BeNull("XF-16");
    }

    [Fact]
    public void Person_und_Fahrzeug_am_selben_Tag_sind_keine_Doppel()
    {
        var plan = Plan(Position(2, "1001", "4711", 8m), Position(3, "1003", "17", 40m));

        plan.Resources.Should().HaveCount(2);
        plan.Warnings.Should().NotContain(TabletReturnRules.ResourceMerged);
    }

    [Theory]
    [InlineData("Rapport.pdf", ".pdf", "Rapport.pdf")]
    [InlineData("..\\..\\Rapport.pdf", ".pdf", "Rapport.pdf")]
    [InlineData("Foto vom Lager", ".jpg", "Muster AG_23.11.2026_300-00017-A2-Anhang.jpg")]
    [InlineData(null, ".bin", "Muster AG_23.11.2026_300-00017-A2-Anhang.bin")]
    public void XR30_Name_eines_Dokuments_aus_DESCRIPTION1_sonst_Kunde_Datum_und_Kennung(string? description1, string extension, string expected)
    {
        ReturnPlanner.DocumentFileName(Task(), OrderId, description1, extension).Should().Be(expected);
    }

    private static TabletReturnPlan Plan(params TabletReturnPosition[] positions) =>
        ReturnPlanner.Plan(
            new TabletReturn(10_000_001, OrderId, "Kunde", null, null, null, null, null, null, positions, []),
            Task(),
            Lookups());

    private static TabletReturnPosition Position(int type, string itemId, string description2, decimal quantity, decimal? breakHours = null, TimeOnly? from = null, TimeOnly? to = null) =>
        new(type, 1, itemId, description2, quantity, breakHours, from, to, []);

    /// <summary>Etappe über zwei Tage: Person 4711 mit Zuteilung 1001 am Montag und 1002 am Dienstag, Lastwagen am Montag.</summary>
    private static TabletTaskState Task() => new(
        TaskId,
        30_000_017,
        2,
        Day1,
        Day2,
        TabletTransferStatuses.InPortal,
        "Muster AG",
        [
            new TabletStateAssignment(Monday, 1001, TabletResourceKinds.Employee, Person, Function, Day1, Day1),
            new TabletStateAssignment(Tuesday, 1002, TabletResourceKinds.Employee, Person, Function, Day2, Day2),
            new TabletStateAssignment(TruckMonday, 1003, TabletResourceKinds.Vehicle, Truck, null, Day1, Day1),
        ],
        [],
        []);

    private static TabletReturnLookups Lookups() => new()
    {
        EmployeesByNumber = new Dictionary<int, Guid> { [4711] = Person },
        AgencyEmployeesByNumber = new Dictionary<int, Guid> { [8800] = Agency },
        VehiclesByKey = new Dictionary<int, Guid> { [17] = Truck },
    };
}
