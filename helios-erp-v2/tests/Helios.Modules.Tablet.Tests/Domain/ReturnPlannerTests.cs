using FluentAssertions;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Modules.Tablet.Domain.Returns;

namespace Helios.Modules.Tablet.Tests.Domain;

/// <summary>Buchung einer Rückdatei ohne Datenbank (XR-22 bis XR-31; XF-10, XF-14 bis XF-16, XF-18).</summary>
public sealed class ReturnPlannerTests
{
    private static readonly Guid _taskId = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid _leader = Guid.Parse("00000000-0000-0000-0000-0000000000e1");
    private static readonly Guid _packer = Guid.Parse("00000000-0000-0000-0000-0000000000e2");
    private static readonly Guid _agencyMan = Guid.Parse("00000000-0000-0000-0000-0000000000e3");
    private static readonly Guid _truck = Guid.Parse("00000000-0000-0000-0000-0000000000f1");
    private static readonly Guid _agencyCar = Guid.Parse("00000000-0000-0000-0000-0000000000f2");
    private static readonly Guid _leaderAssignment = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
    private static readonly Guid _packerAssignment = Guid.Parse("00000000-0000-0000-0000-0000000000b2");
    private static readonly Guid _truckAssignment = Guid.Parse("00000000-0000-0000-0000-0000000000b3");
    private static readonly Guid _function = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    private static readonly Guid _box = Guid.Parse("00000000-0000-0000-0000-0000000000d1");
    private static readonly Guid _paper = Guid.Parse("00000000-0000-0000-0000-0000000000d2");
    private static readonly Guid _boxPosition = Guid.Parse("00000000-0000-0000-0000-0000000000d9");

    [Fact]
    public void XR22_Person_ueber_den_neuen_Schlüssel_der_Zuteilung_mit_Stunden_und_Pause_auf_zwei_Stellen()
    {
        var plan = Plan(Position(2, "55503", "123456", 8.917m, 0.505m, new TimeOnly(7, 0), new TimeOnly(16, 35)));

        var row = plan.Resources.Should().ContainSingle().Subject;
        row.AssignmentId.Should().Be(_leaderAssignment);
        row.ResourceKind.Should().Be(TabletResourceKinds.Employee);
        row.ResourceId.Should().Be(_leader);
        row.FunctionId.Should().Be(_function);
        row.Hours.Should().Be(8.92m);
        row.BreakHours.Should().Be(0.51m);
        row.Kilometres.Should().BeNull("XF-16: eine Personenzeile setzt keine Kilometer");
        row.TimeFrom.Should().Be(new TimeOnly(7, 0));
        row.DateFrom.Should().Be(new DateOnly(2026, 11, 26));
        plan.Positions.Should().ContainSingle().Which.State.Should().Be(TabletInboundPositionStates.Booked);
        plan.Warnings.Should().BeEmpty();
    }

    [Fact]
    public void XR17_XR19_Alter_Schluessel_der_Zuteilung_auch_mit_Vorsatz_und_Bindestrich()
    {
        var plan = Plan(Position(2, "XS-7777002", "234567", 8m));

        plan.Resources.Should().ContainSingle().Which.AssignmentId.Should().Be(_packerAssignment);
    }

    [Fact]
    public void XF14_Fehlt_die_Zuteilung_gilt_die_Personalnummer_mit_Warnung()
    {
        var plan = Plan(Position(2, "99999999", "234567", 4m));

        var row = plan.Resources.Should().ContainSingle().Subject;
        row.ResourceId.Should().Be(_packer);
        row.AssignmentId.Should().Be(_packerAssignment, "die Ressource hat in der Etappe eine Zuteilung");
        plan.Warnings.Should().Contain(TabletRules.ReturnAssignmentMissing);
    }

