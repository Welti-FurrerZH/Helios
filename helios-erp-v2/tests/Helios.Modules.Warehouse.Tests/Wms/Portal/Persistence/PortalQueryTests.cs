#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Portal;
using Helios.Modules.Warehouse.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Persistence;

/// <summary>SQL-Text der Abfragen des Portals ohne Datenbank: Mandantenfilter, Grenze, Indexspalten.</summary>
public sealed class PortalQueryTests
{
    private static readonly string Hash = new('c', 64);

    private static string Where(string sql) => sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

    [Fact]
    public void Anmeldung_sucht_die_E_Mail_ueber_alle_Mandanten_ohne_geloeschte_Konten()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = PortalAccountRepository.ByEmail(context.Set<PortalAccount>(), "anna@example.com").ToQueryString();

        sql.Should().Contain("FROM warehouse.wms_portal_accounts");
        Where(sql).Should().Contain("normalized_email = @");
        Where(sql).Should().Contain("is_deleted");
        Where(sql).Should().NotContain("tenant_id", "vor der Anmeldung ist kein Mandant bekannt");
    }

    [Fact]
    public void Benutzerliste_eines_Lagerkunden_mit_Mandant_und_Grenze()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = PortalAccountRepository.ByClient(context.Set<PortalAccount>(), Guid.NewGuid(), includeDeactivated: false).ToQueryString();

        Where(sql).Should().Contain("wms_client_id = @");
        Where(sql).Should().Contain("status <> 4");
        Where(sql).Should().Contain("tenant_id = @");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Eingeladene_Konten_mit_und_ohne_Lagerkunde_begrenzt()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var all = PortalAccountRepository.PendingInvitations(context.Set<PortalAccount>(), null).ToQueryString();
        var one = PortalAccountRepository.PendingInvitations(context.Set<PortalAccount>(), Guid.NewGuid()).ToQueryString();

        Where(all).Should().Contain("status = 1");
        Where(all).Should().Contain("tenant_id = @");
        all.Should().Contain("LIMIT @");
        Where(one).Should().Contain("wms_client_id = @");
    }

    [Fact]
    public void Token_und_Sitzung_ueber_den_Hash_ohne_Mandant()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var token = PortalTokenRepository.ByHash(context.Set<PortalCredentialToken>(), Hash).ToQueryString();
        var session = PortalSessionRepository.ByHash(context.Set<PortalSession>(), Hash).ToQueryString();

        Where(token).Should().Contain("token_hash = @");
        Where(token).Should().NotContain("tenant_id");
        Where(session).Should().Contain("token_hash = @");
        Where(session).Should().NotContain("tenant_id");
    }

    [Fact]
    public void Offene_Links_und_aktive_Sitzungen_eines_Kontos_begrenzt()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var account = PortalAccountId.New();

        var tokens = PortalTokenRepository.Open(context.Set<PortalCredentialToken>(), account, PortalTokenPurpose.Invitation).ToQueryString();
        var sessions = PortalSessionRepository.Active(context.Set<PortalSession>(), account).ToQueryString();

        Where(tokens).Should().Contain("account_id = @");
        Where(tokens).Should().Contain("used_at IS NULL");
        Where(tokens).Should().Contain("revoked_at IS NULL");
        Where(tokens).Should().Contain("tenant_id = @");
        tokens.Should().Contain("LIMIT @");
        Where(sessions).Should().Contain("ended_at IS NULL");
        sessions.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Faellige_Benachrichtigungen_nach_Zeit_begrenzt_auf_hoechstens_500()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = PortalNotificationRepository.Due(context.Set<PortalNotification>(), DateTimeOffset.UnixEpoch, 10_000).ToQueryString();

        Where(sql).Should().Contain("status = 1");
        Where(sql).Should().Contain("next_attempt_at <= @");
        sql.Should().Contain("ORDER BY");
        sql.Should().Contain("LIMIT @");
        sql.Should().Contain("500");
    }

    [Fact]
    public void Adresse_nur_des_eigenen_Lagerkunden_WR_P23()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var byId = PortalAddressRepository.ById(context.Set<PortalAddress>(), Guid.NewGuid(), PortalAddressId.New()).ToQueryString();
        var number = PortalAddressRepository.HighestNumber(context.Set<PortalAddress>(), Guid.NewGuid()).ToQueryString();

        Where(byId).Should().Contain("id = @");
        Where(byId).Should().Contain("wms_client_id = @");
        Where(byId).Should().Contain("tenant_id = @");
        Where(number).Should().Contain("wms_client_id = @");
    }

    [Fact]
    public void Rechte_mit_Zeilen_und_Rollenliste_begrenzt()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var access = PortalAccessRepository.ByClient(context.Set<PortalAccessProfile>(), Guid.NewGuid()).ToQueryString();
        var roles = PortalRoleRepository.List(context.Set<PortalRole>(), includeInactive: false).ToQueryString();

        access.Should().Contain("wms_portal_permissions");
        Where(access).Should().Contain("wms_client_id = @");
        Where(roles).Should().Contain("is_active");
        roles.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Zuordnung_alter_Benutzer_in_Abschnitten()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = PortalAccountLookup.ByLegacyUsers(context.Set<PortalAccount>(), [1, 2, 3]).ToQueryString();

        Where(sql).Should().Contain("legacy_user_id");
        Where(sql).Should().Contain("tenant_id = @");
    }
}
#endif
