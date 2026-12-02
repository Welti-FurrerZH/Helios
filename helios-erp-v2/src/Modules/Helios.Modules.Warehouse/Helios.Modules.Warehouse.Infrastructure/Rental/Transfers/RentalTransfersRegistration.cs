using Helios.Modules.Warehouse.Application.Rental.Transfers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Warehouse.Infrastructure.Rental.Transfers;

/// <summary>
/// Registrierung der Maske «Transfer Mietartikel» (Paket MT): Lesesicht und Protokoll. Die Handler findet
/// MediatR in der Anwendungsschicht; Repositories und Ports registriert <c>AddRentalPersistence()</c> bzw. der Host.
/// </summary>
public static class RentalTransfersRegistration
{
    public static IServiceCollection AddRentalTransfers(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<IRentTransferReadStore, RentTransferReadStore>();
        services.TryAddScoped<IRentTransferProtocol, RentTransferProtocol>();
        return services;
    }
}
