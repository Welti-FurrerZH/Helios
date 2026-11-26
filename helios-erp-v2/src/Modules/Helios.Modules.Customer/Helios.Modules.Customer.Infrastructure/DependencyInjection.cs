using Helios.Modules.Customer.Infrastructure.Persistence.Customers;
using Helios.Modules.Customer.Infrastructure.Persistence.Groups;
using Helios.Modules.Customer.Domain.Groups;
using Helios.Modules.Customer.Infrastructure.Persistence;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Customer.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registriert Datenbankkontext und Repositories des Moduls Kunden.</summary>
    /// <param name="connectionString">PostgreSQL-Verbindungszeichenfolge.</param>
    public static IServiceCollection AddCustomerInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddDbContext<CustomerDbContext>((provider, options) => options
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsAssembly(typeof(CustomerDbContext).Assembly.FullName)
                .MigrationsHistoryTable(CustomerDbContext.MigrationsHistoryTable, CustomerDbContext.SchemaName))
            .AddInterceptors(provider.GetRequiredService<AuditingInterceptor>()));

        services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<CustomerDbContext>());
        services.AddScoped<ICustomerGroupRepository, CustomerGroupRepository>();
        services.AddCustomerEntryPersistence();
        return services;
    }
}
