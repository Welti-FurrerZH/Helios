using System.Collections.Frozen;
using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Api.Background;

/// <summary>
/// Der Systembenutzer eines Hintergrunddienstes in einem Mandanten (Vorarbeit V-09): angemeldet,
/// Name <c>system:&lt;jobName&gt;</c>, genau die Rechte, die der Dienst nennt.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Id"/> ist immer <see cref="UserId.Empty"/>. Der Systembenutzer ist kein Benutzer der
/// Systemverwaltung; eine erfundene Id sähe in Journal und Änderungsfeldern wie ein echter
/// Benutzer aus und liesse sich doch keinem zuordnen. Die leere Id ist fest, kann nie einem
/// echten Benutzer gehören (neue Ids sind zufällig), und die Module behandeln sie schon heute als
/// «kein Benutzer» (<c>currentUser.Id is { IsEmpty: false }</c>), sodass Prüfungen auf den
/// eigenen Datensatz für den Systembenutzer nie greifen. Welcher Dienst gehandelt hat, steht im
/// Namen; ihn schreibt der Speicher-Interceptor in die Änderungsfelder.
/// </para>
/// <para>
/// Entstehen kann der Systembenutzer nur im <see cref="BackgroundRunner"/>: Die Typen sind
/// <c>internal</c>, und <see cref="SystemUserSlot"/> nimmt ihn nur in einem Scope ohne Sitzung an.
/// </para>
/// </remarks>
internal sealed class SystemUser : ICurrentUser
{
    /// <summary>Vorsilbe der Namen von Systembenutzern; für echte Benutzer gesperrt.</summary>
    public const string UserNamePrefix = "system:";

    private readonly FrozenSet<string> _permissions;

    public SystemUser(string jobName, TenantId tenantId, FrozenSet<string> permissions)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobName);
        ArgumentNullException.ThrowIfNull(permissions);
        if (tenantId.IsEmpty)
        {
            throw new ArgumentException("Ein Systembenutzer braucht einen Mandanten.", nameof(tenantId));
        }

        UserName = UserNamePrefix + jobName;
        TenantId = tenantId;
        _permissions = permissions;
    }

    /// <inheritdoc />
    public UserId? Id => UserId.Empty;

    /// <inheritdoc />
    public string? UserName { get; }

    /// <inheritdoc />
    public TenantId? TenantId { get; }

    /// <inheritdoc />
    public bool IsAuthenticated => true;

    /// <inheritdoc />
    public IReadOnlyCollection<string> Permissions => _permissions;

    /// <inheritdoc />
    public bool HasPermission(string permission) => permission is not null && _permissions.Contains(permission);

    /// <summary>Vorsilbe der Namen des Portal-Systembenutzers (V-P2); ebenfalls für echte Benutzer gesperrt.</summary>
    public const string PortalUserNamePrefix = "portal:";

    /// <summary>
    /// <c>true</c>, wenn <paramref name="userName"/> mit der Vorsilbe der Systembenutzer oder des Portal-Systembenutzers beginnt
    /// (ohne Rücksicht auf Gross- und Kleinschreibung).
    /// </summary>
    public static bool IsReservedName(string? userName) =>
        userName is not null
        && (userName.StartsWith(UserNamePrefix, StringComparison.OrdinalIgnoreCase)
            || userName.StartsWith(PortalUserNamePrefix, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Platz für den Systembenutzer in einem Scope. Leer in jeder Anfrage; gefüllt nur vom
/// <see cref="BackgroundRunner"/> in den Scopes, die er selbst anlegt.
/// </summary>
internal sealed class SystemUserSlot(SessionContext sessionContext)
{
    public SystemUser? Current { get; private set; }

    /// <summary>Meldet den Systembenutzer an; einmal je Scope und nie neben einer Sitzung.</summary>
    /// <exception cref="InvalidOperationException">Im Scope gibt es eine Sitzung oder schon einen Systembenutzer.</exception>
    public void SignIn(SystemUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (sessionContext.Current is not null)
        {
            throw new InvalidOperationException("In einem Scope mit angemeldeter Sitzung gibt es keinen Systembenutzer.");
        }

        if (Current is not null)
        {
            throw new InvalidOperationException("In diesem Scope ist bereits ein Systembenutzer angemeldet.");
        }

        Current = user;
    }
}
