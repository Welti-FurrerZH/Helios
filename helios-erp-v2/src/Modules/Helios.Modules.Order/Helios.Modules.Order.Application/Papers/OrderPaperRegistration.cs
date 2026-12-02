using Helios.Modules.Order.Application.Papers.MaterialSlips;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Order.Application.Papers;

/// <summary>
/// Registrierung des Pakets «Zusatzreiter und Papiere» (Entwurf Auftrag 8.1, Paket 7): Erzeugung der
/// Papiere und die Ersatz-Umsetzungen der beiden Ports dieses Pakets. Handler und Validatoren
/// (Verkehrsträger, Agenten, Schadenfälle, Papiere) trägt <c>AddSharedApplication</c> aus der
/// Assembly ein. Aufruf: eine Zeile in <c>AddOrderInfrastructure</c> bei der Zusammenführung
/// (<c>services.AddOrderExtras();</c>).
/// </summary>
/// <remarks>
/// Alles steht mit <c>TryAdd…</c>: Der Host ersetzt die Ersatz-Umsetzungen durch Adapter
/// (<c>services.Replace(…)</c> in <c>AddHeliosIntegration</c>); die Reihenfolge spielt keine Rolle.
/// <c>IPdfRenderer</c> (<c>AddHeliosPrinting</c>) und <c>PricingOptions</c> trägt der Host ein.
/// </remarks>
public static class OrderPaperRegistration
{
    public static IServiceCollection AddOrderExtras(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Materialschein (Entwurf Materialschein 4.7): Werte des Originals, bis der Host den Abschnitt
        // «Helios:Order:Papers» liest und die Einstellung ersetzt.
        services.TryAddSingleton(MaterialSlipSettings.Original);
        services.TryAddScoped<IOrderPrintLayoutSource, UnavailableOrderPrintLayoutSource>();
        services.TryAddScoped<IOrderPaperDirectory, UnavailableOrderPaperDirectory>();
        services.TryAddScoped<OrderPaperSourceLoader>();
        services.TryAddScoped<IOrderPaperBuilder, OrderPaperBuilder>();

        return services;
    }
}
