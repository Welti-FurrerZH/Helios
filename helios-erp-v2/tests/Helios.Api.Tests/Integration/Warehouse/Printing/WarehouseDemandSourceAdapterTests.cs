using FluentAssertions;
using FluentResults;
using Helios.Api.Integration.Warehouse;
using Helios.Modules.Order.Application.Integration.Warehouse;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Shared.Application.Errors;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Warehouse.Printing;

/// <summary>
/// Adapter P-L5 <c>WarehouseDemandSourceAdapter</c> (Paket LD): <c>ListWarehouseDemand</c> des Auftrags
/// über den Port. Bis der Koordinator die Zeile in <c>WarehouseIntegrationRegistration.cs</c> einträgt,
/// setzt der Test den Adapter selbst ein (<c>Replace</c> über den Namen, der Adapter ist <c>internal</c>);
/// danach ändert das nichts.
/// </summary>
public sealed class WarehouseDemandSourceAdapterTests : IDisposable
{
    private const string AdapterName = "Helios.Api.Integration.Warehouse.Printing.WarehouseDemandSourceAdapter";
    private static readonly Guid Department = Guid.Parse("0a5e0000-0000-4000-8000-0000000000d5");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public WarehouseDemandSourceAdapterTests()
    {
        var services = IntegrationTestServices.WithSender(_sender);
        services.TryAddScoped<IWarehouseDemandSource, UnavailableWarehouseDemandSource>();
        services.AddHeliosWarehouseIntegration(IntegrationTestServices.Configuration());
        var registered = services.LastOrDefault(descriptor => descriptor.ServiceType == typeof(IWarehouseDemandSource));
        if (registered?.ImplementationType == typeof(UnavailableWarehouseDemandSource))
        {
            var adapter = typeof(WarehouseIntegrationRegistration).Assembly.GetType(AdapterName, throwOnError: true)!;
            services.Replace(ServiceDescriptor.Scoped(typeof(IWarehouseDemandSource), adapter));
        }

        _provider = IntegrationTestServices.Build(services);
        _scope = _provider.CreateScope();
    }

    private IWarehouseDemandSource Port => _scope.ServiceProvider.GetRequiredService<IWarehouseDemandSource>();

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    [Fact]
    public async Task Der_Adapter_reicht_Zeitraum_Bereich_und_Gruppenart_weiter_und_bildet_die_Zeilen_ab()
    {
        var row = new WarehouseDemandRowDto(Guid.NewGuid(), 30000001, Guid.NewGuid(), 2, new DateOnly(2026, 12, 3), Guid.NewGuid(), Guid.NewGuid(), 4.5m);
        _sender.Send<Result<IReadOnlyList<WarehouseDemandRowDto>>>(Arg.Any<ListWarehouseDemand>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<WarehouseDemandRowDto>>([row])));

        var result = await Port.ListDemandAsync(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), Department, 3, CancellationToken.None);

        Port.IsAvailable.Should().BeTrue();
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Equal(new WarehouseDemandRow(row.OrderId, row.OrderNumber, row.TaskId, row.TaskNumber, row.DateFrom, row.CustomerId, row.ItemId, row.Quantity));
        await _sender.Received(1).Send<Result<IReadOnlyList<WarehouseDemandRowDto>>>(
            new ListWarehouseDemand(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), Department, 3),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Fehler_des_Angebots_gehen_unveraendert_an_die_Liste()
    {
        var error = new BusinessRuleError("Die Liste ergäbe mehr als 5000 Zeilen. Bitte den Zeitraum einschränken.");
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, OrderWarehouseRules.DemandTooManyRows);
        _sender.Send<Result<IReadOnlyList<WarehouseDemandRowDto>>>(Arg.Any<ListWarehouseDemand>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<WarehouseDemandRowDto>>(error)));

        var result = await Port.ListDemandAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), Department, 1, CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }
}
