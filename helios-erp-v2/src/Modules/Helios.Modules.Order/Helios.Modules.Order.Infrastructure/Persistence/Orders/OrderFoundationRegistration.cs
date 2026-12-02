using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Domain.Orders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Order.Infrastructure.Persistence.Orders;

/// <summary>
/// Registrierung des Fundaments des Moduls Auftrag (Paket 1): Repositories, Nummernvergabe, die
/// Ersatz-Umsetzungen der Ports (Vertrag 1.1, M-5) und die Nachführung des Referenzauftrags ohne
/// Wirkung. Aufgerufen aus <c>AddOrderInfrastructure</c> (eine Zeile bei der Zusammenführung).
/// </summary>
/// <remarks>
/// Ports und <see cref="IReferenceOrderSync"/> stehen mit <c>TryAddScoped</c>: Adapter des Hosts
/// ersetzen sie in <c>AddHeliosIntegration</c> mit <c>services.Replace(…)</c>, die Reihenfolge spielt
/// keine Rolle.
/// </remarks>
internal static class OrderFoundationRegistration
{
    public static IServiceCollection AddOrderFoundation(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IOrderEntryRepository, OrderEntryRepository>();
        services.AddScoped<IOrderTaskRepository, OrderTaskRepository>();
        services.AddScoped<IOrderPositionRepository, OrderPositionRepository>();
        services.AddScoped<IOrderTaskAddressRepository, OrderTaskAddressRepository>();
        services.AddScoped<IOrderTaskRequirementRepository, OrderTaskRequirementRepository>();
        services.AddScoped<IOrderTaskAssignmentRepository, OrderTaskAssignmentRepository>();
        services.AddScoped<IOrderCarrierRepository, OrderCarrierRepository>();
        services.AddScoped<IOrderClaimRepository, OrderClaimRepository>();
        services.AddScoped<IOrderTotalsRepository, OrderTotalsRepository>();
        services.AddScoped<IOrderNumberAllocator, OrderNumberAllocator>();

        services.TryAddScoped<IQuotationHandoverSource, UnavailableQuotationHandoverSource>();
        services.TryAddScoped<IDossierDirectory, UnavailableDossierDirectory>();
        services.TryAddScoped<IItemCatalog, UnavailableItemCatalog>();
        services.TryAddScoped<ICurrencyRates, UnavailableCurrencyRates>();
        services.TryAddScoped<IDepartmentDirectory, UnavailableDepartmentDirectory>();
        services.TryAddScoped<ICustomerDirectory, UnavailableCustomerDirectory>();
        services.TryAddScoped<IReferenceOrderSync, NoReferenceOrderSync>();
        services.TryAddScoped<IOrderRentGoods, UnavailableOrderRentGoods>();

        return services;
    }
}
