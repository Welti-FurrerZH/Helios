using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Application.Wms.Portal.Notifications;
using Helios.Modules.Warehouse.Application.Wms.Portal.Orders;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Portal.Notifications;

/// <summary>
/// Registrierung der Portalaufträge und der Ausgangsliste (Paket WP4; Entwurf «WMS-Portal» 8.5): Mail-Zusammenstellung,
/// Leser und Zwischenstand der Ausgangsliste, offene Mails eines Auftrags, Wiedererkennung wiederholter Anfragen,
/// Versanddienst. Befehle und Abfragen findet MediatR in der Anwendungsschicht. Fehlt die Umsetzung von Teil 1 für
/// <see cref="IWmsPortalOrderIntake"/> und <see cref="IWmsPortalOrderDirectory"/>, tritt
/// <see cref="UnavailableWmsPortalOrders"/> ein (eine vorher eingetragene Umsetzung bleibt). Mehrfacher Aufruf ändert
/// nichts, der Versanddienst steht genau einmal da.
/// </summary>
public static class WmsPortalOrdersRegistration
{
    public static IServiceCollection AddWmsPortalOrders(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<IPortalMailComposer, PortalMailComposer>();
        services.TryAddScoped<IPortalNotificationReader, PortalNotificationReader>();
        services.TryAddScoped<IPortalNotificationCheckpoint, PortalNotificationCheckpoint>();
        services.TryAddScoped<IPortalOrderReplays, PortalOrderReplays>();
        services.TryAddScoped<IPortalOrderNotifications, PortalOrderNotifications>();
        services.TryAddSingleton<UnavailableWmsPortalOrders>();
        services.TryAddScoped<IWmsPortalOrderIntake>(provider => provider.GetRequiredService<UnavailableWmsPortalOrders>());
        services.TryAddScoped<IWmsPortalOrderDirectory>(provider => provider.GetRequiredService<UnavailableWmsPortalOrders>());
        services.AddHostedService(provider => new PortalNotificationWorker(
            provider.GetRequiredService<IBackgroundRunner>(),
            PortalNotificationWorker.ResolveEnabled(
                provider.GetRequiredService<PortalSettings>(),
                provider.GetService<IHostEnvironment>()?.IsDevelopment() ?? false),
            provider.GetRequiredService<IDateTimeProvider>(),
            provider.GetRequiredService<ILogger<PortalNotificationWorker>>()));
        return services;
    }
}
