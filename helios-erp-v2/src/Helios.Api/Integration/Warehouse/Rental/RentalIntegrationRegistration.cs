using Helios.Api.Integration.Order.Orders;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Api.Integration.Warehouse.Rental;

/// <summary>
/// Adapter des Mietkontos im Host (Entwurf Mietkonto 6.3; Gesamtplan 3.2, Paket MV). Der Koordinator ruft
/// <see cref="AddWarehouseRentalIntegration"/> aus <c>WarehouseIntegrationRegistration.cs</c> auf.
/// </summary>
/// <remarks>
/// Eingetragen werden die Einstellungen (8.7), die vier Ports des Mietkontos zu Auftrag, Artikel, Dossier und
/// Rechnung, die Host-Schnittstelle <see cref="IDossierRentLink"/> für den Abschluss des Dossiers (P-5) und
/// der Port <see cref="IOrderRentGoods"/> des Auftrags (VM-5). Der Adapter <c>IInvoiceRentSource</c> steht in
/// <c>InvoiceIntegrationRegistration.cs</c> (Gesamtplan 3.6). <c>IRentSerialNumbers</c> bleibt ohne Adapter
/// (WMS, später).
/// </remarks>
public static class RentalIntegrationRegistration
{
    public static IServiceCollection AddWarehouseRentalIntegration(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.Replace(ServiceDescriptor.Singleton(RentalConfiguration.Read(configuration)));

        services.Replace(ServiceDescriptor.Scoped<IRentOrderDirectory, RentOrderDirectoryAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IRentItemPricing, RentItemPricingAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IRentDossierDirectory, RentDossierDirectoryAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IRentInvoicedPeriods, RentInvoicedPeriodsAdapter>());

        services.Replace(ServiceDescriptor.Scoped<IDossierRentLink, DossierRentLinkAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IOrderRentGoods, OrderRentGoodsAdapter>());

        return services;
    }
}
