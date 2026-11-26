using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Common.Ports;
using Helios.Modules.Tablet.Infrastructure.Persistence;
using Helios.Modules.Tablet.Infrastructure.Persistence.Repositories;
using Helios.Modules.Tablet.Infrastructure.Inbound;
using Helios.Modules.Tablet.Infrastructure.Outbound;
using Helios.Modules.Tablet.Infrastructure.Share;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Tablet.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registriert Datenbankkontext, Repositories, Ordner, Verbindung zur Ablage, Einstellungen und
    /// Ports mit Ersatz-Umsetzung des Moduls Tablet (Entwurf 8.1, Paket X1). Der Host ersetzt
    /// Einstellungen und Ports in <c>AddHeliosIntegration</c> (Block «Tablet»).
    /// </summary>
    /// <param name="services">Die Dienste.</param>
    /// <param name="connectionString">PostgreSQL-Verbindungszeichenfolge.</param>
    public static IServiceCollection AddTabletInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddDbContext<TabletDbContext>((provider, options) => options
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsAssembly(typeof(TabletDbContext).Assembly.FullName)
                .MigrationsHistoryTable(TabletDbContext.MigrationsHistoryTable, TabletDbContext.SchemaName))
            .AddInterceptors(provider.GetRequiredService<AuditingInterceptor>()));

        services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<TabletDbContext>());
        services.AddScoped<ITabletUnitOfWork>(provider => provider.GetRequiredService<TabletDbContext>());

        // Fundament (X1): Vorgaben der Einstellungen (aus, Probelauf) und Ports mit Ersatz-Umsetzung.
        services.TryAddSingleton(new TabletOptions());
        services.TryAddScoped<ITabletOrderSource, UnavailableTabletOrderSource>();
        services.TryAddScoped<ITabletOrderWriter, UnavailableTabletOrderWriter>();
        services.TryAddScoped<ITabletResourceSource, UnavailableTabletResourceSource>();
        services.TryAddScoped<ITabletItemSource, UnavailableTabletItemSource>();
        services.TryAddScoped<ITabletDocumentSink, UnavailableTabletDocumentSink>();

        // Persistenz (X1).
        services.AddScoped<ITabletRunRepository, TabletRunRepository>();
        services.AddScoped<ITabletOutboundFileRepository, TabletOutboundFileRepository>();
        services.AddScoped<ITabletTaskTransferRepository, TabletTaskTransferRepository>();
        services.AddScoped<ITabletEventRepository, TabletEventRepository>();
        services.AddScoped<ITabletInboundRepository, TabletInboundRepository>();
        services.AddScoped<ITabletAttachmentRepository, TabletAttachmentRepository>();
        services.AddScoped<IKnownEmployeeNumbers, KnownEmployeeNumberStore>();
        services.AddScoped<IExternalKeys, ExternalKeyStore>();
        services.AddScoped<ITabletStepLock, TabletStepLock>();

        // Ablage (X1, Reg. C-072): Verbindung mit dem Dienstkonto, Ordner mit geprüften Namen.
        services.TryAddSingleton<IShareConnector>(provider => new WindowsShareConnector(provider.GetRequiredService<TabletOptions>()));
        services.TryAddScoped<ITabletFolder, FileSystemTabletFolder>();

        // Ausgang (X3) und Eingang (X4) mit ihren Hintergrunddiensten.
        services.AddTabletOutbound();
        services.AddTabletInbound();

        return services;
    }
}
