using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Modules.Invoice.Application.Series;
using Helios.Modules.Invoice.Infrastructure.Persistence;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Invoice.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registriert Datenbankkontext und Repositories des Moduls Rechnungen.</summary>
    /// <param name="connectionString">PostgreSQL-Verbindungszeichenfolge.</param>
    public static IServiceCollection AddInvoiceInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddDbContext<InvoiceDbContext>((provider, options) => options
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsAssembly(typeof(InvoiceDbContext).Assembly.FullName)
                .MigrationsHistoryTable(InvoiceDbContext.MigrationsHistoryTable, InvoiceDbContext.SchemaName))
            .AddInterceptors(provider.GetRequiredService<AuditingInterceptor>()));

        services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<InvoiceDbContext>());

        // Welle 7: Kern (R1), Einzelrechnung (R2), Druck und Mail mit Zahlteil (R4, R3), Serie (R5).
        services.AddInvoiceCore();
        services.AddInvoices();
        services.AddInvoicePrintAndMail();
        services.AddInvoiceSeries();
        return services;
    }
}
