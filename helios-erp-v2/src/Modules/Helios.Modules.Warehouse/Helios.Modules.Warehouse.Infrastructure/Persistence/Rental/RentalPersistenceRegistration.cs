using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Rental;

/// <summary>
/// Registrierung des Mietkonto-Kerns (Paket MK; Gesamtplan 1.2, 3.2, 3.3): Repositories, Zähler der
/// Projektbuchungen, die Ersatz-Umsetzungen der fünf Ports und die Vorgaben der Einstellungen. Aufgerufen aus
/// <c>DependencyInjection.AddWarehouseInfrastructure</c> (Zeile im Bericht): <c>services.AddRentalPersistence();</c>
/// </summary>
public static class RentalPersistenceRegistration
{
    public static IServiceCollection AddRentalPersistence(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IRentAccountRepository, RentAccountRepository>();
        services.AddScoped<IRentAccountLineRepository, RentAccountLineRepository>();
        services.AddScoped<IRentHistoryRepository, RentHistoryRepository>();
        services.AddScoped<IRentTransferRepository, RentTransferRepository>();

        // Zähler «rent-export-key» über den Zähler des Lagerkerns (registriert auch von AddWarehouseStockPersistence).
        services.TryAddScoped<WarehouseCounterStore>();
        services.AddScoped<IRentExportKeyCounter, RentExportKeyCounter>();

        // Ersatz-Umsetzungen; die Adapter im Host ersetzen sie (Paket MV).
        services.TryAddScoped<IRentOrderDirectory, UnavailableRentOrderDirectory>();
        services.TryAddScoped<IRentItemPricing, UnavailableRentItemPricing>();
        services.TryAddScoped<IRentDossierDirectory, UnavailableRentDossierDirectory>();
        services.TryAddScoped<IRentInvoicedPeriods, UnavailableRentInvoicedPeriods>();
        services.TryAddScoped<IRentSerialNumbers, UnavailableRentSerialNumbers>();

        // Vorgaben (eine eigene Fassung); der Host ersetzt sie durch die Werte aus «Helios:Warehouse:Rental» (Entwurf 8.7).
        services.TryAddSingleton(RentalSettings.Default);

        return services;
    }
}
