using Helios.Api.Integration.Tablet.Disposition;
using Helios.Api.Integration.Tablet.Items;
using Helios.Api.Integration.Tablet.Orders;
using Helios.Api.Integration.Tablet.Resources;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Tablet.Application.Common.Ports;
using Helios.Modules.Tablet.Application.Inbound;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Api.Integration.Tablet;

/// <summary>
/// Verbindet die Schnittstelle zum Tablet mit den gebauten Modulen (Welle 8, Paket X2; Entwurf XOR 6.1,
/// 8.4): trägt die Einstellungen aus <c>Helios:Tablet</c> und die Adapter der Ports des Moduls Tablet
/// ein. Aufgerufen aus <see cref="IntegrationRegistration.AddHeliosIntegration"/> (eine Zeile bei der
/// Zusammenführung): <c>services.AddHeliosTabletIntegration(configuration);</c>
/// </summary>
/// <remarks>
/// <para>
/// Wie überall ersetzt der Host die Ersatz-Umsetzungen des Moduls mit
/// <c>services.Replace(…)</c>; die Reihenfolge der Registrierung spielt keine Rolle.
/// </para>
/// <para>
/// Ohne Adapter bleibt <c>ITabletDocumentSink</c> (keine Dokumentablage gebaut; Paket X6, Reg. C-073).
/// Die Knöpfe der Tafel (Disposition → Tablet) laufen über <c>IMobilePaperTransfer</c> auf
/// <c>TransferTaskNow</c> und <c>IMobileTransferLog</c> auf <c>ListTaskTransferEvents</c>
/// (Integration/Tablet/Disposition/).
/// </para>
/// </remarks>
public static class TabletIntegrationRegistration
{
    /// <summary>Trägt Einstellungen und Adapter der Schnittstelle zum Tablet ein.</summary>
    /// <param name="services">Die Service-Collection des Hosts.</param>
    /// <param name="configuration">Konfiguration des Hosts; gelesen wird der Abschnitt <c>Helios:Tablet</c>.</param>
    /// <returns>Die Service-Collection zur Verkettung.</returns>
    /// <exception cref="InvalidOperationException">Eine Einstellung ist ungültig (<see cref="TabletConfiguration.Read"/>).</exception>
    public static IServiceCollection AddHeliosTabletIntegration(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        // Einstellungen (Entwurf 3.3): einmal gelesen; ersetzen die Vorgaben des Moduls.
        services.Replace(ServiceDescriptor.Singleton(TabletConfiguration.Read(configuration)));

        // Tablet → Auftrag (Integration/Tablet/Orders/), Mitarbeiter (Resources/), Artikel (Items/).
        services.Replace(ServiceDescriptor.Scoped<ITabletOrderSource, TabletOrderSourceAdapter>());
        services.Replace(ServiceDescriptor.Scoped<ITabletOrderWriter, TabletOrderWriterAdapter>());
        services.Replace(ServiceDescriptor.Scoped<ITabletResourceSource, TabletResourceSourceAdapter>());
        services.Replace(ServiceDescriptor.Scoped<ITabletItemSource, TabletItemSourceAdapter>());

        // Tablet → Auftrag, nur Vergleich V4: Stunden, Kilometer und Pause der Ist-Zeilen.
        services.Replace(ServiceDescriptor.Scoped<ITabletReportRowSource, TabletReportRowSourceAdapter>());

        // Disposition → Tablet: «Transfer manuell» und «Transferstatus» der Tafel.
        services.Replace(ServiceDescriptor.Scoped<IMobilePaperTransfer, MobilePaperTransferAdapter>());
        services.Replace(ServiceDescriptor.Scoped<IMobileTransferLog, MobileTransferLogAdapter>());

        return services;
    }
}
