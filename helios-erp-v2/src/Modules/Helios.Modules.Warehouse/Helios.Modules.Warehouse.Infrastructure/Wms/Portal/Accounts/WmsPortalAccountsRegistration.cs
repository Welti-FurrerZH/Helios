using Helios.Modules.Warehouse.Application.Wms.Portal.Accounts;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Infrastructure.Wms.History;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Portal.Accounts;

/// <summary>
/// Registrierung von Anmeldung, Konten und Rechten des Portals (WP2; Entwurf «Kundenportal» 8.1). Setzt den Portal-Kern
/// voraus (<c>AddWmsPortalFoundation</c>, WP1: Repositories, Einstellungen, Passwort-Hash, Portal-Kontext). Befehle und
/// Abfragen findet MediatR in der Anwendungsschicht. Mehrfacher Aufruf ändert nichts.
/// </summary>
public static class WmsPortalAccountsRegistration
{
    public static IServiceCollection AddWmsPortalAccounts(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<IPortalAccountStore, PortalAccountStore>();
        services.TryAddScoped<IPortalSessionAuthenticator, PortalSessionAuthenticator>();
        services.TryAddScoped<IPortalCredentialLinks, PortalCredentialLinks>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IWmsIntervalJob, PortalSessionCleanupJob>());
        return services;
    }
}
