using FluentAssertions;
using FluentResults;
using Helios.Modules.Disposition.Application.Common;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Disposition.Application.Planning;
using Helios.Modules.Disposition.Domain.Rules;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using NSubstitute;
using static Helios.Modules.Disposition.Tests.Planning.PlanningSample;

namespace Helios.Modules.Disposition.Tests.Planning;

/// <summary>
/// <see cref="GetPlanning"/> und <see cref="GetPlanningDayParts"/> (Entwurf Disposition 5.8, 8.5):
/// Rechte, Grenzen der Abfrage, Auswahl der Etappen (R-34), Namen, Restmenge und Übersicht.
/// </summary>
public sealed class GetPlanningTests
{
    private static readonly PlanningTestUser Planner = new(DispositionPermissions.PlanningView);

    private static GetPlanning Day(DateOnly? from = null, DateOnly? to = null, int? orderStatus = null) =>
        new(from ?? Monday, to ?? from ?? Monday, Department, orderStatus);

    // ---- Rechte und Grenzen -----------------------------------------------------------------------

    [Fact]
    public async Task Ohne_Leserecht_der_Planung_wird_abgelehnt_und_nichts_gelesen()
    {
        var ports = new PlanningPorts();

        var result = await ports.Handler(new PlanningTestUser(DispositionPermissions.BoardView)).Handle(Day(), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        await ports.Orders.DidNotReceiveWithAnyArgs().ListTasksAsync(default, default, default, default);
    }

    [Fact]
    public async Task Die_Etappen_werden_immer_auf_Bereich_und_Zeitraum_begrenzt_gelesen()
    {
        var ports = new PlanningPorts();

        var result = await ports.Handler(Planner).Handle(Day(Monday, Monday.AddDays(6)), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await ports.Orders.Received(1).ListTasksAsync(Monday, Monday.AddDays(6), Department, Arg.Any<CancellationToken>());
        await ports.Orders.DidNotReceiveWithAnyArgs().ListUntimedTasksAsync(default, default, default, default);
        await ports.Orders.DidNotReceiveWithAnyArgs().ListBusyAsync(default, default, default);
        await ports.Resources.Received(1).ListAgencyResourcesAsync(Department, Monday, Monday.AddDays(6), Arg.Any<CancellationToken>());
        await ports.Resources.Received(1).ListAbsencesAsync(Monday, Monday.AddDays(6), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ein_Zeitraum_ueber_92_Tage_oder_mit_Ende_vor_Beginn_wird_abgelehnt_bevor_gelesen_wird()
    {
        var ports = new PlanningPorts();

        var tooLong = await ports.Handler(Planner).Handle(Day(Monday, Monday.AddDays(93)), CancellationToken.None);
        var reversed = await ports.Handler(Planner).Handle(new GetPlanning(Monday, Monday.AddDays(-1), Department), CancellationToken.None);
        var longest = await ports.Handler(Planner).Handle(Day(Monday, Monday.AddDays(92)), CancellationToken.None);

        tooLong.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>().Which.Message.Should().Be(PlanningRules.RangeTooLongMessage);
        reversed.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>().Which.Message.Should().Be(PlanningRules.RangeOrderMessage);
        longest.IsSuccess.Should().BeTrue();
        await ports.Orders.ReceivedWithAnyArgs(1).ListTasksAsync(default, default, default, default);
    }

    [Fact]
    public void Die_Pruefung_der_Abfrage_verlangt_Datum_Zeitraum_und_Bereich()
    {
        var validator = new GetPlanningValidator();

        validator.Validate(Day()).IsValid.Should().BeTrue();
        validator.Validate(Day(Monday, Monday.AddDays(92), 25)).IsValid.Should().BeTrue();
        validator.Validate(Day(Monday, Monday.AddDays(93))).Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be(PlanningRules.RangeTooLongMessage);
        validator.Validate(new GetPlanning(Monday, Monday.AddDays(-1), Department)).Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be(PlanningRules.RangeOrderMessage);
        validator.Validate(new GetPlanning(Monday, Monday, Guid.Empty)).Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be(PlanningRules.DepartmentRequiredMessage);
        validator.Validate(Day(orderStatus: -1)).IsValid.Should().BeFalse();
        new GetPlanningDayPartsValidator().Validate(new GetPlanningDayParts(Monday, Monday.AddDays(93), Department)).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Ein_Fehler_des_Auftrags_geht_unveraendert_zurueck()
    {
        var ports = new PlanningPorts();
        ports.Orders.ListTasksAsync(default, default, default, default)
            .ReturnsForAnyArgs(Result.Fail<IReadOnlyList<DispoTask>>(IntegrationErrors.Unavailable("disposition_order_gateway")));

        var result = await ports.Handler(Planner).Handle(Day(), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>();
    }

    // ---- Auswahl der Etappen (R-34) ---------------------------------------------------------------

    [Fact]
    public async Task Etappen_inaktiver_Dossiers_fehlen_ohne_Angabe_zum_Dossier_gilt_die_Etappe_als_aktiv()
    {
        var activeDossier = Guid.NewGuid();
        var closedDossier = Guid.NewGuid();
        var unknownDossier = Guid.NewGuid();
        var ports = new PlanningPorts();
        ports.Tasks(
            Task(order: 30000001, depotFrom: T(8), depotTo: T(12), dossier: activeDossier),
            Task(order: 30000002, depotFrom: T(8), depotTo: T(12), dossier: closedDossier),
            Task(order: 30000003, depotFrom: T(8), depotTo: T(12), dossier: unknownDossier),
            Task(order: 30000004, depotFrom: T(8), depotTo: T(12)));
        ports.Names.GetDossiersAsync(default!, default)
            .ReturnsForAnyArgs([new DispoDossier(activeDossier, 1232611001, true), new DispoDossier(closedDossier, 1232611002, false)]);

        var result = await ports.Handler(Planner).Handle(Day(), CancellationToken.None);

        result.Value.Tasks.Select(task => task.OrderNumber).Should().Equal(30000001, 30000003, 30000004);
        result.Value.Tasks[0].DossierNumber.Should().Be(1232611001);
    }

    [Fact]
    public async Task Der_Kopfstatus_filtert_ohne_Wahl_15_bis_50_mit_Wahl_genau_den_gewaehlten()
    {
        var ports = new PlanningPorts();
        ports.Tasks(
            Task(order: 30000001, orderStatus: 10, depotFrom: T(8)),
            Task(order: 30000002, orderStatus: 15, depotFrom: T(8)),
            Task(order: 30000003, orderStatus: 25, status: 25, locked: true, depotFrom: T(8)),
            Task(order: 30000004, orderStatus: 60, status: 60, locked: true, depotFrom: T(8)));

        var open = await ports.Handler(Planner).Handle(Day(), CancellationToken.None);
        var scheduled = await ports.Handler(Planner).Handle(Day(orderStatus: 25), CancellationToken.None);

        open.Value.Tasks.Select(task => task.OrderNumber).Should().Equal(30000002, 30000003);
        scheduled.Value.Tasks.Select(task => task.OrderNumber).Should().Equal(30000003);
    }

    [Fact]
    public async Task Etappen_ohne_Zeit_stehen_in_der_Liste_ohne_Zeit_solange_sie_nicht_disponiert_sind()
    {
        var ports = new PlanningPorts();
        ports.Tasks(
            Task(order: 30000001, depotFrom: T(7), depotTo: T(17)),
            Task(order: 30000002, customerFrom: T(8), customerTo: T(10)),
            Task(order: 30000003),
            Task(order: 30000004, status: 25, orderStatus: 25, locked: true));

        var result = await ports.Handler(Planner).Handle(Day(), CancellationToken.None);

        result.Value.Tasks.Select(task => task.OrderNumber).Should().Equal(30000001, 30000002);
        result.Value.UntimedTasks.Select(task => task.OrderNumber).Should().Equal(30000003);
    }

    [Fact]
    public async Task Die_Reihenfolge_ist_Kundenprioritaet_ohne_Prioritaet_zuletzt_dann_Auftrag_und_Etappe()
    {
        var keyCustomer = Guid.NewGuid();
        var second = Guid.NewGuid();
        var plain = Guid.NewGuid();
        var ports = new PlanningPorts();
        ports.Tasks(
            Task(order: 30000001, customer: plain, depotFrom: T(8)),
            Task(order: 30000005, number: 2, customer: keyCustomer, depotFrom: T(8)),
            Task(order: 30000005, number: 1, customer: keyCustomer, depotFrom: T(8)),
            Task(order: 30000003, customer: second, depotFrom: T(8)),
            Task(order: 30000002, depotFrom: T(8)));
        ports.Names.GetCustomersAsync(default!, default).ReturnsForAnyArgs(
        [
            new DispoCustomer(keyCustomer, "Wichtig AG", 1, null),
            new DispoCustomer(second, "Zweite GmbH", 2, null),
            new DispoCustomer(plain, "Ohne Priorität", 0, null),
        ]);

        var result = await ports.Handler(Planner).Handle(Day(), CancellationToken.None);

        result.Value.Tasks.Select(task => (task.OrderNumber, task.TaskNumber)).Should().Equal(
            (30000005, 1), (30000005, 2), (30000003, 1), (30000001, 1), (30000002, 1));
    }

    // ---- Namen und Felder der Etappe ----------------------------------------------------------------

    [Fact]
    public async Task Die_Etappe_traegt_Kunde_Ort_Empfaenger_Dossier_Bedarf_und_die_Namen_ihrer_Zuteilungen()
    {
        var customerId = Guid.NewGuid();
        var customerAddress = Guid.NewGuid();
        var orderAddress = Guid.NewGuid();
        var dossierId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var anna = Staff(Packer, name: "Meier Anna");
        var truck = Vehicle(Truck, department: OtherDepartment, name: "12 Lastwagen");
        var task = Task(
            order: 30000042,
            number: 2,
            depotFrom: T(7),
            depotTo: T(17),
            customerFrom: T(8),
            customerTo: T(16),
            status: 25,
            orderStatus: 25,
            locked: true,
            customer: customerId,
            dossier: dossierId,
            requirements: [Need(Leader, 1m)],
            assignments:
            [
                Assignment(DispoResourceKinds.Employee, anna.Id, Packer, Monday, T(7), T(17)),
                Assignment(DispoResourceKinds.Vehicle, truck.Id, Truck, Monday, T(7), T(17)),
            ]);
        var ports = new PlanningPorts();
        ports.Tasks(task);
        ports.Details(Detail(task, orderAddress, 30000007, new DispoServicePosition(itemId, 2m)));
        ports.ItemFunctions.GetAsync(default!, default).ReturnsForAnyArgs([new DispoItemFunctions(itemId, Packer, Truck)]);
        ports.Resources.ListStaffAsync(default!, default).ReturnsForAnyArgs([anna]);
        ports.Resources.ListVehiclesAsync(default!, default).ReturnsForAnyArgs([truck]);
        ports.Names.GetDossiersAsync(default!, default).ReturnsForAnyArgs([new DispoDossier(dossierId, 1232611001, true)]);
        ports.Names.GetCustomersAsync(default!, default).ReturnsForAnyArgs([new DispoCustomer(customerId, "Muster AG", 2, customerAddress)]);
        ports.Names.GetAddressesAsync(default!, default)
            .ReturnsForAnyArgs([new DispoAddress(customerAddress, "Muster AG", "Zürich"), new DispoAddress(orderAddress, "Filiale Bern", "Bern")]);

        var result = await ports.Handler(Planner).Handle(Day(), CancellationToken.None);

        var dto = result.Value.Tasks.Should().ContainSingle().Subject;
        dto.TaskId.Should().Be(task.TaskId);
        dto.Version.Should().Be(7u);
        dto.OrderNumber.Should().Be(30000042);
        dto.TaskNumber.Should().Be(2);
        dto.CustomerName.Should().Be("Muster AG");
        dto.CustomerPriority.Should().Be(2);
        dto.CustomerCity.Should().Be("Zürich");
        dto.RecipientName.Should().Be("Filiale Bern");
        dto.DossierNumber.Should().Be(1232611001);
        dto.CustomerReference.Should().Be("REF-7");
        dto.CopiedFromLabel.Should().Be("Kopie von 300-00007");
        dto.Volume.Should().Be("30 m3");
        dto.State.Should().Be(BoardTaskState.Scheduled);
        dto.CanEdit.Should().BeTrue();
        dto.Addresses.Should().ContainSingle().Which.City.Should().Be("Zürich");
        // Bedarf (R-08): Position (Packer und Lastwagen je 2) vor der Bedarfszeile (ein Teamleiter).
        dto.Demand.Select(line => (line.FunctionName, line.Kind, line.Quantity, line.Assigned, line.Missing)).Should().Equal(
            ("Packer", DemandKinds.Person, 2m, 1, 1m),
            ("Lastwagen", DemandKinds.Vehicle, 2m, 1, 1m),
            ("Teamleiter", DemandKinds.Person, 1m, 0, 1m));
        // Disponiert gilt als vollständig, auch mit Fehlmenge (Original usp_ORDE_Scheduling.sql:6398).
        dto.Completeness.Should().Be(BoardCompleteness.Complete);
        dto.Assignments.Select(assignment => (assignment.ResourceName, assignment.TimeFrom, assignment.TimeTo)).Should().Equal(
            ("Meier Anna", (TimeOnly?)T(7), (TimeOnly?)T(17)),
            ("12 Lastwagen", (TimeOnly?)T(7), (TimeOnly?)T(17)));
    }

    // ---- Mengen ----------------------------------------------------------------------------------------

    [Fact]
    public async Task Verfuegbar_Abzuege_Restmenge_Uebersicht_und_Startraster_kommen_gerechnet_zurueck()
    {
        var itemId = Guid.NewGuid();
        var anna = Staff(Packer, name: "Meier Anna");
        var bruno = Staff(Packer, name: "Keller Bruno");
        var carla = Staff(Packer, name: "Frei Carla");
        var open = Task(order: 30000001, depotFrom: T(8), depotTo: T(12));
        var locked = Task(
            order: 30000002,
            status: 25,
            orderStatus: 25,
            locked: true,
            depotFrom: T(13),
            depotTo: T(17),
            assignments: [Assignment(DispoResourceKinds.Employee, anna.Id, Packer, Monday, T(13), T(17))]);
        var ports = new PlanningPorts();
        ports.Tasks(open, locked);
        ports.Details(Detail(open, null, null, new DispoServicePosition(itemId, 2m)), Detail(locked, null, null, new DispoServicePosition(itemId, 2m)));
        ports.ItemFunctions.GetAsync(default!, default).ReturnsForAnyArgs([new DispoItemFunctions(itemId, Packer, null)]);
        ports.Resources.ListStaffAsync(default!, default).ReturnsForAnyArgs([anna, bruno, carla]);
        ports.Resources.ListAbsencesAsync(default, default, default)
            .ReturnsForAnyArgs([new DispoAbsence(DispoResourceKinds.Employee, carla.Id, Monday, null, null, null)]);

        var result = await ports.Handler(Planner).Handle(Day(), CancellationToken.None);

        var planning = result.Value;
        planning.StartUnitMinutes.Should().Be(15);
        planning.Functions.Select(row => row.Name).Should().Equal("Teamleiter", "Packer", "Lastwagen");
        planning.Deductions.Should().Equal(
            new PlanningDeductionDto(Packer, Monday, null, null, 1m),
            new PlanningDeductionDto(Packer, Monday, T(13), T(17), 1m));
        var packer = planning.Functions.Single(row => row.FunctionId == Packer);
        packer.Available.Should().Be(3m);
        // 3 verfügbar, 1 Absenz ganztags; 08–12 Bedarf 2 der offenen Etappe; 13–17 eine Zuteilung der
        // gesperrten Etappe (ihr Bedarf von 2 zählt nicht noch einmal, Reg. C-056).
        packer.Days.Single().Runs.Should().Equal(
            new PlanningRunDto(T(0), T(8), 2m, 3),
            new PlanningRunDto(T(8), T(12), 0m, 4),
            new PlanningRunDto(T(12), T(13), 2m, 3),
            new PlanningRunDto(T(13), T(17), 1m, 3),
            new PlanningRunDto(T(17), TimeOnly.MaxValue, 2m, 3));
        // Die Übersicht zählt den Bedarf beider Etappen.
        planning.DayParts.Single().Columns.Should().Equal(
            new PlanningColumnDto(DayPartTotals.PersonsKey, 0m, 2m, 2m, 0m),
            new PlanningColumnDto(DayPartTotals.VehiclesKey, 0m, 0m, 0m, 0m),
            new PlanningColumnDto(DayPartTotals.FunctionKey(Packer), 0m, 2m, 2m, 0m));
    }

    [Theory]
    [InlineData(0, 15)]
    [InlineData(1, 30)]
    [InlineData(3, 60)]
    [InlineData(4, 180)]
    public async Task Das_Startraster_richtet_sich_nach_der_Anzahl_Tage(int moreDays, int unit)
    {
        var result = await new PlanningPorts().Handler(Planner).Handle(Day(Monday, Monday.AddDays(moreDays)), CancellationToken.None);

        result.Value.StartUnitMinutes.Should().Be(unit);
        result.Value.Functions.Should().OnlyContain(row => row.Days.Count == moreDays + 1);
    }

    // ---- Tagesabschnitte für das Dashboard -----------------------------------------------------------

    [Fact]
    public async Task Die_Tagesabschnitte_verlangen_nur_eine_Anmeldung()
    {
        var itemId = Guid.NewGuid();
        var task = Task(depotFrom: T(6), depotTo: T(10));
        var ports = new PlanningPorts();
        ports.Tasks(task, Task(order: 30000009, orderStatus: 60, status: 60, locked: true, depotFrom: T(6), depotTo: T(10)));
        ports.Details(Detail(task, null, null, new DispoServicePosition(itemId, 3m)));
        ports.ItemFunctions.GetAsync(default!, default).ReturnsForAnyArgs([new DispoItemFunctions(itemId, null, Truck)]);

        var anonymous = await ports.DayPartsHandler(new PlanningTestUser { IsAuthenticated = false })
            .Handle(new GetPlanningDayParts(Monday, Monday, Department), CancellationToken.None);
        var signedIn = await ports.DayPartsHandler(new PlanningTestUser())
            .Handle(new GetPlanningDayParts(Monday, Monday, Department), CancellationToken.None);

        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        signedIn.Value.Should().ContainSingle().Which.Columns.Should().Equal(
            new PlanningColumnDto(DayPartTotals.PersonsKey, 0m, 0m, 0m, 0m),
            new PlanningColumnDto(DayPartTotals.VehiclesKey, 0m, 3m, 0m, 0m),
            new PlanningColumnDto(DayPartTotals.FunctionKey(Truck), 0m, 3m, 0m, 0m));
        await ports.Orders.Received(1).ListTasksAsync(Monday, Monday, Department, Arg.Any<CancellationToken>());
        await ports.Resources.DidNotReceiveWithAnyArgs().ListStaffAsync(default!, default);
    }
}
