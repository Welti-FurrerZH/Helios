using Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Wms;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Portal.Accounts;

/// <summary>
/// Konten, Sitzungen, Links und Protokoll mit ausdrücklichem Mandanten (siehe <see cref="IPortalAccountStore"/>). Jede
/// Abfrage hebt die Filter des Kontexts auf und setzt Mandant und «nicht gelöscht» selbst; neue, noch nicht gespeicherte
/// Einträge derselben Anfrage werden mit gefunden.
/// </summary>
/// <remarks>
/// Indizes (WP1): Konten <c>normalized_email</c> und (<c>wms_client_id</c>, <c>status</c>); Sitzungen <c>token_hash</c> und
/// (<c>account_id</c>, <c>ended_at</c>); Links <c>token_hash</c> und (<c>account_id</c>, <c>purpose</c>) offen; Protokoll
/// (<c>account_id</c>, <c>at</c>); Ausgangsliste (<c>wms_client_id</c>, <c>status</c>) und (<c>status</c>,
/// <c>next_attempt_at</c>).
/// </remarks>
internal sealed class PortalAccountStore(WarehouseDbContext context) : IPortalAccountStore
{
    /// <summary>Offene Links bzw. Sitzungen eines Kontos.</summary>
    internal const int MaxPerAccount = 500;

    /// <summary>Offene Kontomails eines Lagerkunden.</summary>
    internal const int MaxNotifications = 1_000;

    /// <summary>Offene Einladungsmails eines Mandanten für die Liste «offene Einladung».</summary>
    internal const int MaxPendingInvitationMails = 5_000;

    private static readonly PortalNotificationKind[] AccountKinds =
        [PortalNotificationKind.Invitation, PortalNotificationKind.PasswordReset, PortalNotificationKind.PasswordChanged];

    private DbSet<PortalAccount> Accounts => context.Set<PortalAccount>();

    private DbSet<PortalSession> Sessions => context.Set<PortalSession>();

    private DbSet<PortalCredentialToken> Tokens => context.Set<PortalCredentialToken>();

    private DbSet<PortalNotification> Notifications => context.Set<PortalNotification>();

    private DbSet<PortalEvent> Events => context.Set<PortalEvent>();

    public async Task<PortalAccount?> FindAccountByEmailAsync(string normalizedEmail, CancellationToken ct)
    {
        var email = PortalAccount.Normalize(normalizedEmail);
        if (email.Length == 0)
        {
            return null;
        }

        return Accounts.Local.FirstOrDefault(account => !account.IsDeleted && account.NormalizedEmail == email)
            ?? await AccountsByEmail(Accounts, email).FirstOrDefaultAsync(ct).ConfigureAwait(false);
    }

    public async Task<bool> IsEmailTakenAsync(string normalizedEmail, PortalAccountId? exceptAccountId, CancellationToken ct)
    {
        var email = PortalAccount.Normalize(normalizedEmail);
        if (email.Length == 0)
        {
            return false;
        }

        if (Accounts.Local.Any(account => !account.IsDeleted && account.NormalizedEmail == email && account.Id != exceptAccountId))
        {
            return true;
        }

        var query = AccountsByEmail(Accounts, email);
        if (exceptAccountId is { } except)
        {
            query = query.Where(account => account.Id != except);
        }

        return await query.AnyAsync(ct).ConfigureAwait(false);
    }

    public async Task<PortalAccount?> GetAccountAsync(Guid tenantId, PortalAccountId accountId, CancellationToken ct) =>
        Accounts.Local.FirstOrDefault(account => account.Id == accountId && account.TenantId == tenantId && !account.IsDeleted)
        ?? await InTenant(Accounts, tenantId).FirstOrDefaultAsync(account => account.Id == accountId, ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<PortalAccount>> ListAccountsAsync(Guid tenantId, Guid wmsClientId, bool includeDeactivated, CancellationToken ct)
    {
        var loaded = await AccountsOfClient(Accounts, tenantId, wmsClientId, includeDeactivated).ToListAsync(ct).ConfigureAwait(false);
        return loaded
            .Concat(Accounts.Local.Where(account => account.TenantId == tenantId && account.WmsClientId == wmsClientId))
            .Where(account => !account.IsDeleted && (includeDeactivated || account.Status != PortalAccountStatus.Deactivated))
            .DistinctBy(account => account.Id)
            .ToList();
    }

    public void AddAccount(Guid tenantId, PortalAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("Der Mandant muss angegeben sein.", nameof(tenantId));
        }

        // Der Mandant kommt aus dem angemeldeten Portalkonto; ohne internen Benutzer kennt der Kontext ihn nicht.
        ((ITenantStamp)account).SetTenant(tenantId);
        Accounts.Add(account);
    }

