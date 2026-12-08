using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Security;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Application;

/// <summary>
/// Datenzugriff der Anmeldung im Speicher. Verhält sich wie der echte Speicher: Rolle,
/// Zuordnung und Bereich gehören zu einer Firma und werden nur für diese Firma gefunden;
/// logisch gelöschte Zeilen gelten als nicht vorhanden.
/// </summary>
internal sealed class FakeIdentityStore : IIdentityStore
{
    public List<Company> Companies { get; } = [];

    public List<User> Users { get; } = [];

    public List<Membership> Memberships { get; } = [];

    public List<Role> Roles { get; } = [];

    public List<Department> Departments { get; } = [];

    public List<Session> Sessions { get; } = [];

    /// <summary>Anzahl der Aufrufe von <see cref="SaveChangesAsync"/>.</summary>
    public int SaveCount { get; private set; }

    /// <summary>Anzahl der Aufrufe von <see cref="FindSessionDepartmentAsync"/>.</summary>
    public int DepartmentReads { get; private set; }

    /// <summary>Anzahl aller Aufrufe über <see cref="IIdentityStore"/>, gleich welcher Methode.</summary>
    public int Calls { get; private set; }

    public Task<IReadOnlyList<Company>> ListLoginCompaniesAsync(CancellationToken cancellationToken)
    {
        Calls++;
        IReadOnlyList<Company> result =
        [
            .. Companies
                .Where(company => !company.IsDeleted && company.IsLoginAllowed)
                .OrderBy(company => company.Name, StringComparer.Ordinal),
        ];
        return Task.FromResult(result);
    }

    public Task<Company?> GetCompanyAsync(TenantId companyId, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(Companies.FirstOrDefault(company => !company.IsDeleted && company.Id == companyId));
    }

    public Task<User?> FindUserByNameAsync(string normalizedUserName, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(Users.FirstOrDefault(user =>
            !user.IsDeleted && string.Equals(user.NormalizedUserName, normalizedUserName, StringComparison.Ordinal)));
    }

    public Task<User?> GetUserAsync(UserId userId, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(Users.FirstOrDefault(user => !user.IsDeleted && user.Id == userId));
    }

    public Task ReloadAsync(User user, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Membership>> ListMembershipsAsync(UserId userId, CancellationToken cancellationToken)
    {
        Calls++;
        IReadOnlyList<Membership> result = [.. Memberships.Where(membership => !membership.IsDeleted && membership.UserId == userId)];
        return Task.FromResult(result);
    }

    public Task<Membership?> FindMembershipAsync(UserId userId, TenantId companyId, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(Memberships.FirstOrDefault(membership =>
            !membership.IsDeleted && membership.TenantId == companyId.Value && membership.UserId == userId));
    }

    public Task<Role?> GetRoleAsync(RoleId roleId, TenantId companyId, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(Roles.FirstOrDefault(role =>
            !role.IsDeleted && role.TenantId == companyId.Value && role.Id == roleId));
    }

    public Task<SessionDepartmentData?> FindSessionDepartmentAsync(
        DepartmentId departmentId,
        TenantId companyId,
        CancellationToken cancellationToken)
    {
        Calls++;
        DepartmentReads++;
        var department = Departments.FirstOrDefault(entry =>
            !entry.IsDeleted && entry.TenantId == companyId.Value && entry.Id == departmentId);
        return Task.FromResult(department is null
            ? null
            : new SessionDepartmentData(department.Id, department.Number, department.Abbreviation, department.Name, department.SavePath));
    }

    public Task AddSessionAsync(Session session, CancellationToken cancellationToken)
    {
        Calls++;
        Sessions.Add(session);
        return Task.CompletedTask;
    }

    public Task<Session?> FindSessionByTokenHashAsync(string tokenHash, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(Sessions.FirstOrDefault(session =>
            string.Equals(session.TokenHash, tokenHash, StringComparison.Ordinal)));
    }

    public Task<Session?> GetSessionAsync(SessionId sessionId, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(Sessions.FirstOrDefault(session => session.Id == sessionId));
    }

    public Task<IReadOnlyList<Session>> ListOpenSessionsAsync(UserId userId, CancellationToken cancellationToken)
    {
        Calls++;
        IReadOnlyList<Session> result = [.. Sessions.Where(session => session.UserId == userId && session.EndedAt is null)];
        return Task.FromResult(result);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        Calls++;
        SaveCount++;
        return Task.CompletedTask;
    }
}

/// <summary>
/// Durchschaubarer Ersatz für den Passwort-Hash: «v2:» + Passwort ist der aktuelle Hash,
/// «v1:» + Passwort ein veralteter, der noch gilt, aber ersetzt werden soll.
/// </summary>
internal sealed class FakePasswordHasher : IPasswordHasher
{
    public const string CurrentPrefix = "v2:";
    public const string LegacyPrefix = "v1:";

