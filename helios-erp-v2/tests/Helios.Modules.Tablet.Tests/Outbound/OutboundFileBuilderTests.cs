using FluentAssertions;
using Helios.Modules.Tablet.Application.Outbound;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Returns;
using Helios.Modules.Tablet.Tests.Outbound.Fakes;

namespace Helios.Modules.Tablet.Tests.Outbound;

/// <summary>Belegung der Hindateien aus den Daten der Ports (Entwurf 2.4, 2.5; XR-05, XR-13).</summary>
public sealed class OutboundFileBuilderTests
{
    private static OrderFileKeys Keys() => new(
        new Dictionary<Guid, int>
        {
            [OutboundSamples.LeaderAssignment] = 7_000_001,
            [OutboundSamples.HelperAssignment] = 8_000_000,
            [OutboundSamples.AgencyAssignment] = 7_000_003,
            [OutboundSamples.VehicleAssignment] = 7_000_004,
            [OutboundSamples.AgencyVehicleAssignment] = 7_000_005,
            [OutboundSamples.PartnerAssignment] = 7_000_006,
        },
        new Dictionary<Guid, int> { [OutboundSamples.Truck] = 17, [OutboundSamples.PartnerTruck] = 99 },
        new Dictionary<Guid, int> { [OutboundSamples.AgencyVan] = 4 },
        new Dictionary<Guid, int> { [OutboundSamples.Boxes] = 901, [OutboundSamples.Paper] = 902 });

    [Fact]
    public void Order_traegt_Kennung_Auftraggeber_Teamleiter_Bereich_und_erste_Ladeadresse()
    {
        var file = OutboundFileBuilder.BuildOrderFile(OutboundSamples.Task(), Keys());

        var order = file.Order;
        order.OrderId.Should().Be(OutboundSamples.OrderId);
        order.OrderDate.Should().Be(new DateOnly(2026, 11, 27));
        order.PrincipalName1.Should().Be("Muster, Anna (12345)");
        order.PrincipalName2.Should().Be("4711 Zeit: 08:00");
        order.LeaderNumber.Should().Be("123456");
        order.CommissionId.Should().Be("301");
        order.ExternalOrderRef.Should().Be("Sachbearbeiterin");
        order.Mail.Should().Be("kontakt@example.invalid");
        order.PickupNotes.Should().Be("Bemerkung der Disposition");
        order.LoadAddress.Should().Be(new TabletPrincipalAddress("Bahnhofstrasse 1", "8000", "Zürich", "CH"), "die erste Ladeadresse nach Reihenfolge; ohne Land gilt CH");
        file.Supplements.Should().BeEmpty("XR-09: ohne Dokumentablage keine ORDER_SUPPLEMENT");
    }

    [Fact]
    public void Auftragstext_wird_aus_dem_Kopf_den_Adressen_und_dem_Material_gebildet()
    {
        var notes = OutboundFileBuilder.BuildOrderFile(OutboundSamples.Task(), Keys()).Order.Notes;

        notes.Should().StartWith("Dossier-Nr.: 4711\r\nAuftrags-Nr.: 300-00017-A2\r\n");
        notes.Should().Contain("Auftraggeber: Muster, Anna (12345)");
        notes.Should().Contain("L1:  8000 Zürich Bahnhofstrasse 1 Alt Anna EG");
        notes.Should().Contain("A2:  8800 Thalwil Seeweg 2 Neu Anna 3. Stock");
        notes.Should().Contain("Umzugskarton, Menge: 12.0");
        notes.Should().NotContain("Lagermiete").And.NotContain("Dienstleistung");
    }

    [Fact]
    public void Positionen_Fahrzeuge_dann_Personen_dann_Material_mit_laufender_Pos_Id()
    {
        var positions = OutboundFileBuilder.BuildOrderFile(OutboundSamples.Task(), Keys()).Positions;

        positions.Select(position => position.PositionType).Should().Equal(3, 3, 3, 2, 2, 2, 1, 1);
        positions.Select(position => position.PosId).Should().Equal(1, 2, 3, 4, 5, 6, 7, 8);
        positions.Should().OnlyContain(position => position.OrderId == OutboundSamples.OrderId);
    }

