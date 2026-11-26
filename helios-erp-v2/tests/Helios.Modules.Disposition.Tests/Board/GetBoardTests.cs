using FluentAssertions;
using Helios.Modules.Disposition.Application.Board;
using Helios.Modules.Disposition.Application.Common;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Disposition.Domain.Rules;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Disposition.Tests.Board;

/// <summary>Lesemodell der Tafel (Entwurf Disposition 3.3, 4.1, 5.1).</summary>
public sealed class GetBoardTests
{
    private readonly BoardWorld _world = new();

    // ---- Recht und Bereich (R-09) --------------------------------------------------------------

    [Fact]
    public async Task Ohne_Recht_keine_Tafel()
    {
        _world.User = new BoardTestUser();

        var result = await _world.BoardAsync();

        result.HasError<ForbiddenError>().Should().BeTrue();
        _world.Orders.TasksCall.Should().BeNull("vor dem Recht wird nichts gelesen");
    }

    [Fact]
    public async Task Fremder_Bereich_nur_fuer_Administratoren()
    {
        var refused = await _world.BoardAsync(department: BoardWorld.Foreign);
        _world.User = BoardTestUser.Administrator();
        var admin = await _world.BoardAsync(department: BoardWorld.Foreign);

        refused.HasError<ForbiddenError>().Should().BeTrue();
        refused.Errors[0].Metadata["rule"].Should().Be(BoardRules.DepartmentNotAllowed);
        admin.IsSuccess.Should().BeTrue();
        admin.Value.DepartmentId.Should().Be(BoardWorld.Foreign);
    }

    [Fact]
    public async Task Ohne_Systemverwaltung_entscheidet_das_Recht_der_Maske()
    {
        _world.Names.IsAvailable = false;
        _world.Names.User = null;

        var result = await _world.BoardAsync(department: BoardWorld.Foreign);

        result.IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(7, true)]
    [InlineData(0, false)]
    [InlineData(2, false)]
    [InlineData(31, false)]
    public void Ein_Tag_oder_eine_Woche(int days, bool valid)
    {
        var validator = new GetBoardValidator();

        validator.Validate(new GetBoard(BoardWorld.Day, BoardWorld.Department, days)).IsValid.Should().Be(valid);
        validator.Validate(new GetBoard(default, BoardWorld.Department, 1)).IsValid.Should().BeFalse();
        validator.Validate(new GetBoard(BoardWorld.Day, Guid.Empty, 1)).IsValid.Should().BeFalse();
    }

    // ---- Etappen (R-01 bis R-04) ---------------------------------------------------------------

    [Fact]
    public async Task Etappen_mit_Zeit_in_die_Tafel_ohne_Zeit_in_die_Liste()
    {
        var timed = _world.AddTask();
        var untimed = _world.AddTask(date: BoardWorld.Day.AddDays(-300), timed: false);
        var customerOnly = _world.AddTask();
        _world.Replace(customerOnly, task => task with { DepotTimeFrom = null, DepotTimeTo = null });
        _world.AddTask(date: BoardWorld.Day.AddDays(1));
        _world.AddTask(department: BoardWorld.Foreign);
        _world.AddTask(timed: false, status: 25, locked: true);

        var result = await _world.BoardAsync();

        result.IsSuccess.Should().BeTrue();
        result.Value.From.Should().Be(BoardWorld.Day);
        result.Value.Days.Should().Be(1);
        result.Value.Tasks.Select(task => task.TaskId).Should().BeEquivalentTo([timed.TaskId, customerOnly.TaskId], "R-02: Depot-Zeit oder Kundenzeit genügt");
        result.Value.UntimedTasks.Select(task => task.TaskId).Should().Equal(untimed.TaskId);
        result.Value.UntimedTruncated.Should().BeFalse();
        _world.Orders.TasksCall.Should().Be((BoardWorld.Day, BoardWorld.Day, (Guid?)BoardWorld.Department));
        _world.Orders.UntimedCall.Should().Be((BoardWorld.Day, (Guid?)BoardWorld.Department, 500));
    }

