using Helios.Modules.Finance.Infrastructure.Persistence.LedgerAccounts;
using Helios.Modules.Finance.Domain.LedgerAccounts;
using Helios.Modules.Finance.Domain.Banks;
using Helios.Modules.Finance.Domain.Vat;
using Helios.Modules.Finance.Infrastructure.Persistence.Banks;
using Helios.Modules.Finance.Infrastructure.Persistence.Vat;
using Helios.Modules.Finance.Domain.Currencies;
using Helios.Modules.Finance.Infrastructure.Persistence;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Finance.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registriert Datenbankkontext und Repositories des Moduls Finanzen.</summary>
    /// <param name="connectionString">PostgreSQL-Verbindungszeichenfolge.</param>
    public static IServiceCollection AddFinanceInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddDbContext<FinanceDbContext>((provider, options) => options
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsAssembly(typeof(FinanceDbContext).Assembly.FullName)
                .MigrationsHistoryTable(FinanceDbContext.MigrationsHistoryTable, FinanceDbContext.SchemaName))
            .AddInterceptors(provider.GetRequiredService<AuditingInterceptor>()));

        services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<FinanceDbContext>());
        services.AddScoped<ICurrencyDefinitionRepository, CurrencyDefinitionRepository>();
        services.AddScoped<IVatCodeRepository, VatCodeRepository>();
        services.AddScoped<IBankRepository, BankRepository>();
        services.AddScoped<ILedgerAccountRepository, LedgerAccountRepository>();
        return services;
    }
}
