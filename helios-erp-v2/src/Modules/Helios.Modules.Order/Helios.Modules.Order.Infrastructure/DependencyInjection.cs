using Helios.Modules.Order.Application.Feedback.Positions;
using Helios.Modules.Order.Application.Feedback.Tasks;
using Helios.Modules.Order.Infrastructure.Persistence.CustomerStorage;
using Helios.Modules.Order.Infrastructure.Persistence.Feedback;
using Helios.Modules.Order.Infrastructure.Persistence.Invoicing;
using Helios.Modules.Order.Infrastructure.Persistence.Rental;
using Helios.Modules.Order.Infrastructure.Persistence.Tablet;
using Helios.Modules.Order.Infrastructure.Persistence.Warehouse;
using Helios.Modules.Order.Infrastructure.Persistence.Wms;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Order.Application.Assignments;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Application.Papers;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Infrastructure.Persistence.Orders;
using Helios.Modules.Order.Infrastructure.Persistence.PaperLists;
using Helios.Modules.Order.Application.PaperLists;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Order.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registriert Datenbankkontext und Repositories des Moduls Aufträge.</summary>
    /// <param name="connectionString">PostgreSQL-Verbindungszeichenfolge.</param>
    public static IServiceCollection AddOrderInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddDbContext<OrderDbContext>((provider, options) => options
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsAssembly(typeof(OrderDbContext).Assembly.FullName)
                .MigrationsHistoryTable(OrderDbContext.MigrationsHistoryTable, OrderDbContext.SchemaName))
            .AddInterceptors(provider.GetRequiredService<AuditingInterceptor>()));

        services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<OrderDbContext>());

        // Fundament (A1): Repositories, Nummernzähler, Ports mit Ersatz-Umsetzungen.
        services.AddOrderFoundation();

        // Kopf (A3): Zugriff und Sperren des Auftrags.
        services.AddScoped<IOrderAccessGuard, OrderAccessGuard>();

        // Etappe, Positionen, Neuberechnung (A4).
        services.AddOrderTasks();

        // Ressourcen, Belegung, Disponieren, Serie (A6).
        services.AddOrderAssignments();

        // Zusatzreiter (International, Schadenfall) und Papiere (A7).
        services.AddOrderExtras();

        // Rückmeldung (Welle 6): Fundament, Arbeitszeiten, Auftragsdetail.
        services.AddOrderFeedbackFoundation();
        services.AddOrderTaskReports();
        services.AddOrderPositionReports();

        // Angebote für die Rechnung (Welle 7, R7).
        services.AddOrderInvoicing();
        services.AddOrderTablet();

        // Angebote an das Mietkonto (Lager-Welle W1, MV).
        services.AddOrderRental();
        // Lager-Welle W2 (LZ): Zulieferungen an Lager und Kundenlager.
        services.AddOrderWarehouse();
        services.AddOrderCustomerStorage();
        services.AddOrderPaperListReader();
        services.AddOrderPaperLists();
        // WMS-Welle W5 (WA): Anfragen des WMS an Auftrag und Etappe.
        services.AddOrderWms();
        return services;
    }
}