    [Fact]
    public async Task Woche_liest_sieben_Tage_und_die_Liste_ohne_Zeit_bis_zum_letzten_Tag()
    {
        var first = _world.AddTask();
        var last = _world.AddTask(date: BoardWorld.Day.AddDays(6));
        _world.AddTask(date: BoardWorld.Day.AddDays(7));

        var result = await _world.BoardAsync(days: 7);

        result.Value.Days.Should().Be(7);
        result.Value.Tasks.Select(task => task.TaskId).Should().BeEquivalentTo([first.TaskId, last.TaskId]);
        _world.Orders.TasksCall.Should().Be((BoardWorld.Day, BoardWorld.Day.AddDays(6), (Guid?)BoardWorld.Department));
        _world.Orders.UntimedCall!.Value.UpTo.Should().Be(BoardWorld.Day.AddDays(6));
    }

    [Fact]
    public async Task Liste_ohne_Zeit_ist_begrenzt_und_meldet_dass_es_mehr_gibt()
    {
        _world.Options = _world.Options with { UntimedLimit = 2 };
        var oldest = _world.AddTask(date: BoardWorld.Day.AddDays(-3), timed: false);
        var second = _world.AddTask(date: BoardWorld.Day.AddDays(-2), timed: false);
        _world.AddTask(date: BoardWorld.Day.AddDays(-1), timed: false);

        var result = await _world.BoardAsync();

        result.Value.UntimedTasks.Select(task => task.TaskId).Should().Equal(oldest.TaskId, second.TaskId);
        result.Value.UntimedTruncated.Should().BeTrue();
        _world.Orders.UntimedCall!.Value.Limit.Should().Be(2);
    }

    [Fact]
    public async Task Etappen_eines_nicht_aktiven_Dossiers_fehlen_ohne_Angabe_gilt_aktiv()
    {
        var active = Guid.NewGuid();
        var closed = Guid.NewGuid();
        var unknown = Guid.NewGuid();
        _world.Names.Dossiers.Add(new DispoDossier(active, 2026_0001, true));
        _world.Names.Dossiers.Add(new DispoDossier(closed, 2026_0002, false));
        var shown = _world.Replace(_world.AddTask(), task => task with { DossierId = active });
        _world.Replace(_world.AddTask(), task => task with { DossierId = closed });
        var assumed = _world.Replace(_world.AddTask(), task => task with { DossierId = unknown });
        _world.Replace(_world.AddTask(timed: false), task => task with { DossierId = closed });

        var result = await _world.BoardAsync();

        result.Value.Tasks.Select(task => task.TaskId).Should().BeEquivalentTo([shown.TaskId, assumed.TaskId]);
        result.Value.Tasks.Single(task => task.TaskId == shown.TaskId).DossierNumber.Should().Be(2026_0001);
        result.Value.UntimedTasks.Should().BeEmpty();
    }

    [Fact]
    public async Task Reihenfolge_nach_Kundenprioritaet_ohne_Prioritaet_zuletzt_dann_Auftrag()
    {
        var important = Guid.NewGuid();
        var normal = Guid.NewGuid();
        _world.Names.Customers.Add(new DispoCustomer(important, "Wichtig AG", 1, null));
        _world.Names.Customers.Add(new DispoCustomer(normal, "Normal AG", 3, null));
        var none = _world.AddTask();
        var third = _world.Replace(_world.AddTask(), task => task with { CustomerId = normal });
        var first = _world.Replace(_world.AddTask(), task => task with { CustomerId = important });
        var second = _world.Replace(_world.AddTask(), task => task with { CustomerId = important });

        var result = await _world.BoardAsync();

        result.Value.Tasks.Select(task => task.TaskId).Should().Equal(first.TaskId, second.TaskId, third.TaskId, none.TaskId);
    }

