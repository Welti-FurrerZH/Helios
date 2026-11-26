using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Disposition.Infrastructure.Persistence;

/// <summary>Datenbankkontext des Moduls Disposition (Schema <c>disposition</c>).</summary>
/// <remarks>
/// Die Entitäten werden über ihre Konfigurationsklassen in dieser Assembly gefunden; der
/// Zugriff erfolgt über <c>Set&lt;T&gt;()</c>.
/// </remarks>
public sealed class DispositionDbContext(DbContextOptions<DispositionDbContext> options, ITenantContext tenantContext)
    : HeliosDbContext(options, tenantContext)
{
    public const string SchemaName = "disposition";

    /// <summary>Tabelle, in der EF Core die angewendeten Migrationen dieses Moduls führt.</summary>
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    protected override string Schema => SchemaName;
}
