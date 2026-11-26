using Helios.Modules.Address.Infrastructure.Persistence.Addresses;
using Helios.Modules.Address.Infrastructure.Persistence.Countries;
using Helios.Modules.Address.Infrastructure.Persistence.FilterTerms;
using Helios.Modules.Address.Infrastructure.Persistence.Salutations;
using Helios.Modules.Address.Infrastructure.Persistence;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Address.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registriert Datenbankkontext und Repositories des Moduls Adressen.</summary>
    /// <param name="connectionString">PostgreSQL-Verbindungszeichenfolge.</param>
    public static IServiceCollection AddAddressInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddDbContext<AddressDbContext>((provider, options) => options
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsAssembly(typeof(AddressDbContext).Assembly.FullName)
                .MigrationsHistoryTable(AddressDbContext.MigrationsHistoryTable, AddressDbContext.SchemaName))
            .AddInterceptors(provider.GetRequiredService<AuditingInterceptor>()));

        services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<AddressDbContext>());
        services.AddSalutationPersistence();
        services.AddCountryPersistence();
        services.AddFilterTermPersistence();
        services.AddAddressEntryPersistence();
        return services;
    }
}
