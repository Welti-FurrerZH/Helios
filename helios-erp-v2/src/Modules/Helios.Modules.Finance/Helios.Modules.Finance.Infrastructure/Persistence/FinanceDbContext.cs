using Helios.Modules.Finance.Domain.Currencies;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Finance.Infrastructure.Persistence;

/// <summary>Datenbankkontext des Moduls Finanzen (Schema <c>finance</c>).</summary>
public sealed class FinanceDbContext(DbContextOptions<FinanceDbContext> options, ITenantContext tenantContext)
    : HeliosDbContext(options, tenantContext)
{
    public const string SchemaName = "finance";

    /// <summary>Tabelle, in der EF Core die angewendeten Migrationen dieses Moduls führt.</summary>
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    protected override string Schema => SchemaName;

    public DbSet<CurrencyDefinition> Currencies => Set<CurrencyDefinition>();
}
