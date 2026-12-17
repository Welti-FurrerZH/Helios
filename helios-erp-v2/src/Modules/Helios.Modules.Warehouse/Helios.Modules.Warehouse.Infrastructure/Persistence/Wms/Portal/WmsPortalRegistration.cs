using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common.Ports;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Application.Security;
using Helios.Shared.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Portal;

/// <summary>
/// Registrierung des Portal-Kerns (WP1; Entwurf «Kundenportal» 8.2). Die Konfigurationen der zehn Tabellen findet
/// <c>WarehouseDbContext</c> selbst (gleiche Assembly). Alle Einträge mit <c>TryAdd</c>: ein zweiter Aufruf ändert nichts,
/// ein Adapter des Hosts (WP2) vor oder nach dem Aufruf bleibt.
/// </summary>
public static class WmsPortalRegistration
{
    /// <summary>
    /// Wie <see cref="AddWmsPortalFoundation(IServiceCollection, IConfiguration)"/>, die Einstellungen aber aus der
    /// <see cref="IConfiguration"/> des Hosts (für <c>AddWarehouseInfrastructure</c> ohne Konfiguration). Gelesen und geprüft
    /// werden sie beim Start des Hosts (<see cref="PortalSettingsStartupCheck"/>): ein unzulässiger Wert verhindert den Start.
    /// </summary>
    public static IServiceCollection AddWmsPortalFoundation(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(provider => PortalSettingsReader.Read(provider.GetService<IConfiguration>()));
        return AddCore(services);
    }

    /// <summary>
    /// Repositories, Portal-Kontext (scoped), Berechtigungsprüfung, Protokoll, Zuordnung alter Benutzer, Passwort-Hash,
    /// Einstellungen (sofort gelesen und geprüft) und die drei Ersatz-Umsetzungen der Ports 6.3.
    /// </summary>
    public static IServiceCollection AddWmsPortalFoundation(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.TryAddSingleton(PortalSettingsReader.Read(configuration));
        return AddCore(services);
    }

    private static IServiceCollection AddCore(IServiceCollection services)
    {
        // Einstellungen beim Start des Hosts lesen und prüfen (einmal, auch bei zweitem Aufruf).
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, PortalSettingsStartupCheck>());

        services.TryAddScoped<IPortalAccountRepository, PortalAccountRepository>();
        services.TryAddScoped<IPortalRoleRepository, PortalRoleRepository>();
        services.TryAddScoped<IPortalAccessRepository, PortalAccessRepository>();
        services.TryAddScoped<IPortalTokenRepository, PortalTokenRepository>();
        services.TryAddScoped<IPortalSessionRepository, PortalSessionRepository>();
        services.TryAddScoped<IPortalAddressRepository, PortalAddressRepository>();
        services.TryAddScoped<IPortalClientSettingsRepository, PortalClientSettingsRepository>();
        services.TryAddScoped<IPortalNotificationRepository, PortalNotificationRepository>();

        services.TryAddScoped<IPortalRequestContext, PortalRequestContext>();
        services.TryAddScoped<IPortalAccessGuard, PortalAccessGuard>();
        services.TryAddScoped<IPortalEventLog, PortalEventLog>();
        services.TryAddScoped<IPortalAccountLookup, PortalAccountLookup>();

        // Gemeinsamer Passwort-Hash (V-P1); das Modul Stammdaten registriert denselben mit TryAdd.
        services.TryAddSingleton<IPasswordHasher>(new Pbkdf2PasswordHasher());
        services.TryAddSingleton<IPortalPasswordHasher, PortalPasswordHasher>();

        services.TryAddScoped<IPortalTypeDirectory, UnavailablePortalTypeDirectory>();
        services.TryAddScoped<IPortalStaffDirectory, UnavailablePortalStaffDirectory>();
        services.TryAddScoped<IPortalCountryDirectory, UnavailablePortalCountryDirectory>();
        return services;
    }
}
