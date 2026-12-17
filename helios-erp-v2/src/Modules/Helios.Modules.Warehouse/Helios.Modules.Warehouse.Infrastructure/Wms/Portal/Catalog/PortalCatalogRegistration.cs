using Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Portal.Catalog;

/// <summary>Registrierung der Stammdaten-Schnittstelle des Portals (Paket WP3).</summary>
public static class PortalCatalogRegistration
{
    /// <summary>
    /// Registriert die Lesesicht des Adressbuchs. Handler und Prüfregeln findet MediatR in der Assembly; Kundenartikel, Preise,
    /// Portal-Kontext, Repositories und Ports registrieren <c>AddWmsMasterData()</c> (Teil 1) und <c>AddWmsPortalFoundation()</c>
    /// (WP1), vor diesem Aufruf.
    /// </summary>
    public static IServiceCollection AddWmsPortalCatalog(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<IPortalAddressReadStore, PortalAddressReadStore>();
        return services;
    }
}
