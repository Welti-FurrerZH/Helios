using FluentAssertions;
using FluentResults;
using FluentValidation.TestHelper;
using Helios.Api.Integration;
using Helios.Api.Integration.Warehouse;
using Helios.Modules.Order.Application.Integration.Warehouse;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.Extensions;

namespace Helios.Api.Tests.Integration.Warehouse.Orders;

/// <summary>
/// Port P-L1, Nachzug zu Lager-Welle W3: der Auftrag zu einer Auftragsnummer (Lagerjournal mit Auftrags-Nr.
/// ohne Schein-Nr.) und die Etappe zu ihrer Id (Buchung auf einen Arbeitsschritt ohne vorgeschlagene
/// Positionen) über den Adapter des Hosts.
/// </summary>
public sealed class WarehouseOrderLookupAdapterTests : IDisposable
{
    private const int OrderNumber = 15_000_123;

    private static readonly Guid Customer = Guid.Parse("0b000000-0000-4000-8000-0000000000c1");
    private static readonly Guid Department = Guid.Parse("0b000000-0000-4000-8000-0000000000d1");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public WarehouseOrderLookupAdapterTests()
    {
        var services = IntegrationTestServices.WithSender(_sender);
        services.AddHeliosWarehouseIntegration(IntegrationTestServices.Configuration());
        _provider = IntegrationTestServices.Build(services);
        _scope = _provider.CreateScope();
    }

    private IWarehouseOrderGateway Gateway => _scope.ServiceProvider.GetRequiredService<IWarehouseOrderGateway>();

    private void Answer<TRequest, TResponse>(Func<TRequest, TResponse> answer)
        where TRequest : IRequest<Result<TResponse>> =>
        _sender.Send<Result<TResponse>>(Arg.Any<TRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(Result.Ok(answer(call.Arg<TRequest>()))));

