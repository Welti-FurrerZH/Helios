using FluentAssertions;
using Helios.Modules.Order.Application.Integration.Tablet;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Feedback.Tasks;
using Helios.Modules.Order.Tests.Tasks;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Order.Tests.Integration.Tablet;

/// <summary>
/// Abfragen und Statusbefehl des Auftrags für die Schnittstelle zum Tablet (Entwurf XOR 6.2): Auswahl
/// nach XR-01 und XR-14, Daten der Hindatei, Etappe zu <c>ORDER_ID</c>, Übertragungsstatus.
/// </summary>
public sealed class TabletTaskQueryTests
{
    [Fact]
    public async Task Markierte_Etappen_nach_XR_01_ohne_Datumsgrenze_aelteste_zuerst()
    {
        var world = new TabletTestWorld();
        var order = world.Inner.AddOrder();
        var later = world.AddMarkedTask(order, 1, new DateOnly(2027, 3, 1));
        var earlier = world.AddMarkedTask(order, 2, new DateOnly(2025, 1, 10));
        var unassigned = world.AddMarkedTask(order, 3);
        var notMarked = world.AddMarkedTask(order, 4, transferStatus: TabletTaskRules.TransferNone);
        var finished = world.AddMarkedTask(order, 5, transferStatus: TabletTaskRules.TransferFinished);
        foreach (var task in new[] { later, earlier, notMarked, finished })
        {
            world.Inner.Assign(task, OrderResourceKinds.Employee, TaskReportWorld.Employee1);
        }

        var result = await world.MarkedHandler().Handle(new ListTabletMarkedTasks(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Equal(earlier.Id.Value, later.Id.Value);
        result.Value.Should().NotContain(unassigned.Id.Value, "XR-01: mindestens eine Zuteilung");
    }

    [Fact]
    public async Task Automatisch_zu_schliessende_Etappen_nur_bis_zum_Stichtag()
    {
        var world = new TabletTestWorld();
        var order = world.Inner.AddOrder();
        var old = world.AddMarkedTask(order, 1, new DateOnly(2026, 8, 1));
        var recent = world.AddMarkedTask(order, 2, new DateOnly(2026, 11, 1));
        world.Inner.Assign(old, OrderResourceKinds.Employee, TaskReportWorld.Employee1);
        world.Inner.Assign(recent, OrderResourceKinds.Employee, TaskReportWorld.Employee1);

        var result = await world.AutoCloseHandler().Handle(new ListTabletAutoCloseTasks(new DateOnly(2026, 9, 26)), CancellationToken.None);

        result.Value.Should().Equal(old.Id.Value);
    }

    [Fact]
    public async Task Daten_der_Hindatei_mit_Kennzeichen_Zuteilungen_Positionen_und_Adressen()
    {
        var world = new TabletTestWorld();
        var order = world.Inner.AddOrder(number: 300_017);
        var task = world.AddMarkedTask(order, 2);
        var leader = world.Inner.Assign(task, OrderResourceKinds.Employee, TaskReportWorld.Employee1, TaskWorld.Function);
        world.Inner.AddPosition(order, task, groupType: 1);
        world.Inner.AddPosition(order, task, groupType: 2);
        world.Inner.AddPosition(order, task, groupType: 4);
        world.Base.Addresses.Seed(OrderTaskAddress.Create(
            OrderTaskAddressId.New(),
            task.Id,
            1,
            new OrderTaskAddressData { Kind = OrderTaskAddressKinds.Loading, Street = "Bahnhofstrasse 1", Zip = "8001", City = "Zürich", Distance = "20 m" }));

        var result = await world.ExportsHandler().Handle(new GetTabletTaskExports([task.Id.Value, Guid.NewGuid()]), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Errors.FirstOrDefault()?.Message);
        var export = result.Value.Should().ContainSingle().Subject;
        export.OrderNumber.Should().Be(300_017);
        export.TaskNumber.Should().Be(2);
        export.TransferStatus.Should().Be(TabletTaskRules.TransferMarked);
        export.HasSendableStatus.Should().BeTrue();
        export.HasAssignments.Should().BeTrue();
        export.ShowInScheduling.Should().BeTrue();
        export.Assignments.Should().ContainSingle().Which.Should().Match<TabletAssignmentDto>(row =>
            row.AssignmentId == leader.Id.Value && row.IsScheduled && row.FunctionId == TaskWorld.Function);
        export.Positions.Select(position => position.GroupTypeNumber).Should().Equal(1, 2);
        export.Addresses.Should().ContainSingle().Which.Distance.Should().Be("20 m");
        export.CustomerId.Should().Be(TaskWorld.Customer);
    }

    [Fact]
    public async Task Mehr_als_200_Etappen_je_Aufruf_lehnt_die_Pruefung_ab()
    {
        var validator = new GetTabletTaskExportsValidator();

        var result = await validator.ValidateAsync(new GetTabletTaskExports(Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToList()));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Etappe_zu_Auftrags_und_Etappennummer_mit_Zuteilungen_Positionen_und_Ist_Zeilen()
    {
        var world = new TabletTestWorld();
        var order = world.Inner.AddOrder(number: 300_021);
        world.AddMarkedTask(order, 1);
        var task = world.AddMarkedTask(order, 2);
        var assignment = world.Inner.Assign(task, OrderResourceKinds.Employee, TaskReportWorld.Employee1);
        var position = world.Inner.AddPosition(order, task, groupType: 1);
        var report = world.Inner.AddReport(task, TaskReportWorld.Data(OrderResourceKinds.Employee, TaskReportWorld.Employee1, hours: 4m));
        TaskReportWorld.Attach(report, TaskReportWorld.Data(OrderResourceKinds.Vehicle, TaskReportWorld.Vehicle1, kilometres: 30m), invoiceId: TaskReportWorld.Invoice);

        var result = await world.FindHandler().Handle(new FindTabletTask(300_021, 2), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Errors.FirstOrDefault()?.Message);
        var state = result.Value!;
        state.TaskId.Should().Be(task.Id.Value);
        state.IsReportable.Should().BeTrue();
        state.Assignments.Should().ContainSingle().Which.AssignmentId.Should().Be(assignment.Id.Value);
        state.Positions.Should().ContainSingle().Which.PositionId.Should().Be(position.Id.Value);
        state.ReportRows.Should().HaveCount(2);
        state.ReportRows.Should().ContainSingle(row => row.IsLocked).Which.ResourceId.Should().Be(TaskReportWorld.Vehicle1);
        state.ReportRows.Should().ContainSingle(row => row.Origin == FeedbackOrigins.Screen);

        var missing = await world.FindHandler().Handle(new FindTabletTask(300_021, 9), CancellationToken.None);
        missing.Value.Should().BeNull();
    }

    [Fact]
    public async Task Uebertragungsstatus_wird_nur_gesetzt_wenn_der_heutige_Wert_passt()
    {
        var world = new TabletTestWorld();
        var order = world.Inner.AddOrder();
        var marked = world.AddMarkedTask(order, 1);
        var inPortal = world.AddMarkedTask(order, 2, transferStatus: TabletTaskRules.TransferInPortal);

        var result = await world.StatusHandler().Handle(
            new SetTaskTransferStatus(
            [
                new TaskTransferStatusChange(marked.Id.Value, [TabletTaskRules.TransferMarked], TabletTaskRules.TransferInPortal),
                new TaskTransferStatusChange(inPortal.Id.Value, [TabletTaskRules.TransferMarked], TabletTaskRules.TransferInPortal),
                new TaskTransferStatusChange(Guid.NewGuid(), null, TabletTaskRules.TransferFinished),
            ]),
            CancellationToken.None);

        result.Value.Should().Be(1);
        marked.TransferStatus.Should().Be(TabletTaskRules.TransferInPortal, "XR-12: nur 1 → 5");
        inPortal.TransferStatus.Should().Be(TabletTaskRules.TransferInPortal);
    }

    [Fact]
    public async Task Ungueltiger_Uebertragungsstatus_wird_abgelehnt()
    {
        var validator = new SetTaskTransferStatusValidator();

        var result = await validator.ValidateAsync(new SetTaskTransferStatus([new TaskTransferStatusChange(Guid.NewGuid(), null, 7)]));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Ohne_Recht_der_Schnittstelle_ist_die_Auswahl_verboten_auch_mit_Rechten_des_Auftrags()
    {
        var world = new TabletTestWorld { User = TaskTestUser.Editor() };

        var result = await world.MarkedHandler().Handle(new ListTabletMarkedTasks(), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Mit_dem_Recht_Senden_ist_die_Auswahl_erlaubt()
    {
        var world = new TabletTestWorld { User = new TaskTestUser(TabletOrderAccess.SendPermission) };

        var result = await world.MarkedHandler().Handle(new ListTabletMarkedTasks(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        OrderStatusRules.Dispatched.Should().Be(TabletTaskRules.MinSendableStatus);
    }
}
