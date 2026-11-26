using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Api.Background;

/// <summary>
/// Der angemeldete Benutzer im Host: in einer Anfrage der Benutzer der geprüften Sitzung (wie
/// bisher <see cref="SessionCurrentUser"/>), in einem Scope des <see cref="BackgroundRunner"/> der
/// Systembenutzer des Dienstes, sonst niemand (Vorarbeit V-09).
/// </summary>
/// <remarks>
/// Eine Sitzung geht immer vor; neben ihr gilt nie ein Systembenutzer. Eine Sitzung, deren
/// Anmeldename mit <c>system:</c> beginnt, gilt nicht als angemeldet: Ein echter Benutzer darf in
/// Journal und Änderungsfeldern nie als Hintergrunddienst erscheinen. Der Mandant folgt wie bisher
/// dem angemeldeten Benutzer (<c>CurrentUserTenantContext</c>).
/// </remarks>
internal sealed class HostCurrentUser(SessionContext sessionContext, SessionCurrentUser sessionUser, SystemUserSlot systemUser)
    : ICurrentUser
{
    /// <inheritdoc />
    public UserId? Id => Effective?.Id;

    /// <inheritdoc />
    public string? UserName => Effective?.UserName;

    /// <inheritdoc />
    public TenantId? TenantId => Effective?.TenantId;

    /// <inheritdoc />
    public bool IsAuthenticated => Effective?.IsAuthenticated ?? false;

    /// <inheritdoc />
    public IReadOnlyCollection<string> Permissions => Effective?.Permissions ?? [];

    private ICurrentUser? Effective =>
        sessionContext.Current is { } session
            ? (SystemUser.IsReservedName(session.UserName) ? null : sessionUser)
            : systemUser.Current;

    /// <inheritdoc />
    public bool HasPermission(string permission) => Effective?.HasPermission(permission) ?? false;
}
