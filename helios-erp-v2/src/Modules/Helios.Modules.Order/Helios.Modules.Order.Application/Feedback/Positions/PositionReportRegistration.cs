using Helios.Modules.Order.Application.Common.Ports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Order.Application.Feedback.Positions;

/// <summary>
/// Registrierung des Pakets «Auftragsdetail (Server)» der Rückmeldung (Entwurf Rückmeldung 8.3,
/// Paket R2): Ersatz-Umsetzung des Ports für den internen Preis, die Vorgaben der Amortisation und
/// der Aufbau des Drucks «Amortisation Packmaterial». Handler und Validatoren trägt
/// <c>AddSharedApplication</c> aus der Assembly ein. Aufruf: eine Zeile in
/// <c>AddOrderInfrastructure</c> bei der Zusammenführung (<c>services.AddOrderPositionReports();</c>).
/// </summary>
/// <remarks>
/// Alles steht mit <c>TryAdd…</c>: Der Host ersetzt Ersatz-Umsetzung und Vorgaben
/// (<c>services.Replace(…)</c> in <c>AddHeliosIntegration</c>); die Reihenfolge spielt keine Rolle.
/// Repositories und Lesesicht trägt <c>AddOrderFeedbackFoundation</c> (Paket R1) ein,
/// <c>IOrderPrintLayoutSource</c> das Paket «Papiere» (<c>AddOrderExtras</c>), <c>IPdfRenderer</c> der
/// Host (<c>AddHeliosPrinting</c>).
/// </remarks>
public static class PositionReportRegistration
{
    public static IServiceCollection AddOrderPositionReports(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<IAmortizationPriceSource, UnavailableAmortizationPriceSource>();
        services.TryAddSingleton(AmortizationSettings.Original);

        return services;
    }
}
