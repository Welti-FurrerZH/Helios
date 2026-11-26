using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Order.Application.Tasks;

/// <summary>
/// Registrierung des Pakets «Etappe» (Entwurf Auftrag 8.1, Paket 4): Neuberechnung, Vorgaben des
/// Schalters «Depot» und die Ersatz-Umsetzungen der beiden Ports dieses Pakets. Handler und
/// Validatoren trägt <c>AddSharedApplication</c> aus der Assembly ein. Aufruf: eine Zeile in
/// <c>AddOrderInfrastructure</c> bei der Zusammenführung (<c>services.AddOrderTasks();</c>).
/// </summary>
/// <remarks>
/// Alles steht mit <c>TryAdd…</c>: Der Host ersetzt die Ersatz-Umsetzungen durch Adapter und die
/// Vorgaben durch die Werte aus <c>Helios:Order</c> (<c>services.Replace(…)</c> in
/// <c>AddHeliosIntegration</c>); die Reihenfolge spielt keine Rolle. <c>PricingOptions</c> trägt der Host ein.
/// </remarks>
public static class OrderTaskRegistration
{
    public static IServiceCollection AddOrderTasks(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Eine Umsetzung je Anfrage, unter beiden Namen dieselbe (die Summenzeile wird nur einmal angelegt).
        services.TryAddScoped<OrderRecalculator>();
        services.TryAdd(ServiceDescriptor.Scoped<IOrderRecalculator>(provider => provider.GetRequiredService<OrderRecalculator>()));

        services.TryAddScoped<IOrderPriceSource, CatalogOrderPriceSource>();
        services.TryAddScoped<IOrderVatRates, UnavailableOrderVatRates>();
        services.TryAddSingleton(OrderTaskTimeDefaults.Original);

        return services;
    }
}
