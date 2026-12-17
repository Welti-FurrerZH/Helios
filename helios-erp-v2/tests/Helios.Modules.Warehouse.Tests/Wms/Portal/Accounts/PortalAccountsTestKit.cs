#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Portal;
using Helios.Shared.Application.Security;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Security;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Accounts;

/// <summary>Uhr mit verstellbarem Zeitpunkt.</summary>
internal sealed class AccountsClock(DateTimeOffset utcNow) : IDateTimeProvider
{
    public DateTimeOffset UtcNow { get; set; } = utcNow;

    public DateOnly Today => DateOnly.FromDateTime(UtcNow.UtcDateTime);

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.Utc;

    public DateTimeOffset NowInSwitzerland => UtcNow;
}

/// <summary>Interner Helios-Benutzer mit Mandant und festen Rechten.</summary>
internal sealed class AccountsAdminUser(Guid tenantId, params string[] permissions) : ICurrentUser
{
    public UserId? Id { get; } = new UserId(Guid.Parse("0190a000-0000-7000-8000-00000000aa01"));

    public string? UserName => "disponent";

    public TenantId? TenantId { get; } = new TenantId(tenantId);

    public bool IsAuthenticated => true;

    public IReadOnlyCollection<string> Permissions { get; } = permissions;

    public bool HasPermission(string permission) => Permissions.Contains(permission);
}

