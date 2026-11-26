using Helios.Modules.Disposition.Application.Printing.Ports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Disposition.Application.AgencyOrders;

/// <summary>
/// Registrierung des Pakets «Agentur Bestellung» (Entwurf Disposition 8.1, Paket D5). Handler und
/// Validatoren trägt <c>AddSharedApplication</c> aus der Assembly ein. Aufruf: eine Zeile in
/// <c>AddDispositionInfrastructure</c> bei der Zusammenführung
/// (<c>services.AddDispositionAgencyOrders();</c>), dazu dort das Repository.
/// </summary>
/// <remarks>
/// Alles steht mit <c>TryAdd…</c>: Der Host ersetzt die Ersatz-Umsetzung des Drucklayouts durch
/// einen Adapter (<c>services.Replace(…)</c> in <c>AddHeliosIntegration</c>) und die Vorgabe der
/// Mail-Einstellungen durch gelesene Werte; die Reihenfolge spielt keine Rolle. <c>IPdfRenderer</c>
/// (<c>AddHeliosPrinting</c>) und <c>IMailSender</c> (<c>AddHeliosMail</c>) trägt der Host ein, die
/// Ports zu Auftrag, Mitarbeitern und Namen das Fundament (D1), die Standortnamen Paket D6.
/// </remarks>
public static class AgencyOrderRegistration
{
    public static IServiceCollection AddDispositionAgencyOrders(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<IAgencyOrderPrintLayoutSource, UnavailableAgencyOrderPrintLayoutSource>();
        services.TryAddScoped<IDispositionPrintLookups, UnavailableDispositionPrintLookups>();
        services.TryAddSingleton(AgencyOrderMailSettings.Default);
        services.TryAddScoped<AgencyOrderDayLoader>();
        services.TryAddScoped<AgencyOrderPdfBuilder>();
        return services;
    }
}
