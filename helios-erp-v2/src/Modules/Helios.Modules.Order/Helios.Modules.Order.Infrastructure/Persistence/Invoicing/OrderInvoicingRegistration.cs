using Helios.Modules.Order.Application.Integration.Invoicing;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Order.Infrastructure.Persistence.Invoicing;

/// <summary>
/// Registrierung des Datenzugriffs der Angebote an die Rechnung (Welle 7, Paket R7). Aufgerufen aus
/// <c>AddOrderInfrastructure</c> (eine Zeile bei der Zusammenführung):
/// <c>services.AddOrderInvoicing();</c>
/// </summary>
/// <remarks>
/// Die Angebote selbst (<c>OrderInvoicingOffers.cs</c>, <c>Integration/Invoicing/</c>) findet MediatR
/// in der Anwendungsschicht von selbst. Neue Tabellen oder Spalten gibt es nicht.
/// </remarks>
public static class OrderInvoicingRegistration
{
    /// <summary>
    /// Trägt den Datenzugriff der Angebote an die Rechnung ein (<see cref="IOrderInvoicingStore"/>) und den
    /// des Angebots an die Serienfakturierung (<see cref="IOrderSeriesPositionStore"/>, Nachzug N2).
    /// </summary>
    public static IServiceCollection AddOrderInvoicing(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IOrderInvoicingStore, OrderInvoicingStore>();
        services.AddScoped<IOrderSeriesPositionStore, OrderSeriesPositionStore>();

        return services;
    }
}
