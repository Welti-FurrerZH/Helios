using Helios.Modules.Document.Infrastructure.Persistence.Templates;
using Helios.Modules.Document.Infrastructure.Persistence.PrintLayouts;
using Helios.Modules.Document.Infrastructure.Persistence.TextDocuments;
using Helios.Modules.Document.Infrastructure.Persistence.TextBlocks;
using Helios.Modules.Document.Infrastructure.Persistence;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Document.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registriert Datenbankkontext und Repositories des Moduls Dokumente.</summary>
    /// <param name="connectionString">PostgreSQL-Verbindungszeichenfolge.</param>
    public static IServiceCollection AddDocumentInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddDbContext<DocumentDbContext>((provider, options) => options
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsAssembly(typeof(DocumentDbContext).Assembly.FullName)
                .MigrationsHistoryTable(DocumentDbContext.MigrationsHistoryTable, DocumentDbContext.SchemaName))
            .AddInterceptors(provider.GetRequiredService<AuditingInterceptor>()));

        services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<DocumentDbContext>());
        services.AddTextBlockPersistence();
        services.AddTextDocumentPersistence();
        services.AddTemplatePersistence();
        services.AddPrintLayoutPersistence();
        return services;
    }
}
