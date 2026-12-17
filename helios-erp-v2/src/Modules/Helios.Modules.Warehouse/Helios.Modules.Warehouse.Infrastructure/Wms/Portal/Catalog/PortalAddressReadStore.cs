using Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Portal.Catalog;

/// <summary>
/// Lesesicht des Adressbuchs (Paket WP3, WR-P27): ohne Verfolgung, je Mandant (Abfragefilter) und Lagerkunde über die Indizes
/// <c>wms_portal_addresses (wms_client_id, name)</c> bzw. <c>(wms_client_id, number)</c>; Suchtexte als Parameter mit
/// maskierten Platzhaltern (Original setzt sie in SQL-Text ein, S8); jede Seite begrenzt. Nur aktive Adressen: inaktiv sind die im
/// Altsystem gelöschten (Übernahme WP6), die das Original nicht mehr zeigt (<c>dbStatus &lt;&gt; 'D'</c>,
/// <c>usp_WEBAPI_ADDR_GetAddress.sql:71</c>).
/// </summary>
internal sealed class PortalAddressReadStore(WarehouseDbContext context) : IPortalAddressReadStore
{
    public async Task<PortalAddressPage> SearchAsync(Guid wmsClientId, PortalAddressFilter filter, int skip, int take, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var filtered = FilterQuery(context.Set<PortalAddress>(), wmsClientId, filter);
        var total = await filtered.CountAsync(cancellationToken).ConfigureAwait(false);
        if (total == 0)
        {
            return new PortalAddressPage([], 0);
        }

        var rows = await PageQuery(filtered, skip, take).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new PortalAddressPage(rows, total);
    }

    public Task<PortalAddress?> FindAsync(Guid wmsClientId, Guid addressId, CancellationToken cancellationToken) =>
        FindQuery(context.Set<PortalAddress>(), wmsClientId, addressId).FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Aktive Adressen des Lagerkunden; je Feld «enthält», ohne Rücksicht auf Gross- und Kleinschreibung, mit UND verknüpft.
    /// </summary>
    internal static IQueryable<PortalAddress> FilterQuery(IQueryable<PortalAddress> addresses, Guid wmsClientId, PortalAddressFilter filter)
    {
        var query = addresses.AsNoTracking().Where(address => address.WmsClientId == wmsClientId && address.IsActive);
        if (Pattern(filter.Name) is { } name)
        {
            query = query.Where(address => EF.Functions.ILike(address.Name, name, "\\"));
        }

        if (Pattern(filter.Street) is { } street)
        {
            query = query.Where(address => EF.Functions.ILike(address.AddressLine1, street, "\\"));
        }

        if (Pattern(filter.Zip) is { } zip)
        {
            query = query.Where(address => EF.Functions.ILike(address.Zip, zip, "\\"));
        }

        if (Pattern(filter.City) is { } city)
        {
            query = query.Where(address => EF.Functions.ILike(address.City, city, "\\"));
        }

        return query;
    }

    /// <summary>Eine Seite nach Name und Nummer (stabil über die Id), höchstens <see cref="PortalCatalogLimits.MaxPageSize"/>.</summary>
    internal static IQueryable<PortalAddress> PageQuery(IQueryable<PortalAddress> addresses, int skip, int take) =>
        addresses
            .OrderBy(address => address.Name)
            .ThenBy(address => address.Number)
            .ThenBy(address => address.Id)
            .Skip(Math.Max(0, skip))
            .Take(Math.Clamp(take, 1, PortalCatalogLimits.MaxPageSize));

    /// <summary>Eine aktive Adresse über den Primärschlüssel, nur im Lagerkunden (inaktiv wie unbekannt, WR-P23).</summary>
    internal static IQueryable<PortalAddress> FindQuery(IQueryable<PortalAddress> addresses, Guid wmsClientId, Guid addressId)
    {
        var id = PortalAddressId.From(addressId);
        return addresses.AsNoTracking().Where(address => address.Id == id && address.WmsClientId == wmsClientId && address.IsActive);
    }

    private static string? Pattern(string? text)
    {
        var term = (text ?? string.Empty).Trim();
        return term.Length == 0 ? null : "%" + StorageLocationRepository.EscapeLike(term) + "%";
    }
}
