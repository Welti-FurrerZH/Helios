using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Portal;

// Datenzugriff des Kundenportals (Entwurf «Kundenportal» 8.2). Jede Liste ist begrenzt und läuft über einen Index (3.7);
// die Abfragen stehen als statische Methoden, damit die Tests ihren SQL-Text ohne Datenbank prüfen. Neue, noch nicht
// gespeicherte Einträge derselben Anfrage findet der Zugriff über die Id bzw. den Lagerkunden ebenfalls.

/// <summary>Grenzen der Listen des Portals.</summary>
internal static class PortalQueryLimits
{
    /// <summary>Konten je Liste (heute 126 Konten insgesamt).</summary>
    public const int MaxAccounts = 1_000;

    /// <summary>Rollen je Liste (heute zehn Identity-Rollen).</summary>
    public const int MaxRoles = 500;

    /// <summary>Offene Links bzw. Sitzungen eines Kontos.</summary>
    public const int MaxPerAccount = 500;

    /// <summary>Benachrichtigungen je Lauf des Versanddienstes.</summary>
    public const int MaxNotificationBatch = 500;
}

/// <summary>Portalkonten.</summary>
internal sealed class PortalAccountRepository(WarehouseDbContext context) : IPortalAccountRepository
{
    private DbSet<PortalAccount> Accounts => context.Set<PortalAccount>();