    [Fact]
    public async Task Zeilenkopf_und_Detailspalte_mit_Namen_Texten_und_Adressen()
    {
        var customer = Guid.NewGuid();
        var customerAddress = Guid.NewGuid();
        var recipientAddress = Guid.NewGuid();
        var dossier = Guid.NewGuid();
        _world.Names.Customers.Add(new DispoCustomer(customer, "Muster AG", 2, customerAddress));
        _world.Names.Addresses.Add(new DispoAddress(customerAddress, "Muster AG", "Zürich"));
        _world.Names.Addresses.Add(new DispoAddress(recipientAddress, "Empfang Bern", "Bern"));
        _world.Names.Dossiers.Add(new DispoDossier(dossier, 300_26_11_007, true));
        var task = _world.Replace(_world.AddTask(), entry => entry with { CustomerId = customer, DossierId = dossier, DispoRemarks = "Schlüssel beim Hauswart", IsOpportunitySlip = true, TransferStatus = 5 });
        _world.AddDetail(task, detail => detail with
        {
            OrderAddressId = recipientAddress,
            CustomerReference = "REF-9",
            SourceOrderNumber = 30_000_012,
            Volume = "30 m3",
            HeavyItems = "Klavier",
            AuxiliaryMaterial = "Decken",
            Assembly = "Betten",
            Packing = "Geschirr",
            Instructions = "Hinterhof",
            DateTimeText = "ab 7 Uhr",
            Addresses =
            [
                new DispoTaskAddress(2, 2, "Ziel AG", "Meier", "Urs", "Weg 2", "3000", "Bern", null, "EG"),
                new DispoTaskAddress(1, 1, string.Empty, "Muster", "Anna", "Gasse 1", "8000", "Zürich", null, "3. OG"),
            ],
        });

        var result = await _world.BoardAsync();

        var row = result.Value.Tasks.Should().ContainSingle().Subject;
        row.Version.Should().Be(task.Version);
        row.OrderNumber.Should().Be(task.OrderNumber);
        row.CustomerName.Should().Be("Muster AG");
        row.CustomerPriority.Should().Be(2);
        row.CustomerCity.Should().Be("Zürich");
        row.RecipientName.Should().Be("Empfang Bern");
        row.DossierNumber.Should().Be(300_26_11_007);
        row.CustomerReference.Should().Be("REF-9");
        row.CopiedFromLabel.Should().Be("300-00012", "die Oberfläche setzt «Kopie von» davor");
        row.DispoRemarks.Should().Be("Schlüssel beim Hauswart");
        row.Volume.Should().Be("30 m3");
        row.HeavyItems.Should().Be("Klavier");
        row.AuxiliaryMaterial.Should().Be("Decken");
        row.Assembly.Should().Be("Betten");
        row.Packing.Should().Be("Geschirr");
        row.Instructions.Should().Be("Hinterhof");
        row.DateTimeText.Should().Be("ab 7 Uhr");
        row.IsOpportunitySlip.Should().BeTrue();
        row.TransferStatus.Should().Be(5);
        row.Addresses.Select(address => (address.SortOrder, address.Kind, address.City)).Should().Equal((1, 1, "Zürich"), (2, 2, "Bern"));
        row.Addresses[0].Should().Be(new BoardAddressDto(1, 1, string.Empty, "Muster", "Anna", "8000", "Zürich", "Gasse 1", "3. OG"));
    }

    [Theory]
    [InlineData(15, false, false, BoardTaskState.Open, true)]
    [InlineData(15, false, true, BoardTaskState.Temporary, true)]
    [InlineData(25, true, false, BoardTaskState.Scheduled, true)]
    [InlineData(30, true, false, BoardTaskState.Beyond, false)]
    public async Task Zustand_und_Aenderbarkeit_der_Etappe(int status, bool locked, bool temporary, BoardTaskState state, bool canEdit)
    {
        _world.AddTask(status: status, locked: locked, temporary: temporary);

        var row = (await _world.BoardAsync()).Value.Tasks.Single();

        row.State.Should().Be(state);
        row.CanEdit.Should().Be(canEdit);
        row.Status.Should().Be(status);
        row.IsLocked.Should().Be(locked);
        row.IsTemporarilyScheduled.Should().Be(temporary);
    }

