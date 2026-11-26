using FluentAssertions;
using FluentResults;
using Helios.Modules.Order.Application.Scheduling;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Tasks;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Order.Tests.Assignments;

/// <summary>Serie (Entwurf 5.7, R-43 bis R-47, F-09, N-10).</summary>
public sealed class CreateTaskSeriesHandlerTests
{
    // Dienstag, 1. Dezember 2026.
    private static readonly DateOnly Start = TaskWorld.TaskDate;

    private readonly AssignmentWorld _world = new();

    private Task<Result<TaskSeriesCreated>> SeriesAsync(
        OrderEntry order,
        OrderTask task,
        DateOnly to,
        DayOfWeek[] weekdays,
        int interval = 1,
        SeriesMode mode = SeriesMode.Weekly,
        bool schedule = false,
        DateOnly? from = null) =>
        _world.SeriesHandler().Handle(
            new CreateTaskSeries(order.Id.Value, task.Id.Value, from ?? Start, to, weekdays, interval, mode, schedule),
            CancellationToken.None);

    private IReadOnlyList<OrderTask> Copies(OrderEntry order, OrderTask source) =>
        _world.Base.Tasks.Of(order).Where(task => task.Id != source.Id).OrderBy(task => task.Number).ToList();

    [Fact]
    public async Task R44_R46_Woechentlich_je_Termin_eine_Abschrift_mit_allen_Unterzeilen()
    {
        var order = _world.AddOrder();
        var source = _world.AddReadyTask(order);
        _world.Base.AddPosition(order, source, TaskWorld.Item(2), new OrderPositionData { Quantity = 2m, Factor = 3m, UnitPrice = 50m });
        _world.Base.Addresses.Seed(OrderTaskAddress.Create(OrderTaskAddressId.New(), source.Id, 1, new OrderTaskAddressData { Kind = 1, City = "Zürich" }));

        var result = await SeriesAsync(order, source, Start.AddDays(20), [DayOfWeek.Tuesday, DayOfWeek.Thursday]);

        result.IsSuccess.Should().BeTrue();
        result.Value.Dates.Should().Equal(
            new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 3), new DateOnly(2026, 12, 8), new DateOnly(2026, 12, 10),
            new DateOnly(2026, 12, 15), new DateOnly(2026, 12, 17));
        var copies = Copies(order, source);
        copies.Select(task => task.Id.Value).Should().Equal(result.Value.TaskIds);
        copies.Select(task => task.Number).Should().Equal(2, 3, 4, 5, 6, 7);
        copies.Select(task => task.DateFrom).Should().Equal(result.Value.Dates);
        copies.Should().AllSatisfy(task =>
        {
            task.DateTo.Should().Be(task.DateFrom);
            task.Status.Should().Be(15);
            task.IsLocked.Should().BeFalse();
            task.Name.Should().Be("Umzug");
            _world.Base.Positions.Of(task).Should().ContainSingle().Which.TotalAmount.Should().Be(300m);
            _world.Base.Addresses.Of(task).Should().ContainSingle().Which.City.Should().Be("Zürich");
            _world.Base.Requirements.Of(task).Should().ContainSingle();
            _world.Assignments.Of(task).Should().HaveCount(2).And.AllSatisfy(assignment =>
            {
                assignment.IsWish.Should().BeTrue();
                assignment.IsScheduled.Should().BeFalse();
                assignment.DateFrom.Should().Be(task.DateFrom);
                assignment.DateTo.Should().Be(task.DateFrom);
            });
        });
        result.Value.Scheduled.Should().BeFalse();
    }

    [Fact]
    public async Task R47_Sofort_disponieren_disponiert_jede_Abschrift()
    {
        var order = _world.AddOrder();
        var source = _world.AddReadyTask(order);

        var result = await SeriesAsync(order, source, Start.AddDays(14), [DayOfWeek.Monday], schedule: true);

        result.IsSuccess.Should().BeTrue();
        result.Value.Scheduled.Should().BeTrue();
        var copies = Copies(order, source);
        copies.Should().HaveCount(2).And.AllSatisfy(task =>
        {
            task.Status.Should().Be(25);
            task.IsLocked.Should().BeTrue();
            _world.Assignments.Of(task).Should().AllSatisfy(assignment => assignment.IsScheduled.Should().BeTrue());
            _world.Assignments.Of(task).Single(assignment => assignment.ResourceKind == OrderResourceKinds.Employee).IsLeader.Should().BeTrue();
        });
        source.IsLocked.Should().BeFalse("die Vorlage bleibt, wie sie ist");
    }

    [Fact]
    public async Task R47_Sofort_disponieren_prueft_vorher_und_legt_sonst_nichts_an()
    {
        var order = _world.AddOrder();
        var source = _world.AddTask(order);

        var result = await SeriesAsync(order, source, Start.AddDays(14), [DayOfWeek.Monday], schedule: true);

        AssignmentWorld.RulesOf(result).Should().Contain(OrderSchedulingRules.ResourcesMissing).And.Contain(OrderTaskRules.SchedulingRequirementMissing);
        Copies(order, source).Should().BeEmpty();
    }

    [Fact]
    public async Task R43_Ohne_Termin_meldet_der_Server_dass_nichts_entsteht()
    {
        var order = _world.AddOrder();
        var source = _world.AddTask(order);

        // Dienstag bis Mittwoch: kein Freitag.
        var result = await SeriesAsync(order, source, Start.AddDays(1), [DayOfWeek.Friday]);

        AssignmentWorld.RuleOf(result).Should().Be(OrderSchedulingRules.SeriesWithoutDates);
        Copies(order, source).Should().BeEmpty();
    }

    [Fact]
    public async Task R45_F09_Monatlich_kein_Termin_nach_dem_Ende()
    {
        var order = _world.AddOrder();
        var source = _world.AddTask(order);

        // Jeder 1. Montag bis 3.1.2027: 7.12.2026; der 1. Montag im Januar (4.1.2027) liegt nach dem Ende.
        var result = await SeriesAsync(order, source, new DateOnly(2027, 1, 3), [DayOfWeek.Monday], interval: 1, mode: SeriesMode.Monthly);

        result.IsSuccess.Should().BeTrue();
        result.Value.Dates.Should().Equal(new DateOnly(2026, 12, 7));
    }

    [Fact]
    public async Task Mehr_als_366_Termine_werden_abgelehnt_bevor_etwas_entsteht()
    {
        var order = _world.AddOrder();
        var source = _world.AddTask(order);
        DayOfWeek[] everyDay = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];

        var result = await SeriesAsync(order, source, Start.AddDays(400), everyDay);

        AssignmentWorld.RuleOf(result).Should().Be(OrderSchedulingRules.SeriesTooLarge);
        Copies(order, source).Should().BeEmpty();
    }

    [Fact]
    public async Task Kein_Termin_nach_dem_Abschlussdatum_des_Dossiers()
    {
        var order = _world.AddOrder(TaskWorld.Dossier);
        var source = _world.AddTask(order);
        _world.DossierClosesOn(Start.AddDays(10));

        var result = await SeriesAsync(order, source, Start.AddDays(20), [DayOfWeek.Tuesday]);

        AssignmentWorld.RuleOf(result).Should().Be(OrderTaskRules.DateAfterClosing);
        Copies(order, source).Should().BeEmpty();
    }

    [Fact]
    public async Task Gesperrter_Auftrag_keine_Serie()
    {
        var order = _world.AddOrder();
        var source = _world.AddTask(order);
        _world.Base.Guard.Outcome = Result.Fail(new BusinessRuleError("Das Dossier ist abgeschlossen."));

        var result = await SeriesAsync(order, source, Start.AddDays(20), [DayOfWeek.Tuesday]);

        result.IsFailed.Should().BeTrue();
        Copies(order, source).Should().BeEmpty();
    }

    [Theory]
    [InlineData(0, SeriesMode.Weekly, 10, true)]
    [InlineData(1, SeriesMode.Weekly, 0, true)]
    [InlineData(53, SeriesMode.Weekly, 10, true)]
    [InlineData(6, SeriesMode.Monthly, 10, true)]
    [InlineData(1, SeriesMode.Weekly, 732, true)]
    [InlineData(5, SeriesMode.Monthly, 731, false)]
    public void Validator_begrenzt_Intervall_und_Dauer(int interval, SeriesMode mode, int days, bool rejected)
    {
        var command = new CreateTaskSeries(Guid.NewGuid(), Guid.NewGuid(), Start, Start.AddDays(days), [DayOfWeek.Monday], interval, mode, false);

        new CreateTaskSeriesValidator().Validate(command).IsValid.Should().Be(!rejected);
    }

    [Fact]
    public void Validator_verlangt_einen_Wochentag()
    {
        var command = new CreateTaskSeries(Guid.NewGuid(), Guid.NewGuid(), Start, Start.AddDays(10), [], 1, SeriesMode.Weekly, false);

        new CreateTaskSeriesValidator().Validate(command).IsValid.Should().BeFalse();
    }
}