    [Fact]
    public void Fahrzeuge_tragen_Schluessel_Agentur_plus_100000_und_Vertragsart()
    {
        var vehicles = OutboundFileBuilder.BuildOrderFile(OutboundSamples.Task(), Keys()).Positions
            .Where(position => position.PositionType == TabletPositionTypes.Vehicle)
            .ToList();

        vehicles.Select(vehicle => vehicle.Description2).Should().Equal("17", "99", "100004");
        vehicles.Select(vehicle => vehicle.Notes).Should().Equal(VehicleFileMapping.Internal, VehicleFileMapping.Partner, UserFileMapping.Agency);
        vehicles.Select(vehicle => vehicle.Description1).Should().Equal("10017", "Partner AG", "Agenturwagen");
        vehicles[0].ItemId.Should().Be("V-7000004").And.NotContain(".", "XOR trennt Kennungen am Punkt");
        vehicles[0].Free1.Should().Be("LKW gross");
        vehicles[0].Free2.Should().Be("ZH 1");
        vehicles.Should().OnlyContain(vehicle => vehicle.Quantity == 1m && vehicle.Unit == OutboundMapping.VehicleUnit);
    }

    [Fact]
    public void Personen_nur_disponiert_und_mit_Funktion_nach_Funktion_Art_und_Name()
    {
        var persons = OutboundFileBuilder.BuildOrderFile(OutboundSamples.Task(), Keys()).Positions
            .Where(position => position.PositionType == TabletPositionTypes.Person)
            .ToList();

        persons.Select(person => person.Description2).Should().Equal("123456", "234567", "345678");
        persons.Select(person => person.ItemId).Should().Equal("7000001", "8000000", "7000003");
        persons[0].Description1.Should().Be("Chauffeur Muster, Hans");
        persons[0].Free1.Should().Be("07:00");
        persons[0].Free2.Should().Be("16:30");
        persons[0].Quantity.Should().Be(9m, "ganze Stunden wie DATEDIFF(HH): 16 − 7");
    }

    [Fact]
    public void Material_nur_Verkauf_und_Miete_ohne_Lagermiete()
    {
        var items = OutboundFileBuilder.BuildOrderFile(OutboundSamples.Task(), Keys()).Positions
            .Where(position => position.PositionType == TabletPositionTypes.Item)
            .ToList();

        items.Select(item => item.ItemId).Should().Equal("901", "902");
        items.Select(item => item.Quantity).Should().Equal(12m, 1.5m);
        items.Should().OnlyContain(item => item.Description2.Length == 0);
    }

    [Theory]
    [InlineData(7, 0, 16, 30, 9)]
    [InlineData(22, 0, 2, 0, 4)]
    [InlineData(8, 15, 8, 45, 0)]
    public void Geplante_Stunden_wie_DATEDIFF_HH(int fromHour, int fromMinute, int toHour, int toMinute, int expected)
    {
        OutboundMapping.PlannedHours(new TimeOnly(fromHour, fromMinute), new TimeOnly(toHour, toMinute)).Should().Be(expected);
        OutboundMapping.PlannedHours(null, new TimeOnly(toHour, toMinute)).Should().Be(0m);
    }

    [Fact]
    public void Mitarbeiterliste_laesst_Personen_ohne_Nummer_weg_XF07_und_kennzeichnet_Agenturen()
    {
        var content = OutboundFileBuilder.BuildUsers(OutboundSamples.Employees());

        content.WithoutNumber.Should().Be(1);
        content.Users.Select(user => user.UserId).Should().Equal("123456", "234567", "345678");
        content.Numbers.Should().Equal(123456, 234567, 345678);
        content.Users[2].CommissionBase.Should().Be(UserFileMapping.Agency);
        content.Users[2].Enabled.Should().BeFalse();
        content.Users[0].CommissionBase.Should().Be("Festangestellter");
        content.Users[0].UserGroupId.Should().Be("301");
    }

    [Fact]
    public void Mitarbeiterliste_schreibt_doppelte_Nummern_nur_einmal()
    {
        var employees = OutboundSamples.Employees();
        employees.Add(new(Guid.NewGuid(), TabletResourceKinds.AgencyEmployee, OutboundSamples.LeaderNumber, "Agentur", "Doppelt", 301, string.Empty, true, true));

        var content = OutboundFileBuilder.BuildUsers(employees);

        content.Duplicates.Should().Be(1);
        content.Users.Count(user => user.UserId == "123456").Should().Be(1);
    }

