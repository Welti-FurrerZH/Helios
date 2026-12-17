#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Portal;
using Helios.Modules.Warehouse.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Persistence;

/// <summary>
/// Modell der zehn Tabellen des Kundenportals ohne Datenbank (Entwurf «Kundenportal» 3.2, 3.7): Schema, Namen, Indizes
/// mit Filtern, Prüfregeln, Spaltenarten. Eine Verbindung wird nie geöffnet.
/// </summary>
public sealed class PortalModelTests
{
    private const int PostgresNameMaxLength = 63;

    private static readonly (Type Type, string Table)[] Tables =
    [
        (typeof(PortalRole), "wms_portal_roles"),
        (typeof(PortalAccessProfile), "wms_portal_access"),
        (typeof(PortalPermission), "wms_portal_permissions"),
        (typeof(PortalAccount), "wms_portal_accounts"),
        (typeof(PortalCredentialToken), "wms_portal_tokens"),
        (typeof(PortalSession), "wms_portal_sessions"),
        (typeof(PortalEvent), "wms_portal_events"),
        (typeof(PortalAddress), "wms_portal_addresses"),
        (typeof(PortalClientSettings), "wms_portal_client_settings"),
        (typeof(PortalNotification), "wms_portal_notifications"),
    ];

    private static IModel DesignModel(WarehouseDbContext context) => context.GetService<IDesignTimeModel>().Model;

    private static IEntityType Entity<T>(IModel model) =>
        model.FindEntityType(typeof(T)) ?? throw new InvalidOperationException(typeof(T).Name + " fehlt im Modell.");

    private static IIndex Index(IEntityType entity, string name) =>
        entity.GetIndexes().Single(index => index.GetDatabaseName() == name);

    private static string Column<T>(IModel model, string property)
    {
        var entity = Entity<T>(model);
        var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
        return entity.FindProperty(property)!.GetColumnName(table)!;
    }

