using Helios.Modules.Project.Infrastructure.Persistence.Checklists;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Infrastructure.Persistence;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Application.DossierIntegration;
using Helios.Modules.Project.Application.DossierOrders;
using Helios.Modules.Project.Application.DossierSteps;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Domain.DossierSteps;
using Helios.Modules.Project.Infrastructure.Persistence.DossierIntegration;
using Helios.Modules.Project.Infrastructure.Persistence.DossierOrders;
using Helios.Modules.Project.Infrastructure.Persistence.Dossiers;
using Helios.Modules.Project.Infrastructure.Persistence.DossierSteps;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Project.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registriert Datenbankkontext und Repositories des Moduls Dossiers.</summary>
    /// <param name="connectionString">PostgreSQL-Verbindungszeichenfolge.</param>
    public static IServiceCollection AddProjectInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddDbContext<ProjectDbContext>((provider, options) => options
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsAssembly(typeof(ProjectDbContext).Assembly.FullName)
                .MigrationsHistoryTable(ProjectDbContext.MigrationsHistoryTable, ProjectDbContext.SchemaName))
            .AddInterceptors(provider.GetRequiredService<AuditingInterceptor>()));

        services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<ProjectDbContext>());
        services.AddScoped<IProjectChecklistRepository, ProjectChecklistRepository>();

        // Dossier (D1) und seine Schritte (D2).
        services.AddScoped<IDossierRepository, DossierRepository>();
        services.AddScoped<IDossierNumberAllocator, DossierNumberAllocator>();
        services.AddScoped<IDossierStepRepository, DossierStepRepository>();
        services.AddScoped<IDossierChecklistPointReader, DossierChecklistPointReader>();
        services.AddScoped<IDossierStepService, DossierStepService>();

        // Ports: Ersatz-Umsetzungen, bis der Host einen Adapter einträgt (Integration/Project/).
        services.TryAddScoped<IDossierCustomerReader, UnavailableDossierCustomerReader>();
        services.TryAddScoped<IDossierBranchReader, UnavailableDossierBranchReader>();
        services.TryAddScoped<IDossierUserReader, UnavailableDossierUserReader>();
        services.TryAddScoped<IDossierQuotationReader, UnavailableDossierQuotationReader>();
        services.TryAddScoped<IDossierQuotationWriter, UnavailableDossierQuotationWriter>();
        services.TryAddScoped<IDossierRelatedSearch, UnavailableDossierRelatedSearch>();
        services.TryAddScoped<IDossierOrderLinkLookup, UnavailableDossierOrderLinkLookup>();

        // Aufträge im Dossier (D3); die Schritte finden ihre Aufträge über das Repository von D3.
        services.AddScoped<IDossierOrderRepository, DossierOrderRepository>();
        services.AddScoped<IDossierOrderChecklistReader, DossierOrderChecklistReader>();
        services.Replace(ServiceDescriptor.Scoped<IDossierOrderLinkLookup, DossierOrderLinkLookup>());
        services.TryAddScoped<IDossierOrderGateway, UnavailableDossierOrderGateway>();

        // Abschluss und Angebote nach aussen (D4).
        services.AddScoped<IDossierIntegrationReader, DossierIntegrationReader>();
        services.TryAddScoped<IDossierClosingFacts, UnavailableDossierClosingFacts>();
        return services;
    }
}
