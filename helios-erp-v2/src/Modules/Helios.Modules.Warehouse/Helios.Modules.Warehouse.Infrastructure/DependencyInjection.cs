using Helios.Modules.Warehouse.Application.Inventory;
using Helios.Modules.Warehouse.Application.Rental.Accounts;
using Helios.Modules.Warehouse.Application.Rental.Ledger;
using Helios.Modules.Warehouse.Infrastructure.Bookings;
using Helios.Modules.Warehouse.Infrastructure.CustomerStorage.Goods;
using Helios.Modules.Warehouse.Infrastructure.CustomerStorage.Storage;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.CustomerStorage;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Rental;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Tracking;
using Helios.Modules.Warehouse.Infrastructure.Rental.Accounts;
using Helios.Modules.Warehouse.Infrastructure.Rental.Integration;
using Helios.Modules.Warehouse.Infrastructure.Rental.Jobs;
using Helios.Modules.Warehouse.Infrastructure.Rental.Ledger;
using Helios.Modules.Warehouse.Infrastructure.Rental.Transfers;
using Helios.Modules.Warehouse.Infrastructure.Wms.Bookings;
using Helios.Modules.Warehouse.Infrastructure.Wms.Clients;
using Helios.Modules.Warehouse.Infrastructure.Wms.DeskBookings;
using Helios.Modules.Warehouse.Infrastructure.Wms.Orders;
using Helios.Modules.Warehouse.Infrastructure.Wms.Serials;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Warehouse.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registriert Datenbankkontext und Repositories des Moduls Lager.</summary>
    /// <param name="connectionString">PostgreSQL-Verbindungszeichenfolge.</param>
    public static IServiceCollection AddWarehouseInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddDbContext<WarehouseDbContext>((provider, options) => options
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsAssembly(typeof(WarehouseDbContext).Assembly.FullName)
                .MigrationsHistoryTable(WarehouseDbContext.MigrationsHistoryTable, WarehouseDbContext.SchemaName))
            .AddInterceptors(provider.GetRequiredService<AuditingInterceptor>()));

        services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<WarehouseDbContext>());

        // Lagerkern (W1, LK): Bestand, Zähler.
        services.AddWarehouseStockPersistence();

        // Lager-Welle W3, LB: Buchungsweg (IStockBookingService) und Abgleich mit dem Auftrag (WarehouseSyncWorker).
        services.AddWarehouseBookings();
        services.AddScoped<IInventoryCountWriter, InventoryCountWriter>();

        // Mietkonto (W1, MK, MA, MU): Datenzugriff, Angebote, Nachtläufe, Projektbuchungen.
        services.AddRentalPersistence();
        services.AddRentalOffers();
        services.AddRentalJobs();
        services.AddScoped<IRentLedgerReadStore, RentLedgerReadStore>();

        // Lager-Welle W2: Kundenlager-Kern (KK), Maske Mietkonto (MM), Transfer Mietartikel (MT).
        services.AddCustomerStorageFoundation();
        services.AddScoped<IRentAccountReadStore, RentAccountReadStore>();
        services.AddRentalTransfers();

        // Lager-Welle W3: Kundenlager-Server (KS) mit Lesespeicher und Kontoeröffnung, Güter und Korrektur (KG).
        services.AddCustomerStorageScreenReads();
        services.AddCustomerGoodsReads();

        // WMS-Welle W5 (Bereich Wms): Kern (WK), Stammdaten (WS), Seriennummern (WL; ersetzt IRentSerialNumbers aus
        // AddRentalPersistence), Tracking-Grundlage (TRK; WB und WA brauchen Journal und Leser), Buchungen (WB),
        // Lageraufträge (WA), zuletzt die Handbuchung (WH; ihre zwei Schritte vor BookStock und der Inventur).
        services.AddWmsFoundation();
        services.AddWmsMasterData();
        services.AddWmsSerials();
        services.AddWmsTrackingFoundation();
        services.AddWmsBookings();
        services.AddWmsOrders();
        services.AddWmsDeskBookings();
        return services;
    }
}