    [Fact]
    public void Fahrzeugliste_Agenturfahrzeug_ohne_100000_mit_Vertragsart()
    {
        var content = OutboundFileBuilder.BuildVehicles(
            OutboundSamples.Vehicles(),
            new Dictionary<Guid, int> { [OutboundSamples.Truck] = 17, [OutboundSamples.PartnerTruck] = 99 },
            new Dictionary<Guid, int> { [OutboundSamples.AgencyVan] = 4 });

        content.Vehicles.Select(vehicle => vehicle.VehicleId).Should().Equal("17", "99", "4");
        content.Vehicles.Select(vehicle => vehicle.Note).Should().Equal(VehicleFileMapping.Internal, VehicleFileMapping.Partner, UserFileMapping.Agency);
        content.Vehicles[0].Name.Should().Be("10017 LKW gross");
        content.Vehicles[2].UserGroupId.Should().BeEmpty();
    }

    [Fact]
    public void Artikelliste_mit_Zusatz_V_und_M()
    {
        var content = OutboundFileBuilder.BuildItems(OutboundSamples.Items(), new Dictionary<Guid, int> { [OutboundSamples.Boxes] = 901, [OutboundSamples.Paper] = 902 });

        content.Items.Select(item => item.Description).Should().Equal("Umzugskarton (M)", "Packpapier (V)");
        content.Items.Select(item => item.ExternalKey).Should().Equal("901", "902");
    }

    [Fact]
    public void Schluesselanfragen_nennen_nur_gesendete_Zeilen_mit_altem_Schluessel()
    {
        var requests = OutboundFileBuilder.KeyRequests(OutboundSamples.Task());

        requests.Assignments.Should().HaveCount(6);
        requests.Assignments.Should().Contain(new OutboundKeyRequest(OutboundSamples.LeaderAssignment, 7_000_001));
        requests.Vehicles.Should().Equal(new OutboundKeyRequest(OutboundSamples.Truck, 17), new OutboundKeyRequest(OutboundSamples.PartnerTruck, 99));
        requests.AgencyVehicles.Should().Equal(new OutboundKeyRequest(OutboundSamples.AgencyVan, 4));
        requests.Items.Select(request => request.LegacyId).Should().Equal(901, 902);
    }
}

/// <summary>Auswahl einer Etappe (XR-01 bis XR-04).</summary>
public sealed class OutboundSelectionTests
{
    [Fact]
    public void Eine_markierte_disponierte_Etappe_mit_Teamleiter_ist_sendbar()
    {
        OutboundSelection.Check(OutboundSamples.Task()).Should().BeNull();
    }

    [Theory]
    [InlineData(54, TabletRules.TransferFinished)]
    [InlineData(0, TabletRules.TransferNotMarked)]
    [InlineData(5, TabletRules.TransferNotMarked)]
    [InlineData(9, TabletRules.TransferNotMarked)]
    public void Uebertragungsstatus_entscheidet(int transferStatus, string rule)
    {
        OutboundSelection.Check(OutboundSamples.Task(transferStatus: transferStatus))!.Rule.Should().Be(rule);
    }

    [Fact]
    public void Status_5_nur_mit_acceptInPortal()
    {
        OutboundSelection.Check(OutboundSamples.Task(transferStatus: 5), acceptInPortal: true).Should().BeNull();
    }

    [Fact]
    public void Nicht_disponierte_Etappen_werden_mit_Grund_abgelehnt()
    {
        var task = OutboundSamples.Task();

        OutboundSelection.Check(task with { ShowInScheduling = false })!.Rule.Should().Be(TabletRules.TransferNotScheduled);
        OutboundSelection.Check(task with { TaskStatus = 24 })!.Rule.Should().Be(TabletRules.TransferNotScheduled);
        OutboundSelection.Check(task with { TaskStatus = 100 })!.Rule.Should().Be(TabletRules.TransferNotScheduled);
        OutboundSelection.Check(task with { AssignmentCount = 0 })!.Rule.Should().Be(TabletRules.TransferNotScheduled);
        OutboundSelection.Check(task with { IsDossierActive = false })!.Message.Should().Contain("Dossier");
    }

    [Fact]
    public void Ohne_Teamleiter_mit_Personalnummer_wird_nicht_gesendet_XR04()
    {
        var rejection = OutboundSelection.Check(OutboundSamples.Task(leaderNumber: 0));

        rejection!.Rule.Should().Be(TabletRules.TransferNoLeader);
        rejection.Message.Should().NotContain("Muster", "Meldungen tragen keine Namen");
    }

    [Fact]
    public void Ohne_bildbare_Kennung_wird_nicht_gesendet()
    {
        OutboundSelection.Check(OutboundSamples.Task(orderNumber: 999))!.Rule.Should().Be(TabletRules.FormatInvalid);
    }
}
