using FluentAssertions;
using Helios.Modules.Order.Application.Integration.Invoicing;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Order.Infrastructure.Persistence.Invoicing;
using Helios.Modules.Order.Tests.Invoicing;
using Helios.Modules.Order.Tests.Persistence;
using Helios.Modules.Order.Tests.Tasks;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Order.Tests.Nachzug;

/// <summary>
/// Nachzug N2, Punkt 1 (Befund serie/B1, B2; D-serie offen 2): Angebot des Auftrags an die
/// Serienfakturierung. Etappen mit Nummer und Positionen jedes Status, nicht gelöscht, mit Reihenfolge;
/// höchstens 200 Aufträge je Aufruf; in der Datenbank über die Indizes nach Auftrag.
/// </summary>
public sealed class SerienPositionenAngebotTests
{
    private static readonly Guid Tenant = Guid.Parse("0193a5c0-0000-7000-8000-0000000000aa");
    private static readonly Guid OrderA = Guid.Parse("0193a5c0-0000-7000-8000-00000000a001");
    private static readonly Guid OrderB = Guid.Parse("0193a5c0-0000-7000-8000-00000000a002");
    private static readonly Guid TaskA1 = Guid.Parse("0193a5c0-0000-7000-8000-00000000b001");
    private static readonly Guid TaskA2 = Guid.Parse("0193a5c0-0000-7000-8000-00000000b002");
    private static readonly Guid Item = Guid.Parse("0193a5c0-0000-7000-8000-00000000c001");

    private static bool HasIndex<T>(OrderDbContext context, params string[] properties) =>
        context.Model.FindEntityType(typeof(T))!.GetIndexes().Any(index => index.Properties.Select(property => property.Name).SequenceEqual(properties));

    private static SeriesOrderPositionDto Position(Guid orderId, Guid taskId, int sequence, int groupType = 3, int status = 15, decimal price = 10m) =>
        new(Guid.NewGuid(), orderId, taskId, sequence, Item, groupType, false, 2m, price, price, 5m, status);

    [Fact]
    public async Task Liefert_Etappen_mit_Nummer_und_Positionen_jedes_Status_in_fester_Reihenfolge()
    {
        var rentLater = Position(OrderA, TaskA1, sequence: 7, status: 45, price: 12m);
        var rentFirst = Position(OrderA, TaskA1, sequence: 2, status: 99, price: 0m);
        var fee = Position(OrderA, TaskA2, sequence: 1, groupType: 4, status: 35);
        var store = new FixedSeriesStore(
            [new SeriesOrderTaskDto(TaskA2, OrderA, 2), new SeriesOrderTaskDto(TaskA1, OrderA, 1)],
            [rentLater, fee, rentFirst]);

        var result = await new ListSeriesOrderPositionsHandler(store, new TaskTestUser())
            .Handle(new ListSeriesOrderPositions([OrderA, OrderA]), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Tasks.Select(task => task.TaskNumber).Should().Equal(1, 2);
        result.Value.Positions.Should().Equal(rentFirst, rentLater, fee);
        result.Value.Positions.Select(position => position.Status).Should().Contain(new[] { 35, 45, 99 }, "kein Statusfilter (serie/B1)");
        fee.Kind.Should().Be(PriceLineKind.Fee);
        rentFirst.Kind.Should().Be(PriceLineKind.Rent);
        store.Asked.Should().ContainSingle().Which.Should().Equal(OrderA);
    }

    [Fact]
    public async Task Hoechstens_200_Auftraege_je_Aufruf_und_nur_mit_Anmeldung()
    {
        var tooMany = Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToList();

        var validation = new ListSeriesOrderPositionsValidator().Validate(new ListSeriesOrderPositions(tooMany));
        var anonymous = await new ListSeriesOrderPositionsHandler(new FixedSeriesStore([], []), new AnonymousInvoicingUser())
            .Handle(new ListSeriesOrderPositions([OrderA]), CancellationToken.None);

        validation.IsValid.Should().BeFalse();
        new ListSeriesOrderPositionsValidator().Validate(new ListSeriesOrderPositions([OrderA, OrderB])).IsValid.Should().BeTrue();
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public void Positionen_ueber_den_Index_des_Auftrags_ohne_Statusfilter_nicht_geloescht_mit_Reihenfolge()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = new OrderSeriesPositionStore(context).PositionsOf([OrderA, OrderB]).ToQueryString();

        sql.Should().MatchRegex(@"order_id = ANY \(@|order_id IN \(");
        sql.Should().NotContain("status <", "die Serie liest jede Position, auch 35, 45 und 99");
        sql.Should().NotContain("status >");
        sql.Should().NotContain("status =");
        sql.Should().Contain("is_deleted", "nur nicht gelöschte Positionen nicht gelöschter Aufträge");
        sql.Should().Contain("tenant_id = @");
        sql.Should().Contain("sequence");
        sql.Should().Contain("unit_price_foreign");
        sql.Should().Contain("discount_percent");
        HasIndex<OrderPosition>(context, "OrderId").Should().BeTrue();
    }

    [Fact]
    public void Etappen_ueber_den_Index_Auftrag_und_Nummer()
    {
        using var context = OrderModelTests.CreateContext(Tenant);

        var sql = new OrderSeriesPositionStore(context).TasksOf([OrderA]).ToQueryString();

        sql.Should().MatchRegex(@"order_id = ANY \(@|order_id IN \(");
        sql.Should().Contain("number");
        sql.Should().Contain("is_deleted");
        sql.Should().Contain("tenant_id = @");
        HasIndex<OrderTask>(context, "OrderId", "Number").Should().BeTrue();
    }

    /// <summary>Datenzugriff mit festen Zeilen; merkt sich die angefragten Aufträge.</summary>
    private sealed class FixedSeriesStore(IReadOnlyList<SeriesOrderTaskDto> tasks, IReadOnlyList<SeriesOrderPositionDto> positions)
        : IOrderSeriesPositionStore
    {
        public List<IReadOnlyCollection<Guid>> Asked { get; } = [];

        public Task<IReadOnlyList<SeriesOrderTaskDto>> ListTasksAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken = default)
        {
            Asked.Add(orderIds);
            return Task.FromResult<IReadOnlyList<SeriesOrderTaskDto>>(tasks.Where(task => orderIds.Contains(task.OrderId)).ToList());
        }

        public Task<IReadOnlyList<SeriesOrderPositionDto>> ListPositionsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SeriesOrderPositionDto>>(positions.Where(position => orderIds.Contains(position.OrderId)).ToList());
    }
}
