using Helios.Modules.Warehouse.Application.Rental.Transfers;
using Helios.Modules.Warehouse.Infrastructure.Persistence;

namespace Helios.Modules.Warehouse.Infrastructure.Rental.Transfers;

/// <summary>
/// Speichert nur <see cref="WarehouseDbContext"/>: die Unterbrechung eines Transfers, wenn der fremde Schritt
/// gescheitert ist und der Befehl darum einen Fehler meldet (die Klammer speichert dann nichts).
/// </summary>
internal sealed class RentTransferProtocol(WarehouseDbContext context) : IRentTransferProtocol
{
    public async Task SaveAsync(CancellationToken cancellationToken) =>
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
}
