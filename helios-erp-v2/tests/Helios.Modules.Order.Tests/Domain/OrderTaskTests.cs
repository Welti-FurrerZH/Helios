using FluentAssertions;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Tests.Domain;

public sealed class OrderTaskTests
{
    private static readonly OrderEntryId Order = OrderEntryId.New();

    private static OrderTask NewTask(OrderTaskData? data = null, OrderTaskState? state = null) =>
        OrderTask.Create(OrderTaskId.New(), Order, 1, data ?? OrderTestData.Task(), state);

    [Fact]
    public void Create_setzt_die_Vorgaben_einer_neuen_Etappe()
    {
        var task = NewTask(OrderTestData.Task() with
        {
            Name = "  Umzug  ",
            Description = "Möbel <i>sorgfältig</i>",
            Volume = "  ca. 40 m³\r\n",
            SchedulingDepartmentId = Guid.Empty,
        });

        task.OrderId.Should().Be(Order);
        task.Number.Should().Be(1);
        task.Status.Should().Be(15);
        task.ShowInScheduling.Should().BeTrue("«In Disposition anzeigen» ist die Vorgabe (R-32)");
        task.IsLocked.Should().BeFalse();
        task.TransferStatus.Should().Be(0);
        task.Name.Should().Be("Umzug");
        task.Description.Should().Be("<p>Möbel <em>sorgfältig</em></p>");
        task.Volume.Should().Be("ca. 40 m³");
        task.SchedulingDepartmentId.Should().BeNull();
        task.IsEditable.Should().BeTrue();
        task.IsDeletable.Should().BeTrue();
    }

    [Fact]
    public void Create_verlangt_Nummer_und_Datum()
    {
        var noNumber = () => OrderTask.Create(OrderTaskId.New(), Order, 0, OrderTestData.Task());
        var noDate = () => NewTask(OrderTestData.Task() with { DateFrom = default });

        noNumber.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.task.number_invalid");
        noDate.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.task.date_from_required");
    }

    [Fact]
    public void Datum_bis_darf_nicht_vor_Datum_von_liegen()
    {
        var act = () => NewTask(OrderTestData.Task() with { DateFrom = new DateOnly(2026, 12, 2), DateTo = new DateOnly(2026, 12, 1) });

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.task.date_to_before_from");
    }

    [Fact]
    public void Zeiten_stehen_in_der_Folge_Depot_Kunde_Kunde_Depot()
    {
        var valid = NewTask(OrderTestData.Task() with
        {
            DepotTimeFrom = new TimeOnly(6, 30),
            CustomerTimeFrom = new TimeOnly(8, 0),
            CustomerTimeTo = new TimeOnly(12, 0),
            DepotTimeTo = new TimeOnly(18, 0),
        });
        var customerOnly = NewTask(OrderTestData.Task() with { CustomerTimeFrom = new TimeOnly(8, 0), CustomerTimeTo = new TimeOnly(10, 0) });
        var wrong = () => NewTask(OrderTestData.Task() with { DepotTimeFrom = new TimeOnly(9, 0), CustomerTimeFrom = new TimeOnly(8, 0) });

        valid.DepotTimeTo.Should().Be(new TimeOnly(18, 0));
        customerOnly.DepotTimeFrom.Should().BeNull("die Umwandlung aus der Offerte bringt nur Kundenzeiten (Vertrag 2.7)");
        wrong.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.task.times_out_of_order");
    }

    [Fact]
    public void Disponierte_Etappe_ist_weder_aenderbar_noch_loeschbar()
    {
        var task = NewTask();
        task.MarkScheduled();

        task.Status.Should().Be(25);
        task.IsLocked.Should().BeTrue();
        task.TransferStatus.Should().Be(1);
        task.Invoking(t => t.Update(OrderTestData.Task() with { Name = "Neu" }))
            .Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.task.not_editable");
        task.Invoking(t => t.EnsureDeletable())
            .Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.task.not_deletable");
        task.Name.Should().Be("Umzug", "die abgelehnte Änderung lässt die Etappe unberührt");
    }

    [Fact]
    public void Status_unter_15_sperrt_die_Etappe_ebenfalls()
    {
        var task = NewTask(state: new OrderTaskState(Status: 10));

        task.IsEditable.Should().BeFalse();
        task.Invoking(t => t.EnsureEditable()).Should().Throw<BusinessRuleViolationException>();
        task.IsDeletable.Should().BeTrue();
    }

    [Fact]
    public void Disponieren_behaelt_einen_hoeheren_Status()
    {
        var task = NewTask();
        task.RaiseStatus(30);

        task.MarkScheduled();

        task.Status.Should().Be(30);
    }

    [Fact]
    public void Ruecksetzen_durch_die_Disposition()
    {
        var task = NewTask();
        task.MarkScheduled();
        task.SetTemporarilyScheduled(true);

        task.ResetToCaptured();

        task.Status.Should().Be(15);
        task.IsLocked.Should().BeFalse();
        task.IsTemporarilyScheduled.Should().BeFalse();
        task.IsEditable.Should().BeTrue();
    }

    [Fact]
    public void Die_Disposition_setzt_Zeiten_auch_bei_disponierter_Etappe()
    {
        var task = NewTask();
        task.MarkScheduled();

        task.SetTimes(new TimeOnly(7, 0), new TimeOnly(17, 0), new TimeOnly(8, 0), new TimeOnly(16, 0));

        task.DepotTimeFrom.Should().Be(new TimeOnly(7, 0));
        task.CustomerTimeTo.Should().Be(new TimeOnly(16, 0));
        task.Invoking(t => t.SetTimes(new TimeOnly(9, 0), new TimeOnly(8, 0), null, null))
            .Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.task.times_out_of_order");
    }

    [Fact]
    public void Pause_hat_fuenf_Nachkommastellen_und_ist_nicht_negativ()
    {
        var task = NewTask(OrderTestData.Task() with { BreakHours = 0.3333349m });
        var negative = () => NewTask(OrderTestData.Task() with { BreakHours = -0.5m });

        task.BreakHours.Should().Be(0.33333m);
        negative.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.task.break_invalid");
    }

    [Fact]
    public void Die_Datenuebernahme_gibt_den_Zustand_der_Disposition_mit()
    {
        var source = OrderTaskId.New();
        var task = OrderTask.Create(
            OrderTaskId.New(),
            Order,
            4,
            OrderTestData.Task(),
            new OrderTaskState(26, IsLocked: true, IsTemporarilyScheduled: false, TransferStatus: 2, IsOpportunitySlip: true),
            source,
            legacyId: 99);

        task.Status.Should().Be(26);
        task.IsLocked.Should().BeTrue();
        task.TransferStatus.Should().Be(2);
        task.IsOpportunitySlip.Should().BeTrue();
        task.SourceTaskId.Should().Be(source);
        task.LegacyId.Should().Be(99);
    }

    [Fact]
    public void ToData_ergibt_eine_Abschrift_mit_denselben_Angaben()
    {
        var task = NewTask(OrderTestData.Task() with
        {
            IsOption = true,
            DateTo = new DateOnly(2026, 12, 3),
            Freight = "<p>Klavier</p>",
            InsuranceNumber = 2,
            PlannedDate = new DateOnly(2026, 11, 30),
        });

        var copy = OrderTask.Create(OrderTaskId.New(), Order, 2, task.ToData());

        copy.ToData().Should().Be(task.ToData());
    }
}