    // ---- Bedarf und Zuteilungen (R-06 bis R-08) ------------------------------------------------

    [Fact]
    public async Task Bedarf_aus_Dienstleistungs_Positionen_und_Bedarfszeilen_mit_Fehlmenge()
    {
        var item = Guid.NewGuid();
        _world.ItemFunctions.Items.Add(new DispoItemFunctions(item, BoardWorld.Mover, BoardWorld.Truck));
        var task = _world.AddTask(assignments:
        [
            BoardWorld.Assignment(DispoResourceKinds.Employee, BoardWorld.Anna, BoardWorld.Mover),
            BoardWorld.Assignment(DispoResourceKinds.Vehicle, BoardWorld.Lorry, BoardWorld.Truck),
        ]);
        _world.Replace(task, entry => entry with { Requirements = [new DispoRequirement(BoardWorld.Driver, 3, 1m)] });
        _world.AddDetail(task, detail => detail with { ServicePositions = [new DispoServicePosition(item, 2m)] });

        var row = (await _world.BoardAsync()).Value.Tasks.Single();

        row.Demand.Should().BeEquivalentTo(
        [
            new BoardDemandDto(BoardWorld.Mover, "Zügelmann", 1, 0, 2m, 1, 1m),
            new BoardDemandDto(BoardWorld.Truck, "Lastwagen", 2, 0, 2m, 1, 1m),
            new BoardDemandDto(BoardWorld.Driver, "Chauffeur", 1, 3, 1m, 0, 1m),
        ]);
        row.Completeness.Should().Be(BoardCompleteness.Incomplete);
        row.Color.Should().Be(BoardColors.Incomplete);
    }

    [Fact]
    public async Task Gedeckter_Bedarf_ist_vollstaendig_ohne_Bedarf_nicht_bewertet()
    {
        var complete = _world.AddTask(assignments: [BoardWorld.Assignment(DispoResourceKinds.Employee, BoardWorld.Anna, BoardWorld.Mover)]);
        _world.Replace(complete, entry => entry with { Requirements = [new DispoRequirement(BoardWorld.Mover, 0, 1m)] });
        var unrated = _world.AddTask();

        var rows = (await _world.BoardAsync()).Value.Tasks;

        rows.Single(row => row.TaskId == complete.TaskId).Completeness.Should().Be(BoardCompleteness.Complete);
        rows.Single(row => row.TaskId == complete.TaskId).Color.Should().Be(BoardColors.DayOrder);
        rows.Single(row => row.TaskId == unrated.TaskId).Completeness.Should().Be(BoardCompleteness.NotRated);
        rows.Single(row => row.TaskId == unrated.TaskId).Color.Should().Be(BoardColors.Incomplete);
    }

    [Fact]
    public async Task Zuteilungen_mit_Namen_SMS_Feldern_und_Schutz()
    {
        var stranger = Guid.NewGuid();
        var location = Guid.NewGuid();
        _world.Resources.Staff.Add(new DispoStaff(stranger, "Fremd Fritz", 99, BoardWorld.Foreign, 1, BoardWorld.Mover, 10, 10, string.Empty, true));
        var notified = BoardWorld.Assignment(DispoResourceKinds.Employee, BoardWorld.Anna, BoardWorld.Mover, wish: true, scheduleState: 2, from: new TimeOnly(8, 0), to: new TimeOnly(12, 0)) with
        {
            IsLeader = true,
            IsBroken = true,
            SmsStatus = 3,
            SmsRemarks = "kommt später",
            Mobile = "+41 79 000 00 00",
            LocationId = location,
        };
        _world.AddTask(assignments: [notified, BoardWorld.Assignment(DispoResourceKinds.Employee, stranger, null, wish: true, scheduleState: 0)]);

        var rows = (await _world.BoardAsync()).Value.Tasks.Single().Assignments;

        rows[0].Should().Be(new BoardAssignmentDto(
            notified.Id, DispoResourceKinds.Employee, BoardWorld.Anna, "Muster Anna", BoardWorld.Mover, new TimeOnly(8, 0), new TimeOnly(12, 0),
            IsLeader: true, IsWish: true, IsScheduled: true, IsNotified: true, SmsStatus: 3, SmsRemarks: "kommt später", Mobile: "+41 79 000 00 00",
            LocationId: location, AgencyOrderId: null, IsProtected: true));
        rows[1].ResourceName.Should().Be("Fremd Fritz", "Namen fremder Bereiche werden nachgelesen");
        rows[1].IsScheduled.Should().BeFalse();
        rows[1].IsProtected.Should().BeFalse();
        _world.Resources.AllStaffCalls.Should().Be(1);
    }

