using Helios.Modules.Order.Application.Integration.Rental;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Order.Infrastructure.Persistence.Rental;

/// <summary>
/// Registrierung des Datenzugriffs der Angebote an das Mietkonto (Lager-Welle W1, Paket MV; Entwurf
/// Mietkonto VM-1 bis VM-3). Aufgerufen aus <c>AddOrderInfrastructure</c> (eine Zeile bei der
/// Zusammenführung): <c>services.AddOrderRental();</c>
/// </summary>
/// <remarks>
/// Die Angebote selbst (<c>Integration/Rental/RentalOrderOffers.cs</c>) findet MediatR in der
/// Anwendungsschicht von selbst. Neue Tabellen, Spalten oder Indizes gibt es nicht.
/// </remarks>
public static class OrderRentalRegistration
{
    /// <summary>Trägt den Datenzugriff ein (<see cref="IOrderRentalStore"/>).</summary>
    /// <param name="services">Die Service-Collection.</param>
    /// <returns>Die Service-Collection zur Verkettung.</returns>
    public static IServiceCollection AddOrderRental(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IOrderRentalStore, OrderRentalStore>();

        return services;
    }
}
