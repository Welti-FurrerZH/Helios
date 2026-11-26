using Helios.Modules.Tablet.Application.Outbound;
using Helios.Modules.Tablet.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Tablet.Infrastructure.Outbound;

/// <summary>
/// Registrierung des Ausgangs (Paket X3). <c>AddTabletInfrastructure</c> ruft
/// <see cref="AddTabletOutbound"/> auf (eine Zeile in der gemeinsamen <c>DependencyInjection.cs</c> des
/// Moduls). Der Hintergrunddienst braucht <c>IBackgroundRunner</c> aus dem Host (<c>AddHeliosBackground</c>);
/// die Befehle findet MediatR über <c>Helios.Modules.Tablet.Application.AssemblyMarker</c>.
/// </summary>
public static class TabletOutboundRegistration
{
    /// <summary>
    /// Kern des Ausgangs, nur lesende Schlüssel für den Probelauf, Verwerfen nach einem gescheiterten
    /// Speichern und Hintergrunddienst <c>tablet-outbound</c>.
    /// </summary>
    public static IServiceCollection AddTabletOutbound(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<IExternalKeyLookup, ExternalKeyStore>();
        services.TryAddScoped<IOutboundChangeReset, TabletOutboundChangeReset>();
        services.AddScoped<TabletOutboundEngine>();
        services.AddHostedService<TabletOutboundWorker>();
        return services;
    }
}
