using FluentAssertions;
using FluentResults;
using Helios.Api.Integration.Warehouse.Wms.Orders;
using Helios.Modules.Order.Application.Integration.Wms;
using Helios.Modules.Project.Application.DossierIntegration;
using Helios.Modules.Project.Application.DossierOrders;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace Helios.Api.Tests.Integration.Warehouse.Wms.Orders;

/// <summary>Adapter der Ports <see cref="IWmsOrderGateway"/> und <see cref="IWmsDossierGateway"/> (Paket WA): nur <c>sender.Send</c>.</summary>
public sealed class WmsOrderAdaptersTests : IDisposable
{
    private static readonly Guid OrderId = Guid.Parse("5b2e0000-0000-4000-8000-000000000001");
    private static readonly Guid TaskId = Guid.Parse("5b2e0000-0000-4000-8000-000000000002");
    private static readonly Guid DossierId = Guid.Parse("5b2e0000-0000-4000-8000-000000000003");
    private static readonly DateOnly Day = new(2026, 12, 15);

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public WmsOrderAdaptersTests()
    {
        var services = IntegrationTestServices.WithSender(_sender);
        services.AddScoped<IWmsOrderGateway, UnavailableWmsOrderGateway>();
        services.AddScoped<IWmsDossierGateway, UnavailableWmsDossierGateway>();
        services.AddWmsOrderAdapters();
        services.AddWmsOrderAdapters();
        _provider = IntegrationTestServices.Build(services);
        _scope = _provider.CreateScope();
    }

    private IWmsOrderGateway Orders => _scope.ServiceProvider.GetRequiredService<IWmsOrderGateway>();

    private IWmsDossierGateway Dossiers => _scope.ServiceProvider.GetRequiredService<IWmsDossierGateway>();

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private static WmsOrderDraft Draft() =>
        new(
            Guid.Parse("5b2e0000-0000-4000-8000-0000000000aa"),
            DossierId,
            "Ausstellung",
            Day,
            "REF-1",
            null,
            null,
            "intern",
            new WmsTaskDraft("Etappe 1", Day, Day.AddDays(1), new TimeOnly(8, 0), null, "morgens", "3 m3", "Vorsicht", "Decken", "Kisten", true),
            [new WmsAddressDraft(2, "Muster AG", "Muster", "Max", "Weg 1", string.Empty, "8000", "Zürich", null, "044", string.Empty, string.Empty, "2. OG", "10 m", "ja", string.Empty)],
            [new WmsServicePositionDraft(Guid.Parse("5b2e0000-0000-4000-8000-0000000000bb"), 2m, 1.5m, 1, "Saal 1")]);

    [Fact]
    public void Offer_names_of_the_order_do_not_clash_with_port_names()
    {
        static HashSet<string> Names(Type sample) =>
            sample.Assembly.GetExportedTypes().Where(type => type.Namespace == sample.Namespace).Select(type => type.Name).ToHashSet(StringComparer.Ordinal);

        Names(typeof(CreateWarehouseOrder)).Intersect(Names(typeof(IWmsOrderGateway))).Should().BeEmpty();
    }

    [Fact]
    public void Registration_replaces_the_unavailable_defaults()
    {
        Orders.IsAvailable.Should().BeTrue();
        Dossiers.IsAvailable.Should().BeTrue();
        _scope.ServiceProvider.GetServices<IWmsOrderGateway>().Should().ContainSingle();
    }

    [Fact]
    public async Task Create_maps_the_draft_field_by_field()
    {
        _sender.Send(Arg.Any<CreateWarehouseOrder>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new WarehouseOrderCreatedDto(OrderId, TaskId, 2_612_345, 1, true)));

        var result = await Orders.CreateOrderAsync(Draft(), CancellationToken.None);

