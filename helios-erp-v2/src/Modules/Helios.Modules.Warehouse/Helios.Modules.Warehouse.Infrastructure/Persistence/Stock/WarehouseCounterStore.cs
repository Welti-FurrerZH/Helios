using Helios.Modules.Warehouse.Domain.Counters;
using Helios.Modules.Warehouse.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;

/// <summary>
/// Vergibt Nummern aus <c>warehouse.warehouse_counters</c> mit einer Anweisung
/// <c>INSERT … ON CONFLICT … DO UPDATE … RETURNING</c> (Gesamtplan 3.3; Muster
/// <c>OrderNumberAllocator</c>): gleichzeitige Aufrufe erhalten verschiedene Nummern, ohne Sperre im
/// Programm. Benutzt von <c>IWarehouseCounter</c> (Inventur), <c>IRentExportKeyCounter</c> (Mietkonto),
/// <c>IGoodsNumberAllocator</c> (Kundenlager).
/// </summary>
internal sealed class WarehouseCounterStore(WarehouseDbContext context)
{
    /// <summary>Höchstens so viele Nummern in einem Aufruf.</summary>
    public const int MaxCount = 10_000;

    // {0} = Mandant, {1} = Schlüssel, {2} = Untergrenze (höchste schon vergebene Nummer), {3} = Anzahl.
    // Tabellen- und Spaltennamen stehen fest; sie stammen nicht aus einer Eingabe.
    internal const string Sql =
        "INSERT INTO " + WarehouseDbContext.SchemaName + "." + WarehouseCounterConfiguration.TableName
        + " AS c (tenant_id, \"key\", \"value\") VALUES ({0}, {1}, GREATEST({2}, 0) + {3}) "
        + "ON CONFLICT (tenant_id, \"key\") DO UPDATE SET \"value\" = GREATEST(c.\"value\", {2}) + {3} "
        + "RETURNING c.\"value\" - {3} + 1 AS \"Value\"";

    /// <summary>Reserviert <paramref name="count"/> fortlaufende Nummern; die erste ist max(Zählerstand, floor) + 1.</summary>
    /// <param name="key">Schlüssel (<see cref="WarehouseCounterKeys"/>).</param>
    /// <param name="floor">Höchste schon vergebene Nummer (aus den Daten des Bereichs), ab 0.</param>
    /// <param name="count">Anzahl Nummern, 1 bis <see cref="MaxCount"/>.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    /// <returns>Die erste reservierte Nummer.</returns>
    public async Task<long> ReserveAsync(string key, long floor, int count, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (key.Length > WarehouseCounterKeys.MaxLength)
        {
            throw new ArgumentException($"Der Schlüssel hat höchstens {WarehouseCounterKeys.MaxLength} Zeichen.", nameof(key));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(floor);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, MaxCount);

        var tenantId = context.CurrentTenantId;
        if (tenantId == Guid.Empty)
        {
            throw new InvalidOperationException("Ohne Mandant kann keine Nummer des Lagers vergeben werden.");
        }

        // Nicht weiter zusammensetzen (kein Where, kein First): Die Anweisung ist kein SELECT.
        var numbers = await context.Database
            .SqlQueryRaw<long>(Sql, tenantId, key, floor, count)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return numbers.Count == 1
            ? numbers[0]
            : throw new InvalidOperationException("Der Zähler des Lagers hat nicht genau eine Nummer geliefert.");
    }
}

/// <summary>«Inventar ID» der Inventurläufe (<see cref="IWarehouseCounter"/>; Schlüssel <c>inventory-number</c>).</summary>
internal sealed class WarehouseInventoryCounter(WarehouseDbContext context, WarehouseCounterStore store) : IWarehouseCounter
{
    public async Task<int> NextInventoryNumberAsync(CancellationToken ct = default)
    {
        var tenantId = context.CurrentTenantId;
        if (tenantId == Guid.Empty)
        {
            throw new InvalidOperationException("Ohne Mandant kann keine Inventurnummer vergeben werden.");
        }

        // Untergrenze: die höchste Nummer auch gelöschter Läufe (Index tenant_id, number).
        var highest = await context.Set<InventoryRun>()
            .IgnoreQueryFilters()
            .Where(run => run.TenantId == tenantId)
            .MaxAsync(run => (int?)run.Number, ct)
            .ConfigureAwait(false) ?? 0;

        var next = await store.ReserveAsync(WarehouseCounterKeys.InventoryNumber, highest, 1, ct).ConfigureAwait(false);
        return next <= int.MaxValue
            ? (int)next
            : throw new InvalidOperationException("Die Inventurnummern sind aufgebraucht.");
    }
}
