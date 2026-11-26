using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence;

/// <summary>Datenbankkontext des Moduls Systemverwaltung (Schema <c>system_admin</c>).</summary>
public sealed class SystemAdminDbContext(DbContextOptions<SystemAdminDbContext> options, ITenantContext tenantContext)
    : HeliosDbContext(options, tenantContext)
{
    public const string SchemaName = "system_admin";

    /// <summary>Tabelle, in der EF Core die angewendeten Migrationen dieses Moduls führt.</summary>
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    protected override string Schema => SchemaName;

    public DbSet<Company> Companies => Set<Company>();

    public DbSet<User> Users => Set<User>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<Membership> Memberships => Set<Membership>();

    public DbSet<Session> Sessions => Set<Session>();
}
