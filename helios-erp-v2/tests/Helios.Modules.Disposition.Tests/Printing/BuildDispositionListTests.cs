using FluentAssertions;
using Helios.Modules.Disposition.Application.Common;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Disposition.Application.Printing;
using Helios.Modules.Disposition.Application.Printing.Ports;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Disposition.Tests.Printing;

/// <summary>Die Abfrage <see cref="BuildDispositionList"/>: Rechte, Bereich, Lesen über die Ports, PDF.</summary>
public sealed class BuildDispositionListTests
{
    private static readonly Guid _department = PrintTestWorld.Department;

    private static BuildDispositionList Query(DispositionListKind kind, DateOnly? dateTo = null, Guid? staffMemberId = null, Guid? departmentId = null) =>
        new(kind, PrintSample.Day, dateTo, departmentId ?? _department, staffMemberId);

    private static PrintTestUser Administrator() => new(DispositionPermissions.BoardView, DispositionPermissions.Administrator);

    // ------------------------------------------------------------------------------------
    // Rechte und Bereich
    // ------------------------------------------------------------------------------------

    [Fact]
    public async Task Ohne_Leserecht_der_Tafel_abgelehnt()
    {
        var world = new PrintTestWorld();

        var result = await world.Handler(new PrintTestUser()).Handle(Query(DispositionListKind.DefinitiveDay), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        world.Renderer.Last.Should().BeNull();
        world.Orders.ListCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task Fremder_Bereich_nur_fuer_Administratoren()
    {
        var world = new PrintTestWorld();
        var user = new PrintTestUser(DispositionPermissions.BoardView);
        world.Names.Users.Add(new DispoUser(user.Id!.Value.Value, "Disponent", Guid.NewGuid(), string.Empty, string.Empty));

        var foreign = await world.Handler(user).Handle(Query(DispositionListKind.DefinitiveDay), CancellationToken.None);
        var admin = await world.Handler(Administrator()).Handle(Query(DispositionListKind.DefinitiveDay), CancellationToken.None);

        foreign.IsFailed.Should().BeTrue();
        foreign.Errors[0].Should().BeOfType<ForbiddenError>();
        foreign.Errors[0].Metadata["rule"].Should().Be(DispositionPermissions.DepartmentNotAllowedRule);
        admin.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Eigener_Bereich_erlaubt()
    {
        var world = new PrintTestWorld();
        var user = new PrintTestUser(DispositionPermissions.BoardView);
        world.Names.Users.Add(new DispoUser(user.Id!.Value.Value, "Disponent", _department, string.Empty, string.Empty));

        var result = await world.Handler(user).Handle(Query(DispositionListKind.Wishes), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Auftragsliste_auch_mit_Leserecht_der_Planung_und_dort_in_jedem_Bereich()
    {
        var world = new PrintTestWorld();
        var planner = new PrintTestUser(DispositionPermissions.PlanningView);

        var orderList = await world.Handler(planner).Handle(Query(DispositionListKind.OrderList, PrintSample.Day.AddDays(6)), CancellationToken.None);
        var other = await world.Handler(planner).Handle(Query(DispositionListKind.DefinitiveDay), CancellationToken.None);

        orderList.IsSuccess.Should().BeTrue();
        other.IsFailed.Should().BeTrue();
        other.Errors[0].Should().BeOfType<ForbiddenError>();
    }

    // ------------------------------------------------------------------------------------
    // Prüfung der Eingabe
    // ------------------------------------------------------------------------------------

    [Fact]
    public void Eingabe_wird_geprueft()
    {
        var validator = new BuildDispositionListValidator();

        validator.Validate(Query(DispositionListKind.DefinitiveDay)).IsValid.Should().BeTrue();
        validator.Validate(Query((DispositionListKind)0)).IsValid.Should().BeFalse();
        validator.Validate(Query(DispositionListKind.DefinitiveDay, departmentId: Guid.Empty) with { DepartmentId = Guid.Empty }).IsValid.Should().BeFalse();
        validator.Validate(Query(DispositionListKind.DefinitiveDay) with { Date = default }).IsValid.Should().BeFalse();
        validator.Validate(Query(DispositionListKind.LoadUnload, PrintSample.Day.AddDays(-1))).Errors
            .Should().ContainSingle().Which.ErrorMessage.Should().Be(BuildDispositionListValidator.RangeMessage);
        validator.Validate(Query(DispositionListKind.LoadUnload, PrintSample.Day.AddDays(93))).Errors
            .Should().ContainSingle().Which.ErrorMessage.Should().Be(BuildDispositionListValidator.RangeTooLongMessage);
        validator.Validate(Query(DispositionListKind.LoadUnload, PrintSample.Day.AddDays(92))).IsValid.Should().BeTrue();
        validator.Validate(Query(DispositionListKind.DefinitiveDay, PrintSample.Day.AddDays(-1))).IsValid
            .Should().BeTrue("Listen eines Tages beachten «Datum bis» nicht");
    }

    // ------------------------------------------------------------------------------------
    // PDF
    // ------------------------------------------------------------------------------------

    [Fact]
    public async Task Liefert_PDF_mit_Dateiname_und_Seitenzahl_und_aendert_nichts()
    {
        var world = new PrintTestWorld();
        world.AddTask();

        var result = await world.Handler(Administrator()).Handle(Query(DispositionListKind.DefinitiveDay), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.FileName.Should().Be("Disposition-definitiv-2026-11-26.pdf");
        result.Value.PageCount.Should().Be(2);
        result.Value.Content.Should().NotBeEmpty();
        world.Renderer.Last!.Title.Should().Be("Disposition definitiv vom 26.11.2026");
        world.Renderer.Last.Blocks.OfType<PrintRichText>().First().RichText.Should().Contain("Bereich: 300 Umzug");
        world.Orders.ApplyCalls.Should().Be(0, "Drucken ändert keinen Status");
        world.Orders.ListCalls.Should().Equal((PrintSample.Day, PrintSample.Day, (Guid?)_department));
    }

    [Fact]
    public async Task Nicht_darstellbares_Dokument_wird_zur_Geschaeftsregel()
    {
        var world = new PrintTestWorld();
        world.Renderer.FailWith = "Das Dokument hat mehr als 5'000 Tabellenzeilen.";

        var result = await world.Handler(Administrator()).Handle(Query(DispositionListKind.OrderList, PrintSample.Day.AddDays(90)), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Message.Should().Contain("5'000 Tabellenzeilen");
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(BuildDispositionListHandler.NotPrintableRule);
    }

    // ------------------------------------------------------------------------------------
    // Lesen über die Ports
    // ------------------------------------------------------------------------------------

    [Fact]
    public async Task Lader_setzt_Namen_Bedarf_Adressen_und_Standort_ein()
    {
        var world = new PrintTestWorld();
        var customerId = Guid.NewGuid();
        var customerAddressId = Guid.NewGuid();
        var recipientId = Guid.NewGuid();
        var dossierId = Guid.NewGuid();
        var sourceDossierId = Guid.NewGuid();
        var mover = new DispoFunction(Guid.NewGuid(), "Zügelmann", 1, null, 20, false, true);
        var truck = new DispoFunction(Guid.NewGuid(), "LKW 18 t", 4, null, 1, true, true);
        var locationId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var urs = world.AddStaff("Zeller Urs");
        var vehicle = new DispoVehicle(Guid.NewGuid(), 12, "12 MAN", _department, truck.Id, null, true);
        var temp = new DispoAgencyResource(DispoResourceKinds.AgencyEmployee, Guid.NewGuid(), 7, "Temp Tina", null, "Agentur", mover.Id, false, true, _department, []);
        world.Resources.Functions.AddRange([mover, truck]);
        world.Resources.Vehicles.Add(vehicle);
        world.Resources.AgencyResources.Add(temp);
        world.Names.Customers.Add(new DispoCustomer(customerId, "Muster AG", 2, customerAddressId));
        world.Names.Addresses.Add(new DispoAddress(recipientId, "Empfang AG", "Zug"));
        world.Names.Dossiers.Add(new DispoDossier(dossierId, 1232611001, true));
        world.Names.Dossiers.Add(new DispoDossier(sourceDossierId, 1232610004, true));
        world.ItemFunctions.Items.Add(new DispoItemFunctions(itemId, mover.Id, truck.Id));
        world.Lookups.Types[DispositionPrintTypeGroups.License] = new Dictionary<int, string> { [3] = "Kat. C" };
        world.Lookups.Locations[locationId] = "Depot Nord";
        var task = world.AddTask(
            customerId: customerId,
            dossierId: dossierId,
            assignments:
            [
                PrintTestWorld.Assignment(urs.Id, functionId: mover.Id, time: "06:30-12:00"),
                PrintTestWorld.Assignment(vehicle.Id, DispoResourceKinds.Vehicle, truck.Id),
                PrintTestWorld.Assignment(temp.Id, DispoResourceKinds.AgencyEmployee, mover.Id),
                PrintTestWorld.Assignment(Guid.NewGuid()),
            ]);
        world.Orders.Tasks[0] = task with
        {
            DispoLocationId = locationId,
            DispoRemarks = "Lift bestellt",
            Requirements = [new DispoRequirement(mover.Id, 3, 1)],
        };
        world.Orders.Details.Add(new DispoTaskDetail
        {
            TaskId = task.TaskId,
            OrderId = task.OrderId,
            OrderNumber = task.OrderNumber,
            TaskNumber = 1,
            TaskName = "Etappe",
            OrderAddressId = recipientId,
            CustomerReference = "PO-77",
            SourceOrderId = Guid.NewGuid(),
            SourceOrderNumber = 30000009,
            SourceDossierId = sourceDossierId,
            DateTimeText = string.Empty,
            Volume = "40 m3",
            HeavyItems = string.Empty,
            AuxiliaryMaterial = string.Empty,
            Assembly = string.Empty,
            Packing = string.Empty,
            Instructions = string.Empty,
            Addresses = [new DispoTaskAddress(2, 2, string.Empty, "Neu", "Nina", "Seeweg 2", "6300", "Zug", null, "2"), new DispoTaskAddress(1, 1, "Alt AG", "Muster", "Hans", "Bahnhofstrasse 1", "8001", "Zürich", null, string.Empty)],
            ServicePositions = [new DispoServicePosition(itemId, 2)],
        });

        var loaded = await world.Loader().LoadAsync(Query(DispositionListKind.DefinitiveDay), CancellationToken.None);

        loaded.IsSuccess.Should().BeTrue();
        var data = loaded.Value;
        data.DepartmentName.Should().Be("300 Umzug");
        data.PrintedAt.Should().Be(PrintSample.PrintedAt);
        data.Notes.Should().BeEmpty();
        var mapped = data.Tasks.Should().ContainSingle().Subject;
        mapped.CustomerName.Should().Be("Muster AG");
        mapped.CustomerPriority.Should().Be(2);
        mapped.RecipientName.Should().Be("Empfang AG");
        mapped.DossierNumber.Should().Be(1232611001);
        mapped.CustomerReference.Should().Be("PO-77");
        mapped.CopiedFrom.Should().Be("123.26.10.004/300-00009");
        mapped.LocationName.Should().Be("Depot Nord");
        mapped.DispoRemarks.Should().Be("Lift bestellt");
        mapped.Volume.Should().Be("40 m3");
        mapped.Addresses.Should().Equal(
            new ListAddress(1, "Alt AG", "Hans Muster", "Bahnhofstrasse 1", "8001", "Zürich"),
            new ListAddress(2, string.Empty, "Nina Neu", "Seeweg 2", "6300", "Zug"));
        mapped.Demand.Should().Equal(
            new ListDemand("Zügelmann", string.Empty, 2),
            new ListDemand("LKW 18 t", string.Empty, 2),
            new ListDemand("Zügelmann", "Kat. C", 1));
        mapped.Assignments.Select(assignment => (assignment.ResourceName, assignment.FunctionName, assignment.FunctionSort))
            .Should().Equal(("Zeller Urs", "Zügelmann", 20), ("12 MAN", "LKW 18 t", 1), ("Temp Tina", "Zügelmann", 20), (string.Empty, string.Empty, int.MaxValue));
        mapped.Assignments[0].TimeFrom.Should().Be(new TimeOnly(6, 30));
    }

    [Fact]
    public async Task Lader_holt_je_Liste_nur_was_sie_zeigt()
    {
        var world = new PrintTestWorld();
        world.AddTask();

        var wishes = await world.Loader().LoadAsync(Query(DispositionListKind.Wishes), CancellationToken.None);

        wishes.IsSuccess.Should().BeTrue();
        world.Orders.DetailCalls.Should().Be(0, "die Wunschliste zeigt keine Angaben der Etappe");
        world.Orders.UntimedLimit.Should().BeNull();
        world.Resources.AbsenceCalls.Should().Be(0);

        var range = await world.Loader().LoadAsync(Query(DispositionListKind.LoadUnload, PrintSample.Day.AddDays(3)), CancellationToken.None);

        range.Value.DateTo.Should().Be(PrintSample.Day.AddDays(3));
        world.Orders.ListCalls[^1].Should().Be((PrintSample.Day, PrintSample.Day.AddDays(3), (Guid?)_department));
        world.Orders.DetailCalls.Should().Be(1);
    }

    [Fact]
    public async Task Vorschlag_liest_die_Liste_ohne_Zeit_begrenzt_und_laesst_inaktive_Dossiers_weg()
    {
        var world = new PrintTestWorld { Options = new DispositionOptions { UntimedLimit = 2 } };
        var inactive = Guid.NewGuid();
        world.Names.Dossiers.Add(new DispoDossier(inactive, 1232611077, false));
        world.AddTask(order: 30000001);
        world.AddTask(order: 30000002, dossierId: inactive);
        world.AddTask(order: 30000003, depot: null, status: 15, untimedBacklog: true);
        world.AddTask(order: 30000004, depot: null, status: 15, untimedBacklog: true);
        world.AddTask(order: 30000005, depot: null, status: 15, untimedBacklog: true);

        var loaded = await world.Loader().LoadAsync(Query(DispositionListKind.ProposalAll), CancellationToken.None);

        world.Orders.UntimedLimit.Should().Be(2);
        loaded.Value.Tasks.Select(task => task.OrderNumber).Should().Equal(30000001);
        loaded.Value.UntimedTasks.Select(task => task.OrderNumber).Should().Equal(30000003, 30000004);
        loaded.Value.Notes.Should().ContainSingle().Which.Should().Contain("ältesten 2 Etappen");
    }

    [Fact]
    public async Task Vorschlag_zeigt_Ausfaelle_des_Bereichs_mit_der_Art_ohne_Bemerkung()
    {
        var world = new PrintTestWorld();
        var urs = world.AddStaff("Zeller Urs");
        var foreign = world.AddStaff("Fremd Franz", Guid.NewGuid());
        var gone = world.AddStaff("Weg Walter", active: false);
        var vehicle = new DispoVehicle(Guid.NewGuid(), 12, "12 MAN", _department, null, null, true);
        world.Resources.Vehicles.Add(vehicle);
        world.Lookups.Types[DispositionPrintTypeGroups.StaffLeave] = new Dictionary<int, string> { [1] = "Ferien" };
        world.Lookups.Types[DispositionPrintTypeGroups.VehicleLeave] = new Dictionary<int, string> { [1] = "Service" };
        world.Resources.Absences.AddRange(
        [
            new DispoAbsence(DispoResourceKinds.Employee, urs.Id, PrintSample.Day, new TimeOnly(13, 0), new TimeOnly(17, 0), 1),
            new DispoAbsence(DispoResourceKinds.Employee, foreign.Id, PrintSample.Day, null, null, 1),
            new DispoAbsence(DispoResourceKinds.Employee, gone.Id, PrintSample.Day, null, null, 1),
            new DispoAbsence(DispoResourceKinds.Vehicle, vehicle.Id, PrintSample.Day, null, null, 1),
            new DispoAbsence(DispoResourceKinds.Vehicle, vehicle.Id, PrintSample.Day.AddDays(1), null, null, 1),
        ]);

        var loaded = await world.Loader().LoadAsync(Query(DispositionListKind.ProposalAll), CancellationToken.None);
        var definitive = await world.Loader().LoadAsync(Query(DispositionListKind.DefinitiveDay), CancellationToken.None);

        loaded.Value.Absences.Should().BeEquivalentTo(
        [
            new ListAbsence(false, "Zeller Urs", new TimeOnly(13, 0), new TimeOnly(17, 0), "Ferien"),
            new ListAbsence(true, "12 MAN", null, null, "Service"),
        ]);
        definitive.Value.Absences.Should().BeEmpty("nur der Vorschlag zeigt im Original die Ausfälle");
    }

    [Fact]
    public async Task Absenz_ohne_gelieferte_Art_bleibt_Ausfall()
    {
        var world = new PrintTestWorld();
        var urs = world.AddStaff("Zeller Urs");
        world.Resources.Absences.Add(new DispoAbsence(DispoResourceKinds.Employee, urs.Id, PrintSample.Day, null, null, null));

        var loaded = await world.Loader().LoadAsync(Query(DispositionListKind.ProposalAll), CancellationToken.None);
        var list = DispositionListFactory.Build(loaded.Value);

        loaded.Value.Absences.Should().ContainSingle().Which.LeaveTypeName.Should().BeEmpty();
        PrintSample.Text(list).Should().Contain("Zeller Urs | ganzer Tag | Ausfall");
    }

    [Fact]
    public async Task Mitarbeitereinsatzliste_waehlt_einen_oder_alle_Mitarbeiter_mit_Zuteilung()
    {
        var world = new PrintTestWorld();
        var urs = world.AddStaff("Zeller Urs");
        var rolf = world.AddStaff("Ammann Rolf");
        world.AddStaff("Ohne Einsatz");
        world.AddTask(assignments: [PrintTestWorld.Assignment(urs.Id), PrintTestWorld.Assignment(rolf.Id), PrintTestWorld.Assignment(Guid.NewGuid(), DispoResourceKinds.Vehicle)]);

        var all = await world.Loader().LoadAsync(Query(DispositionListKind.DefinitiveByEmployee, PrintSample.Day.AddDays(6)), CancellationToken.None);
        var one = await world.Loader().LoadAsync(Query(DispositionListKind.DefinitiveByEmployee, PrintSample.Day.AddDays(6), urs.Id), CancellationToken.None);

        all.Value.Staff.Select(member => member.Name).Should().Equal("Ammann Rolf", "Zeller Urs");
        one.Value.Staff.Should().Equal(new ListStaffMember(urs.Id, "Zeller Urs"));
    }

    [Fact]
    public async Task Einsatz_pro_Tag_nennt_Mitarbeiter_des_Bereichs_in_fremden_Etappen()
    {
        var world = new PrintTestWorld();
        var urs = world.AddStaff("Zeller Urs");
        var foreign = world.AddStaff("Fremd Franz", Guid.NewGuid());
        var own = world.AddTask(assignments: [PrintTestWorld.Assignment(urs.Id)]);
        world.Orders.Busy.AddRange(
        [
            new DispoBusy(Guid.NewGuid(), own.TaskId, DispoResourceKinds.Employee, urs.Id, PrintSample.Day, PrintSample.Day, new TimeOnly(7, 0), new TimeOnly(17, 0), false, true),
            new DispoBusy(Guid.NewGuid(), Guid.NewGuid(), DispoResourceKinds.Employee, urs.Id, PrintSample.Day, PrintSample.Day, new TimeOnly(18, 0), new TimeOnly(20, 0), false, true),
            new DispoBusy(Guid.NewGuid(), Guid.NewGuid(), DispoResourceKinds.Employee, urs.Id, PrintSample.Day, PrintSample.Day, null, null, true, false),
            new DispoBusy(Guid.NewGuid(), Guid.NewGuid(), DispoResourceKinds.Employee, foreign.Id, PrintSample.Day, PrintSample.Day, null, null, false, true),
        ]);

        var loaded = await world.Loader().LoadAsync(Query(DispositionListKind.DefinitiveByResourceDay), CancellationToken.None);

        loaded.Value.OutsideJobs.Should().Equal(new ListOutsideJob("Zeller Urs", new TimeOnly(18, 0), new TimeOnly(20, 0)));
    }

    [Fact]
    public async Task Ohne_angeschlossene_Module_entsteht_eine_leere_Liste_mit_Hinweisen()
    {
        var loader = new DispositionListLoader(
            new UnavailableDispositionOrderGateway(),
            new UnavailableDispositionResourceDirectory(),
            new UnavailableDispositionNames(),
            new UnavailableDispositionItemFunctions(),
            new UnavailableDispositionPrintLookups(),
            new DispositionOptions(),
            new PrintTestClock());

        var loaded = await loader.LoadAsync(Query(DispositionListKind.ProposalAll), CancellationToken.None);

        loaded.IsSuccess.Should().BeTrue();
        loaded.Value.Tasks.Should().BeEmpty();
        loaded.Value.Notes.Should().HaveCount(3);
        var list = DispositionListFactory.Build(loaded.Value);
        PrintSample.Text(list).Should().Contain("Hinweis: Der Auftrag ist nicht angeschlossen");
    }
}
