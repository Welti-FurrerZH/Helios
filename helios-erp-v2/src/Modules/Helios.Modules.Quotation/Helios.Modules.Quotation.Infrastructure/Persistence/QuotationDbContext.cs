using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Quotation.Infrastructure.Persistence;

/// <summary>Datenbankkontext des Moduls Offerten (Schema <c>quotation</c>).</summary>
/// <remarks>
/// Die Entitäten werden über ihre Konfigurationsklassen in dieser Assembly gefunden; der
/// Zugriff erfolgt über <c>Set&lt;T&gt;()</c>.
/// </remarks>
public sealed class QuotationDbContext(DbContextOptions<QuotationDbContext> options, ITenantContext tenantContext)
    : HeliosDbContext(options, tenantContext)
{
    public const string SchemaName = "quotation";

    /// <summary>Tabelle, in der EF Core die angewendeten Migrationen dieses Moduls führt.</summary>
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    protected override string Schema => SchemaName;
}
