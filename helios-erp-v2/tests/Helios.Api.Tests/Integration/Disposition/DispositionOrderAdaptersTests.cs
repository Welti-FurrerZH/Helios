using FluentAssertions;
using FluentResults;
using Helios.Modules.Disposition.Application.Board;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Order.Application.Assignments;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Application.Integration.Board;
using Helios.Modules.Order.Application.Papers;
using Helios.Shared.Application.Errors;
using MediatR;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Disposition;

/// <summary>
/// Adapter Disposition → Auftrag (<c>Integration/Disposition/</c>): <see cref="IDispositionOrderGateway"/>,
/// <see cref="IBoardTaskLookup"/> und <see cref="IDispositionAgencyAssignments"/>.
/// </summary>
public sealed class DispositionOrderAdaptersTests : IDisposable
{
    private static readonly Guid Department = Guid.Parse("d1a00000-0000-4000-8000-0000000000b1");
    private static readonly Guid TaskA = Guid.Parse("d1a00000-0000-4000-8000-0000000000e1");
    private static readonly Guid OrderA = Guid.Parse("d1a00000-0000-4000-8000-0000000000a1");
    private static readonly Guid Staff = Guid.Parse("d1a00000-0000-4000-8000-000000000011");
    private static readonly Guid Function = Guid.Parse("d1a00000-0000-4000-8000-000000000001");
    private static readonly Guid AgencyOrder = Guid.Parse("d1a00000-0000-4000-8000-0000000000c1");
    private static readonly DateOnly Monday = new(2026, 11, 30);

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly DispositionAdapterTestServices _services;

    public DispositionOrderAdaptersTests()
    {
        _services = DispositionAdapterTestServices.Create(_sender);
    }

    private IDispositionOrderGateway Gateway => _services.Get<IDispositionOrderGateway>();

    private IBoardTaskLookup Lookup => _services.Get<IBoardTaskLookup>();

    private IDispositionAgencyAssignments AgencyAssignments => _services.Get<IDispositionAgencyAssignments>();

    public void Dispose() => _services.Dispose();

    private IEnumerable<object?> SentRequests() => _sender.ReceivedCalls().Select(call => call.GetArguments()[0]);

    private static OrderTaskAssignmentDto Assignment(Guid? taskId = null, int kind = 1) => new()
    {
        Id = Guid.NewGuid(),
        TaskId = taskId ?? TaskA,
        ResourceKind = kind,
        ResourceId = Staff,
        FunctionId = Function,
        DateFrom = Monday,
        DateTo = Monday.AddDays(1),
        DepotTimeFrom = new TimeOnly(7, 0),
        DepotTimeTo = new TimeOnly(12, 0),
        CustomerTimeFrom = new TimeOnly(8, 0),
        CustomerTimeTo = new TimeOnly(11, 0),
        IsWish = true,
        IsLeader = true,
        IsScheduled = true,
        ScheduleState = 2,
        IsDeletable = false,
        SmsStatus = 3,
        AgencyOrderId = AgencyOrder,
        Version = 41,
        SmsRemarks = "bestätigt",
        Mobile = "079 000 00 01",
        LocationId = Guid.NewGuid(),
        IsBroken = true,
    };

    private static SchedulableTaskDto SampleTask(Guid? taskId = null, int number = 2) => new()
    {
        TaskId = taskId ?? TaskA,
        OrderId = OrderA,
        OrderNumber = 300_017,
        OrderTitle = "Umzug Muster",
        OrderStatus = 20,
        CustomerId = Guid.NewGuid(),
        DossierId = Guid.NewGuid(),
        DepartmentId = Guid.NewGuid(),
        BranchId = Guid.NewGuid(),
        TaskNumber = number,
        Name = "Ausladen",
        Status = 25,
        IsLocked = true,
        IsTemporarilyScheduled = true,
        IsOption = true,
        DateFrom = Monday,
        DateTo = Monday.AddDays(1),
        DepotTimeFrom = new TimeOnly(7, 0),
        DepotTimeTo = new TimeOnly(17, 0),
        CustomerTimeFrom = new TimeOnly(8, 0),
        CustomerTimeTo = new TimeOnly(16, 0),
        SchedulingDepartmentId = Department,
        LocationId = Guid.NewGuid(),
        DispoLocationId = Guid.NewGuid(),
        TransferStatus = 5,
        IsOpportunitySlip = true,
        DispoRemarks = "Lift bestellt",
        Requirements = [new SchedulableRequirementDto(Function, 12, 2m), new SchedulableRequirementDto(null, 0, 1m)],
        Assignments = [Assignment(taskId), Assignment(taskId, kind: 2)],
        Version = 9,
    };