/// <summary>
/// Konten, Rollen, Rechte, Sitzungen, Links, Ausgangsliste und Protokoll im Speicher, mit Mandant wie die Umsetzung
/// (<see cref="IPortalAccountStore"/>) und zusätzlich als Repositories des Portal-Kerns für die interne Verwaltung.
/// </summary>
internal sealed class MemoryPortalStore :
    IPortalAccountStore,
    IPortalAccountRepository,
    IPortalRoleRepository,
    IPortalAccessRepository,
    IPortalClientSettingsRepository
{
    public List<PortalAccount> Accounts { get; } = [];

    public List<PortalRole> Roles { get; } = [];

    public List<PortalAccessProfile> Profiles { get; } = [];

    public List<PortalClientSettings> Settings { get; } = [];

    public List<PortalSession> Sessions { get; } = [];

    public List<PortalCredentialToken> Tokens { get; } = [];

    public List<PortalNotification> Notifications { get; } = [];

    public List<PortalEvent> Events { get; } = [];

    /// <summary>Lagerkunden: Id → (Nummer, Name, gelöscht).</summary>
    public Dictionary<Guid, (int Number, string Name, bool IsDeleted)> Clients { get; } = [];

    /// <summary>Mandant der internen Repositories (Mandant des angemeldeten Benutzers).</summary>
    public Guid RepositoryTenant { get; set; }

    public int Saves { get; private set; }

    /// <summary>So viele der nächsten Speicherungen scheitern mit einem Versionskonflikt.</summary>
    public int FailNextSaves { get; set; }

    public int Reads { get; private set; }

    // ----- IPortalAccountStore -----

    public Task<PortalAccount?> FindAccountByEmailAsync(string normalizedEmail, CancellationToken ct)
    {
        Reads++;
        var email = PortalAccount.Normalize(normalizedEmail);
        return Task.FromResult(Accounts.FirstOrDefault(account => !account.IsDeleted && account.NormalizedEmail == email));
    }

    public Task<bool> IsEmailTakenAsync(string normalizedEmail, PortalAccountId? exceptAccountId, CancellationToken ct) =>
        Task.FromResult(Accounts.Any(account => !account.IsDeleted && account.NormalizedEmail == normalizedEmail && account.Id != exceptAccountId));

    public Task<PortalAccount?> GetAccountAsync(Guid tenantId, PortalAccountId accountId, CancellationToken ct) =>
        Task.FromResult(Accounts.FirstOrDefault(account => account.Id == accountId && account.TenantId == tenantId && !account.IsDeleted));

    public Task<IReadOnlyList<PortalAccount>> ListAccountsAsync(Guid tenantId, Guid wmsClientId, bool includeDeactivated, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PortalAccount>>(Accounts
            .Where(account => account.TenantId == tenantId && account.WmsClientId == wmsClientId
                && (includeDeactivated || account.Status != PortalAccountStatus.Deactivated))
            .ToList());

    public void AddAccount(Guid tenantId, PortalAccount account)
    {
        ((ITenantStamp)account).SetTenant(tenantId);
        Accounts.Add(account);
    }

    public Task<PortalRole?> GetRoleAsync(Guid tenantId, PortalRoleId roleId, CancellationToken ct) =>
        Task.FromResult(Roles.FirstOrDefault(role => role.Id == roleId && role.TenantId == tenantId));

    public Task<IReadOnlyList<PortalRole>> ListRolesAsync(Guid tenantId, bool includeInactive, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PortalRole>>(Roles
            .Where(role => role.TenantId == tenantId && (includeInactive || role.IsActive))
            .OrderBy(role => role.Number)
            .ToList());

    public Task<IReadOnlySet<string>> GetFunctionsAsync(Guid tenantId, Guid wmsClientId, PortalRoleId roleId, CancellationToken ct)
    {
        var profile = Profiles.FirstOrDefault(entry => entry.TenantId == tenantId && entry.WmsClientId == wmsClientId);
        return Task.FromResult(profile?.EnabledFunctions(roleId) ?? (IReadOnlySet<string>)new HashSet<string>());
    }

    public Task<PortalClientGate?> GetClientGateAsync(Guid tenantId, Guid wmsClientId, CancellationToken ct)
    {
        if (!Clients.TryGetValue(wmsClientId, out var client))
        {
            return Task.FromResult<PortalClientGate?>(null);
        }

        var enabled = Settings.FirstOrDefault(entry => entry.TenantId == tenantId && entry.WmsClientId == wmsClientId)?.IsEnabled ?? false;
        return Task.FromResult<PortalClientGate?>(new PortalClientGate(wmsClientId, client.Number, client.Name, client.IsDeleted, enabled));
    }

    public Task<PortalSession?> FindSessionAsync(string tokenHash, CancellationToken ct)
    {
        Reads++;
        return Task.FromResult(Sessions.FirstOrDefault(session => session.TokenHash == tokenHash));
    }

    public Task<PortalSession?> GetSessionAsync(Guid tenantId, PortalSessionId sessionId, CancellationToken ct) =>
        Task.FromResult(Sessions.FirstOrDefault(session => session.Id == sessionId && session.TenantId == tenantId));

    public Task<IReadOnlyList<PortalSession>> ListOpenSessionsAsync(Guid tenantId, PortalAccountId accountId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PortalSession>>(Sessions
            .Where(session => session.TenantId == tenantId && session.AccountId == accountId && session.EndedAt is null)
            .ToList());

    public Task<IReadOnlyList<PortalSession>> ListOpenSessionsOfClientAsync(Guid tenantId, Guid wmsClientId, CancellationToken ct)
    {
        var ids = Accounts.Where(account => account.TenantId == tenantId && account.WmsClientId == wmsClientId).Select(account => account.Id).ToHashSet();
        return Task.FromResult<IReadOnlyList<PortalSession>>(Sessions
            .Where(session => session.TenantId == tenantId && ids.Contains(session.AccountId) && session.EndedAt is null)
            .ToList());
    }

    public void AddSession(PortalSession session) => Sessions.Add(session);

    public Task<PortalCredentialToken?> FindTokenAsync(string tokenHash, CancellationToken ct) =>
        Task.FromResult(Tokens.FirstOrDefault(token => token.TokenHash == tokenHash));

    public Task<IReadOnlyList<PortalCredentialToken>> ListOpenTokensAsync(
        Guid tenantId,
        PortalAccountId accountId,
        PortalTokenPurpose? purpose,
        CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PortalCredentialToken>>(Tokens
            .Where(token => token.TenantId == tenantId && token.AccountId == accountId && token.UsedAt is null && token.RevokedAt is null
                && (purpose is null || token.Purpose == purpose))
            .ToList());

    public void AddToken(PortalCredentialToken token) => Tokens.Add(token);

    public Task<IReadOnlySet<PortalAccountId>> ListAccountsWithOpenInvitationAsync(
        Guid tenantId,
        IReadOnlyCollection<PortalAccountId> accountIds,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var withLink = Tokens
            .Where(token => token.TenantId == tenantId && token.Purpose == PortalTokenPurpose.Invitation && token.IsUsable(now))
            .Select(token => token.AccountId);
        var withMail = Notifications
            .Where(notification => notification.TenantId == tenantId && notification.Kind == PortalNotificationKind.Invitation
                && notification.Status == PortalNotificationStatus.Pending && notification.AccountId is not null)
            .Select(notification => notification.AccountId!.Value);
        return Task.FromResult<IReadOnlySet<PortalAccountId>>(withLink.Concat(withMail).Where(accountIds.Contains).ToHashSet());
    }

    public Task<IReadOnlyList<PortalNotification>> ListOpenAccountNotificationsAsync(
        Guid tenantId,
        Guid wmsClientId,
        PortalAccountId? accountId,
        CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PortalNotification>>(Notifications
            .Where(notification => notification.TenantId == tenantId && notification.WmsClientId == wmsClientId
                && notification.Kind is PortalNotificationKind.Invitation or PortalNotificationKind.PasswordReset or PortalNotificationKind.PasswordChanged
                && notification.Status is PortalNotificationStatus.Pending or PortalNotificationStatus.Failed
                && (accountId is null || notification.AccountId == accountId))
            .ToList());

    public void AddNotification(PortalNotification notification) => Notifications.Add(notification);

    public Task<int> CountEventsSinceAsync(Guid tenantId, PortalAccountId accountId, string kind, DateTimeOffset since, CancellationToken ct) =>
        Task.FromResult(Events.Count(entry => entry.TenantId == tenantId && entry.AccountId == accountId.Value && entry.Kind == kind && entry.At >= since));

    public Task<IReadOnlyList<PortalEvent>> ListEventsAsync(Guid tenantId, PortalAccountId accountId, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PortalEvent>>(Events
            .Where(entry => entry.TenantId == tenantId && entry.AccountId == accountId.Value)
            .OrderByDescending(entry => entry.At)
            .Take(take)
            .ToList());

    public void AddEvent(PortalEvent portalEvent) => Events.Add(portalEvent);

    public Task SaveChangesAsync(CancellationToken ct)
    {
        if (FailNextSaves > 0)
        {
            FailNextSaves--;
            throw new ConcurrencyConflictException("PortalAccount", Guid.Empty);
        }

        Saves++;
        return Task.CompletedTask;
    }

    public Task ReloadAsync(PortalAccount account, CancellationToken ct) => Task.CompletedTask;

    // ----- Repositories des Portal-Kerns (Mandant des Benutzers) -----

    Task<PortalAccount?> IPortalAccountRepository.GetAsync(PortalAccountId id, CancellationToken cancellationToken) =>
        GetAccountAsync(RepositoryTenant, id, cancellationToken);

    Task<PortalAccount?> IPortalAccountRepository.FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        FindAccountByEmailAsync(normalizedEmail, cancellationToken);

    Task<PortalAccount?> IPortalAccountRepository.FindByLegacyIdentityIdAsync(string legacyIdentityId, CancellationToken cancellationToken) =>
        Task.FromResult(Accounts.FirstOrDefault(account => account.LegacyIdentityId == legacyIdentityId));

    Task<IReadOnlyList<PortalAccount>> IPortalAccountRepository.ListByClientAsync(Guid wmsClientId, bool includeDeactivated, CancellationToken cancellationToken) =>
        ListAccountsAsync(RepositoryTenant, wmsClientId, includeDeactivated, cancellationToken);

    Task<IReadOnlyList<PortalAccount>> IPortalAccountRepository.ListPendingInvitationsAsync(Guid? wmsClientId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PortalAccount>>(Accounts
            .Where(account => account.TenantId == RepositoryTenant && account.Status == PortalAccountStatus.Invited
                && (wmsClientId is null || account.WmsClientId == wmsClientId))
            .ToList());

    Task<bool> IPortalAccountRepository.AnyActiveWithRoleAsync(PortalRoleId roleId, CancellationToken cancellationToken) =>
        Task.FromResult(Accounts.Any(account => account.TenantId == RepositoryTenant && account.RoleId == roleId
            && account.Status != PortalAccountStatus.Deactivated));

    void IPortalAccountRepository.Add(PortalAccount account) => AddAccount(RepositoryTenant, account);

    Task<PortalRole?> IPortalRoleRepository.GetAsync(PortalRoleId id, CancellationToken cancellationToken) =>
        GetRoleAsync(RepositoryTenant, id, cancellationToken);

    Task<IReadOnlyList<PortalRole>> IPortalRoleRepository.ListAsync(bool includeInactive, CancellationToken cancellationToken) =>
        ListRolesAsync(RepositoryTenant, includeInactive, cancellationToken);

    Task<PortalRole?> IPortalRoleRepository.FindByLegacyIdAsync(int legacyId, CancellationToken cancellationToken) =>
        Task.FromResult(Roles.FirstOrDefault(role => role.LegacyId == legacyId));

    void IPortalRoleRepository.Add(PortalRole role)
    {
        ((ITenantStamp)role).SetTenant(RepositoryTenant);
        Roles.Add(role);
    }

    Task<PortalAccessProfile?> IPortalAccessRepository.GetByClientAsync(Guid wmsClientId, CancellationToken cancellationToken) =>
        Task.FromResult(Profiles.FirstOrDefault(profile => profile.TenantId == RepositoryTenant && profile.WmsClientId == wmsClientId));

    void IPortalAccessRepository.Add(PortalAccessProfile profile)
    {
        ((ITenantStamp)profile).SetTenant(RepositoryTenant);
        Profiles.Add(profile);
    }

    Task<PortalClientSettings?> IPortalClientSettingsRepository.GetByClientAsync(Guid wmsClientId, CancellationToken cancellationToken) =>
        Task.FromResult(Settings.FirstOrDefault(entry => entry.TenantId == RepositoryTenant && entry.WmsClientId == wmsClientId));

    void IPortalClientSettingsRepository.Add(PortalClientSettings settings)
    {
        ((ITenantStamp)settings).SetTenant(RepositoryTenant);
        Settings.Add(settings);
    }
}

/// <summary>Bausteine der Tests von Anmeldung, Konten und Rechten: ein Mandant, ein Lagerkunde, zwei Rollen.</summary>
internal sealed class PortalAccountsTestKit
{
    public static readonly Guid TenantId = Guid.Parse("0190a000-0000-7000-8000-0000000002a1");
    public static readonly Guid OtherTenantId = Guid.Parse("0190a000-0000-7000-8000-0000000002a2");
    public static readonly Guid ClientId = Guid.Parse("0190a000-0000-7000-8000-0000000002c1");
    public static readonly Guid OtherClientId = Guid.Parse("0190a000-0000-7000-8000-0000000002c2");

    /// <summary>Dienstag, 15.12.2026, 09:00 Schweizer Zeit.</summary>
    public static readonly DateTimeOffset Now = new(2026, 12, 15, 8, 0, 0, TimeSpan.Zero);

    /// <summary>Erfundenes Passwort der Tests (erfüllt die Regel: 12 Zeichen, nicht die E-Mail).</summary>
    public const string Password = "Lagerhalle-Sonne-42";

    public PortalAccountsTestKit()
    {
        Store.RepositoryTenant = TenantId;
        Store.Clients[ClientId] = (4711, "Muster Logistik AG", false);
        Store.Clients[OtherClientId] = (4712, "Andere AG", false);

        AdminRole = Role(1, "Administrator");
        UserRole = Role(2, "Benutzer");
        EnablePortal(ClientId);
        EnablePortal(OtherClientId);
        Grant(ClientId, AdminRole, PortalFunctions.All.Select(function => function.Key).ToArray());
        Grant(ClientId, UserRole, PortalFunctions.OrdersRead, PortalFunctions.UsersList, PortalFunctions.UsersRead);
    }

    public MemoryPortalStore Store { get; } = new();

    public AccountsClock Clock { get; } = new(Now);

    public PortalSettings Settings { get; } = new() { PublicBaseUrl = "https://portal.example.test" };

    /// <summary>Echter Hash über PBKDF2 mit wenigen Runden (nur für Tests).</summary>
    public IPortalPasswordHasher Hasher { get; } = new PortalPasswordHasher(new Pbkdf2PasswordHasher(1_000));

    public PortalRequestContext Context { get; } = new();

    public IPortalAccessGuard Guard => new PortalAccessGuard(Context);

    public PortalRole AdminRole { get; }

    public PortalRole UserRole { get; }

    public static PortalContactData Contact(string first = "Anna", string last = "Muster") =>
        new(first, last, "Hauptstrasse 1", "8000", "Zürich", "ZH", "044 000 00 00", string.Empty, "de");

    public PortalRole Role(int number, string name)
    {
        var role = PortalRole.Create(number, name, string.Empty, null);
        ((ITenantStamp)role).SetTenant(TenantId);
        Store.Roles.Add(role);
        return role;
    }

    public void EnablePortal(Guid clientId, bool enabled = true)
    {
        var settings = Store.Settings.FirstOrDefault(entry => entry.WmsClientId == clientId);
        if (settings is null)
        {
            settings = PortalClientSettings.Create(clientId);
            ((ITenantStamp)settings).SetTenant(TenantId);
            Store.Settings.Add(settings);
        }

        settings.Update(enabled, [], null, false);
    }

    public void Grant(Guid clientId, PortalRole role, params string[] functions)
    {
        var profile = Store.Profiles.FirstOrDefault(entry => entry.WmsClientId == clientId);
        if (profile is null)
        {
            profile = PortalAccessProfile.Create(clientId);
            ((ITenantStamp)profile).SetTenant(TenantId);
            Store.Profiles.Add(profile);
        }

        foreach (var function in functions)
        {
            profile.Set(role.Id, function, true);
        }
    }

    /// <summary>Ein Konto des Lagerkunden; mit Passwort «aktiv», sonst «eingeladen».</summary>
    public PortalAccount Account(
        string email,
        PortalRole? role = null,
        bool withPassword = true,
        bool isMain = false,
        Guid? clientId = null,
        Guid? tenantId = null)
    {
        var account = PortalAccount.Invite(clientId ?? ClientId, (role ?? UserRole).Id, email, Contact(), isMain, Now.AddDays(-30), "test");
        ((ITenantStamp)account).SetTenant(tenantId ?? TenantId);
        if (withPassword)
        {
            account.SetPassword(Hasher.Hash(Password), Now.AddDays(-29));
        }

        Store.Accounts.Add(account);
        return account;
    }

    /// <summary>Eine laufende Sitzung des Kontos; liefert das Token für das Cookie.</summary>
    public (string Token, PortalSession Session) Session(PortalAccount account, DateTimeOffset? at = null)
    {
        var (token, hash) = SessionTokens.Create();
        var session = PortalSession.Start(account.TenantId, account.Id, hash, at ?? Now, Settings.SessionAbsoluteLifetime, "127.0.0.1", "Test");
        Store.Sessions.Add(session);
        return (token, session);
    }

    /// <summary>Ein offener Einmal-Link des Kontos; liefert das Token für die Mail.</summary>
    public (string Token, PortalCredentialToken Link) Link(PortalAccount account, PortalTokenPurpose purpose, DateTimeOffset? at = null)
    {
        var (token, hash) = SessionTokens.Create();
        var link = PortalCredentialToken.Issue(account.TenantId, account.Id, purpose, hash, at ?? Now, Settings.TokenLifetimes(), "test");
        Store.Tokens.Add(link);
        return (token, link);
    }

    /// <summary>Meldet das Konto im Portal-Kontext an (wie das Anmeldeschema).</summary>
    public PortalPrincipal SignInAs(PortalAccount account)
    {
        var functions = Store.Profiles.First(entry => entry.WmsClientId == account.WmsClientId).EnabledFunctions(account.RoleId);
        var principal = new PortalPrincipal(
            account.Id, account.TenantId, account.WmsClientId, 4711, account.RoleId, account.Email, "de", PortalSessionId.New(), functions, account.IsMainAccount);
        Context.Set(principal);
        return principal;
    }

    /// <summary>Code des ersten Fehlers, wie ihn die Antwort zeigt (Metadatum <c>code</c>).</summary>
    public static string? CodeOf(FluentResults.IResultBase result) =>
        result.Errors.OfType<Helios.Shared.Application.Errors.Error>().FirstOrDefault() is { } error
            ? error.Metadata.TryGetValue(Helios.Shared.Application.Errors.Error.CodeMetadataKey, out var code) ? code.ToString() : error.Code
            : null;

    public IReadOnlyList<string> EventKinds(PortalAccount account) =>
        Store.Events.Where(entry => entry.AccountId == account.Id.Value).Select(entry => entry.Kind).ToList();
}
#endif
