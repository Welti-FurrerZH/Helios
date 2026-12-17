using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;

// Adressbuch des Lagerkunden im Portal (Paket WP3; Entwurf «Kundenportal» 4.4, 6.4, 8.4). Original api/Address/EditAddress
// (AD:25-69, usp_WEBAPI_ADDR_SaveAddress) und api/Address/GetAddress (AD:71-143, usp_WEBAPI_ADDR_GetAddress). Das Portal des
// Originals kennt weder Löschen noch Deaktivieren; der Nachbau auch nicht (C-097, Bericht WP3). Inaktiv werden nur Adressen,
// die im Altsystem gelöscht wurden (Übernahme WP6); sie fehlen wie im Original (dbStatus <> 'D') und gelten als unbekannt.

/// <summary>Eine Adresse mit Versionsmarke und dem Namen des Landes in der Sprache des Kontos.</summary>
public sealed record PortalAddressDto(Guid Id, uint Version, int Number, PortalAddressData Data, string CountryName, bool IsActive);

/// <summary>
/// Suche im Adressbuch (WR-P27): Name, Adresszeile 1, PLZ und Ort je «enthält», mit UND verknüpft, parametrisiert (Original
/// setzt die Werte in SQL-Text ein, <c>usp_WEBAPI_ADDR_GetAddress.sql:74-89</c>, Mangel S8); Seiten zu höchstens 200.
/// Wie im Original alle nicht gelöschten Adressen des Lagerkunden (<c>:71</c>), hier die aktiven, sortiert nach Name und Nummer.
/// </summary>
public sealed record SearchPortalAddresses(
    string? Name,
    string? Street,
    string? Zip,
    string? City,
    int Page = 1,
    int PageSize = PortalCatalogLimits.DefaultPageSize) : IQuery<PagedResult<PortalAddressDto>>;

/// <summary>Eine Adresse des Lagerkunden; fremd, unbekannt oder inaktiv: 404 (WR-P23).</summary>
public sealed record GetPortalAddress(Guid Id) : IQuery<PortalAddressDto>;

/// <summary>Legt eine aktive Adresse an (WR-P25, WR-P26; WF-P15: das Original legt sie inaktiv an). Ohne Land: Schweiz.</summary>
public sealed record CreatePortalAddress(PortalAddressData Data) : ICommand<Guid>;

/// <summary>Ändert eine Adresse des Lagerkunden mit Versionsprüfung (WR-P23: fremde oder inaktive Id 404; Original ohne Prüfung, S9).</summary>
public sealed record UpdatePortalAddress(Guid Id, uint Version, PortalAddressData Data) : ICommand;

/// <summary>Länderliste für Adressen und Hersteller (WR-P25: Auswahl per Id; das Original sucht den Text per <c>LIKE</c>).</summary>
public sealed record ListPortalCountries : IQuery<IReadOnlyList<PortalCountryDto>>;

/// <summary>Ein Land in der Sprache des Kontos.</summary>
public sealed record PortalCountryDto(Guid Id, string IsoAlpha2, string Name);

/// <summary>Filter der Adresssuche (je «enthält», leer = ohne Filter).</summary>
public sealed record PortalAddressFilter(string? Name, string? Street, string? Zip, string? City);

/// <summary>Eine Seite der Adresssuche mit der Gesamtzahl.</summary>
public sealed record PortalAddressPage(IReadOnlyList<PortalAddress> Items, int TotalCount);

/// <summary>
/// Lesesicht des Adressbuchs (Umsetzung <c>W/Infrastructure/Wms/Portal/Catalog/PortalAddressReadStore.cs</c>): ohne
/// Verfolgung, je Mandant und Lagerkunde über <c>wms_portal_addresses (wms_client_id, …)</c>, Suchtexte als Parameter.
/// </summary>
public interface IPortalAddressReadStore
{
    /// <summary>Eine Seite der aktiven Adressen des Lagerkunden nach Name und Nummer.</summary>
    Task<PortalAddressPage> SearchAsync(Guid wmsClientId, PortalAddressFilter filter, int skip, int take, CancellationToken cancellationToken);

    /// <summary>Eine aktive Adresse des Lagerkunden; <c>null</c>, wenn sie fehlt, inaktiv ist oder einem anderen Lagerkunden gehört.</summary>
    Task<PortalAddress?> FindAsync(Guid wmsClientId, Guid addressId, CancellationToken cancellationToken);
}