    public async Task<PortalRole?> GetRoleAsync(Guid tenantId, PortalRoleId roleId, CancellationToken ct) =>
        context.Set<PortalRole>().Local.FirstOrDefault(role => role.Id == roleId && role.TenantId == tenantId && !role.IsDeleted)
        ?? await InTenant(context.Set<PortalRole>(), tenantId).FirstOrDefaultAsync(role => role.Id == roleId, ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<PortalRole>> ListRolesAsync(Guid tenantId, bool includeInactive, CancellationToken ct) =>
        await Roles(context.Set<PortalRole>(), tenantId, includeInactive).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlySet<string>> GetFunctionsAsync(Guid tenantId, Guid wmsClientId, PortalRoleId roleId, CancellationToken ct)
    {
        var functions = await Functions(context.Set<PortalAccessProfile>(), context.Set<PortalPermission>(), tenantId, wmsClientId, roleId)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        return functions.Where(PortalFunctions.IsKnown).ToHashSet(StringComparer.Ordinal);
    }

    public async Task<PortalClientGate?> GetClientGateAsync(Guid tenantId, Guid wmsClientId, CancellationToken ct)
    {
        var client = await Client(context.Set<WmsClient>(), tenantId, wmsClientId).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        if (client is null)
        {
            return null;
        }

        var enabled = await PortalEnabled(context.Set<PortalClientSettings>(), tenantId, wmsClientId).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        return new PortalClientGate(wmsClientId, client.Number, client.Name, client.IsDeleted, enabled ?? false);
    }

    public async Task<PortalSession?> FindSessionAsync(string tokenHash, CancellationToken ct)
    {
        if (!PortalTokenHash.IsValid(tokenHash))
        {
            return null;
        }

        return Sessions.Local.FirstOrDefault(session => session.TokenHash == tokenHash)
            ?? await Sessions.IgnoreQueryFilters().FirstOrDefaultAsync(session => session.TokenHash == tokenHash, ct).ConfigureAwait(false);
    }

    public async Task<PortalSession?> GetSessionAsync(Guid tenantId, PortalSessionId sessionId, CancellationToken ct) =>
        Sessions.Local.FirstOrDefault(session => session.Id == sessionId && session.TenantId == tenantId)
        ?? await Sessions.IgnoreQueryFilters()
            .FirstOrDefaultAsync(session => session.Id == sessionId && session.TenantId == tenantId, ct)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<PortalSession>> ListOpenSessionsAsync(Guid tenantId, PortalAccountId accountId, CancellationToken ct)
    {
        var loaded = await OpenSessions(Sessions, tenantId, [accountId]).ToListAsync(ct).ConfigureAwait(false);
        return loaded
            .Concat(Sessions.Local.Where(session => session.TenantId == tenantId && session.AccountId == accountId))
            .Where(session => session.EndedAt is null)
            .DistinctBy(session => session.Id)
            .ToList();
    }

    public async Task<IReadOnlyList<PortalSession>> ListOpenSessionsOfClientAsync(Guid tenantId, Guid wmsClientId, CancellationToken ct)
    {
        // Sitzungen kennen den Lagerkunden nicht: erst die Konten (Index client_status), dann deren Sitzungen.
        var accountIds = await AccountsOfClient(Accounts, tenantId, wmsClientId, includeDeactivated: true)
            .Select(account => account.Id)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        var result = new List<PortalSession>();
        foreach (var chunk in WmsModelBuilding.InChunks(accountIds))
        {
            result.AddRange(await OpenSessions(Sessions, tenantId, chunk).ToListAsync(ct).ConfigureAwait(false));
        }

        var ids = accountIds.ToHashSet();
        return result
            .Concat(Sessions.Local.Where(session => session.TenantId == tenantId && ids.Contains(session.AccountId)))
            .Where(session => session.EndedAt is null)
            .DistinctBy(session => session.Id)
            .ToList();
    }

    public void AddSession(PortalSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        Sessions.Add(session);
    }

    public async Task<PortalCredentialToken?> FindTokenAsync(string tokenHash, CancellationToken ct)
    {
        if (!PortalTokenHash.IsValid(tokenHash))
        {
            return null;
        }

        return Tokens.Local.FirstOrDefault(token => token.TokenHash == tokenHash)
            ?? await Tokens.IgnoreQueryFilters().FirstOrDefaultAsync(token => token.TokenHash == tokenHash, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PortalCredentialToken>> ListOpenTokensAsync(
        Guid tenantId,
        PortalAccountId accountId,
        PortalTokenPurpose? purpose,
        CancellationToken ct)
    {
        var loaded = await OpenTokens(Tokens, tenantId, accountId, purpose).ToListAsync(ct).ConfigureAwait(false);
        return loaded
            .Concat(Tokens.Local.Where(token => token.TenantId == tenantId && token.AccountId == accountId))
            .Where(token => token.UsedAt is null && token.RevokedAt is null && (purpose is null || token.Purpose == purpose))
            .DistinctBy(token => token.Id)
            .ToList();
    }

    public void AddToken(PortalCredentialToken token)
    {
        ArgumentNullException.ThrowIfNull(token);
        Tokens.Add(token);
    }

    public async Task<IReadOnlySet<PortalAccountId>> ListAccountsWithOpenInvitationAsync(
        Guid tenantId,
        IReadOnlyCollection<PortalAccountId> accountIds,
        DateTimeOffset now,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(accountIds);
        var result = new HashSet<PortalAccountId>();
        if (accountIds.Count == 0)
        {
            return result;
        }

        foreach (var chunk in WmsModelBuilding.InChunks(accountIds))
        {
            var withLink = await OpenInvitationLinks(Tokens, tenantId, chunk, now).ToListAsync(ct).ConfigureAwait(false);
            result.UnionWith(withLink);
        }

        // Noch nicht gesendete Einladungen: wenige je Mandant; Index (status, next_attempt_at).
        var wanted = accountIds.ToHashSet();
        var pending = await PendingInvitationMails(Notifications, tenantId).ToListAsync(ct).ConfigureAwait(false);
        result.UnionWith(pending
            .Concat(Notifications.Local
                .Where(notification => notification.TenantId == tenantId
                    && notification.Kind == PortalNotificationKind.Invitation
                    && notification.Status == PortalNotificationStatus.Pending)
                .Select(notification => notification.AccountId))
            .Where(id => id is { } value && wanted.Contains(value))
            .Select(id => id!.Value));
        return result;
    }

    public async Task<IReadOnlyList<PortalNotification>> ListOpenAccountNotificationsAsync(
        Guid tenantId,
        Guid wmsClientId,
        PortalAccountId? accountId,
        CancellationToken ct)
    {
        var loaded = await OpenAccountMails(Notifications, tenantId, wmsClientId, accountId).ToListAsync(ct).ConfigureAwait(false);
        return loaded
            .Concat(Notifications.Local.Where(notification => notification.TenantId == tenantId && notification.WmsClientId == wmsClientId))
            .Where(notification => AccountKinds.Contains(notification.Kind)
                && notification.Status is PortalNotificationStatus.Pending or PortalNotificationStatus.Failed
                && (accountId is null || notification.AccountId == accountId))
            .DistinctBy(notification => notification.Id)
            .ToList();
    }

    public void AddNotification(PortalNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);
        Notifications.Add(notification);
    }

    public Task<int> CountEventsSinceAsync(Guid tenantId, PortalAccountId accountId, string kind, DateTimeOffset since, CancellationToken ct) =>
        EventsOf(Events, tenantId, accountId).CountAsync(entry => entry.Kind == kind && entry.At >= since, ct);

    public async Task<IReadOnlyList<PortalEvent>> ListEventsAsync(Guid tenantId, PortalAccountId accountId, int take, CancellationToken ct) =>
        await EventsOf(Events, tenantId, accountId)
            .AsNoTracking()
            .OrderByDescending(entry => entry.At)
            .ThenByDescending(entry => entry.Id)
            .Take(Math.Clamp(take, 1, PortalAccountLimits.MaxEventsTake))
            .ToListAsync(ct)
            .ConfigureAwait(false);

    public void AddEvent(PortalEvent portalEvent)
    {
        ArgumentNullException.ThrowIfNull(portalEvent);
        Events.Add(portalEvent);
    }

    public Task SaveChangesAsync(CancellationToken ct) => context.SaveChangesAsync(ct);

    public async Task ReloadAsync(PortalAccount account, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(account);

        // Nach einem Versionskonflikt hat der Kontext die verfolgten Einträge vergessen; der Stand der Datenbank gilt.
        var entry = context.Entry(account);
        var values = await entry.GetDatabaseValuesAsync(ct).ConfigureAwait(false);
        if (values is null)
        {
            return;
        }

        entry.CurrentValues.SetValues(values);
        entry.OriginalValues.SetValues(values);
        entry.State = EntityState.Unchanged;
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Abfragen (statisch, damit die Tests ihren SQL-Text ohne Datenbank prüfen)
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>Über alle Mandanten, ohne gelöschte (Index <c>normalized_email</c>, eindeutig).</summary>
    internal static IQueryable<PortalAccount> AccountsByEmail(IQueryable<PortalAccount> accounts, string normalizedEmail) =>
        accounts.IgnoreQueryFilters().Where(account => !account.IsDeleted && account.NormalizedEmail == normalizedEmail);

    /// <summary>Mandant ausdrücklich, ohne gelöschte.</summary>
    internal static IQueryable<TEntity> InTenant<TEntity>(IQueryable<TEntity> entities, Guid tenantId)
        where TEntity : class, ITenantScoped, ISoftDeletable =>
        entities.IgnoreQueryFilters().Where(entity => entity.TenantId == tenantId && !entity.IsDeleted);

    /// <summary>Konten eines Lagerkunden (Index <c>client_status</c>), begrenzt.</summary>
    internal static IQueryable<PortalAccount> AccountsOfClient(IQueryable<PortalAccount> accounts, Guid tenantId, Guid wmsClientId, bool includeDeactivated)
    {
        var query = InTenant(accounts, tenantId).Where(account => account.WmsClientId == wmsClientId);
        if (!includeDeactivated)
        {
            query = query.Where(account => account.Status != PortalAccountStatus.Deactivated);
        }

        return query.OrderBy(account => account.NormalizedEmail).ThenBy(account => account.Id).Take(PortalAccountLimits.MaxAccountsPerClient);
    }

    /// <summary>Rollen nach Nummer (Index <c>tenant_number</c>), begrenzt.</summary>
    internal static IQueryable<PortalRole> Roles(IQueryable<PortalRole> roles, Guid tenantId, bool includeInactive)
    {
        var query = InTenant(roles, tenantId);
        if (!includeInactive)
        {
            query = query.Where(role => role.IsActive);
        }

        return query.OrderBy(role => role.Number).ThenBy(role => role.Id).Take(500);
    }

    /// <summary>Freigegebene Funktionen einer Rolle beim Lagerkunden (Index <c>client</c> und eindeutiger Zeilenindex).</summary>
    internal static IQueryable<string> Functions(
        IQueryable<PortalAccessProfile> profiles,
        IQueryable<PortalPermission> permissions,
        Guid tenantId,
        Guid wmsClientId,
        PortalRoleId roleId)
    {
        var profileIds = InTenant(profiles, tenantId).Where(profile => profile.WmsClientId == wmsClientId).Select(profile => profile.Id);
        return permissions
            .IgnoreQueryFilters()
            .Where(permission => permission.TenantId == tenantId
                && profileIds.Contains(permission.AccessId)
                && permission.RoleId == roleId
                && permission.IsEnabled)
            .OrderBy(permission => permission.Function)
            .Select(permission => permission.Function)
            .Take(PortalFunctions.All.Count * 2);
    }

    /// <summary>Nummer, Name und «gelöscht» des Lagerkunden (Primärschlüssel); gelöschte bewusst mit.</summary>
    internal static IQueryable<ClientRow> Client(IQueryable<WmsClient> clients, Guid tenantId, Guid wmsClientId)
    {
        var id = new WmsClientId(wmsClientId);
        return clients
            .IgnoreQueryFilters()
            .Where(client => client.Id == id && client.TenantId == tenantId)
            .Select(client => new ClientRow(client.Number, client.Name, client.IsDeleted));
    }

    /// <summary>«Portal freigegeben» des Lagerkunden (Index <c>client</c>); ohne Einstellungen <c>null</c>.</summary>
    internal static IQueryable<bool?> PortalEnabled(IQueryable<PortalClientSettings> settings, Guid tenantId, Guid wmsClientId) =>
        InTenant(settings, tenantId).Where(entry => entry.WmsClientId == wmsClientId).Select(entry => (bool?)entry.IsEnabled);

    /// <summary>Nicht beendete Sitzungen von Konten (Index <c>account_ended</c>), begrenzt.</summary>
    internal static IQueryable<PortalSession> OpenSessions(IQueryable<PortalSession> sessions, Guid tenantId, IReadOnlyCollection<PortalAccountId> accountIds) =>
        sessions
            .IgnoreQueryFilters()
            .Where(session => session.TenantId == tenantId && accountIds.Contains(session.AccountId) && session.EndedAt == null)
            .OrderBy(session => session.CreatedAt)
            .ThenBy(session => session.Id)
            .Take(MaxPerAccount * Math.Max(1, accountIds.Count));

    /// <summary>Offene Links eines Kontos (Index <c>account_purpose_open</c>), begrenzt.</summary>
    internal static IQueryable<PortalCredentialToken> OpenTokens(
        IQueryable<PortalCredentialToken> tokens,
        Guid tenantId,
        PortalAccountId accountId,
        PortalTokenPurpose? purpose)
    {
        var query = tokens
            .IgnoreQueryFilters()
            .Where(token => token.TenantId == tenantId && token.AccountId == accountId && token.UsedAt == null && token.RevokedAt == null);
        if (purpose is { } wanted)
        {
            query = query.Where(token => token.Purpose == wanted);
        }

        return query.OrderBy(token => token.CreatedAt).ThenBy(token => token.Id).Take(MaxPerAccount);
    }

    /// <summary>Konten mit gültigem, offenem Einladungslink (Index <c>account_purpose_open</c>).</summary>
    internal static IQueryable<PortalAccountId> OpenInvitationLinks(
        IQueryable<PortalCredentialToken> tokens,
        Guid tenantId,
        IReadOnlyCollection<PortalAccountId> accountIds,
        DateTimeOffset now) =>
        tokens
            .IgnoreQueryFilters()
            .Where(token => token.TenantId == tenantId
                && accountIds.Contains(token.AccountId)
                && token.Purpose == PortalTokenPurpose.Invitation
                && token.UsedAt == null
                && token.RevokedAt == null
                && token.ExpiresAt > now)
            .Select(token => token.AccountId)
            .Distinct();

    /// <summary>Noch nicht gesendete Einladungen des Mandanten (Index <c>due</c>), begrenzt.</summary>
    internal static IQueryable<PortalAccountId?> PendingInvitationMails(IQueryable<PortalNotification> notifications, Guid tenantId) =>
        notifications
            .IgnoreQueryFilters()
            .Where(notification => notification.Status == PortalNotificationStatus.Pending
                && notification.TenantId == tenantId
                && notification.Kind == PortalNotificationKind.Invitation)
            .OrderBy(notification => notification.Id)
            .Select(notification => notification.AccountId)
            .Take(MaxPendingInvitationMails);

    /// <summary>Offene oder fehlgeschlagene Kontomails eines Lagerkunden (Index <c>client_status</c>), begrenzt.</summary>
    internal static IQueryable<PortalNotification> OpenAccountMails(
        IQueryable<PortalNotification> notifications,
        Guid tenantId,
        Guid wmsClientId,
        PortalAccountId? accountId)
    {
        var query = notifications
            .IgnoreQueryFilters()
            .Where(notification => notification.WmsClientId == wmsClientId
                && (notification.Status == PortalNotificationStatus.Pending || notification.Status == PortalNotificationStatus.Failed)
                && notification.TenantId == tenantId
                && AccountKinds.Contains(notification.Kind));
        if (accountId is { } account)
        {
            query = query.Where(notification => notification.AccountId == account);
        }

        return query.OrderBy(notification => notification.Id).Take(MaxNotifications);
    }

    /// <summary>Protokoll eines Kontos (Index (<c>account_id</c>, <c>at</c>)).</summary>
    internal static IQueryable<PortalEvent> EventsOf(IQueryable<PortalEvent> events, Guid tenantId, PortalAccountId accountId)
    {
        Guid? id = accountId.Value;
        return events.IgnoreQueryFilters().Where(entry => entry.AccountId == id && entry.TenantId == tenantId);
    }

    internal sealed record ClientRow(int Number, string Name, bool IsDeleted);
}