    // ---- Ressourcen (2.2, R-05, R-27) ----------------------------------------------------------

    [Fact]
    public async Task Ressourcen_des_Bereichs_und_des_Partnerbereichs_in_der_Reihenfolge_der_Tafel()
    {
        var agencyMan = Guid.NewGuid();
        var agencyCar = Guid.NewGuid();
        var agencyGone = Guid.NewGuid();
        var staff = _world.Resources.Staff;
        staff.Add(new DispoStaff(Guid.NewGuid(), "Partner Paul", 31, BoardWorld.Partner, 1, BoardWorld.Mover, 40, 40, string.Empty, true));
        staff.Add(new DispoStaff(Guid.NewGuid(), "Partner Temp", 32, BoardWorld.Partner, 2, BoardWorld.Mover, 40, 40, string.Empty, true));
        staff.Add(new DispoStaff(Guid.NewGuid(), "Aushilfe Tom", 21, BoardWorld.Department, 2, BoardWorld.Mover, 20, 20, string.Empty, true));
        staff.Add(new DispoStaff(Guid.NewGuid(), "Sub Susi", 22, BoardWorld.Department, 3, null, 0, 0, string.Empty, true));
        staff.Add(new DispoStaff(Guid.NewGuid(), "Ohne Funktion", 13, BoardWorld.Department, 1, null, 0, 0, string.Empty, true));
        staff.Add(new DispoStaff(Guid.NewGuid(), "Ehemalig Emil", 14, BoardWorld.Department, 1, BoardWorld.Mover, 99, 99, string.Empty, false));
        staff.Add(new DispoStaff(Guid.NewGuid(), "Fremd Fritz", 99, BoardWorld.Foreign, 1, BoardWorld.Mover, 10, 10, string.Empty, true));
        _world.Resources.Vehicles.Add(new DispoVehicle(Guid.NewGuid(), 3, "3 Ohne Typ", BoardWorld.Department, null, null, true));
        _world.Resources.Vehicles.Add(new DispoVehicle(Guid.NewGuid(), 9, "9 Partner", BoardWorld.Partner, BoardWorld.Truck, null, true));
        _world.Resources.Agency.Add(new DispoAgencyResource(3, agencyMan, 1, "Temp Tina", null, "Agentur A", BoardWorld.Mover, false, true, BoardWorld.Department, [new DispoPeriod(BoardWorld.Day, BoardWorld.Day)]));
        _world.Resources.Agency.Add(new DispoAgencyResource(4, agencyCar, 2, "Mietwagen", null, "Agentur A", BoardWorld.Truck, false, true, BoardWorld.Department, [new DispoPeriod(BoardWorld.Day.AddDays(-5), BoardWorld.Day.AddDays(5))]));
        _world.Resources.Agency.Add(new DispoAgencyResource(3, agencyGone, 3, "Temp Abgelaufen", null, "Agentur A", BoardWorld.Mover, false, true, BoardWorld.Department, [new DispoPeriod(BoardWorld.Day.AddDays(-9), BoardWorld.Day.AddDays(-1))]));

        var result = await _world.BoardAsync();

        result.Value.PartnerDepartmentIds.Should().Equal(BoardWorld.Partner);
        result.Value.Resources.Select(resource => (resource.Name, resource.Group, resource.IsPartnerDepartment)).Should().Equal(
            ("Keller Beat", 101, false),
            ("Muster Anna", 101, false),
            ("Ohne Funktion", 101, false),
            ("Partner Paul", 101, true),
            ("7 MAN", 102, false),
            ("9 Partner", 102, true),
            ("Aushilfe Tom", 103, false),
            ("Sub Susi", 104, false),
            ("Temp Tina", 105, false),
            ("Mietwagen", 106, false));
        result.Value.Resources.Select(resource => resource.SortOrder).Should().Equal(Enumerable.Range(1, 10));
        var anna = result.Value.Resources.Single(resource => resource.ResourceId == BoardWorld.Anna);
        anna.Should().Be(new BoardResourceDto(1, BoardWorld.Anna, "Muster Anna", 101, BoardWorld.Department, false, BoardWorld.Mover, 50, 2, "+41 79 111 11 11", false));
        result.Value.Resources.Single(resource => resource.ResourceId == BoardWorld.Lorry).MainFunctionId.Should().Be(BoardWorld.Truck);
        result.Value.Functions.Should().BeEquivalentTo(
        [
            new BoardFunctionDto(BoardWorld.Mover, "Zügelmann", 1, false, true),
            new BoardFunctionDto(BoardWorld.Driver, "Chauffeur", 1, false, true),
            new BoardFunctionDto(BoardWorld.Truck, "Lastwagen", 4, true, true),
        ]);
    }