    private void Fails<TRequest, TResponse>(IError error)
        where TRequest : IRequest<Result<TResponse>> =>
        _sender.Configure().Send<Result<TResponse>>(Arg.Any<TRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<TResponse>(error)));

    private List<TRequest> Sent<TRequest>() =>
        [.. _sender.ReceivedCalls().Select(call => call.GetArguments()[0]).OfType<TRequest>()];

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    [Fact]
    public async Task Der_Auftrag_zur_Auftragsnummer_ist_seine_Id()
    {
        var orderId = Guid.NewGuid();
        Answer<FindWarehouseOrder, WarehouseOrderDto?>(query => query.OrderNumber == OrderNumber ? new WarehouseOrderDto(orderId, OrderNumber, false) : null);

        (await Gateway.FindOrderAsync(OrderNumber, CancellationToken.None)).Should().Be(orderId);
        (await Gateway.FindOrderAsync(OrderNumber + 1, CancellationToken.None)).Should().BeNull();

        Sent<FindWarehouseOrder>().Should().Equal(new FindWarehouseOrder(OrderNumber), new FindWarehouseOrder(OrderNumber + 1));
    }

    [Fact]
    public async Task Ein_geloeschter_Auftrag_wird_wie_im_Original_gefunden()
    {
        // Das Lagerjournal zeigt die Bewegungen eines Auftrags auch, nachdem er gelöscht wurde.
        var orderId = Guid.NewGuid();
        Answer<FindWarehouseOrder, WarehouseOrderDto?>(_ => new WarehouseOrderDto(orderId, OrderNumber, true));

        (await Gateway.FindOrderAsync(OrderNumber, CancellationToken.None)).Should().Be(orderId);
    }

    [Fact]
    public async Task Die_Etappe_zur_Id_wird_abgebildet()
    {
        var task = new WarehouseTaskDto(Guid.NewGuid(), Guid.NewGuid(), OrderNumber, 2, true, Customer, Department, true);
        Answer<GetWarehouseTask, WarehouseTaskDto?>(query => query.TaskId == task.TaskId ? task : null);

        (await Gateway.GetTaskAsync(task.TaskId, CancellationToken.None))
            .Should().Be(new WarehouseTaskRef(task.TaskId, task.OrderId, OrderNumber, 2, true, Customer, Department, true));
        (await Gateway.GetTaskAsync(Guid.NewGuid(), CancellationToken.None)).Should().BeNull();

        Sent<GetWarehouseTask>().Should().HaveCount(2);
        Sent<GetWarehouseTask>()[0].Should().Be(new GetWarehouseTask(task.TaskId));
    }

    [Fact]
    public async Task Lesefehler_werden_zur_Ausnahme_ohne_Inhalt()
    {
        Fails<FindWarehouseOrder, WarehouseOrderDto?>(new BusinessRuleError("Muster AG gesperrt."));
        Fails<GetWarehouseTask, WarehouseTaskDto?>(new UnauthorizedError());

        (await FluentActions.Awaiting(() => Gateway.FindOrderAsync(OrderNumber, CancellationToken.None))
            .Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain(nameof(FindWarehouseOrder)).And.NotContain("Muster");
        (await FluentActions.Awaiting(() => Gateway.GetTaskAsync(Guid.NewGuid(), CancellationToken.None))
            .Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain(nameof(GetWarehouseTask)).And.Contain(ErrorCodes.Security.Unauthorized);
    }
}

/// <summary>
/// Die Angebote des Auftrags hinter den beiden Aufrufen: <see cref="FindWarehouseOrder"/> und
/// <see cref="GetWarehouseTask"/>. Sie verlangen nur eine Anmeldung und lesen über Indizes.
/// </summary>
public sealed class WarehouseOrderLookupHandlerTests
{
    private const int OrderNumber = 300_00017;

    private static readonly Guid Department = Guid.Parse("0193a5c0-0000-7000-8000-000000000001");
    private static readonly Guid Customer = Guid.Parse("0193a5c0-0000-7000-8000-000000000003");

    private readonly IOrderFeedbackReader _reader = Substitute.For<IOrderFeedbackReader>();
    private readonly IOrderWarehouseStore _store = Substitute.For<IOrderWarehouseStore>();
    private readonly IDeletedWarehouseOrderReader _deleted = Substitute.For<IDeletedWarehouseOrderReader>();
    private readonly ICurrentUser _user = Substitute.For<ICurrentUser>();

    public WarehouseOrderLookupHandlerTests() => _user.IsAuthenticated.Returns(true);

    /// <summary>Ohne eingetragenen Leser der gelöschten Aufträge (Stand vor der Zeile in <c>AddOrderWarehouse</c>).</summary>
    private Task<Result<WarehouseOrderDto?>> Find(int orderNumber = OrderNumber) =>
        new FindWarehouseOrderHandler(_reader, _store, [], _user).Handle(new FindWarehouseOrder(orderNumber), CancellationToken.None);

    /// <summary>Mit dem Leser der gelöschten Aufträge.</summary>
    private Task<Result<WarehouseOrderDto?>> FindWithReader(int orderNumber = OrderNumber) =>
        new FindWarehouseOrderHandler(_reader, _store, [_deleted], _user).Handle(new FindWarehouseOrder(orderNumber), CancellationToken.None);

    private static OrderEntry Order() =>
        OrderEntry.Create(
            OrderEntryId.New(),
            OrderNumber,
            new OrderOrigin { DepartmentId = Department },
            new OrderHeaderData { OrderDate = new DateOnly(2026, 11, 25), Title = "Umzug Muster", CustomerId = Customer });

    private static WarehouseTaskDto DeletedOrderTask(int taskNumber) =>
        new(Guid.NewGuid(), Guid.NewGuid(), OrderNumber, taskNumber, false, Customer, Department, true);

    [Fact]
    public async Task Der_nicht_geloeschte_Auftrag_kommt_ueber_die_Nummer_ohne_Blick_auf_Etappen()
    {
        var order = Order();
        _reader.FindOrderByNumberAsync(OrderNumber, Arg.Any<CancellationToken>()).Returns(order);

        var result = await Find();

        result.Value.Should().Be(new WarehouseOrderDto(order.Id.Value, OrderNumber, false));
        await _store.DidNotReceiveWithAnyArgs().FindTaskAsync(default, default, default);
    }

    [Fact]
    public async Task Ein_in_Helios_geloeschter_Auftrag_ohne_Etappen_wird_ueber_die_Nummer_gefunden()
    {
        // Das Löschen eines Auftrags in Helios entfernt alle seine Etappen: Über die Etappen ist er nicht mehr zu
        // finden, das Lagerjournal antwortete «Auftrag nicht gefunden», obwohl Bewegungen bestehen. Das Original
        // findet ihn (SELECT TOP 1 intOrderID FROM tblOrder WHERE intOrderNo = …, ohne Blick auf den Status).
        var orderId = Guid.NewGuid();
        _reader.FindOrderByNumberAsync(OrderNumber, Arg.Any<CancellationToken>()).Returns((OrderEntry?)null);
        _store.FindTaskAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns((WarehouseTaskDto?)null);
        _deleted.FindDeletedOrderAsync(OrderNumber, Arg.Any<CancellationToken>()).Returns(new WarehouseOrderDto(orderId, OrderNumber, true));

        var result = await FindWithReader();

        result.Value.Should().Be(new WarehouseOrderDto(orderId, OrderNumber, true));
        await _store.DidNotReceiveWithAnyArgs().FindTaskAsync(default, default, default);

        // Ohne den Leser bleibt er unentdeckt (Ersatz über die Etappen).
        (await Find()).Value.Should().BeNull();
    }

    [Fact]
    public async Task Mit_dem_Leser_entscheidet_er_allein_ueber_geloeschte_Auftraege()
    {
        _reader.FindOrderByNumberAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns((OrderEntry?)null);
        _deleted.FindDeletedOrderAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns((WarehouseOrderDto?)null);

        var result = await FindWithReader(15_000_999);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeNull();
        await _deleted.Received(1).FindDeletedOrderAsync(15_000_999, Arg.Any<CancellationToken>());
        await _store.DidNotReceiveWithAnyArgs().FindTaskAsync(default, default, default);
    }

    [Fact]
    public async Task Der_nicht_geloeschte_Auftrag_geht_dem_geloeschten_mit_derselben_Nummer_vor()
    {
        var order = Order();
        _reader.FindOrderByNumberAsync(OrderNumber, Arg.Any<CancellationToken>()).Returns(order);
        _deleted.FindDeletedOrderAsync(OrderNumber, Arg.Any<CancellationToken>()).Returns(new WarehouseOrderDto(Guid.NewGuid(), OrderNumber, true));

        var result = await FindWithReader();

        result.Value.Should().Be(new WarehouseOrderDto(order.Id.Value, OrderNumber, false));
        _deleted.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Ein_geloeschter_Auftrag_wird_ueber_seine_ersten_Etappen_gefunden()
    {
        // Das Original sucht den Auftrag ohne Blick auf «gelöscht» (usp_RPLL_1514_GetWarehouseJournal).
        var task = DeletedOrderTask(2);
        _reader.FindOrderByNumberAsync(OrderNumber, Arg.Any<CancellationToken>()).Returns((OrderEntry?)null);
        _store.FindTaskAsync(OrderNumber, 2, Arg.Any<CancellationToken>()).Returns(task);

        var result = await Find();

        result.Value.Should().Be(new WarehouseOrderDto(task.OrderId, OrderNumber, true));
        await _store.Received(1).FindTaskAsync(OrderNumber, 1, Arg.Any<CancellationToken>());
        await _store.Received(1).FindTaskAsync(OrderNumber, 2, Arg.Any<CancellationToken>());
        await _store.DidNotReceive().FindTaskAsync(OrderNumber, 3, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ein_als_geloescht_gelesener_Auftrag_gilt_nicht_als_aktiv()
    {
        var order = Order();
        order.MarkDeleted(new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero), "test");
        var task = DeletedOrderTask(1) with { OrderId = order.Id.Value };
        _reader.FindOrderByNumberAsync(OrderNumber, Arg.Any<CancellationToken>()).Returns(order);
        _store.FindTaskAsync(OrderNumber, 1, Arg.Any<CancellationToken>()).Returns(task);

        (await Find()).Value.Should().Be(new WarehouseOrderDto(order.Id.Value, OrderNumber, true));
    }

    [Fact]
    public async Task Eine_Nummer_ohne_Auftrag_ergibt_nichts_nach_einer_festen_Zahl_Versuche()
    {
        _reader.FindOrderByNumberAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns((OrderEntry?)null);
        _store.FindTaskAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns((WarehouseTaskDto?)null);

        var result = await Find(15_000_999);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeNull();
        await _reader.Received(1).FindOrderByNumberAsync(15_000_999, Arg.Any<CancellationToken>());
        await _store.ReceivedWithAnyArgs(FindWarehouseOrderHandler.MaxTaskProbe).FindTaskAsync(default, default, default);
        FindWarehouseOrderHandler.MaxTaskProbe.Should().Be(3);
    }

    [Fact]
    public async Task Ohne_Anmeldung_liest_keines_der_Angebote()
    {
        _user.IsAuthenticated.Returns(false);

        var order = await Find();
        var task = await new GetWarehouseTaskHandler(_store, _user).Handle(new GetWarehouseTask(Guid.NewGuid()), CancellationToken.None);

        order.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        (await FindWithReader()).Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        task.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        _reader.ReceivedCalls().Should().BeEmpty();
        _store.ReceivedCalls().Should().BeEmpty();
        _deleted.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Die_Etappe_zur_Id_kommt_aus_dem_Speicher_auch_zu_einem_geloeschten_Auftrag()
    {
        var task = DeletedOrderTask(1);
        _store.GetTaskAsync(task.TaskId, Arg.Any<CancellationToken>()).Returns(task);
        var handler = new GetWarehouseTaskHandler(_store, _user);

        (await handler.Handle(new GetWarehouseTask(task.TaskId), CancellationToken.None)).Value.Should().Be(task);
        (await handler.Handle(new GetWarehouseTask(Guid.NewGuid()), CancellationToken.None)).Value.Should().BeNull();
    }

    [Fact]
    public void Die_Angaben_werden_geprueft()
    {
        new FindWarehouseOrderValidator().TestValidate(new FindWarehouseOrder(0)).ShouldHaveValidationErrorFor(query => query.OrderNumber);
        new FindWarehouseOrderValidator().TestValidate(new FindWarehouseOrder(OrderNumber)).ShouldNotHaveAnyValidationErrors();
        new GetWarehouseTaskValidator().TestValidate(new GetWarehouseTask(Guid.Empty)).ShouldHaveValidationErrorFor(query => query.TaskId);
        new GetWarehouseTaskValidator().TestValidate(new GetWarehouseTask(Guid.NewGuid())).ShouldNotHaveAnyValidationErrors();
    }
}
