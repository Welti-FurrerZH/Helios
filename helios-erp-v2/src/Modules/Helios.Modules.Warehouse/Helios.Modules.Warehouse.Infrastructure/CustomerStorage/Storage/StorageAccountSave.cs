using Helios.Modules.Warehouse.Application.CustomerStorage.Storage;
using Helios.Modules.Warehouse.Infrastructure.Persistence;

namespace Helios.Modules.Warehouse.Infrastructure.CustomerStorage.Storage;

/// <summary>
/// Speichert nur <see cref="WarehouseDbContext"/>: «Konto eröffnen» vor dem Ende des Befehls, damit ein gleichzeitiges
/// Eröffnen als Konflikt erkannt und neu gelesen wird. Die Klammer des Befehls speichert danach nichts mehr.
/// </summary>
internal sealed class StorageAccountSave(WarehouseDbContext context) : IStorageAccountSave
{
    public async Task SaveAsync(CancellationToken cancellationToken) =>
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
}
