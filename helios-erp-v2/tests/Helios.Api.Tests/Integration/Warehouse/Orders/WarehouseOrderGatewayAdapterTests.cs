using FluentAssertions;
using FluentResults;
using Helios.Api.Integration;
using Helios.Api.Integration.Warehouse;
using Helios.Modules.Order.Application.Integration.Warehouse;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Exceptions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using NSubstitute.Extensions;

namespace Helios.Api.Tests.Integration.Warehouse.Orders;

/// <summary>
/// Port P-L1 des Lagers über die Angebote des Auftrags (Paket LB): Abbildung, Abschnitte zu 200, Lesefehler als
/// Ausnahme, Konflikt der Nachmeldung als <see cref="ConflictError"/>.
/// </summary>
/// <remarks>
/// Der Adapter ist <c>internal</c>. Bis der Koordinator ihn in <c>WarehouseIntegrationRegistration.cs</c>
/// einträgt, setzt der Test ihn selbst ein (<c>Replace</c>); danach ändert das nichts mehr.
/// </remarks>
public sealed class WarehouseOrderGatewayAdapterTests : IDisposable
{
    private const string AdapterName = "Helios.Api.Integration.Warehouse.Orders.WarehouseOrderGatewayAdapter";

    private static readonly Guid Customer = Guid.Parse("0b000000-0000-4000-8000-0000000000c1");
    private static readonly Guid Department = Guid.Parse("0b000000-0000-4000-8000-0000000000d1");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public WarehouseOrderGatewayAdapterTests()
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

    private static WarehousePositionDto PositionDto(Guid id, Guid taskId) =>
        new(id, Guid.NewGuid(), 15_000_123, taskId, 2, true, Guid.NewGuid(), 3, true, 5m, 2m, 21, Customer, false);

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    [Fact]
    public void Der_Adapter_ist_der_Port_und_angeschlossen()
    {
        Gateway.GetType().FullName.Should().Be(AdapterName);
        Gateway.IsAvailable.Should().BeTrue();
    }

    /// <summary>
    /// Prüft die echte Registrierung ohne das <c>Replace</c> des Konstruktors. Fehlt die Zeile in
    /// <c>WarehouseIntegrationRegistration.cs</c>, läuft im Betrieb die Ersatz-Umsetzung (IsAvailable false) und das
    /// Lager meldet nichts an den Auftrag. Übersprungen, bis der Koordinator die Zeile einträgt (Bericht LB).
    /// </summary>
    [Fact]
    public void Der_Host_traegt_den_Adapter_selbst_ein()
    {
        var services = IntegrationTestServices.WithSender(_sender);
        services.AddHeliosWarehouseIntegration(IntegrationTestServices.Configuration());
        using var provider = IntegrationTestServices.Build(services);
        using var scope = provider.CreateScope();

        var gateway = scope.ServiceProvider.GetRequiredService<IWarehouseOrderGateway>();

        gateway.GetType().FullName.Should().Be(AdapterName);
        gateway.IsAvailable.Should().BeTrue();
    }

    [Fact]
    public async Task Etappen_zum_Auslagern_werden_seitenweise_abgebildet()
    {
        var task = new WarehouseIssueTaskDto(Guid.NewGuid(), Guid.NewGuid(), 15_000_123, 1, new DateOnly(2026, 11, 20), Guid.NewGuid(), Customer, 3);
        Answer<ListWarehouseIssueTasks, PagedResult<WarehouseIssueTaskDto>>(query => PagedResult<WarehouseIssueTaskDto>.Create([task], query.Page, query.PageSize, 51));

        var page = (await Gateway.ListIssueTasksAsync(Department, "150-00123", 2, 50, CancellationToken.None)).Value;

        Sent<ListWarehouseIssueTasks>().Should().Equal(new ListWarehouseIssueTasks(Department, "150-00123", 2, 50));
        page.Items.Should().Equal(new WarehouseIssueTask(task.TaskId, task.OrderId, 15_000_123, 1, task.DateFrom, task.DossierId, Customer, 3));
        page.TotalCount.Should().Be(51);
    }

    [Fact]
    public async Task Positionen_in_Abschnitten_zu_200_ohne_leere_und_doppelte_Ids()
    {
        var ids = Enumerable.Range(0, 401).Select(_ => Guid.NewGuid()).ToList();
        var taskId = Guid.NewGuid();
        Answer<GetWarehousePositions, IReadOnlyList<WarehousePositionDto>>(query => [.. query.PositionIds.Select(id => PositionDto(id, taskId))]);

        var positions = await Gateway.GetPositionsAsync([.. ids, ids[0], Guid.Empty], CancellationToken.None);

        Sent<GetWarehousePositions>().Select(query => query.PositionIds.Count).Should().Equal(200, 200, 1);
        positions.Should().HaveCount(401);
        positions[0].Should().Match<WarehousePosition>(position =>
            position.PositionId == ids[0]
            && position.OrderNumber == 15_000_123
            && position.TaskId == taskId
            && position.TaskNumber == 2
            && position.TaskIsReturn
            && position.GroupTypeNumber == 3
            && position.IsWarehouseRent
            && position.Quantity == 5m
            && position.DeliveredQuantity == 2m
            && position.Status == 21
            && position.CustomerId == Customer
            && !position.IsDeleted);
    }

