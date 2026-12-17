#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Tests.Persistence;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking.Internal;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Persistence;

/// <summary>
/// WR-P16: Ändern sich nur die Zeilen der Rechte, schreibt EF Core den Kopf <c>wms_portal_access</c> trotzdem mit, prüft
/// seine Versionsmarke und wechselt sie. Ohne Datenbank: geprüft bis zur Liste der Einträge, die EF Core schreiben würde,
/// und mit einer Attrappe der Datenbank, die wie PostgreSQL die Versionsmarke jedes geschriebenen Kopfs vergleicht.
/// </summary>
public sealed class PortalAccessConcurrencyTests
{
    private const uint LoadedVersion = 41;

    private static readonly DateTimeOffset Now = new(2026, 12, 16, 15, 0, 0, TimeSpan.Zero);
    private static readonly Guid Tenant = WarehouseStockModelTests.Tenant;
    private static readonly Guid ClientId = Guid.Parse("0193e2a0-0000-7000-8000-0000000000a7");
    private static readonly PortalRoleId Reader = PortalRoleId.From(Guid.Parse("0193e2a0-0000-7000-8000-0000000000d1"));

    [Fact]
    public void Ausschalten_einer_Zeile_schreibt_den_Kopf_mit_Versionspruefung()
    {
        using var context = Context();
        var profile = Loaded(context, PortalFunctions.OrdersRead, PortalFunctions.OrdersEdit);
        var row = profile.Permissions.Single(permission => permission.Function == PortalFunctions.OrdersEdit);

        profile.Set(Reader, PortalFunctions.OrdersEdit, false).IsSuccess.Should().BeTrue();
        context.ChangeTracker.DetectChanges();

        var head = context.Entry(profile);
        head.State.Should().Be(EntityState.Modified, "ohne den Zähler bliebe der Kopf unverändert und seine Versionsmarke ungeprüft");
        head.Property(entity => entity.Revision).IsModified.Should().BeTrue();
        var version = head.Property(entity => entity.Version);
        version.Metadata.IsConcurrencyToken.Should().BeTrue();
        version.OriginalValue.Should().Be(LoadedVersion, "diese Marke steht in der Bedingung der Speicherung");

        var toSave = EntriesToSave(context);
        toSave[profile].Should().Be(EntityState.Modified);
        toSave[row].Should().Be(EntityState.Modified);
        toSave.Should().HaveCount(2);
        profile.ModifiedAt.Should().Be(Now, "der Kopf wird als geändert gestempelt");
    }

    [Fact]
    public void Neue_Zeile_schreibt_den_Kopf_mit()
    {
        using var context = Context();
        var profile = Loaded(context, PortalFunctions.OrdersRead);

        profile.Set(Reader, PortalFunctions.OrdersDelete, true).IsSuccess.Should().BeTrue();

        var added = profile.Permissions.Single(permission => permission.Function == PortalFunctions.OrdersDelete);
        var toSave = EntriesToSave(context);
        toSave[profile].Should().Be(EntityState.Modified);
        toSave[added].Should().Be(EntityState.Added);
        added.TenantId.Should().Be(Tenant);
    }

    [Fact]
    public void Ohne_wirksame_Aenderung_wird_nichts_geschrieben()
    {
        using var context = Context();
        var profile = Loaded(context, PortalFunctions.OrdersRead);

        profile.Set(Reader, PortalFunctions.OrdersRead, true).IsSuccess.Should().BeTrue();
        profile.Set(Reader, PortalFunctions.OrdersDelete, false).IsSuccess.Should().BeTrue();

        EntriesToSave(context).Should().BeEmpty();
        context.Entry(profile).State.Should().Be(EntityState.Unchanged);
    }

    [Fact]
    public async Task Zwei_gleichzeitige_Speicherungen_derselben_Rechte_ergeben_einen_Konflikt_statt_einer_verlorenen_Aenderung()
    {
        // Admin A und Admin B laden beide die Rechte mit Version 41 (Beispiel des Nachprüfers).
        var database = new VersionCheckingDatabase();
        database.Versions[ClientId] = LoadedVersion;
        await using var first = Context(database);
        await using var second = Context(database);
        var profileA = Loaded(first, PortalFunctions.OrdersEdit);
        var profileB = Loaded(second, PortalFunctions.OrdersEdit);

        profileA.Set(Reader, PortalFunctions.OrdersEdit, false).IsSuccess.Should().BeTrue();
        await first.SaveChangesAsync();

        profileA.Version.Should().BeGreaterThan(LoadedVersion, "die neue Versionsmarke geht an die Maske zurück");
        database.Versions[ClientId].Should().Be(profileA.Version);

        profileB.Set(Reader, PortalFunctions.OrdersRead, true).IsSuccess.Should().BeTrue();
        var save = () => second.SaveChangesAsync();

        await save.Should().ThrowAsync<ConcurrencyConflictException>("B speichert mit der veralteten Version 41 (409)");
        second.ChangeTracker.Entries().Should().BeEmpty("der Kontext verwirft die veralteten Änderungen");
        database.Versions[ClientId].Should().Be(profileA.Version, "die Änderung von A bleibt");
    }