        result.Value.Should().Be(new WmsOrderCreated(OrderId, TaskId, 2_612_345, 1, true));
        await _sender.Received(1).Send(
            Arg.Is<CreateWarehouseOrder>(command => command.DossierId == DossierId
                && command.Order.Title == "Ausstellung"
                && command.Order.Notes == "intern"
                && command.Order.Task.Packing == "Kisten"
                && command.Order.Task.CustomerTimeFrom == new TimeOnly(8, 0)
                && command.Order.Addresses.Single().Floor == "2. OG"
                && command.Order.Addresses.Single().Elevator == "ja"
                && command.Order.ServicePositions.Single().Duration == 1.5m),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Concurrency_conflict_becomes_a_conflict_error()
    {
        _sender.Send(Arg.Any<UpdateWarehouseOrder>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ConcurrencyConflictException("OrderEntry", OrderId));

        var result = await Orders.UpdateOrderAsync(OrderId, Draft(), CancellationToken.None);

        result.Errors.Should().ContainSingle(error => error is ConflictError);
    }

    [Fact]
    public async Task Task_lists_over_200_ids_are_split()
    {
        _sender.Send(Arg.Any<GetWarehouseTasks>(), Arg.Any<CancellationToken>())
            .Returns(call => Result.Ok<IReadOnlyList<WarehouseTaskInfoDto>>(call.Arg<GetWarehouseTasks>().TaskIds
                .Select(id => new WarehouseTaskInfoDto(id, OrderId, 1, 1, "E", Day, true, 10, "T", string.Empty, string.Empty, null, null, null, string.Empty, false))
                .ToList()));
        var ids = Enumerable.Range(0, 450).Select(_ => Guid.NewGuid()).ToList();

        var tasks = await Orders.GetTasksAsync(ids, CancellationToken.None);

        tasks.Should().HaveCount(450);
        await _sender.Received(3).Send(Arg.Any<GetWarehouseTasks>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Unexpected_read_failure_throws()
    {
        _sender.Send(Arg.Any<GetWarehouseOrderHeads>(), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<IReadOnlyList<WarehouseOrderHeadDto>>(new UnauthorizedError()));

        var act = () => Orders.GetOrderHeadsAsync([OrderId], CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Status_raise_and_close_pass_results_through()
    {
        _sender.Send(Arg.Any<RaiseWarehouseTaskStatus>(), Arg.Any<CancellationToken>()).Returns(Result.Ok());
        _sender.Send(Arg.Any<CloseWarehouseTaskPositions>(), Arg.Any<CancellationToken>()).Returns(Result.Ok(4));

        (await Orders.RaiseTaskStatusAsync(TaskId, 21, CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await Orders.CloseTaskPositionsAsync(TaskId, CancellationToken.None)).Value.Should().Be(4);
        await _sender.Received(1).Send(Arg.Is<RaiseWarehouseTaskStatus>(command => command.TaskId == TaskId && command.Status == 21), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Delivery_positions_are_mapped()
    {
        var position = new WarehouseDeliveryPositionDto(Guid.NewGuid(), TaskId, Guid.NewGuid(), "L-1", "Leistung", 2m, 1m, 1, "Saal", 3, true, false);
        _sender.Send(Arg.Any<ListWarehouseDeliveryPositions>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<WarehouseDeliveryPositionDto>>([position]));

        var result = await Orders.ListDeliveryPositionsAsync(TaskId, CancellationToken.None);

        result.Value.Should().ContainSingle(row => row.ItemNumber == "L-1" && row.GroupTypeNumber == 3 && row.IsWarehouseRent && row.DeliveredQuantity == 1m);
    }

    [Fact]
    public async Task Month_dossier_and_link_go_to_the_project_offers()
    {
        _sender.Send(Arg.Any<EnsureWarehouseMonthDossier>(), Arg.Any<CancellationToken>()).Returns(Result.Ok(DossierId));
        _sender.Send(Arg.Any<EnsureDossierOrderLink>(), Arg.Any<CancellationToken>()).Returns(Result.Ok(Guid.NewGuid()));
        _sender.Send(Arg.Any<GetDefaultWarehouseOrderChecklist>(), Arg.Any<CancellationToken>()).Returns(Result.Ok<Guid?>(null));
        var request = new WmsMonthDossierRequest(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 2026, 12, "Lager Monatsdossier Dezember 2026", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        (await Dossiers.EnsureMonthDossierAsync(request, CancellationToken.None)).Value.Should().Be(DossierId);
        (await Dossiers.EnsureOrderLinkAsync(DossierId, OrderId, null, CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await Dossiers.GetDefaultOrderChecklistAsync(Guid.NewGuid(), CancellationToken.None)).Should().BeNull();
        await _sender.Received(1).Send(
            Arg.Is<EnsureWarehouseMonthDossier>(command => command.Year == 2026 && command.Month == 12 && command.Name1 == request.Name1 && command.SalesUserId == request.SalesUserId),
            Arg.Any<CancellationToken>());
        await _sender.Received(1).Send(Arg.Is<EnsureDossierOrderLink>(command => command.DossierId == DossierId && command.OrderId == OrderId && command.ChecklistId == null), Arg.Any<CancellationToken>());
    }
}
