using Helios.Modules.SystemAdmin.Application;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Tests.Application;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Users;

/// <summary>
/// Datenzugriff der Maske «Benutzer» im Speicher. Verhält sich wie der echte: Benutzer stehen
/// über den Firmen, Zuordnungen gehören zu einer Firma, logisch gelöschte Zeilen gelten als
/// nicht vorhanden. Welche Benutzer eine Firma sieht, bestimmt wie im echten Datenzugriff
/// <see cref="UserCompanyScope.From"/>.
/// </summary>
internal sealed class InMemoryUserAdminRepository(IDateTimeProvider clock, string actor = "a.admin") : IUserAdminRepository
{
    public List<User> Users { get; } = [];

    public List<Membership> Memberships { get; } = [];

    public List<Session> Sessions { get; } = [];

    /// <summary>Wie oft eine Abfrage für die Auswahllisten aufgerufen wurde (ein Aufruf = ein Datenbankzugriff).</summary>
    public int OptionQueries { get; private set; }

    /// <summary>Die Ids des letzten Aufrufs von <see cref="ListOptionRowsByIdsAsync"/>.</summary>
    public IReadOnlyCollection<UserId>? LastOptionIds { get; private set; }

    public Task<IReadOnlyList<UserOptionRow>> ListOptionRowsAsync(TenantId companyId, bool includeDeleted, CancellationToken cancellationToken)
    {
        OptionQueries++;
        IReadOnlyList<UserOptionRow> rows =
        [
            .. Users
                .Where(user => includeDeleted || !user.IsDeleted)
                .Select(user => (User: user, Membership: MembershipIn(user.Id, companyId)))
                .Where(pair => pair.Membership is not null)
                .Select(pair => new UserOptionRow(pair.User, true, pair.Membership!.DepartmentId)),
        ];
        return Task.FromResult(rows);
    }

    /// <summary>Wie die Datenbank: ohne bestimmte Reihenfolge, hier bewusst umgekehrt zur Anlage.</summary>
    public Task<IReadOnlyList<UserOptionRow>> ListOptionRowsByIdsAsync(
        IReadOnlyCollection<UserId> ids,
        TenantId companyId,
        CancellationToken cancellationToken)
    {
        OptionQueries++;
        LastOptionIds = ids;
        IReadOnlyList<UserOptionRow> rows =
        [
            .. Users
                .Where(user => ids.Contains(user.Id))
                .Reverse()
                .Select(user => MembershipIn(user.Id, companyId) is { } membership
                    ? new UserOptionRow(user, true, membership.DepartmentId)
                    : new UserOptionRow(user, false, null)),
        ];
        return Task.FromResult(rows);
    }

    public Task<IReadOnlyList<UserAdminRow>> ListAsync(TenantId companyId, CancellationToken cancellationToken)
    {
        IReadOnlyList<UserAdminRow> rows =
        [
            .. Users
                .Where(user => !user.IsDeleted)
                .Select(user => new UserAdminRow(user, ScopeOf(user.Id, companyId)))
                .Where(row => row.Scope.IsVisible),
        ];
        return Task.FromResult(rows);
    }

    public Task<UserAdminRow?> FindAsync(UserId id, TenantId companyId, CancellationToken cancellationToken)
    {
        var user = Users.FirstOrDefault(candidate => !candidate.IsDeleted && candidate.Id == id);
        if (user is null)
        {
            return Task.FromResult<UserAdminRow?>(null);
        }

        var scope = ScopeOf(id, companyId);
        return Task.FromResult<UserAdminRow?>(scope.IsVisible ? new UserAdminRow(user, scope) : null);
    }

    public Task<bool> IsUserNameTakenAsync(string normalizedUserName, UserId? except, CancellationToken cancellationToken) =>
        Task.FromResult(Users.Any(user =>
            !user.IsDeleted
            && string.Equals(user.NormalizedUserName, normalizedUserName, StringComparison.Ordinal)
            && (except is null || user.Id != except.Value)));

    public Task AddAsync(User user, CancellationToken cancellationToken)
    {
        Users.Add(user);
        return Task.CompletedTask;
    }

    public void Remove(User user) => user.MarkDeleted(clock.UtcNow, actor);

    public Task<IReadOnlyList<Session>> ListOpenSessionsAsync(UserId userId, CancellationToken cancellationToken)
    {
        IReadOnlyList<Session> result = [.. Sessions.Where(session => session.UserId == userId && session.EndedAt is null)];
        return Task.FromResult(result);
    }

    /// <summary>Die nicht gelöschte Zuordnung des Benutzers zu dieser Firma, sofern es eine gibt.</summary>
    private Membership? MembershipIn(UserId userId, TenantId companyId) =>
        Memberships.FirstOrDefault(membership =>
            !membership.IsDeleted && membership.UserId == userId && membership.TenantId == companyId.Value);

    private UserCompanyScope ScopeOf(UserId userId, TenantId companyId) =>
        UserCompanyScope.From(
            companyId,
            Memberships
                .Where(membership => !membership.IsDeleted && membership.UserId == userId)
                .Select(membership => (membership.TenantId, membership.IsAdministrator)));
}

/// <summary>Angemeldeter Benutzer mit vorgegebener Id, Firma und frei wählbaren Berechtigungen.</summary>
internal sealed class ActingUser(UserId id, TenantId? tenantId, params string[] permissions) : ICurrentUser
{
    private readonly HashSet<string> _permissions = new(permissions, StringComparer.Ordinal);

    public UserId? Id { get; } = id;

    public string? UserName => "a.admin";

