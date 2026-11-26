using Helios.Modules.Tablet.Application.Inbound;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Tablet.Infrastructure.Inbound;

/// <summary>
/// Registrierung des Eingangs (Paket X4). <c>AddTabletInfrastructure</c> ruft <see cref="AddTabletInbound"/>
/// auf (eine Zeile in der gemeinsamen <c>DependencyInjection.cs</c>).
/// </summary>
public static class TabletInboundRegistration
{
    /// <summary>
    /// Dienste der Verbuchung, Warteschlange, Port <see cref="ITabletReportRowSource"/> mit
    /// Ersatz-Umsetzung und der Hintergrunddienst <see cref="TabletInboundWorker"/>. Er braucht
    /// <c>IBackgroundRunner</c> aus dem Host (<c>AddHeliosBackground</c>).
    /// </summary>
    public static IServiceCollection AddTabletInbound(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<TabletInboundRunLog>();
        services.AddScoped<TabletInboundFiles>();
        services.AddScoped<TabletReturnLookupResolver>();
        services.AddScoped<TabletReturnBooker>();
        services.AddScoped<ITabletInboundQueue, TabletInboundQueue>();
        services.AddScoped<ITabletAttachmentNames, TabletAttachmentNames>();
        services.TryAddScoped<ITabletReportRowSource, UnavailableTabletReportRowSource>();

        services.AddHostedService<TabletInboundWorker>();
        return services;
    }
}
