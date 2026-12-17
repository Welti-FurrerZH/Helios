using System.Collections.Frozen;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Api.Background;

/// <summary>
/// Der Benutzer einer Anfrage des Kundenportals (Entwurf «Kundenportal» V-P2, B-7): angemeldet, Name
/// <c>portal:&lt;Lagerkunden-Nr.&gt;</c>, Mandant des Portalkontos, genau die Rechte aus
/// <c>Helios:Warehouse:Wms:Portal:ModulePermissions</c>.
/// </summary>
/// <remarks>
/// Wie beim <see cref="SystemUser"/> ist <see cref="Id"/> immer <see cref="UserId.Empty"/>: Das Portalkonto ist kein Benutzer
/// der Systemverwaltung. Welcher Lagerkunde gehandelt hat, steht im Namen; das Konto selbst schreibt das Portal in sein
/// eigenes Protokoll (WR-P61). Entstehen kann er nur in <see cref="HostCurrentUser"/>, wenn das Anmeldeschema des Portals
/// den Portal-Kontext der Anfrage gesetzt hat.
/// </remarks>
internal sealed class PortalSystemUser : ICurrentUser
{
    private readonly FrozenSet<string> _permissions;

    public PortalSystemUser(PortalPrincipal principal, IEnumerable<string> permissions)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(permissions);
        if (principal.TenantId == Guid.Empty)
        {
            throw new ArgumentException("Ein Portalkonto braucht einen Mandanten.", nameof(principal));
        }

        UserName = PortalActors.PortalPrefix + principal.ClientNumber.ToString(System.Globalization.CultureInfo.InvariantCulture);
        TenantId = Shared.Domain.Primitives.TenantId.From(principal.TenantId);
        _permissions = permissions
            .Where(permission => !string.IsNullOrWhiteSpace(permission))
            .Select(permission => permission.Trim())
            .ToFrozenSet(StringComparer.Ordinal);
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
}