    /// <summary>Anzahl der Prüfungen gegen einen vorhandenen Hash.</summary>
    public int VerifyCount { get; private set; }

    /// <summary>Anzahl der Scheinprüfungen ohne Hash.</summary>
    public int VerifyAgainstNothingCount { get; private set; }

    public static string Current(string password) => CurrentPrefix + password;

    public static string Legacy(string password) => LegacyPrefix + password;

    public string Hash(string password) => Current(password);

    public PasswordVerification Verify(string passwordHash, string password)
    {
        VerifyCount++;

        if (string.Equals(passwordHash, Current(password), StringComparison.Ordinal))
        {
            return new PasswordVerification(Succeeded: true, NeedsRehash: false);
        }

        if (string.Equals(passwordHash, Legacy(password), StringComparison.Ordinal))
        {
            return new PasswordVerification(Succeeded: true, NeedsRehash: true);
        }

        return new PasswordVerification(Succeeded: false, NeedsRehash: false);
    }

    public void VerifyAgainstNothing(string password) => VerifyAgainstNothingCount++;
}

/// <summary>Uhr, die stehen bleibt, bis der Test sie stellt.</summary>
internal sealed class FixedClock(DateTimeOffset utcNow) : IDateTimeProvider
{
    public DateTimeOffset UtcNow { get; set; } = utcNow;

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    public DateTimeOffset NowInSwitzerland => TimeZoneInfo.ConvertTime(UtcNow, SwissTimeZone);

    public DateOnly Today => DateOnly.FromDateTime(NowInSwitzerland.DateTime);

    public void Advance(TimeSpan duration) => UtcNow = UtcNow.Add(duration);
}

/// <summary>Angemeldeter Benutzer mit frei wählbarer Firma und frei wählbaren Berechtigungen.</summary>
internal sealed class StubCurrentUser(TenantId? tenantId, params string[] permissions) : ICurrentUser
{
    private readonly HashSet<string> _permissions = new(permissions, StringComparer.Ordinal);

    public UserId? Id { get; } = UserId.New();

    public string? UserName => "a.admin";

    public TenantId? TenantId { get; } = tenantId;

    public bool IsAuthenticated => true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);
}

/// <summary>
/// Die Welt, in der die Tests der Anmeldung spielen: eine Firma (Anmeldung erlaubt), eine
/// Rolle mit vollem Zugriff auf die Maske «Currency» und Lesezugriff auf die Maske «User»,
/// der Benutzer «m.muster» mit Passwort und seine Zuordnung zur Firma.
/// </summary>
internal sealed class IdentityWorld
{
    public const string UserName = "m.muster";
    public const string Password = "Sommer-2026-Bern";
    public const string CompanyName = "Muster Transport AG";
    public const string RoleName = "Disposition";
    public const string CurrencyScreen = "Currency";
    public const string UserScreen = "User";
    public const string ClientAddress = "192.0.2.10";
    public const string UserAgent = "xunit";

    public static readonly DateTimeOffset Start = new(2026, 11, 11, 8, 0, 0, TimeSpan.Zero);

    /// <summary>«Berechtigt», «Sichtbar» und «Nur Lesen».</summary>
    public static readonly AccessRights ReadOnlyRights = new(IsEnabled: true, IsVisible: true, IsReadOnly: true, CanDelete: false);

    public IdentityWorld()
    {
        Company = AddCompany(CompanyName);
        Role = AddRole(Company, RoleName, (CurrencyScreen, AccessRights.Full), (UserScreen, ReadOnlyRights));
        User = AddUser(UserName, Password, "Max", "Muster");
        Membership = AddMembership(User, Company, Role);
    }

    public FakeIdentityStore Store { get; } = new();

    public FakePasswordHasher Hasher { get; } = new();

    public FixedClock Clock { get; } = new(Start);

    public AuthOptions Options { get; } = new();

    public SessionContext SessionContext { get; } = new();

    public Company Company { get; }

    public Role Role { get; }

    public User User { get; }

    public Membership Membership { get; }

