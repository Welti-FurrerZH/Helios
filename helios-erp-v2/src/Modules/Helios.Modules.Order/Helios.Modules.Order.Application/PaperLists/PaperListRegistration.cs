using Helios.Modules.Order.Application.Common.Ports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Order.Application.PaperLists;

/// <summary>
/// Registrierung des Pakets «Materialschein-Listen und Druckaufträge» (Entwurf Materialschein 8.3,
/// Paket M2/PL): die Ersatz-Umsetzungen der beiden Ports. Handler und Validatoren trägt
/// <c>AddSharedApplication</c> aus der Assembly ein. Aufruf: eine Zeile in
/// <c>AddOrderInfrastructure</c> bei der Zusammenführung (<c>services.AddOrderPaperLists();</c>).
/// </summary>
/// <remarks>
/// Alles steht mit <c>TryAdd…</c>: Der Host ersetzt die Ersatz-Umsetzungen
/// (<c>services.Replace(…)</c> in <c>AddHeliosIntegration</c>); die Reihenfolge spielt keine Rolle.
/// Lesesicht und Sammelzugriff trägt <c>AddOrderPaperListReader</c> ein, <c>IOrderPaperBuilder</c> das
/// Paket «Papiere» (<c>AddOrderExtras</c>), <c>IPdfMerger</c> der Host (<c>AddHeliosPrinting</c>).
/// </remarks>
public static class PaperListRegistration
{
    public static IServiceCollection AddOrderPaperLists(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<IEmptySlipItemCatalog, UnavailableEmptySlipItemCatalog>();
        services.TryAddScoped<IPaperListUsers, UnavailablePaperListUsers>();

        return services;
    }
}