    [Fact]
    public void Zehn_Tabellen_liegen_im_Schema_warehouse()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);

        foreach (var (type, table) in Tables)
        {
            var entity = model.FindEntityType(type);
            entity.Should().NotBeNull(type.Name + " fehlt im Modell");
            (entity!.GetSchema(), entity.GetTableName()).Should().Be(("warehouse", table));
        }
    }

    [Fact]
    public void Namen_passen_in_PostgreSQL()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);

        foreach (var entity in Tables.Select(entry => model.FindEntityType(entry.Type)!))
        {
            var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
            entity.GetProperties().Select(property => property.GetColumnName(table)!).Should().OnlyContain(name => name.Length <= PostgresNameMaxLength);
            entity.GetIndexes().Select(index => index.GetDatabaseName()!).Should().OnlyContain(name => name.Length <= PostgresNameMaxLength);
            entity.GetForeignKeys().Select(key => key.GetConstraintName()!).Should().OnlyContain(name => name.Length <= PostgresNameMaxLength);
            entity.GetCheckConstraints().Select(check => check.Name!).Should().OnlyContain(name => name.Length <= PostgresNameMaxLength);
        }
    }

    [Fact]
    public void Anmeldename_eindeutig_ueber_alle_Mandanten_unter_nicht_geloeschten_Konten_WR_P01()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);
        var accounts = Entity<PortalAccount>(model);

        var email = Index(accounts, PortalAccountConfiguration.EmailIndex);
        email.IsUnique.Should().BeTrue();
        email.Properties.Select(property => property.Name).Should().Equal(nameof(PortalAccount.NormalizedEmail));
        email.GetFilter().Should().Be("is_deleted = false");

        var legacy = Index(accounts, PortalAccountConfiguration.LegacyIdentityIndex);
        legacy.IsUnique.Should().BeTrue();
        legacy.GetFilter().Should().Be("legacy_identity_id IS NOT NULL");

        Index(accounts, PortalAccountConfiguration.ClientStatusIndex).Properties.Select(property => property.Name)
            .Should().Equal(nameof(PortalAccount.WmsClientId), nameof(PortalAccount.Status));
        Index(accounts, PortalAccountConfiguration.LegacyUserIndex).GetFilter().Should().Be("legacy_user_id IS NOT NULL");
        accounts.GetCheckConstraints().Select(check => check.Sql).Should().Contain("status BETWEEN 1 AND 4");
        accounts.FindProperty(nameof(PortalAccount.Version))!.IsConcurrencyToken.Should().BeTrue();
        accounts.FindProperty(nameof(PortalAccount.PasswordHash))!.IsNullable.Should().BeTrue();
        accounts.FindProperty(nameof(PortalAccount.Language))!.GetMaxLength().Should().Be(2);
        accounts.FindProperty(nameof(PortalAccount.Contact)).Should().BeNull();
    }

    [Fact]
    public void Token_und_Sitzungen_speichern_nur_den_Hash_eindeutig()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);
        var tokens = Entity<PortalCredentialToken>(model);
        var sessions = Entity<PortalSession>(model);

        tokens.FindProperty(nameof(PortalCredentialToken.TokenHash))!.GetMaxLength().Should().Be(64);
        tokens.FindProperty(nameof(PortalCredentialToken.TokenHash))!.IsFixedLength().Should().BeTrue();
        Index(tokens, PortalCredentialTokenConfiguration.HashIndex).IsUnique.Should().BeTrue();
        Index(tokens, PortalCredentialTokenConfiguration.OpenIndex).GetFilter().Should().Be("used_at IS NULL AND revoked_at IS NULL");
        tokens.GetCheckConstraints().Select(check => check.Sql).Should().Contain("purpose IN (1, 2)");
        tokens.GetProperties().Select(property => property.Name).Should().NotContain(name => name.Contains("Token", StringComparison.Ordinal) && name != nameof(PortalCredentialToken.TokenHash));

        Index(sessions, PortalSessionConfiguration.HashIndex).IsUnique.Should().BeTrue();
        Index(sessions, PortalSessionConfiguration.AccountIndex).Properties.Select(property => property.Name)
            .Should().Equal(nameof(PortalSession.AccountId), nameof(PortalSession.EndedAt));
        sessions.FindProperty(nameof(PortalSession.Version))!.IsConcurrencyToken.Should().BeTrue();
    }

    [Fact]
    public void Rechte_eine_Zeile_je_Kopf_Rolle_und_Funktion_mit_Mandant_und_Kaskade()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);
        var permissions = Entity<PortalPermission>(model);
        var profiles = Entity<PortalAccessProfile>(model);

        var unique = Index(permissions, PortalPermissionConfiguration.UniqueIndex);
        unique.IsUnique.Should().BeTrue();
        unique.Properties.Select(property => property.Name).Should().Equal(
            nameof(PortalPermission.AccessId), nameof(PortalPermission.RoleId), nameof(PortalPermission.Function));
        permissions.FindProperty(nameof(PortalPermission.TenantId)).Should().NotBeNull();
        permissions.GetForeignKeys().Single().DeleteBehavior.Should().Be(DeleteBehavior.Cascade);
        Index(profiles, PortalAccessProfileConfiguration.ClientIndex).IsUnique.Should().BeTrue();
        Column<PortalPermission>(model, nameof(PortalPermission.AccessId)).Should().Be("access_id");

        // WR-P16: der Zähler schreibt den Kopf bei jeder Änderung der Zeilen mit, dessen Versionsmarke dann geprüft wird.
        Column<PortalAccessProfile>(model, nameof(PortalAccessProfile.Revision)).Should().Be("revision");
        profiles.FindProperty(nameof(PortalAccessProfile.Revision))!.IsNullable.Should().BeFalse();
        profiles.GetCheckConstraints().Select(check => check.Sql).Should().Contain("revision >= 0");
        profiles.FindProperty(nameof(PortalAccessProfile.Version))!.IsConcurrencyToken.Should().BeTrue();
        permissions.GetProperties().Should().NotContain(property => property.IsConcurrencyToken, "die Zeilen prüft der Kopf");
    }

    [Fact]
    public void Adressen_Einstellungen_und_Rollen_mit_eindeutigen_Nummern_und_Altschluesseln()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);

        var addresses = Entity<PortalAddress>(model);
        Index(addresses, PortalAddressConfiguration.NumberIndex).IsUnique.Should().BeTrue();
        Index(addresses, PortalAddressConfiguration.NameIndex).IsUnique.Should().BeFalse();
        Index(addresses, PortalAddressConfiguration.ZipIndex).IsUnique.Should().BeFalse();
        Index(addresses, PortalAddressConfiguration.LegacyIndex).GetFilter().Should().Be("legacy_id IS NOT NULL");

        var settings = Entity<PortalClientSettings>(model);
        Index(settings, PortalClientSettingsConfiguration.ClientIndex).IsUnique.Should().BeTrue();
        settings.FindProperty(nameof(PortalClientSettings.ConfirmationRecipients))!.GetMaxLength().Should().Be(1000);
        settings.FindProperty(nameof(PortalClientSettings.ConfirmationText))!.GetColumnType().Should().Be("text");

        var roles = Entity<PortalRole>(model);
        Index(roles, PortalRoleConfiguration.NumberIndex).GetFilter().Should().Be("is_deleted = false");
    }

    [Fact]
    public void Ausgangsliste_mit_Faelligkeitsindex_jsonb_und_Pruefregeln()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);
        var notifications = Entity<PortalNotification>(model);

        var due = Index(notifications, PortalNotificationConfiguration.DueIndex);
        due.Properties.Select(property => property.Name).Should().Equal(nameof(PortalNotification.Status), nameof(PortalNotification.NextAttemptAt));
        due.GetFilter().Should().Be("status = 1");
        notifications.FindProperty(nameof(PortalNotification.Snapshot))!.GetColumnType().Should().Be("jsonb");
        notifications.FindProperty(nameof(PortalNotification.Snapshot))!.IsNullable.Should().BeTrue();
        notifications.GetCheckConstraints().Select(check => check.Sql).Should().Contain("kind > 3 OR snapshot IS NOT NULL");
        notifications.FindProperty(nameof(PortalNotification.LastError))!.GetMaxLength().Should().Be(100);
    }

    [Fact]
    public void Protokoll_nur_anhaengen_mit_Index_nach_Konto_und_Zeit()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);
        var events = Entity<PortalEvent>(model);

        Index(events, PortalEventConfiguration.AccountIndex).Properties.Select(property => property.Name)
            .Should().Equal(nameof(PortalEvent.AccountId), nameof(PortalEvent.At));
        Index(events, PortalEventConfiguration.AtIndex).Properties.Single().Name.Should().Be(nameof(PortalEvent.At));
        events.FindProperty(nameof(PortalEvent.Kind))!.GetMaxLength().Should().Be(40);
        events.FindProperty(nameof(PortalEvent.Detail))!.GetMaxLength().Should().Be(200);
        events.GetQueryFilter().Should().NotBeNull("der Mandantenfilter gilt auch für das Protokoll");
    }

    [Fact]
    public void Indizes_fuer_Aufraeumen_interne_Liste_und_Vorgangsschluessel_der_anderen_Portalpakete()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);

        // WP2 PortalSessionCleanupJob: abgelaufene Sitzungen und Links über expires_at.
        Index(Entity<PortalSession>(model), PortalSessionConfiguration.ExpiresIndex).Properties.Single().Name
            .Should().Be(nameof(PortalSession.ExpiresAt));
        Index(Entity<PortalCredentialToken>(model), PortalCredentialTokenConfiguration.ExpiresIndex).Properties.Single().Name
            .Should().Be(nameof(PortalCredentialToken.ExpiresAt));

        // WP4 PortalNotificationReader: Lagerkunde, neueste zuerst.
        var listed = Index(Entity<PortalNotification>(model), PortalNotificationConfiguration.ClientCreatedIndex);
        listed.Properties.Select(property => property.Name).Should().Equal(nameof(PortalNotification.WmsClientId), nameof(PortalNotification.CreatedAt));
        listed.IsDescending.Should().Equal(false, true);

        // WP4 Idempotency-Key (WR-P42): ein Vorgang je Konto, Art und Schlüssel; der Filter nennt genau die Arten von WP4.
        var operation = Index(Entity<PortalEvent>(model), PortalEventConfiguration.OrderOperationIndex);
        operation.IsUnique.Should().BeTrue();
        operation.Properties.Select(property => property.Name)
            .Should().Equal(nameof(PortalEvent.AccountId), nameof(PortalEvent.Kind), nameof(PortalEvent.Detail));
        operation.GetFilter().Should().Be(PortalEventConfiguration.OrderOperationFilter);
        foreach (var kind in new[]
        {
            Helios.Modules.Warehouse.Application.Wms.Portal.Orders.PortalOrderEvents.Created,
            Helios.Modules.Warehouse.Application.Wms.Portal.Orders.PortalOrderEvents.Changed,
            Helios.Modules.Warehouse.Application.Wms.Portal.Orders.PortalOrderEvents.Deleted,
        })
        {
            operation.GetFilter().Should().Contain("'" + kind + "'");
        }
    }

    [Fact]
    public void Empfaenger_und_Momentaufnahme_ueberstehen_die_Umwandlung()
    {
        var recipients = new List<string> { "a@example.com", "b@example.com" };
        var text = PortalRecipientsConversion.Converter.ConvertToProviderTyped(recipients);
        text.Should().Be("a@example.com;b@example.com");
        PortalRecipientsConversion.Converter.ConvertFromProviderTyped(text).Should().Equal(recipients);
        PortalRecipientsConversion.Comparer.Equals(recipients, ["a@example.com", "b@example.com"]).Should().BeTrue();

        var snapshot = new PortalNotificationSnapshot("250123", 1, "Umzug", 4711, "kontakt@example.com", new DateOnly(2026, 12, 18), Guid.NewGuid());
        var json = PortalSnapshotConversion.Converter.ConvertToProviderTyped(snapshot);
        PortalSnapshotConversion.Converter.ConvertFromProviderTyped(json).Should().Be(snapshot);
    }
}
#endif