    [Fact]
    public async Task Benachrichtigt_ist_wer_in_jeder_Zuteilung_der_Tafel_benachrichtigt_ist()
    {
        _world.AddTask(assignments:
        [
            BoardWorld.Assignment(DispoResourceKinds.Employee, BoardWorld.Anna, BoardWorld.Mover) with { IsBroken = true },
            BoardWorld.Assignment(DispoResourceKinds.Employee, BoardWorld.Beat, BoardWorld.Driver) with { IsBroken = true },
        ]);
        _world.AddTask(assignments: [BoardWorld.Assignment(DispoResourceKinds.Employee, BoardWorld.Beat, BoardWorld.Driver)]);

        var resources = (await _world.BoardAsync()).Value.Resources;

        resources.Single(resource => resource.ResourceId == BoardWorld.Anna).IsNotified.Should().BeTrue();
        resources.Single(resource => resource.ResourceId == BoardWorld.Beat).IsNotified.Should().BeFalse();
        resources.Single(resource => resource.ResourceId == BoardWorld.Lorry).IsNotified.Should().BeFalse();
    }

    // ---- Ausfälle und «Einsatz in Auftrag» (R-23, C-053) ---------------------------------------

    [Fact]
    public async Task Ausfaelle_der_Ressourcen_der_Tafel_mit_Absenzart_fuer_jeden_der_die_Tafel_sieht()
    {
        _world.User = BoardTestUser.Viewer();
        _world.Resources.Absences.Add(new DispoAbsence(1, BoardWorld.Anna, BoardWorld.Day, null, null, 9));
        _world.Resources.Absences.Add(new DispoAbsence(2, BoardWorld.Lorry, BoardWorld.Day, new TimeOnly(8, 0), new TimeOnly(10, 0), 1));
        _world.Resources.Absences.Add(new DispoAbsence(1, Guid.NewGuid(), BoardWorld.Day, null, null, 2));
        _world.Resources.Absences.Add(new DispoAbsence(1, BoardWorld.Beat, BoardWorld.Day.AddDays(1), null, null, 2));

        var result = await _world.BoardAsync();

        result.Value.Absences.Should().BeEquivalentTo(
        [
            new BoardAbsenceDto(1, BoardWorld.Anna, BoardWorld.Day, null, null, 9),
            new BoardAbsenceDto(2, BoardWorld.Lorry, BoardWorld.Day, new TimeOnly(8, 0), new TimeOnly(10, 0), 1),
        ]);
    }