    public async Task<PortalAccount?> GetAsync(PortalAccountId id, CancellationToken cancellationToken) =>
        Accounts.Local.FirstOrDefault(account => account.Id == id)
        ?? await Accounts.FirstOrDefaultAsync(account => account.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<PortalAccount?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken)
    {
        var email = PortalAccount.Normalize(normalizedEmail);
        if (email.Length == 0)
        {
            return null;
        }

        return Accounts.Local.FirstOrDefault(account => !account.IsDeleted && account.NormalizedEmail == email)
            ?? await ByEmail(Accounts, email).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<PortalAccount?> FindByLegacyIdentityIdAsync(string legacyIdentityId, CancellationToken cancellationToken)
    {
        var key = (legacyIdentityId ?? string.Empty).Trim();
        if (key.Length == 0)
        {
            return null;
        }

        return Accounts.Local.FirstOrDefault(account => account.LegacyIdentityId == key)
            ?? await Accounts.FirstOrDefaultAsync(account => account.LegacyIdentityId == key, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PortalAccount>> ListByClientAsync(Guid wmsClientId, bool includeDeactivated, CancellationToken cancellationToken) =>
        await ByClient(Accounts, wmsClientId, includeDeactivated).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<PortalAccount>> ListPendingInvitationsAsync(Guid? wmsClientId, CancellationToken cancellationToken) =>
        await PendingInvitations(Accounts, wmsClientId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<bool> AnyActiveWithRoleAsync(PortalRoleId roleId, CancellationToken cancellationToken) =>
        Accounts.AnyAsync(account => account.RoleId == roleId && account.Status != PortalAccountStatus.Deactivated, cancellationToken);

    public void Add(PortalAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        Accounts.Add(account);
    }

    /// <summary>Über alle Mandanten, ohne gelöschte (Index <c>normalized_email</c>).</summary>
    internal static IQueryable<PortalAccount> ByEmail(IQueryable<PortalAccount> accounts, string normalizedEmail) =>
        accounts.IgnoreQueryFilters().Where(account => !account.IsDeleted && account.NormalizedEmail == normalizedEmail);

    /// <summary>Konten eines Lagerkunden (Index <c>client_status</c>), begrenzt.</summary>
    internal static IQueryable<PortalAccount> ByClient(IQueryable<PortalAccount> accounts, Guid wmsClientId, bool includeDeactivated)
    {
        var query = accounts.Where(account => account.WmsClientId == wmsClientId);
        if (!includeDeactivated)
        {
            query = query.Where(account => account.Status != PortalAccountStatus.Deactivated);
        }

        return query.OrderBy(account => account.NormalizedEmail).ThenBy(account => account.Id).Take(PortalQueryLimits.MaxAccounts);
    }

    /// <summary>Eingeladene Konten (Index <c>client_status</c> bzw. <c>tenant_status</c>), begrenzt.</summary>
    internal static IQueryable<PortalAccount> PendingInvitations(IQueryable<PortalAccount> accounts, Guid? wmsClientId)
    {
        var query = accounts.Where(account => account.Status == PortalAccountStatus.Invited);
        if (wmsClientId is { } client)
        {
            query = query.Where(account => account.WmsClientId == client);
        }

        return query.OrderBy(account => account.NormalizedEmail).ThenBy(account => account.Id).Take(PortalQueryLimits.MaxAccounts);
    }
}

/// <summary>Portalrollen.</summary>
internal sealed class PortalRoleRepository(WarehouseDbContext context) : IPortalRoleRepository
{
    private DbSet<PortalRole> Roles => context.Set<PortalRole>();

    public async Task<PortalRole?> GetAsync(PortalRoleId id, CancellationToken cancellationToken) =>
        Roles.Local.FirstOrDefault(role => role.Id == id)
        ?? await Roles.FirstOrDefaultAsync(role => role.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<PortalRole>> ListAsync(bool includeInactive, CancellationToken cancellationToken) =>
        await List(Roles, includeInactive).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<PortalRole?> FindByLegacyIdAsync(int legacyId, CancellationToken cancellationToken) =>
        Roles.Local.FirstOrDefault(role => role.LegacyId == legacyId)
        ?? await Roles.FirstOrDefaultAsync(role => role.LegacyId == legacyId, cancellationToken).ConfigureAwait(false);

    public void Add(PortalRole role)
    {
        ArgumentNullException.ThrowIfNull(role);
        Roles.Add(role);
    }

    /// <summary>Rollen nach Nummer (Index <c>tenant_number</c>), begrenzt.</summary>
    internal static IQueryable<PortalRole> List(IQueryable<PortalRole> roles, bool includeInactive)
    {
        var query = includeInactive ? roles : roles.Where(role => role.IsActive);
        return query.OrderBy(role => role.Number).ThenBy(role => role.Id).Take(PortalQueryLimits.MaxRoles);
    }
}

/// <summary>Rechte je Lagerkunde.</summary>
internal sealed class PortalAccessRepository(WarehouseDbContext context) : IPortalAccessRepository
{
    private DbSet<PortalAccessProfile> Profiles => context.Set<PortalAccessProfile>();

    public async Task<PortalAccessProfile?> GetByClientAsync(Guid wmsClientId, CancellationToken cancellationToken) =>
        Profiles.Local.FirstOrDefault(profile => profile.WmsClientId == wmsClientId)
        ?? await ByClient(Profiles, wmsClientId).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public void Add(PortalAccessProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        Profiles.Add(profile);
    }

    /// <summary>Kopf mit Zeilen (Index <c>client</c>; Zeilen über den Fremdschlüssel).</summary>
    internal static IQueryable<PortalAccessProfile> ByClient(IQueryable<PortalAccessProfile> profiles, Guid wmsClientId) =>
        profiles.Include(profile => profile.Permissions).Where(profile => profile.WmsClientId == wmsClientId);
}

/// <summary>Einmal-Links.</summary>
internal sealed class PortalTokenRepository(WarehouseDbContext context) : IPortalTokenRepository
{
    private DbSet<PortalCredentialToken> Tokens => context.Set<PortalCredentialToken>();

    public async Task<PortalCredentialToken?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken)
    {
        if (!PortalTokenHash.IsValid(tokenHash))
        {
            return null;
        }

        return Tokens.Local.FirstOrDefault(token => token.TokenHash == tokenHash)
            ?? await ByHash(Tokens, tokenHash).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PortalCredentialToken>> ListOpenAsync(PortalAccountId accountId, PortalTokenPurpose purpose, CancellationToken cancellationToken)
    {
        var loaded = await Open(Tokens, accountId, purpose).ToListAsync(cancellationToken).ConfigureAwait(false);
        return loaded
            .Concat(Tokens.Local.Where(token => token.AccountId == accountId && token.Purpose == purpose))
            .Where(token => token.UsedAt is null && token.RevokedAt is null)
            .DistinctBy(token => token.Id)
            .ToList();
    }

    public void Add(PortalCredentialToken token)
    {
        ArgumentNullException.ThrowIfNull(token);
        Tokens.Add(token);
    }

    /// <summary>Über alle Mandanten (Index <c>token_hash</c>, eindeutig).</summary>
    internal static IQueryable<PortalCredentialToken> ByHash(IQueryable<PortalCredentialToken> tokens, string tokenHash) =>
        tokens.IgnoreQueryFilters().Where(token => token.TokenHash == tokenHash);

    /// <summary>Offene Links eines Kontos und Zwecks (Index <c>account_purpose_open</c>), begrenzt.</summary>
    internal static IQueryable<PortalCredentialToken> Open(IQueryable<PortalCredentialToken> tokens, PortalAccountId accountId, PortalTokenPurpose purpose) =>
        tokens
            .Where(token => token.AccountId == accountId && token.Purpose == purpose && token.UsedAt == null && token.RevokedAt == null)
            .OrderBy(token => token.CreatedAt)
            .ThenBy(token => token.Id)
            .Take(PortalQueryLimits.MaxPerAccount);
}

/// <summary>Portalsitzungen.</summary>
internal sealed class PortalSessionRepository(WarehouseDbContext context) : IPortalSessionRepository
{
    private DbSet<PortalSession> Sessions => context.Set<PortalSession>();

    public async Task<PortalSession?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken)
    {
        if (!PortalTokenHash.IsValid(tokenHash))
        {
            return null;
        }

        return Sessions.Local.FirstOrDefault(session => session.TokenHash == tokenHash)
            ?? await ByHash(Sessions, tokenHash).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PortalSession>> ListActiveAsync(PortalAccountId accountId, CancellationToken cancellationToken)
    {
        var loaded = await Active(Sessions, accountId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return loaded
            .Concat(Sessions.Local.Where(session => session.AccountId == accountId))
            .Where(session => session.EndedAt is null)
            .DistinctBy(session => session.Id)
            .ToList();
    }

    public void Add(PortalSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        Sessions.Add(session);
    }

    /// <summary>Über alle Mandanten (Index <c>token_hash</c>, eindeutig).</summary>
    internal static IQueryable<PortalSession> ByHash(IQueryable<PortalSession> sessions, string tokenHash) =>
        sessions.IgnoreQueryFilters().Where(session => session.TokenHash == tokenHash);

    /// <summary>Nicht beendete Sitzungen eines Kontos (Index <c>account_ended</c>), begrenzt.</summary>
    internal static IQueryable<PortalSession> Active(IQueryable<PortalSession> sessions, PortalAccountId accountId) =>
        sessions
            .Where(session => session.AccountId == accountId && session.EndedAt == null)
            .OrderBy(session => session.CreatedAt)
            .ThenBy(session => session.Id)
            .Take(PortalQueryLimits.MaxPerAccount);
}

/// <summary>Adressbuch.</summary>
internal sealed class PortalAddressRepository(WarehouseDbContext context) : IPortalAddressRepository
{
    private DbSet<PortalAddress> Addresses => context.Set<PortalAddress>();

    public async Task<PortalAddress?> GetAsync(Guid wmsClientId, PortalAddressId id, CancellationToken cancellationToken) =>
        Addresses.Local.FirstOrDefault(address => address.Id == id && address.WmsClientId == wmsClientId && !address.IsDeleted)
        ?? await ById(Addresses, wmsClientId, id).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public async Task<int> NextNumberAsync(Guid wmsClientId, CancellationToken cancellationToken)
    {
        var stored = await HighestNumber(Addresses, wmsClientId).MaxAsync(cancellationToken).ConfigureAwait(false) ?? 0;
        var local = Addresses.Local
            .Where(address => address.WmsClientId == wmsClientId)
            .Select(address => address.Number)
            .DefaultIfEmpty(0)
            .Max();
        return Math.Max(stored, local) + 1;
    }

    public async Task<PortalAddress?> FindByLegacyIdAsync(int legacyId, CancellationToken cancellationToken) =>
        Addresses.Local.FirstOrDefault(address => address.LegacyId == legacyId)
        ?? await Addresses.FirstOrDefaultAsync(address => address.LegacyId == legacyId, cancellationToken).ConfigureAwait(false);

    public void Add(PortalAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        Addresses.Add(address);
    }

    /// <summary>Adresse nur des Lagerkunden; eine fremde Id findet nichts (WR-P23).</summary>
    internal static IQueryable<PortalAddress> ById(IQueryable<PortalAddress> addresses, Guid wmsClientId, PortalAddressId id) =>
        addresses.Where(address => address.Id == id && address.WmsClientId == wmsClientId);

    /// <summary>Höchste Nummer je Lagerkunde (Index <c>client_number</c>).</summary>
    internal static IQueryable<int?> HighestNumber(IQueryable<PortalAddress> addresses, Guid wmsClientId) =>
        addresses.Where(address => address.WmsClientId == wmsClientId).Select(address => (int?)address.Number);
}

/// <summary>Portal-Einstellungen je Lagerkunde.</summary>
internal sealed class PortalClientSettingsRepository(WarehouseDbContext context) : IPortalClientSettingsRepository
{
    private DbSet<PortalClientSettings> Settings => context.Set<PortalClientSettings>();

    public async Task<PortalClientSettings?> GetByClientAsync(Guid wmsClientId, CancellationToken cancellationToken) =>
        Settings.Local.FirstOrDefault(settings => settings.WmsClientId == wmsClientId && !settings.IsDeleted)
        ?? await Settings.FirstOrDefaultAsync(settings => settings.WmsClientId == wmsClientId, cancellationToken).ConfigureAwait(false);

    public void Add(PortalClientSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Settings.Add(settings);
    }
}

/// <summary>Ausgangsliste.</summary>
internal sealed class PortalNotificationRepository(WarehouseDbContext context) : IPortalNotificationRepository
{
    private DbSet<PortalNotification> Notifications => context.Set<PortalNotification>();

    public async Task<IReadOnlyList<PortalNotification>> ListDueAsync(DateTimeOffset now, int take, CancellationToken cancellationToken) =>
        await Due(Notifications, now, take).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<PortalNotification?> GetAsync(PortalNotificationId id, CancellationToken cancellationToken) =>
        Notifications.Local.FirstOrDefault(notification => notification.Id == id)
        ?? await Notifications.FirstOrDefaultAsync(notification => notification.Id == id, cancellationToken).ConfigureAwait(false);

    public void Add(PortalNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);
        Notifications.Add(notification);
    }

    /// <summary>Fällige offene Benachrichtigungen, älteste zuerst (Index <c>due</c>), begrenzt.</summary>
    internal static IQueryable<PortalNotification> Due(IQueryable<PortalNotification> notifications, DateTimeOffset now, int take) =>
        notifications
            .Where(notification => notification.Status == PortalNotificationStatus.Pending && notification.NextAttemptAt <= now)
            .OrderBy(notification => notification.NextAttemptAt)
            .ThenBy(notification => notification.Id)
            .Take(Math.Clamp(take, 1, PortalQueryLimits.MaxNotificationBatch));
}