    [Fact]
    public void XR23_Agenturmitarbeiter_ohne_Zuteilung_und_unbekannte_Person_uebersprungen()
    {
        var plan = Plan(Position(2, "", "4711", 5m), Position(2, "", "8888", 5m));

        var row = plan.Resources.Should().ContainSingle().Subject;
        row.ResourceKind.Should().Be(TabletResourceKinds.AgencyEmployee);
        row.ResourceId.Should().Be(_agencyMan);
        row.AssignmentId.Should().BeNull();
        row.DateTo.Should().Be(new DateOnly(2026, 11, 27), "ohne Zuteilung gilt das Datum der Etappe");
        plan.Positions.Should().Equal(
            new TabletPlannedPosition(1, TabletInboundPositionStates.Booked, null),
            new TabletPlannedPosition(2, TabletInboundPositionStates.Skipped, TabletRules.ReturnUnknownResource));
    }

    [Fact]
    public void XR24_XF16_Fahrzeug_mit_Kilometern_ohne_Stunden_Agenturfahrzeug_ab_100000()
    {
        var plan = Plan(Position(3, "55505", "17", 123.4m), Position(3, "", "100004", 80m));

        plan.Resources.Should().HaveCount(2);
        plan.Resources[0].Should().Match<TabletPlannedResource>(row =>
            row.AssignmentId == _truckAssignment && row.ResourceId == _truck && row.Kilometres == 123.4m && row.Hours == null && row.BreakHours == null);
        plan.Resources[1].Should().Match<TabletPlannedResource>(row =>
            row.ResourceKind == TabletResourceKinds.AgencyVehicle && row.ResourceId == _agencyCar && row.Kilometres == 80m && row.AssignmentId == null);
    }

    [Fact]
    public void XR28_Material_ueber_Schluessel_sonst_Nummer_summiert_je_Artikel()
    {
        var plan = Plan(
            Position(1, "901", "", 3m),
            Position(1, "901", "", 2m),
            Position(1, "A-1002", "", 1.5m),
            Position(1, "nicht da", "", 1m));

        plan.Materials.Should().BeEquivalentTo([
            new TabletPlannedMaterial(_box, 5m, _boxPosition),
            new TabletPlannedMaterial(_paper, 1.5m, null),
        ]);
        plan.Positions.Last().Should().Be(new TabletPlannedPosition(4, TabletInboundPositionStates.Skipped, TabletRules.ReturnUnknownItem));
    }

    [Fact]
    public void XR25_Verrechnete_Zeile_bleibt_unveraendert_mit_Warnung()
    {
        var task = Task() with
        {
            ReportRows = [new TabletStateReportRow(Guid.NewGuid(), _leaderAssignment, TabletResourceKinds.Employee, _leader, TabletReportOrigins.Interface, true)],
        };

        var plan = ReturnPlanner.Plan(Message(Position(2, "55503", "123456", 8m)), task, Lookups());

        plan.Resources.Should().BeEmpty();
        plan.Warnings.Should().Contain(TabletRules.ReturnRowLocked);
    }

    [Fact]
    public void Dieselbe_Ressource_am_selben_Tag_zweimal_wird_zusammengezaehlt()
    {
        // Schlussprüfung Welle 8, Befund 4: wie der Auftrag (RF-36) zählen die Mengen zusammen, statt dass die zweite Position verloren geht.
        var plan = Plan(Position(2, "55503", "123456", 8m), Position(2, "", "123456", 2m));

        plan.Resources.Should().ContainSingle().Which.Hours.Should().Be(10m);
        plan.Warnings.Should().Contain(TabletReturnRules.ResourceMerged).And.NotContain(TabletRules.ReturnDuplicateResource);
    }

    [Fact]
    public void XR29_XR30_Unterschriften_und_Anhaenge_mit_sicherem_Namen_ohne_Doppel()
    {
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2];
        byte[] pdf = [.. "%PDF-1.4"u8.ToArray(), 1, 2, 3];
        byte[] unknown = [1, 2, 3, 4];
        var message = Message() with
        {
            Signature = jpeg,
            Signature2 = jpeg,
            Infos =
            [
                new TabletReturnInfo(5, "..\\Rapport.pdf", null, pdf),
                new TabletReturnInfo(5, "Bilddokumentation", null, pdf),
                new TabletReturnInfo(5, "Foto", null, unknown),
                new TabletReturnInfo(3, "Rapporttext", "", null),
            ],
        };

        var plan = ReturnPlanner.Plan(message, Task(), Lookups());