    private static SchedulingTaskDetailDto Detail(Guid taskId) => new()
    {
        TaskId = taskId,
        OrderId = OrderA,
        OrderNumber = 300_017,
        TaskNumber = 2,
        TaskName = "Ausladen",
        OrderAddressId = Guid.NewGuid(),
        CustomerReference = "PO 4711",
        SourceOrderId = Guid.NewGuid(),
        SourceOrderNumber = 300_001,
        SourceDossierId = Guid.NewGuid(),
        DateTimeText = "ab 08:00",
        Volume = "30 m3",
        HeavyItems = "Tresor",
        AuxiliaryMaterial = "Rollbretter",
        Assembly = "Betten",
        Packing = "Geschirr",
        Instructions = "Hintereingang",
        Addresses = [new SchedulingTaskAddressDto(1, 2, "Muster AG", "Muster", "Hans", "Bahnhofstrasse 1", "8001", "Zürich", Guid.NewGuid(), "3. OG")],
        ServicePositions = [new SchedulingServicePositionDto(Guid.NewGuid(), 2.5m)],
    };

    // ---- IDispositionOrderGateway -----------------------------------------

    [Fact]
    public void Die_Adapter_melden_verfuegbar()
    {
        Gateway.IsAvailable.Should().BeTrue();
        Gateway.GetType().Name.Should().Be("DispositionOrderGatewayAdapter");
        Lookup.IsAvailable.Should().BeTrue();
        Lookup.GetType().Name.Should().Be("BoardTaskLookupAdapter");
        AgencyAssignments.IsAvailable.Should().BeTrue();
        AgencyAssignments.GetType().Name.Should().Be("DispositionAgencyAssignmentsAdapter");
    }

