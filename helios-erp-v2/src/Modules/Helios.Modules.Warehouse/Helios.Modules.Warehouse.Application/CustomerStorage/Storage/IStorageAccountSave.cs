namespace Helios.Modules.Warehouse.Application.CustomerStorage.Storage;

/// <summary>
/// Speichert «Konto eröffnen» sofort und nur im Kontext des Lagers, damit der Befehl ein gleichzeitiges Eröffnen erkennt
/// (KE 5.1, wiederholbar). Verletzt die Speicherung einen eindeutigen Index (z. B. <c>customer_storage_positions</c> je
/// Position oder das Konto je Kunde und Art), meldet die Umsetzung eine
/// <see cref="Helios.Shared.Domain.Exceptions.ConcurrencyConflictException"/> und hat die verfolgten Änderungen verworfen
/// (<c>HeliosDbContext.SaveChangesAsync</c>). Umsetzung: <c>W/Infrastructure/CustomerStorage/Storage/StorageAccountSave.cs</c>.
/// </summary>
public interface IStorageAccountSave
{
    /// <summary>Speichert die verfolgten Änderungen des Lagers.</summary>
    Task SaveAsync(CancellationToken cancellationToken);
}
