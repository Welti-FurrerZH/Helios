using Helios.Modules.SystemAdmin.Application;
using Helios.Modules.SystemAdmin.Application.Access;
using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Tests.Application;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Access;

/// <summary>
/// Datenzugriff der Maske «Zugriffsberechtigung» im Speicher. Verhält sich wie der echte:
/// geliefert werden nur Rollen der eigenen Firma, die nicht gelöscht sind, und eine als
/// geändert gemeldete Rolle erhält eine neue Versionsmarke.
/// </summary>
internal sealed class FakeAccessAdminRepository(TenantId companyId) : IAccessAdminRepository
{
    public List<Role> Roles { get; } = [];

    /// <summary>Rollen, die als geändert gemeldet wurden, in der Reihenfolge der Meldungen.</summary>
    public List<Role> Changed { get; } = [];

    private IEnumerable<Role> Visible => Roles.Where(role => !role.IsDeleted && role.TenantId == companyId.Value);

    public Task<IReadOnlyList<Role>> ListRolesAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<Role> result = [.. Visible];
        return Task.FromResult(result);
    }

    public Task<Role?> FindRoleAsync(RoleId roleId, CancellationToken cancellationToken) =>
        Task.FromResult(Visible.FirstOrDefault(role => role.Id == roleId));

    public Task<Role?> GetRoleForUpdateAsync(RoleId roleId, CancellationToken cancellationToken) =>
        Task.FromResult(Visible.FirstOrDefault(role => role.Id == roleId));

    public void MarkAccessChanged(Role role)
    {
        Changed.Add(role);
        SetVersion(role, role.Version + 1);
    }

    /// <summary>
    /// Setzt die Versionsmarke, die sonst nur die Datenbank vergibt. Die Eigenschaft gehört
    /// der Basisklasse; nur über sie ist der private Setter erreichbar.
    /// </summary>
    public static void SetVersion(Role role, uint version) =>
        typeof(AggregateRoot<RoleId>).GetProperty(nameof(AggregateRoot<RoleId>.Version))!.SetValue(role, version);
}

/// <summary>
/// Die Welt der Tests zur Maske «Zugriffsberechtigung»: eine Firma, die Rolle «Verwaltung»,
/// mit der der Aufrufer angemeldet ist und die die Maske voll bedienen darf, und die Rolle
/// «Disposition» mit Rechten auf einzelnen Masken.
/// </summary>
internal sealed class AccessWorld
{
    public const string Currency = "Currency";
    public const string Customer = "Customer";
    public const string AccessScreen = AccessRules.AccessScreenKey;

    public static readonly AccessRights ReadOnly = new(IsEnabled: true, IsVisible: true, IsReadOnly: true, CanDelete: false);

    public AccessWorld()
    {
        Repository = new FakeAccessAdminRepository(CompanyId);
        OwnRole = AddRole("Verwaltung", (AccessScreen, AccessRights.Full), (Currency, AccessRights.Full));
        OtherRole = AddRole("Disposition", (Currency, ReadOnly));
    }

    public TenantId CompanyId { get; } = TenantId.New();

    public FakeAccessAdminRepository Repository { get; }

    public SessionContext SessionContext { get; } = new();

    /// <summary>Die Rolle, mit der der Aufrufer angemeldet ist.</summary>
    public Role OwnRole { get; }

    public Role OtherRole { get; }

    public Role AddRole(string name, params (string ScreenKey, AccessRights Rights)[] access) =>
        AddRole(CompanyId, name, access);

    public Role AddRole(TenantId companyId, string name, params (string ScreenKey, AccessRights Rights)[] access)
    {
        var role = Role.Create(RoleId.New(), name, description: null);
        role.SetTenant(companyId);
        foreach (var (screenKey, rights) in access)
        {
            role.SetAccess(screenKey, rights);
        }

        Repository.Roles.Add(role);
        return role;
    }

    /// <summary>Meldet den Aufrufer mit der Rolle «Verwaltung» und den genannten Berechtigungen an.</summary>
    public SessionCurrentUser SignIn(params string[] permissions)
    {
        var principal = TestPrincipals.Create(
            permissions,
            isAdministrator: permissions.Contains(SystemAdminPermissions.Administrator, StringComparer.Ordinal));
        SessionContext.Set(principal with { CompanyId = CompanyId, RoleId = OwnRole.Id });
        return new SessionCurrentUser(SessionContext);
    }

    /// <summary>Darf die Maske ansehen und bearbeiten, trägt aber nicht das Kennzeichen «Administrator».</summary>
    public SessionCurrentUser SignInAsEditor() =>
        SignIn(SystemAdminPermissions.Access.View, SystemAdminPermissions.Access.Edit);

    /// <summary>Darf die Maske ansehen und bearbeiten und trägt das Kennzeichen «Administrator».</summary>
    public SessionCurrentUser SignInAsAdministrator() =>
        SignIn(SystemAdminPermissions.Access.View, SystemAdminPermissions.Access.Edit, SystemAdminPermissions.Administrator);

    public static AccessEntryDto Entry(string screenKey, AccessRights rights) => AccessEntryDto.From(screenKey, rights);
}