    [Fact]
    public async Task ListTasks_fragt_den_Auftrag_und_uebertraegt_jedes_Feld()
    {
        var task = SampleTask();
        _sender.Send(new ListSchedulableTasks(Monday, Monday.AddDays(6), Department), Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<SchedulableTaskDto>>([task]));

        var result = await Gateway.ListTasksAsync(Monday, Monday.AddDays(6), Department, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().ContainSingle().Which.Should().BeEquivalentTo(task);
        result.Value[0].Assignments[0].SmsRemarks.Should().Be("bestätigt");
        result.Value[0].Assignments[0].IsBroken.Should().BeTrue();
        SentRequests().Should().ContainSingle().Which.Should().Be(new ListSchedulableTasks(Monday, Monday.AddDays(6), Department));
    }

    [Fact]
    public async Task ListUntimedTasks_reicht_Tag_Bereich_und_Grenze_weiter()
    {
        var task = SampleTask();
        _sender.Send(new ListUntimedSchedulableTasks(Monday, null, 500), Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<SchedulableTaskDto>>([task]));

        var result = await Gateway.ListUntimedTasksAsync(Monday, null, 500, CancellationToken.None);

        result.Value.Should().ContainSingle().Which.Should().BeEquivalentTo(task);
    }

    [Fact]
    public async Task GetTaskDetails_fragt_jede_Id_einmal_und_teilt_ueber_200_Ids_auf()
    {
        var ids = Enumerable.Range(0, 450).Select(_ => Guid.NewGuid()).ToList();
        _sender.Send(Arg.Any<GetSchedulingTaskDetails>(), Arg.Any<CancellationToken>())
            .Returns(call => Result.Ok<IReadOnlyList<SchedulingTaskDetailDto>>(call.Arg<GetSchedulingTaskDetails>().TaskIds.Select(Detail).ToList()));

        var result = await Gateway.GetTaskDetailsAsync([.. ids, ids[0], Guid.Empty], CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(detail => detail.TaskId).Should().Equal(ids);
        SentRequests().Cast<GetSchedulingTaskDetails>().Select(query => query.TaskIds.Count).Should().Equal(200, 200, 50);
    }

    [Fact]
    public async Task GetTaskDetails_uebertraegt_jedes_Feld_und_fragt_ohne_Ids_nicht_nach()
    {
        var detail = Detail(TaskA);
        _sender.Send(Arg.Any<GetSchedulingTaskDetails>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<SchedulingTaskDetailDto>>([detail]));

        var result = await Gateway.GetTaskDetailsAsync([TaskA], CancellationToken.None);
        _sender.ClearReceivedCalls();
        var none = await Gateway.GetTaskDetailsAsync([], CancellationToken.None);

        result.Value.Should().ContainSingle().Which.Should().BeEquivalentTo(detail);
        none.Value.Should().BeEmpty();
        _sender.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task ListBusy_fragt_alle_Arten_ohne_Zeitfenster()
    {
        var busy = new BusyResourceDto(Guid.NewGuid(), TaskA, 2, Staff, Monday, Monday.AddDays(2), new TimeOnly(7, 0), new TimeOnly(9, 0), IsWish: true, IsScheduled: false);
        _sender.Send(new ListBusyResources(Monday, Monday.AddDays(6)), Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<BusyResourceDto>>([busy]));

        var result = await Gateway.ListBusyAsync(Monday, Monday.AddDays(6), CancellationToken.None);

        result.Value.Should().Equal(new DispoBusy(busy.AssignmentId, TaskA, 2, Staff, Monday, Monday.AddDays(2), new TimeOnly(7, 0), new TimeOnly(9, 0), true, false));
    }

    [Fact]
    public async Task Apply_sendet_die_Angaben_der_Disposition_unveraendert_an_den_Auftrag()
    {
        _sender.Send(Arg.Any<ApplyScheduling>(), Arg.Any<CancellationToken>()).Returns(Result.Ok());
        var scheduling = new DispoScheduling
        {
            Mode = DispoSchedulingMode.Locked,
            DateFrom = Monday,
            DateTo = Monday.AddDays(1),
            DepotTimeFrom = new TimeOnly(7, 0),
            DepotTimeTo = new TimeOnly(17, 0),
            CustomerTimeFrom = new TimeOnly(8, 0),
            CustomerTimeTo = new TimeOnly(16, 0),
            DispoLocationId = Guid.NewGuid(),
            TransferStatus = 5,
            IsOpportunitySlip = true,
            Resources =
            [
                new DispoScheduledResource
                {
                    ResourceKind = 3,
                    ResourceId = Staff,
                    FunctionId = Function,
                    TimeFrom = new TimeOnly(7, 0),
                    TimeTo = new TimeOnly(12, 0),
                    IsLeader = true,
                    IsBroken = true,
                    SmsStatus = 1,
                    SmsRemarks = "unterwegs",
                    Mobile = "079 000 00 02",
                    LocationId = Guid.NewGuid(),
                    AgencyOrderId = AgencyOrder,
                },
            ],
        };

        var result = await Gateway.ApplyAsync(TaskA, 9, scheduling, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var sent = SentRequests().Should().ContainSingle().Which.Should().BeOfType<ApplyScheduling>().Subject;
        sent.TaskId.Should().Be(TaskA);
        sent.ExpectedVersion.Should().Be(9u);
        sent.Scheduling.Mode.Should().Be(TaskSchedulingMode.Locked);
        sent.Scheduling.Should().BeEquivalentTo(scheduling, options => options.Excluding(expected => expected.Mode));
    }

    [Theory]
    [InlineData(DispoSchedulingMode.Reset, TaskSchedulingMode.Reset)]
    [InlineData(DispoSchedulingMode.Temporary, TaskSchedulingMode.Temporary)]
    [InlineData(DispoSchedulingMode.Locked, TaskSchedulingMode.Locked)]
    public async Task Apply_uebersetzt_die_Art_und_laesst_fehlende_Zuteilungen_fehlen(DispoSchedulingMode mode, TaskSchedulingMode expected)
    {
        _sender.Send(Arg.Any<ApplyScheduling>(), Arg.Any<CancellationToken>()).Returns(Result.Ok());

        await Gateway.ApplyAsync(TaskA, null, new DispoScheduling { Mode = mode }, CancellationToken.None);

        var sent = SentRequests().Should().ContainSingle().Which.Should().BeOfType<ApplyScheduling>().Subject;
        sent.ExpectedVersion.Should().BeNull();
        sent.Scheduling.Mode.Should().Be(expected);
        sent.Scheduling.Resources.Should().BeNull();
        sent.Scheduling.DateFrom.Should().BeNull();
    }

    [Fact]
    public async Task Fehler_des_Auftrags_kommen_unveraendert_zurueck()
    {
        var conflict = new ConflictError("Die Etappe wurde inzwischen geändert.");
        var unauthorized = new UnauthorizedError();
        _sender.Send(Arg.Any<ApplyScheduling>(), Arg.Any<CancellationToken>()).Returns(Result.Fail(conflict));
        _sender.Send(Arg.Any<ListSchedulableTasks>(), Arg.Any<CancellationToken>()).Returns(Result.Fail<IReadOnlyList<SchedulableTaskDto>>(unauthorized));
        _sender.Send(Arg.Any<ListUntimedSchedulableTasks>(), Arg.Any<CancellationToken>()).Returns(Result.Fail<IReadOnlyList<SchedulableTaskDto>>(unauthorized));
        _sender.Send(Arg.Any<GetSchedulingTaskDetails>(), Arg.Any<CancellationToken>()).Returns(Result.Fail<IReadOnlyList<SchedulingTaskDetailDto>>(unauthorized));
        _sender.Send(Arg.Any<ListBusyResources>(), Arg.Any<CancellationToken>()).Returns(Result.Fail<IReadOnlyList<BusyResourceDto>>(unauthorized));
        _sender.Send(Arg.Any<ListSchedulableTasksByIds>(), Arg.Any<CancellationToken>()).Returns(Result.Fail<IReadOnlyList<SchedulableTaskDto>>(unauthorized));

        (await Gateway.ApplyAsync(TaskA, 9, new DispoScheduling(), CancellationToken.None)).Errors.Should().ContainSingle().Which.Should().BeSameAs(conflict);
        (await Gateway.ListTasksAsync(Monday, Monday, null, CancellationToken.None)).Errors.Should().ContainSingle().Which.Should().BeSameAs(unauthorized);
        (await Gateway.ListUntimedTasksAsync(Monday, null, 10, CancellationToken.None)).Errors.Should().ContainSingle().Which.Should().BeSameAs(unauthorized);
        (await Gateway.GetTaskDetailsAsync([TaskA], CancellationToken.None)).Errors.Should().ContainSingle().Which.Should().BeSameAs(unauthorized);
        (await Gateway.ListBusyAsync(Monday, Monday, CancellationToken.None)).Errors.Should().ContainSingle().Which.Should().BeSameAs(unauthorized);
        (await Lookup.GetTasksAsync([TaskA], CancellationToken.None)).Errors.Should().ContainSingle().Which.Should().BeSameAs(unauthorized);
    }

    // ---- IBoardTaskLookup --------------------------------------------------

    [Fact]
    public async Task Lookup_liest_Etappen_nach_Ids_in_Paketen_und_uebertraegt_jedes_Feld()
    {
        var ids = Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToList();
        var tasks = ids.ToDictionary(id => id, id => SampleTask(id));
        _sender.Send(Arg.Any<ListSchedulableTasksByIds>(), Arg.Any<CancellationToken>())
            .Returns(call => Result.Ok<IReadOnlyList<SchedulableTaskDto>>(call.Arg<ListSchedulableTasksByIds>().TaskIds.Select(id => tasks[id]).ToList()));

        var result = await Lookup.GetTasksAsync([.. ids, ids[3]], CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(task => task.TaskId).Should().Equal(ids);
        result.Value[200].Should().BeEquivalentTo(tasks[ids[200]]);
        SentRequests().Cast<ListSchedulableTasksByIds>().Select(query => query.TaskIds.Count).Should().Equal(200, 1);
    }

    [Fact]
    public async Task Lookup_fragt_ohne_Ids_nicht_nach()
    {
        var result = await Lookup.GetTasksAsync([Guid.Empty], CancellationToken.None);

        result.Value.Should().BeEmpty();
        _sender.ReceivedCalls().Should().BeEmpty();
    }

    // ---- IDispositionAgencyAssignments ------------------------------------

    [Fact]
    public async Task Agentur_Zuteilungen_kommen_mit_Etappe_Status_Dossier_und_Adressen()
    {
        var assignment = new AgencyAssignmentDto
        {
            Assignment = Assignment(kind: 3),
            OrderId = OrderA,
            OrderNumber = 300_017,
            OrderTitle = "Umzug Muster",
            CustomerId = Guid.NewGuid(),
            TaskId = TaskA,
            TaskNumber = 2,
            TaskName = "Ausladen",
            TaskDateFrom = Monday,
            TaskDateTo = Monday.AddDays(1),
            SchedulingDepartmentId = Department,
            Addresses = [new AgencyTaskAddressDto(1, 1, "Muster AG", "Muster", "Hans", "Bahnhofstrasse 1", "8001", "Zürich", Guid.NewGuid(), "EG")],
            TaskStatus = 26,
            DossierId = Guid.NewGuid(),
        };
        _sender.Send(new ListAgencyAssignments(Monday, Monday, Department), Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<AgencyAssignmentDto>>([assignment]));

        var result = await AgencyAssignments.ListAsync(Monday, Monday, Department, CancellationToken.None);

        result.Value.Should().ContainSingle().Which.Should().BeEquivalentTo(assignment);
        result.Value[0].TaskStatus.Should().Be(26);
    }

    [Fact]
    public async Task Link_bindet_in_Paketen_zu_200_und_ohne_Ids_gar_nicht()
    {
        _sender.Send(Arg.Any<LinkAssignmentsToAgencyOrder>(), Arg.Any<CancellationToken>()).Returns(Result.Ok());
        var ids = Enumerable.Range(0, 250).Select(_ => Guid.NewGuid()).ToList();

        var none = await AgencyAssignments.LinkAsync([], AgencyOrder, CancellationToken.None);
        _sender.ReceivedCalls().Should().BeEmpty();
        var linked = await AgencyAssignments.LinkAsync(ids, AgencyOrder, CancellationToken.None);
        var released = await AgencyAssignments.LinkAsync([ids[0]], null, CancellationToken.None);

        none.IsSuccess.Should().BeTrue();
        linked.IsSuccess.Should().BeTrue();
        released.IsSuccess.Should().BeTrue();
        var sent = SentRequests().Cast<LinkAssignmentsToAgencyOrder>().ToList();
        sent.Select(command => (command.AssignmentIds.Count, command.AgencyOrderId)).Should().Equal((200, AgencyOrder), (50, AgencyOrder), (1, null));
        sent.Take(2).SelectMany(command => command.AssignmentIds).Should().Equal(ids);
    }

    [Fact]
    public async Task Link_bricht_beim_ersten_Fehler_ab_und_reicht_ihn_durch()
    {
        var error = new NotFoundError("Zuteilung", Guid.NewGuid());
        _sender.Send(Arg.Any<LinkAssignmentsToAgencyOrder>(), Arg.Any<CancellationToken>()).Returns(Result.Fail(error));

        var result = await AgencyAssignments.LinkAsync(Enumerable.Range(0, 250).Select(_ => Guid.NewGuid()).ToList(), AgencyOrder, CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
        _sender.ReceivedCalls().Should().ContainSingle();
    }

    [Theory]
    [InlineData(DispoPaperKind.OrderSlip, OrderPaperKind.OrderSlip)]
    [InlineData(DispoPaperKind.DeliveryNote, OrderPaperKind.DeliveryNote)]
    public async Task BuildPaper_erzeugt_das_Papier_ohne_den_Druck_zu_vermerken(DispoPaperKind kind, OrderPaperKind expected)
    {
        byte[] content = [1, 2, 3];
        _sender.Send(Arg.Any<BuildOrderPaper>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new OrderPaperPdf(content, "Auftragsschein-300017-2.pdf", 1, ["Hinweis"], [])));

        var result = await AgencyAssignments.BuildPaperAsync(OrderA, TaskA, kind, CancellationToken.None);

        result.Value.Content.Should().BeSameAs(content);
        result.Value.FileName.Should().Be("Auftragsschein-300017-2.pdf");
        SentRequests().Should().ContainSingle().Which.Should().Be(new BuildOrderPaper(OrderA, TaskA, expected, MarkPrinted: false));
    }

    [Fact]
    public async Task BuildPaper_und_List_reichen_Fehler_des_Auftrags_durch()
    {
        var error = new NotFoundError("Etappe", TaskA);
        _sender.Send(Arg.Any<BuildOrderPaper>(), Arg.Any<CancellationToken>()).Returns(Result.Fail<OrderPaperPdf>(error));
        _sender.Send(Arg.Any<ListAgencyAssignments>(), Arg.Any<CancellationToken>()).Returns(Result.Fail<IReadOnlyList<AgencyAssignmentDto>>(error));

        (await AgencyAssignments.BuildPaperAsync(OrderA, TaskA, DispoPaperKind.OrderSlip, CancellationToken.None)).Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
        (await AgencyAssignments.ListAsync(Monday, Monday, null, CancellationToken.None)).Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }
}
