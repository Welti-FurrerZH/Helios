using Helios.Modules.Disposition.Application.AgencyOrders;
using Helios.Modules.Disposition.Application.Board;
using Helios.Modules.Disposition.Application.Common;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Disposition.Application.Printing;
using Helios.Modules.Disposition.Domain.AgencyOrders;
using Helios.Modules.Disposition.Infrastructure.Persistence;
using Helios.Modules.Disposition.Infrastructure.Persistence.AgencyOrders;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Disposition.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registriert Datenbankkontext und Repositories des Moduls Disposition.</summary>
    /// <param name="connectionString">PostgreSQL-Verbindungszeichenfolge.</param>
    public static IServiceCollection AddDispositionInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddDbContext<DispositionDbContext>((provider, options) => options
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsAssembly(typeof(DispositionDbContext).Assembly.FullName)
                .MigrationsHistoryTable(DispositionDbContext.MigrationsHistoryTable, DispositionDbContext.SchemaName))
            .AddInterceptors(provider.GetRequiredService<AuditingInterceptor>()));

        services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<DispositionDbContext>());

        // Fundament (D1): Einstellungen und Ports mit Ersatz-Umsetzung; der Host ersetzt sie durch Adapter.
        services.TryAddSingleton(new DispositionOptions());
        services.TryAddScoped<IDispositionOrderGateway, UnavailableDispositionOrderGateway>();
        services.TryAddScoped<IDispositionAgencyAssignments, UnavailableDispositionAgencyAssignments>();
        services.TryAddScoped<IDispositionResourceDirectory, UnavailableDispositionResourceDirectory>();
        services.TryAddScoped<IDispositionItemFunctions, UnavailableDispositionItemFunctions>();
        services.TryAddScoped<IDispositionNames, UnavailableDispositionNames>();
        services.TryAddScoped<ISmsDispatch, UnavailableSmsDispatch>();
        services.TryAddScoped<IMobilePaperTransfer, UnavailableMobilePaperTransfer>();
        services.TryAddScoped<IMobileTransferLog, UnavailableMobileTransferLog>();

        // Tafel (D2).
        services.TryAddScoped<IBoardTaskLookup, UnavailableBoardTaskLookup>();

        // Listen und Druck (D6).
        services.AddDispositionPrinting();

        // Agentur Bestellung (D5).
        services.AddScoped<IAgencyOrderRepository, AgencyOrderRepository>();
        services.AddDispositionAgencyOrders();
        return services;
    }
}
