using FluentAssertions;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Tasks;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Order.Tests.Assignments;

/// <summary>Angebote an Agentur Bestellung, Rückmeldung, Rechnung und Lager (Entwurf 6.3; Status nach 3.9).</summary>
public sealed class FollowUpOfferTests
{
    private static readonly Guid Invoice = Guid.Parse("0193a5c0-0000-7000-8000-0000000001a1");

    private readonly AssignmentWorld _world = new();

    private OrderPosition AddPosition(OrderEntry order, OrderTask task, int groupType = 2) =>
        _world.Base.AddPosition(order, task, TaskWorld.Item(groupType), new OrderPositionData { Quantity = 1m, Factor = 1m, UnitPrice = 10m });

    [Fact]
    public async Task Agentur_Zuteilungen_mit_Etappe_Auftrag_und_Adressen()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        _world.Base.Addresses.Seed(OrderTaskAddress.Create(OrderTaskAddressId.New(), task.Id, 1, new OrderTaskAddressData { Kind = 2, City = "Bern" }));
        var helper = _world.Assign(task, OrderResourceKinds.AgencyEmployee, Guid.NewGuid());
        _world.Assign(task, OrderResourceKinds.Employee, AssignmentWorld.Employee1);

        var result = await _world.AgencyListHandler().Handle(new ListAgencyAssignments(TaskWorld.TaskDate, TaskWorld.TaskDate), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var entry = result.Value.Should().ContainSingle().Subject;
        entry.Assignment.Id.Should().Be(helper.Id.Value);
        entry.OrderNumber.Should().Be(order.Number);
        entry.TaskNumber.Should().Be(task.Number);
        entry.Addresses.Should().ContainSingle().Which.City.Should().Be("Bern");
    }

    [Fact]
    public async Task Agentur_Bestellung_verknuepfen_und_loesen_nur_fuer_Agentur_Ressourcen()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var helper = _world.Assign(task, OrderResourceKinds.AgencyVehicle, Guid.NewGuid());
        var own = _world.Assign(task, OrderResourceKinds.Employee, AssignmentWorld.Employee1);
        var agencyOrder = Guid.NewGuid();

        var linked = await _world.AgencyLinkHandler().Handle(new LinkAssignmentsToAgencyOrder([helper.Id.Value], agencyOrder), CancellationToken.None);
        var again = await _world.AgencyLinkHandler().Handle(new LinkAssignmentsToAgencyOrder([helper.Id.Value], agencyOrder), CancellationToken.None);
        var refused = await _world.AgencyLinkHandler().Handle(new LinkAssignmentsToAgencyOrder([own.Id.Value], agencyOrder), CancellationToken.None);

        linked.IsSuccess.Should().BeTrue();
        again.IsSuccess.Should().BeTrue("wiederholbar");
        helper.AgencyOrderId.Should().Be(agencyOrder);
        AssignmentWorld.RuleOf(refused).Should().Be("order.assignment.not_agency");
        own.AgencyOrderId.Should().BeNull();

        await _world.AgencyLinkHandler().Handle(new LinkAssignmentsToAgencyOrder([helper.Id.Value], null), CancellationToken.None);
        helper.AgencyOrderId.Should().BeNull();
    }

    [Fact]
    public async Task Rueckmeldung_hebt_Etappe_und_Kopf_auf_30_aber_nie_tiefer()
    {
        var order = _world.AddOrder();
        order.RaiseStatus(35);
        var task = _world.AddTask(order, state: new OrderTaskState(25, IsLocked: true));
        var position = AddPosition(order, task);

        var result = await _world.TaskReportedHandler().Handle(new MarkTaskReported(task.Id.Value), CancellationToken.None);
        var line = await _world.PositionReportedHandler().Handle(new MarkPositionReported(position.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        line.IsSuccess.Should().BeTrue();
        task.Status.Should().Be(30);
        order.Status.Should().Be(35, "der Status steigt nur");
        position.Status.Should().Be(30);
    }

    [Fact]
    public async Task Rechnung_setzt_Bezug_und_Status_und_hebt_den_Kopf()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var first = AddPosition(order, task);
        var second = AddPosition(order, task, 1);

        var result = await _world.InvoicedHandler().Handle(new MarkInvoiced([first.Id.Value, second.Id.Value], Invoice, 35), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        first.InvoiceId.Should().Be(Invoice);
        first.Status.Should().Be(35);
        second.Status.Should().Be(35);
        order.Status.Should().Be(35);
    }

    [Fact]
    public async Task Rechnung_mit_unbekannter_Position_aendert_nichts()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var known = AddPosition(order, task);

        var result = await _world.InvoicedHandler().Handle(new MarkInvoiced([known.Id.Value, Guid.NewGuid()], Invoice, 35), CancellationToken.None);

        result.HasError<NotFoundError>().Should().BeTrue();
        known.InvoiceId.Should().BeNull();
        order.Status.Should().Be(15);
    }

    [Fact]
    public async Task Geloeschte_Rechnung_setzt_Positionen_und_Kopf_auf_30_zurueck()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var position = AddPosition(order, task);
        var other = AddPosition(order, task);
        position.SetInvoice(Invoice, 45);
        other.SetInvoice(Guid.NewGuid(), 35);
        order.RaiseStatus(45);

        var result = await _world.ResetInvoicedHandler().Handle(new ResetInvoiced(Invoice), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        position.InvoiceId.Should().BeNull();
        position.Status.Should().Be(30);
        other.Status.Should().Be(35, "gehört zu einer anderen Rechnung");
        order.Status.Should().Be(30);
    }

    [Fact]
    public async Task Als_fakturiert_markieren_und_Liefermenge()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var position = AddPosition(order, task, 1);

        var marked = await _world.MarkedInvoicedHandler().Handle(new MarkPositionsAsInvoiced([position.Id.Value]), CancellationToken.None);
        var delivered = await _world.DeliveredHandler().Handle(new SetDeliveredQuantity(position.Id.Value, 3m), CancellationToken.None);

        marked.IsSuccess.Should().BeTrue();
        delivered.IsSuccess.Should().BeTrue();
        position.Status.Should().Be(99);
        position.DeliveredQuantity.Should().Be(3m);
    }

    [Fact]
    public void Listen_mit_Ids_umfassen_1_bis_200_Eintraege()
    {
        var validator = new MarkPositionsAsInvoicedValidator();

        validator.Validate(new MarkPositionsAsInvoiced([])).IsValid.Should().BeFalse();
        validator.Validate(new MarkPositionsAsInvoiced(Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToList())).IsValid.Should().BeFalse();
        validator.Validate(new MarkPositionsAsInvoiced([Guid.NewGuid()])).IsValid.Should().BeTrue();
        new MarkInvoicedValidator().Validate(new MarkInvoiced([Guid.NewGuid()], Invoice, 30)).IsValid.Should().BeFalse();
    }
}
