using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence;

/// <summary>Datenbankkontext des Moduls Lager (Schema <c>warehouse</c>).</summary>
/// <remarks>
/// Die Entitäten werden über ihre Konfigurationsklassen in dieser Assembly gefunden; der
/// Zugriff erfolgt über <c>Set&lt;T&gt;()</c>.
/// </remarks>
public sealed class WarehouseDbContext(DbContextOptions<WarehouseDbContext> options, ITenantContext tenantContext)
    : HeliosDbContext(options, tenantContext)
{
    public const string SchemaName = "warehouse";

    /// <summary>Tabelle, in der EF Core die angewendeten Migrationen dieses Moduls führt.</summary>
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    protected override string Schema => SchemaName;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Teilwortsuche der Güter nach Eigentümer und Bezeichnung (Kundenlager 5.1 b, R-KL-20, R-KL-34):
        // Trigramm-Indizes in CustomerGoodConfiguration.
        modelBuilder.HasPostgresExtension("pg_trgm");
    }
}