    // ---- Hilfen ----------------------------------------------------------------------------------

    /// <summary>Rechte, wie sie aus der Datenbank kämen: Kopf und Zeilen unverändert, Versionsmarke 41.</summary>
    private static PortalAccessProfile Loaded(WarehouseDbContext context, params string[] enabled)
    {
        var profile = PortalAccessProfile.Create(ClientId);
        foreach (var function in enabled)
        {
            profile.Set(Reader, function, true).IsSuccess.Should().BeTrue();
        }

        profile.SetTenant(Tenant);
        foreach (var permission in profile.Permissions)
        {
            permission.SetTenant(Tenant);
        }

        context.Attach(profile);
        context.Entry(profile).Property(entity => entity.Version).CurrentValue = LoadedVersion;
        context.ChangeTracker.AcceptAllChanges();
        context.Entry(profile).State.Should().Be(EntityState.Unchanged);
        return profile;
    }

    private static WarehouseDbContext Context(VersionCheckingDatabase? database = null)
    {
        var builder = new DbContextOptionsBuilder<WarehouseDbContext>()
            .UseNpgsql("Host=localhost;Database=helios_model_only");
        builder = database is null
            ? builder.AddInterceptors(Interceptor())
            : builder.AddInterceptors(Interceptor(), database);
        return new WarehouseDbContext(builder.Options, TenantContext());
    }

    /// <summary>Was EF Core nach dem Stempeln schreiben würde; die Verbindung wird nicht geöffnet.</summary>
    private static Dictionary<object, EntityState> EntriesToSave(WarehouseDbContext context)
    {
        context.ChangeTracker.DetectChanges();
        Interceptor().SavingChanges(new DbContextEventData(null!, (_, _) => string.Empty, context), default);

#pragma warning disable EF1001 // Internes API von EF Core: nur hier, um ohne Datenbank zu sehen, was geschrieben würde.
        var toSave = context.GetService<IStateManager>().GetEntriesToSave(cascadeChanges: true);
        return toSave.ToDictionary(entry => entry.ToEntityEntry().Entity, entry => entry.EntityState);
#pragma warning restore EF1001
    }

    private static AuditingInterceptor Interceptor()
    {
        var user = Substitute.For<ICurrentUser>();
        user.UserName.Returns("tester");
        var clock = Substitute.For<IDateTimeProvider>();
        clock.UtcNow.Returns(Now);
        return new AuditingInterceptor(user, clock, TenantContext());
    }

    private static ITenantContext TenantContext()
    {
        var tenant = Substitute.For<ITenantContext>();
        tenant.HasTenant.Returns(true);
        tenant.CurrentTenant.Returns(new TenantId(Tenant));
        return tenant;
    }

    /// <summary>
    /// Attrappe der Datenbank: Wie PostgreSQL mit <c>WHERE xmin = @alt</c> schreibt sie einen geänderten Kopf nur, wenn seine
    /// ursprüngliche Versionsmarke der gespeicherten entspricht, und vergibt dann eine neue; sonst meldet sie wie EF Core
    /// einen Versionskonflikt. Zeilen ohne Versionsmarke schreibt sie ungeprüft (wie <c>wms_portal_permissions</c>).
    /// </summary>
    private sealed class VersionCheckingDatabase : SaveChangesInterceptor
    {
        public Dictionary<Guid, uint> Versions { get; } = [];

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(eventData);
            var context = eventData.Context!;
            var heads = context.ChangeTracker.Entries<PortalAccessProfile>().Where(entry => entry.State == EntityState.Modified).ToList();
            if (heads.Exists(head => Versions[head.Entity.WmsClientId] != head.Property(entity => entity.Version).OriginalValue))
            {
                throw new DbUpdateConcurrencyException("Die Versionsmarke des Kopfs ist veraltet (Attrappe).");
            }

            foreach (var head in heads)
            {
                var next = Versions[head.Entity.WmsClientId] + 1;
                Versions[head.Entity.WmsClientId] = next;
                head.Property(entity => entity.Version).CurrentValue = next;
            }

            var written = context.ChangeTracker.Entries().Count(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);
            context.ChangeTracker.AcceptAllChanges();
            return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(written));
        }
    }
}
#endif