    [Fact]
    public async Task Lesefehler_ohne_Result_werden_zur_Ausnahme_ohne_Inhalt()
    {
        Fails<GetWarehousePositions, IReadOnlyList<WarehousePositionDto>>(new BusinessRuleError("Muster AG gesperrt."));
        Fails<FindWarehouseTask, WarehouseTaskDto?>(new BusinessRuleError("Muster AG gesperrt."));

        (await FluentActions.Awaiting(() => Gateway.GetPositionsAsync([Guid.NewGuid()], CancellationToken.None))
            .Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().NotContain("Muster");
        await FluentActions.Awaiting(() => Gateway.FindTaskAsync(15_000_123, 1, CancellationToken.None))
            .Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Etappe_zu_Auftrags_und_Etappennummer()
    {
        var task = new WarehouseTaskDto(Guid.NewGuid(), Guid.NewGuid(), 15_000_123, 3, true, Customer, Department, false);
        Answer<FindWarehouseTask, WarehouseTaskDto?>(query => query.TaskNumber == 3 ? task : null);

        (await Gateway.FindTaskAsync(15_000_123, 3, CancellationToken.None))
            .Should().Be(new WarehouseTaskRef(task.TaskId, task.OrderId, 15_000_123, 3, true, Customer, Department, false));
        (await Gateway.FindTaskAsync(15_000_123, 4, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task Positionen_der_Etappe_und_der_Ruecknahme_geben_Fehler_weiter()
    {
        var taskId = Guid.NewGuid();
        var id = Guid.NewGuid();
        Answer<ListWarehouseIssuePositions, IReadOnlyList<WarehousePositionDto>>(query => [PositionDto(id, query.TaskId)]);
        var missing = new NotFoundError("Etappe", taskId);
        Fails<ListWarehouseReturnPositions, IReadOnlyList<WarehousePositionDto>>(missing);

        (await Gateway.ListIssuePositionsAsync(taskId, CancellationToken.None)).Value.Should().ContainSingle()
            .Which.Should().Match<WarehousePosition>(position => position.PositionId == id && position.TaskId == taskId);
        (await Gateway.ListReturnPositionsAsync(taskId, CancellationToken.None)).Errors.Should().Equal(missing);
    }

    [Fact]
    public async Task Nachmeldung_in_Abschnitten_zu_200_mit_Ergebnis_je_Bewegung()
    {
        var deliveries = Enumerable.Range(0, 450)
            .Select(index => new WarehouseDelivery(Guid.NewGuid(), Guid.NewGuid(), index % 2 == 0 ? 2m : -1m, index == 0 ? Guid.NewGuid() : null))
            .ToList();
        Answer<RecordWarehouseDeliveries, IReadOnlyList<WarehouseDeliveryResultDto>>(command =>
            [.. command.Deliveries.Select(row => new WarehouseDeliveryResultDto(row.MovementId, row.PositionId, row.QuantityDelta > 0m, row.QuantityDelta > 0m ? null : "order.warehouse.rule"))]);

        var results = (await Gateway.RecordDeliveriesAsync(deliveries, CancellationToken.None)).Value;

        var sent = Sent<RecordWarehouseDeliveries>();
        sent.Select(command => command.Deliveries.Count).Should().Equal(200, 200, 50);
        sent[0].Deliveries[0].Should().Be(new WarehouseDeliveryInput(deliveries[0].MovementId, deliveries[0].PositionId, 2m, deliveries[0].SubstituteItemId));
        results.Should().HaveCount(450);
        results[1].Should().Be(new WarehouseDeliveryResult(deliveries[1].MovementId, deliveries[1].PositionId, false, "order.warehouse.rule"));
    }

    [Fact]
    public async Task Ein_Konflikt_der_Nachmeldung_wird_zum_ConflictError_und_beendet_die_Meldung()
    {
        var deliveries = Enumerable.Range(0, 250).Select(_ => new WarehouseDelivery(Guid.NewGuid(), Guid.NewGuid(), 1m, null)).ToList();
        _sender.Send<Result<IReadOnlyList<WarehouseDeliveryResultDto>>>(Arg.Any<RecordWarehouseDeliveries>(), Arg.Any<CancellationToken>())
            .Returns<Task<Result<IReadOnlyList<WarehouseDeliveryResultDto>>>>(_ => throw new ConcurrencyConflictException("OrderPosition", Guid.NewGuid()));

        var result = await Gateway.RecordDeliveriesAsync(deliveries, CancellationToken.None);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>().Subject;
        error.Metadata["command"].Should().Be("RecordWarehouseDeliveries");
        error.Metadata["entityType"].Should().Be("OrderPosition");
        Sent<RecordWarehouseDeliveries>().Should().ContainSingle("im selben Scope wird nicht wiederholt");
    }

    [Fact]
    public async Task Ein_gescheiterter_Abschnitt_beendet_die_Meldung_mit_seinem_Fehler()
    {
        var deliveries = Enumerable.Range(0, 250).Select(_ => new WarehouseDelivery(Guid.NewGuid(), Guid.NewGuid(), 1m, null)).ToList();
        var refused = new BusinessRuleError("Gesperrt.");
        Fails<RecordWarehouseDeliveries, IReadOnlyList<WarehouseDeliveryResultDto>>(refused);

        var result = await Gateway.RecordDeliveriesAsync(deliveries, CancellationToken.None);

        result.Errors.Should().Equal(refused);
        Sent<RecordWarehouseDeliveries>().Should().ContainSingle();
    }
}
