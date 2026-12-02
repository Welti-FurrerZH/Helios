using FluentAssertions;
using FluentResults;
using Helios.Api.Integration;
using Helios.Api.Integration.Warehouse.Rental;
using Helios.Api.Tests.Integration.Business;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Rental;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Application.Integration.Rental;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Infrastructure.Persistence.Rental;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Api.Tests.Integration.Warehouse.Rental;

/// <summary>
/// Paket MV im ganzen Host (wie <c>Program.cs</c>, ohne Datenbank): Mit den Zeilen, die der Bericht dem
/// Koordinator nennt, baut der Container jedes Angebot von VM-1 bis VM-6 und jeden Adapter des Pakets.
/// </summary>
/// <remarks>
/// Die Zeilen trägt <see cref="WithReportedLines"/> selbst ein, bis sie in den gemeinsamen Dateien stehen;
/// danach ändern sie nichts mehr.
/// </remarks>
public sealed class RentalHostRegistrationTests
{
    private static ServiceCollection WithReportedLines()
    {
        var services = HostServices.Create();

        // Order DependencyInjection.cs, OrderFoundationRegistration.cs
        if (!services.Any(descriptor => descriptor.ServiceType == typeof(IOrderRentalStore)))
        {
            services.AddOrderRental();
        }

        services.TryAddScoped<IOrderRentGoods, UnavailableOrderRentGoods>();

        // WarehouseIntegrationRegistration.cs, InvoiceIntegrationRegistration.cs
        var configuration = (IConfiguration)services.Single(descriptor => descriptor.ServiceType == typeof(IConfiguration)).ImplementationInstance!;
        services.AddWarehouseRentalIntegration(configuration);
        var adapter = typeof(IntegrationRegistration).Assembly.GetType("Helios.Api.Integration.Invoice.Rental.InvoiceRentSourceAdapter", throwOnError: true)!;
        services.Replace(ServiceDescriptor.Scoped(typeof(IInvoiceRentSource), adapter));
        return services;
    }

    [Fact]
    public void Der_Container_baut_jedes_Angebot_des_Pakets()
    {
        using var provider = HostServices.Build(WithReportedLines());
        using var scope = provider.CreateScope();
        var resolve = scope.ServiceProvider;

        resolve.GetRequiredService<IRequestHandler<ListRentalTaskReferences, Result<IReadOnlyList<RentalTaskReferenceDto>>>>()
            .Should().BeOfType<ListRentalTaskReferencesHandler>();
        resolve.GetRequiredService<IRequestHandler<ListRentalPositions, Result<IReadOnlyList<RentalPositionDto>>>>()
            .Should().BeOfType<ListRentalPositionsHandler>();
        resolve.GetRequiredService<IRequestHandler<AddRentalSalePosition, Result<RentalSalePositionDto>>>()
            .Should().BeOfType<AddRentalSalePositionHandler>();
        resolve.GetRequiredService<IRequestHandler<TransferRentalOrder, Result<RentalOrderTransferDto>>>()
            .Should().BeOfType<TransferRentalOrderHandler>();
        resolve.GetRequiredService<IRequestHandler<UpdateOrder, Result>>().Should().BeOfType<UpdateOrderHandler>();
        resolve.GetRequiredService<IRequestHandler<ListRentLineBillings, Result<IReadOnlyList<RentLineBillingDto>>>>()
            .Should().BeOfType<ListRentLineBillingsHandler>();
        resolve.GetRequiredService<IRequestHandler<ListRentSaleItems, Result<IReadOnlyList<RentSaleItemDto>>>>()
            .Should().BeOfType<ListRentSaleItemsHandler>();
    }

    [Fact]
    public void Der_Host_ersetzt_die_Ersatz_Umsetzungen_des_Mietkontos_und_des_Auftrags()
    {
        using var provider = HostServices.Build(WithReportedLines());
        using var scope = provider.CreateScope();
        var resolve = scope.ServiceProvider;

        resolve.GetRequiredService<IRentOrderDirectory>().GetType().Name.Should().Be("RentOrderDirectoryAdapter");
        resolve.GetRequiredService<IRentItemPricing>().GetType().Name.Should().Be("RentItemPricingAdapter");
        resolve.GetRequiredService<IRentDossierDirectory>().GetType().Name.Should().Be("RentDossierDirectoryAdapter");
        resolve.GetRequiredService<IRentInvoicedPeriods>().GetType().Name.Should().Be("RentInvoicedPeriodsAdapter");
        resolve.GetRequiredService<IOrderRentGoods>().GetType().Name.Should().Be("OrderRentGoodsAdapter");
        resolve.GetRequiredService<IInvoiceRentSource>().GetType().Name.Should().Be("InvoiceRentSourceAdapter");
        resolve.GetRequiredService<IDossierClosingFacts>().GetType().Name.Should().Be("DossierClosingFactsAdapter");
        resolve.GetRequiredService<RentalSettings>().SaleFallbackPriceListLegacyId.Should().Be(83);
    }
}