    public Company AddCompany(string name, bool isLoginAllowed = true)
    {
        var company = Company.Create(TenantId.New(), name, isLoginAllowed);
        Store.Companies.Add(company);
        return company;
    }

    public Role AddRole(Company company, string name, params (string ScreenKey, AccessRights Rights)[] access)
    {
        var role = Role.Create(RoleId.New(), name, description: null);
        role.SetTenant(company.Id);
        foreach (var (screenKey, rights) in access)
        {
            role.SetAccess(screenKey, rights);
        }

        Store.Roles.Add(role);
        return role;
    }

    /// <summary>Legt einen Benutzer an; ohne <paramref name="password"/> hat er noch kein Passwort.</summary>
    public User AddUser(
        string userName,
        string? password = Password,
        string? firstName = null,
        string? lastName = null,
        bool mustChangePassword = false)
    {
        var user = User.Create(UserId.New(), userName, firstName, lastName, email: null);
        if (password is not null)
        {
            user.SetPassword(FakePasswordHasher.Current(password), mustChangePassword, Clock.UtcNow);
        }

        Store.Users.Add(user);
        return user;
    }

    public Membership AddMembership(User user, Company company, Role role, bool isAdministrator = false)
    {
        var membership = Membership.Create(MembershipId.New(), user.Id, role.Id, isAdministrator);
        membership.SetTenant(company.Id);
        Store.Memberships.Add(membership);
        return membership;
    }

    /// <summary>Legt einen Bereich der Firma an; ohne <paramref name="savePath"/> hat er kein eigenes Verzeichnis.</summary>
    public Department AddDepartment(Company company, int number, string abbreviation, string name, string? savePath = null)
    {
        var department = Department.Create(
            DepartmentId.New(),
            new DepartmentSettings(number, abbreviation, name, SavePath: savePath));
        department.SetTenant(company.Id);
        Store.Departments.Add(department);
        return department;
    }

    /// <summary>Legt unmittelbar eine offene Sitzung an, ohne den Weg über die Anmeldung.</summary>
    public (Session Session, string Token) OpenSession(User? user = null, Company? company = null)
    {
        var (token, tokenHash) = SessionTokens.Create();
        var session = Session.Start(
            SessionId.New(),
            (user ?? User).Id,
            (company ?? Company).Id,
            tokenHash,
            Clock.UtcNow,
            Options.SessionAbsoluteLifetime,
            ClientAddress,
            UserAgent);
        Store.Sessions.Add(session);
        return (session, token);
    }

    /// <summary>Legt eine offene Sitzung an und macht sie zur Sitzung der laufenden Anfrage.</summary>
    public async Task<(Session Session, string Token)> EnterSessionAsync(User? user = null, Company? company = null)
    {
        var (session, token) = OpenSession(user, company);
        var principal = await CreateAuthenticator().BuildPrincipalAsync(session, Clock.UtcNow, CancellationToken.None)
            ?? throw new InvalidOperationException("Die Testwelt lässt für diesen Benutzer keine Sitzung zu.");
        SessionContext.Set(principal);
        return (session, token);
    }

    public SessionAuthenticator CreateAuthenticator() => new(Store, Clock, Options);

    public SignInHandler CreateSignInHandler() => new(Store, Hasher, CreateAuthenticator(), Clock, Options);

    public SignIn SignInCommand(string userName = UserName, string password = Password, Guid? companyId = null) =>
        new(userName, password, companyId ?? Company.Id.Value, ClientAddress, UserAgent);
}

/// <summary>Von Hand zusammengestellte Sitzungen für Tests, die keinen Speicher brauchen.</summary>
internal static class TestPrincipals
{
    public static readonly DateTimeOffset ExpiresAt = IdentityWorld.Start.AddHours(12);

    public static SessionPrincipal Create(
        IEnumerable<string>? permissions = null,
        IReadOnlyDictionary<string, AccessRights>? screenAccess = null,
        bool isAdministrator = false,
        bool mustChangePassword = false) =>
        new(
            SessionId.New(),
            UserId.New(),
            IdentityWorld.UserName,
            "Max Muster",
            TenantId.New(),
            IdentityWorld.CompanyName,
            RoleId.New(),
            IdentityWorld.RoleName,
            isAdministrator,
            mustChangePassword,
            "de-CH",
            "fr-CH",
            ExpiresAt,
            new HashSet<string>(permissions ?? [], StringComparer.Ordinal),
            screenAccess ?? new Dictionary<string, AccessRights>(StringComparer.Ordinal));
}