    [Fact]
    public async Task Einsatz_in_Auftrag_fuer_Zuteilungen_ausserhalb_der_Tafel_Wuensche_gekennzeichnet()
    {
        var recipient = Guid.NewGuid();
        _world.Names.Addresses.Add(new DispoAddress(recipient, "Empfang Bern", "Bern"));
        var onBoard = _world.AddTask(assignments: [BoardWorld.Assignment(DispoResourceKinds.Employee, BoardWorld.Anna, BoardWorld.Mover)]);
        var elsewhere = _world.AddTask(department: BoardWorld.Foreign);
        _world.AddDetail(elsewhere, detail => detail with
        {
            TaskName = "Lieferung",
            OrderAddressId = recipient,
            Addresses = [new DispoTaskAddress(1, 1, string.Empty, "A", string.Empty, string.Empty, "8000", "Zürich", null, string.Empty), new DispoTaskAddress(2, 2, string.Empty, "B", string.Empty, string.Empty, "3000", "Bern", null, string.Empty)],
        });
        _world.Orders.Busy.Add(new DispoBusy(Guid.NewGuid(), onBoard.TaskId, 1, BoardWorld.Anna, BoardWorld.Day, BoardWorld.Day, BoardWorld.Seven, BoardWorld.Five, false, true));
        _world.Orders.Busy.Add(new DispoBusy(Guid.NewGuid(), elsewhere.TaskId, 1, BoardWorld.Anna, BoardWorld.Day, BoardWorld.Day, new TimeOnly(18, 0), new TimeOnly(20, 0), false, true));
        _world.Orders.Busy.Add(new DispoBusy(Guid.NewGuid(), elsewhere.TaskId, 2, BoardWorld.Lorry, BoardWorld.Day, BoardWorld.Day, null, null, true, false));
        _world.Orders.Busy.Add(new DispoBusy(Guid.NewGuid(), elsewhere.TaskId, 1, Guid.NewGuid(), BoardWorld.Day, BoardWorld.Day, null, null, false, true));

        var result = await _world.BoardAsync();

        var label = $"Einsatz in Auftrag: {BoardText.TaskLabel(elsewhere.OrderNumber, 1)} – 3000 Bern – Lieferung – Empfang Bern";
        result.Value.OutsideJobs.Should().BeEquivalentTo(
        [
            new BoardOutsideJobDto(1, BoardWorld.Anna, elsewhere.TaskId, BoardWorld.Day, BoardWorld.Day, new TimeOnly(18, 0), new TimeOnly(20, 0), false, label),
            new BoardOutsideJobDto(2, BoardWorld.Lorry, elsewhere.TaskId, BoardWorld.Day, BoardWorld.Day, null, null, true, label),
        ]);
    }

    [Fact]
    public async Task Ohne_angeschlossenen_Auftrag_zeigt_die_Tafel_nur_Ressourcen_und_Ausfaelle()
    {
        var handler = new GetBoardHandler(new UnavailableDispositionOrderGateway(), _world.Resources, _world.ItemFunctions, _world.Names, _world.Options, _world.User);
        _world.Resources.Absences.Add(new DispoAbsence(1, BoardWorld.Anna, BoardWorld.Day, null, null, 9));

        var result = await handler.Handle(new GetBoard(BoardWorld.Day, BoardWorld.Department), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Tasks.Should().BeEmpty();
        result.Value.Resources.Should().HaveCount(3);
        result.Value.Absences.Should().ContainSingle();
    }

    [Fact]
    public async Task Fehler_des_Auftrags_kommen_unveraendert()
    {
        _world.Orders.ListFailure = FluentResults.Result.Fail(new ForbiddenError("Kein Zugriff auf Aufträge."));

        var result = await _world.BoardAsync();

        result.HasError<ForbiddenError>().Should().BeTrue();
        result.Errors[0].Message.Should().Be("Kein Zugriff auf Aufträge.");
    }

    [Fact]
    public void Schreibweise_von_Auftrag_und_Etappe()
    {
        BoardText.OrderNumber(30_000_012).Should().Be("300-00012");
        BoardText.OrderNumber(0).Should().BeEmpty();
        BoardText.TaskLabel(30_000_012, 2).Should().Be("300-00012-2");
    }
}
