using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Api.Background;

/// <summary>
/// Der angemeldete Benutzer im Host: in einer Anfrage der Benutzer der geprüften Sitzung (wie
/// bisher <see cref="SessionCurrentUser"/>), in einem Scope des <see cref="BackgroundRunner"/> der
/// Systembenutzer des Dienstes, in einer Anfrage des Kundenportals der <see cref="PortalSystemUser"/> (V-P2), sonst niemand
/// (Vorarbeit V-09).
/// </summary>
/// <remarks>
/// Eine Sitzung geht immer vor; neben ihr gilt nie ein Systembenutzer. Eine Sitzung, deren
/// Anmeldename mit <c>system:</c> beginnt, gilt nicht als angemeldet: Ein echter Benutzer darf in
/// Journal und Änderungsfeldern nie als Hintergrunddienst erscheinen. Der Mandant folgt wie bisher
/// dem angemeldeten Benutzer (<c>CurrentUserTenantContext</c>).
/// Hat das Anmeldeschema des Portals den Portal-Kontext gesetzt, gilt nur der Portal-Systembenutzer: Auf Portalrouten wird
/// eine interne Sitzung nicht beachtet (WR-P59), auch wenn das Standardschema sie angemeldet hat.
/// </remarks>
internal sealed class HostCurrentUser(
    SessionContext sessionContext,
    SessionCurrentUser sessionUser,
    SystemUserSlot systemUser,
    IPortalRequestContext? portalContext = null,
    PortalSettings? portalSettings = null)
    : ICurrentUser
{
    private PortalSystemUser? _portalUser;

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
        portalContext?.Current is { } portal
            ? PortalUser(portal)
            : sessionContext.Current is { } session
                ? (SystemUser.IsReservedName(session.UserName) ? null : sessionUser)
                : systemUser.Current;

    /// <inheritdoc />
    public bool HasPermission(string permission) => Effective?.HasPermission(permission) ?? false;

    /// <summary>Einmal je Scope; der Portal-Kontext lässt nach dem Setzen kein anderes Konto zu.</summary>
    private PortalSystemUser PortalUser(PortalPrincipal portal) =>
        _portalUser ??= new PortalSystemUser(portal, portalSettings?.ModulePermissions ?? []);
}
