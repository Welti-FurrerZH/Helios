#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Infrastructure.Wms.History;
using Helios.Modules.Warehouse.Infrastructure.Wms.Portal.Accounts;
using Helios.Modules.Warehouse.Tests.Persistence;
using Helios.Shared.Application.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Accounts;

/// <summary>Einmal-Links, Abfragen des Speichers (SQL-Text ohne Datenbank), Aufräumen und Registrierung.</summary>
public sealed class PortalAccountsInfrastructureTests
{
    private readonly PortalAccountsTestKit _kit = new();

    private static string Where(string sql) => sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

    private PortalCredentialLinks Links() =>
        new(_kit.Store, _kit.Store, _kit.Settings, _kit.Clock, new AccountsAdminUser(PortalAccountsTestKit.TenantId));

    [Fact]
    public async Task Einladungslink_enthaelt_das_Token_gespeichert_wird_nur_der_Hash()
    {
        // WR-P04; Original S3: das Token stand in der Antwort von ForgotPassword.
        var account = _kit.Account("neu@example.test", withPassword: false);
        var (_, older) = _kit.Link(account, PortalTokenPurpose.Invitation, PortalAccountsTestKit.Now.AddHours(-1));

        var result = await Links().CreateLinkAsync(account.Id, PortalTokenPurpose.Invitation, default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().StartWith("https://portal.example.test" + PortalCredentialLinks.InvitationPath + "?token=");
        var token = Uri.UnescapeDataString(result.Value[(result.Value.IndexOf('=', StringComparison.Ordinal) + 1)..]);
        SessionTokens.HasValidFormat(token).Should().BeTrue();
        _kit.Store.Tokens.Should().ContainSingle(link => link.TokenHash == SessionTokens.Hash(token) && link.UsedAt == null && link.RevokedAt == null);
        _kit.Store.Tokens.Should().NotContain(link => link.TokenHash == token);
        older.RevokedAt.Should().Be(PortalAccountsTestKit.Now, "ältere offene Links desselben Zwecks verfallen");
        _kit.Store.Saves.Should().Be(1, "der Link besteht, bevor die Mail ihn enthält");
    }

    [Fact]
    public async Task Ohne_Portaladresse_entsteht_kein_Link()
    {
        var account = _kit.Account("neu@example.test", withPassword: false);
        _kit.Settings.PublicBaseUrl = string.Empty;

        var result = await Links().CreateLinkAsync(account.Id, PortalTokenPurpose.Invitation, default);

        result.IsFailed.Should().BeTrue();
        _kit.Store.Tokens.Should().BeEmpty();
    }

    [Fact]
    public async Task Einladung_fuer_ein_aktives_und_Zuruecksetzen_fuer_ein_gesperrtes_Konto_gibt_es_nicht()
    {
        var active = _kit.Account("anna@example.test");
        var locked = _kit.Account("gesperrt@example.test");
        locked.Lock();

        (await Links().CreateLinkAsync(active.Id, PortalTokenPurpose.Invitation, default)).IsFailed.Should().BeTrue();
        (await Links().CreateLinkAsync(locked.Id, PortalTokenPurpose.PasswordReset, default)).IsFailed.Should().BeTrue();
        (await Links().CreateLinkAsync(active.Id, PortalTokenPurpose.PasswordReset, default)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Konten_mit_ausdruecklichem_Mandanten_statt_dem_Filter_des_Kontexts()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var byEmail = PortalAccountStore.AccountsByEmail(context.Set<PortalAccount>(), "anna@example.test").ToQueryString();
        var ofClient = PortalAccountStore.AccountsOfClient(context.Set<PortalAccount>(), Guid.NewGuid(), Guid.NewGuid(), includeDeactivated: false).ToQueryString();

        Where(byEmail).Should().Contain("normalized_email = @").And.Contain("is_deleted").And.NotContain("tenant_id");
        Where(ofClient).Should().Contain("tenant_id = @").And.Contain("wms_client_id = @").And.Contain("status <> 4");
        ofClient.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Sitzungen_Links_und_Protokoll_laufen_ueber_Index_und_Grenze()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var tenant = Guid.NewGuid();
        var account = PortalAccountId.New();

        var sessions = PortalAccountStore.OpenSessions(context.Set<PortalSession>(), tenant, [account]).ToQueryString();
        var tokens = PortalAccountStore.OpenTokens(context.Set<PortalCredentialToken>(), tenant, account, null).ToQueryString();
        var invitations = PortalAccountStore.OpenInvitationLinks(context.Set<PortalCredentialToken>(), tenant, [account], PortalAccountsTestKit.Now).ToQueryString();
        var events = PortalAccountStore.EventsOf(context.Set<PortalEvent>(), tenant, account).ToQueryString();
        var mails = PortalAccountStore.OpenAccountMails(context.Set<PortalNotification>(), tenant, Guid.NewGuid(), account).ToQueryString();
        var pending = PortalAccountStore.PendingInvitationMails(context.Set<PortalNotification>(), tenant).ToQueryString();

        Where(sessions).Should().Contain("account_id").And.Contain("ended_at IS NULL").And.Contain("tenant_id = @");
        sessions.Should().Contain("LIMIT @");
        Where(tokens).Should().Contain("used_at IS NULL").And.Contain("revoked_at IS NULL").And.Contain("tenant_id = @");
        Where(invitations).Should().Contain("purpose = 1").And.Contain("expires_at > @");
        Where(events).Should().Contain("account_id = @").And.Contain("tenant_id = @");
        Where(mails).Should().Contain("wms_client_id = @").And.Contain("tenant_id = @");
        mails.Should().Contain("LIMIT @");
        Where(pending).Should().Contain("status = 1").And.Contain("kind = 4");
        pending.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Funktionen_und_Freigabe_des_Lagerkunden_mit_Mandant()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var tenant = Guid.NewGuid();

        var functions = PortalAccountStore.Functions(
            context.Set<PortalAccessProfile>(), context.Set<PortalPermission>(), tenant, Guid.NewGuid(), PortalRoleId.New()).ToQueryString();
        var client = PortalAccountStore.Client(context.Set<Helios.Modules.Warehouse.Domain.Wms.WmsClient>(), tenant, Guid.NewGuid()).ToQueryString();
        var enabled = PortalAccountStore.PortalEnabled(context.Set<PortalClientSettings>(), tenant, Guid.NewGuid()).ToQueryString();

        Where(functions).Should().Contain("is_enabled").And.Contain("role_id = @").And.Contain("tenant_id = @");
        Where(client).Should().Contain("tenant_id = @");
        Where(enabled).Should().Contain("wms_client_id = @").And.Contain("tenant_id = @");
    }

    [Fact]
    public void Aufraeumen_loescht_nur_Abgelaufenes()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var cutoff = PortalAccountsTestKit.Now.AddDays(-90);

        var sessions = PortalSessionCleanupJob.ExpiredSessions(context.Set<PortalSession>(), cutoff).ToQueryString();
        var tokens = PortalSessionCleanupJob.ExpiredTokens(context.Set<PortalCredentialToken>(), cutoff).ToQueryString();
        var events = PortalSessionCleanupJob.OldEvents(context.Set<PortalEvent>(), cutoff).ToQueryString();

        Where(sessions).Should().Contain("expires_at < @").And.Contain("tenant_id", "der Filter des Kontexts begrenzt auf den Mandanten des Laufs");
        Where(tokens).Should().Contain("expires_at < @");
        Where(events).Should().Contain("at < @");
    }

    [Fact]
    public void Registrierung_bringt_Speicher_Sitzungspruefung_Links_und_Aufraeumen()
    {
        var services = new ServiceCollection();

        services.AddWmsPortalAccounts();
        services.AddWmsPortalAccounts();

        services.Should().ContainSingle(descriptor => descriptor.ServiceType == typeof(IPortalAccountStore));
        services.Should().ContainSingle(descriptor => descriptor.ServiceType == typeof(IPortalSessionAuthenticator));
        services.Should().ContainSingle(descriptor => descriptor.ServiceType == typeof(IPortalCredentialLinks));
        services.Should().ContainSingle(descriptor => descriptor.ServiceType == typeof(IWmsIntervalJob)
            && descriptor.ImplementationType == typeof(PortalSessionCleanupJob));
    }
}
#endif
