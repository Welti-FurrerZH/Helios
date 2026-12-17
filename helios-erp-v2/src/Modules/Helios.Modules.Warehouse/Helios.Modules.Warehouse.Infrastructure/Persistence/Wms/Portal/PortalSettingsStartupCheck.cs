using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Portal;

/// <summary>
/// Liest die Portal-Einstellungen beim Start des Hosts. Ohne übergebene Konfiguration entstehen sie sonst erst beim ersten
/// Gebrauch; so verhindert ein unzulässiger Wert den Start selbst, nicht erst die erste Portalanfrage oder ein anderer
/// Dienst, der sie zufällig beim Hochfahren auflöst. Die Meldung nennt den Schlüssel, nie den Wert.
/// </summary>
internal sealed class PortalSettingsStartupCheck(IServiceProvider services) : IHostedService
{
    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">Ein Wert der Einstellungen ist unzulässig.</exception>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _ = services.GetRequiredService<PortalSettings>();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
