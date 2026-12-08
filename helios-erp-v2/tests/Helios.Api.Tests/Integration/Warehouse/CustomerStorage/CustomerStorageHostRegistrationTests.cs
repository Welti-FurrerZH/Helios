using FluentAssertions;
using FluentResults;
using Helios.Api.Integration.Warehouse.CustomerStorage;
using Helios.Api.Tests.Integration.Business;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Order.Application.Integration.CustomerStorage;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common.Ports;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Api.Tests.Integration.Warehouse.CustomerStorage;

/// <summary>
/// Paket KV im ganzen Host (wie <c>Program.cs</c>, ohne Datenbank): Mit der Zeile, die der Bericht dem Koordinator
/// nennt, ersetzt der Host die Ersatz-Umsetzungen von P-W1 und P-W4, und der Container baut jede Abfrage, die die
/// Adapter senden.
/// </summary>
/// <remarks>
/// Die Zeile <c>services.AddWarehouseCustomerStorageIntegration();</c> trägt <see cref="WithReportedLine"/> selbst
/// ein, bis sie in <c>WarehouseIntegrationRegistration.cs</c> steht; danach ändert sie nichts mehr.
/// </remarks>
public sealed class CustomerStorageHostRegistrationTests
{
    private static ServiceCollection WithReportedLine()
    {
        var services = HostServices.Create();
        services.AddWarehouseCustomerStorageIntegration();
        return services;
    }

    [Fact]
    public void Der_Host_ersetzt_die_Ersatz_Umsetzungen_des_Kundenlagers()
    {
        using var provider = HostServices.Build(WithReportedLine());
        using var scope = provider.CreateScope();
        var resolve = scope.ServiceProvider;

        resolve.GetRequiredService<ICustomerStorageOrderDirectory>().GetType().Name.Should().Be("CustomerStorageOrderDirectoryAdapter");
        resolve.GetRequiredService<ICustomerStorageInvoiceLookup>().GetType().Name.Should().Be("CustomerStorageInvoiceLookupAdapter");
        resolve.GetServices<ICustomerStorageOrderDirectory>().Should().ContainSingle("Replace statt eines zweiten Eintrags");
    }

    [Fact]
    public void Der_Container_baut_jede_Abfrage_der_Adapter()
    {
        using var provider = HostServices.Build(WithReportedLine());
        using var scope = provider.CreateScope();
        var resolve = scope.ServiceProvider;

        resolve.GetRequiredService<IRequestHandler<SearchStorageRentOrders, Result<PagedResult<StorageRentOrderDto>>>>()
            .Should().BeOfType<SearchStorageRentOrdersHandler>();
        resolve.GetRequiredService<IRequestHandler<ListStorageRentOrders, Result<IReadOnlyList<StorageRentOrderDto>>>>()
            .Should().BeOfType<ListStorageRentOrdersHandler>();
        resolve.GetRequiredService<IRequestHandler<ListStorageRentPositions, Result<IReadOnlyList<StorageRentPositionDto>>>>()
            .Should().BeOfType<ListStorageRentPositionsHandler>();
        resolve.GetRequiredService<IRequestHandler<FindDossierIdsByInvoiceNumber, Result<IReadOnlyList<Guid>>>>()
            .Should().BeOfType<InvoiceSummaryHandlers>();
    }

    [Fact]
    public void Mehrfacher_Aufruf_aendert_nichts()
    {
        var services = WithReportedLine();
        var before = services.Count;

        services.AddWarehouseCustomerStorageIntegration();

        services.Count.Should().Be(before);
    }
}