    public TenantId? TenantId { get; } = tenantId;

    public bool IsAuthenticated => true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);
}

/// <summary>
/// Die Welt, in der die Tests der Maske «Benutzer» spielen: die eigene Firma, eine fremde
/// Firma und eine stehende Uhr. Benutzer, Zuordnungen und Sitzungen legen die Tests selbst an.
/// </summary>
internal sealed class UserAdminWorld
{
    public static readonly DateTimeOffset Start = new(2026, 11, 11, 8, 0, 0, TimeSpan.Zero);

    public UserAdminWorld()
    {
        Clock = new FixedClock(Start);
        Repository = new InMemoryUserAdminRepository(Clock);
    }

    public FixedClock Clock { get; }

    public InMemoryUserAdminRepository Repository { get; }

    /// <summary>Die Firma des Aufrufers.</summary>
    public TenantId Company { get; } = TenantId.New();

    public TenantId OtherCompany { get; } = TenantId.New();

    /// <summary>Verwalter der eigenen Firma mit allen Rechten der Maske, aber ohne das Kennzeichen «Administrator».</summary>
    public ICurrentUser Manager() =>
        new StubCurrentUser(
            Company,
            SystemAdminPermissions.Users.View,
            SystemAdminPermissions.Users.Edit,
            SystemAdminPermissions.Users.Delete);

    /// <summary>Wie <see cref="Manager"/>, zusätzlich mit dem Kennzeichen «Administrator».</summary>
    public ICurrentUser Administrator() =>
        new StubCurrentUser(
            Company,
            SystemAdminPermissions.Users.View,
            SystemAdminPermissions.Users.Edit,
            SystemAdminPermissions.Users.Delete,
            SystemAdminPermissions.Administrator);

    /// <summary>Verwalter mit allen Rechten der Maske, der selbst der Benutzer <paramref name="user"/> ist.</summary>
    public ICurrentUser ManagerBeing(User user) =>
        new ActingUser(
            user.Id,
            Company,
            SystemAdminPermissions.Users.View,
            SystemAdminPermissions.Users.Edit,
            SystemAdminPermissions.Users.Delete);

    /// <summary>Legt einen Benutzer ohne Zuordnung an.</summary>
    public User AddUser(string userName, string? firstName = null, string? lastName = null, string? email = null)
    {
        var user = User.Create(UserId.New(), userName, firstName, lastName, email);
        Repository.Users.Add(user);
        return user;
    }

    /// <summary>Legt einen Benutzer an und ordnet ihn der eigenen Firma zu.</summary>
    public User AddMember(string userName, string? firstName = null, string? lastName = null, bool isAdministrator = false)
    {
        var user = AddUser(userName, firstName, lastName);
        Assign(user, Company, isAdministrator);
        return user;
    }

    public Membership Assign(User user, TenantId company, bool isAdministrator = false)
    {
        var membership = Membership.Create(MembershipId.New(), user.Id, RoleId.New(), isAdministrator);
        membership.SetTenant(company);
        Repository.Memberships.Add(membership);
        return membership;
    }

    public Session OpenSession(User user, TenantId? company = null)
    {
        var session = Session.Start(
            SessionId.New(),
            user.Id,
            company ?? Company,
            new string('a', Session.TokenHashLength),
            Clock.UtcNow,
            TimeSpan.FromDays(7),
            "192.0.2.10",
            "xunit");
        Repository.Sessions.Add(session);
        return session;
    }
}

/// <summary>Befehle der Maske mit gültigen Vorgaben; die Tests ändern mit <c>with</c>, was sie prüfen.</summary>
internal static class UserSamples
{
    public static CreateUser Create(string userName = "n.neu") =>
        new(
            UserName: userName,
            FirstName: "Nina",
            LastName: "Neu",
            Initials: "NN",
            AbacusNumber: 4711,
            Email: "nina.neu@example.ch",
            Phone: "+41 31 000 00 00",
            Fax: "+41 31 000 00 01",
            Website: "https://example.ch",
            Street: "Musterweg 1",
            PostalCode: "3000",
            City: "Bern",
            JobFunction: "Disponentin",
            ManagementLevel: "Mitglied des Kaders",
            LanguageCode: "de-CH",
            WorkLanguageCode: "fr-CH",
            IsLocked: false,
            IsFieldStaff: true,
            CanTransferOrders: false,
            IsMiddleman: true,
            CanLockCustomers: false,
            CanEditInvoiceValueDate: true);

    /// <summary>Änderungsbefehl, der den Benutzer so lässt, wie er ist.</summary>
    public static UpdateUser Update(User user) =>
        new(
            Id: user.Id.Value,
            ExpectedVersion: user.Version,
            UserName: user.UserName,
            FirstName: user.FirstName,
            LastName: user.LastName,
            Initials: user.Initials,
            AbacusNumber: user.AbacusNumber,
            Email: user.Email,
            Phone: user.Phone,
            Fax: user.Fax,
            Website: user.Website,
            Street: user.Street,
            PostalCode: user.PostalCode,
            City: user.City,
            JobFunction: user.JobFunction,
            ManagementLevel: user.ManagementLevel,
            LanguageCode: user.LanguageCode,
            WorkLanguageCode: user.WorkLanguageCode,
            IsLocked: user.IsLocked,
            IsFieldStaff: user.IsFieldStaff,
            CanTransferOrders: user.CanTransferOrders,
            IsMiddleman: user.IsMiddleman,
            CanLockCustomers: user.CanLockCustomers,
            CanEditInvoiceValueDate: user.CanEditInvoiceValueDate);
}