        plan.Attachments.Select(attachment => (attachment.Kind, attachment.FileName, attachment.InfoSequence)).Should().Equal(
            (TabletAttachmentKinds.Signature, "300-00017-A2-Unterschrift.jpg", (int?)null),
            (TabletAttachmentKinds.Signature2, "300-00017-A2-Unterschrift2.jpg", (int?)null),
            (TabletAttachmentKinds.Document, "Rapport.pdf", (int?)1),
            (TabletAttachmentKinds.Document, "Muster AG_26.11.2026_300-00017-A2-Anhang.bin", (int?)3));
        plan.Warnings.Should().Contain(TabletRules.ReturnAttachmentUnknownType);
    }

    [Fact]
    public void Schluessel_der_Datei_werden_gesammelt()
    {
        var keys = ReturnPlanner.CollectKeys(Message(
            Position(2, "55503", "123456", 1m),
            Position(3, "x-55505", "100004", 1m),
            Position(3, "", "17", 1m),
            Position(1, "901", "", 1m),
            Position(1, "A-1002", "", 1m)));

        keys.AssignmentKeys.Should().Equal(55503, 55505);
        keys.PersonNumbers.Should().Equal(123456);
        keys.VehicleKeys.Should().Equal(17);
        keys.AgencyVehicleKeys.Should().Equal(4);
        keys.ItemKeys.Should().Equal(901);
        keys.ItemNumbers.Should().BeEquivalentTo(["901", "A-1002"]);
    }

    [Fact]
    public void Eine_fremde_Etappe_wird_abgewiesen()
    {
        var task = Task() with { TaskNumber = 3 };

        FluentActions.Invoking(() => ReturnPlanner.Plan(Message(), task, Lookups())).Should().Throw<ArgumentException>();
    }

    private static TabletReturnPlan Plan(params TabletReturnPosition[] positions) =>
        ReturnPlanner.Plan(Message(positions), Task(), Lookups());

    private static TabletReturn Message(params TabletReturnPosition[] positions) =>
        new(10_000_001, "300-00017-A2", "Kunde", null, null, null, new TimeOnly(7, 0), new TimeOnly(17, 0), null, positions, []);

    private static TabletReturnPosition Position(int type, string itemId, string description2, decimal quantity, decimal? breakHours = null, TimeOnly? from = null, TimeOnly? to = null) =>
        new(type, 1, itemId, description2, quantity, breakHours, from, to, []);

    private static TabletTaskState Task() => new(
        _taskId,
        30000017,
        2,
        new DateOnly(2026, 11, 26),
        new DateOnly(2026, 11, 27),
        TabletTransferStatuses.InPortal,
        "Muster AG",
        [
            new TabletStateAssignment(_leaderAssignment, 7777001, TabletResourceKinds.Employee, _leader, _function, new DateOnly(2026, 11, 26), new DateOnly(2026, 11, 26)),
            new TabletStateAssignment(_packerAssignment, 7777002, TabletResourceKinds.Employee, _packer, _function, new DateOnly(2026, 11, 26), new DateOnly(2026, 11, 26)),
            new TabletStateAssignment(_truckAssignment, null, TabletResourceKinds.Vehicle, _truck, null, new DateOnly(2026, 11, 26), new DateOnly(2026, 11, 26)),
        ],
        [new TabletStatePosition(_boxPosition, _box, 0m)],
        []);

    private static TabletReturnLookups Lookups() => new()
    {
        AssignmentsByKey = new Dictionary<int, Guid> { [55503] = _leaderAssignment, [55505] = _truckAssignment },
        EmployeesByNumber = new Dictionary<int, Guid> { [123456] = _leader, [234567] = _packer },
        AgencyEmployeesByNumber = new Dictionary<int, Guid> { [4711] = _agencyMan },
        VehiclesByKey = new Dictionary<int, Guid> { [17] = _truck },
        AgencyVehiclesByKey = new Dictionary<int, Guid> { [4] = _agencyCar },
        ItemsByKey = new Dictionary<int, Guid> { [901] = _box },
        ItemsByNumber = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase) { ["a-1002"] = _paper },
    };
}
