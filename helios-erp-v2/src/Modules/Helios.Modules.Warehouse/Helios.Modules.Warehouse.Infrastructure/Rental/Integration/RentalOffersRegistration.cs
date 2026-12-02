using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Integration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Warehouse.Infrastructure.Rental.Integration;

/// <summary>
/// Registrierung der Angebote des Mietkontos (Paket MA, Gesamtplan 3.3, 3.4): Lesesicht und der modulinterne
/// Vertrag <see cref="IRentLedger"/>. Die Handler der Angebote findet MediatR in der Anwendungsschicht; Ports,
/// Repositories und <c>RentalSettings</c> registriert <c>AddRentalPersistence()</c>.
/// </summary>
public static class RentalOffersRegistration
{
    public static IServiceCollection AddRentalOffers(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<IRentIntegrationReadStore, RentIntegrationReadStore>();

        // Je Anfrage ein Ledger: Er merkt sich neue Konten, Positionen und gebuchte Bewegungen bis zum Speichern.
        services.TryAddScoped<IRentLedger, RentLedger>();
        return services;
    }
}
