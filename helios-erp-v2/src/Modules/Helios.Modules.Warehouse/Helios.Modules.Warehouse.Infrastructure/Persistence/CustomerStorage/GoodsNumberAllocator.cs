using Helios.Modules.Warehouse.Domain.Counters;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.CustomerStorage.Rules;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.CustomerStorage;

/// <summary>
/// Nummern der Güter über <see cref="WarehouseCounterStore"/> (Entwurf Kundenlager 3.8; Gesamtplan 3.3): je
/// Aufruf eine Anweisung am Zähler, Untergrenze aus den Daten (auch gelöschte Güter). Gleichzeitiges Anlegen
/// ergibt verschiedene Nummern (berichtigt F-KL-14).
/// </summary>
internal sealed class GoodsNumberAllocator(WarehouseDbContext context, WarehouseCounterStore store) : IGoodsNumberAllocator
{
    public async Task<IReadOnlyList<int>> NextUniqueNumbersAsync(int count, CancellationToken ct = default)
    {
        EnsureCount(count);
        var tenantId = RequireTenant();

        // Index (tenant_id, unique_number).
        var highest = await UniqueFloorQuery(context.Set<CustomerGood>(), tenantId)
            .MaxAsync(number => (int?)number, ct)
            .ConfigureAwait(false) ?? 0;

        var first = await store.ReserveAsync(WarehouseCounterKeys.GoodsUnique, Math.Max(0, highest), count, ct).ConfigureAwait(false);
        if (first < 1 || first + count - 1 > int.MaxValue)
        {
            throw new InvalidOperationException("Die Nummern der Güter sind aufgebraucht.");
        }

        return Enumerable.Range((int)first, count).ToList();
    }

    public async Task<IReadOnlyList<int>> NextLabelNumbersAsync(Guid customerId, bool isCrate, int count, CancellationToken ct = default)
    {
        if (customerId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(CustomerStorageRuleNames.CustomerRequired, "Bitte einen Kunden wählen.");
        }

        EnsureCount(count);
        var tenantId = RequireTenant();
        var (from, to) = LabelNumbers.Range(isCrate);

        // Index (tenant_id, customer_id, label_number); auch gelöschte Güter (Original MAX + 1 ohne Löschfilter).
        var highest = await LabelFloorQuery(context.Set<CustomerGood>(), tenantId, customerId, from, to)
            .MaxAsync(number => (int?)number, ct)
            .ConfigureAwait(false) ?? from - 1;

        var key = WarehouseCounterKeys.GoodsLabel(customerId, isCrate);
        var first = await store.ReserveAsync(key, Math.Max(from - 1, highest), count, ct).ConfigureAwait(false);
        var last = first + count - 1;
        if (first < from || last > to)
        {
            throw new BusinessRuleViolationException(
                CustomerStorageRuleNames.LabelRangeExhausted,
                isCrate
                    ? "Die Etiketten-Nr. der Kisten dieses Kunden sind aufgebraucht."
                    : $"Die Etiketten-Nr. der Objekte dieses Kunden reichen nur bis {to}; bitte Kisten verwenden oder Nummern von Hand vergeben.");
        }

        return Enumerable.Range((int)first, count).ToList();
    }

    /// <summary>«Nr.» aller Güter des Mandanten, auch gelöschter.</summary>
    internal static IQueryable<int> UniqueFloorQuery(IQueryable<CustomerGood> goods, Guid tenantId) =>
        goods
            .IgnoreQueryFilters()
            .Where(good => good.TenantId == tenantId)
            .Select(good => good.UniqueNumber);

    /// <summary>Etiketten-Nr. des Kunden im Bereich, auch gelöschter Güter.</summary>
    internal static IQueryable<int> LabelFloorQuery(IQueryable<CustomerGood> goods, Guid tenantId, Guid customerId, int from, int to) =>
        goods
            .IgnoreQueryFilters()
            .Where(good => good.TenantId == tenantId
                && good.CustomerId == customerId
                && good.LabelNumber >= from
                && good.LabelNumber <= to)
            .Select(good => good.LabelNumber!.Value);

    private static void EnsureCount(int count)
    {
        if (count < 1 || count > CustomerStorageValues.MaxNewGoods)
        {
            throw new BusinessRuleViolationException(
                CustomerStorageRuleNames.CountInvalid,
                $"Bitte 1 bis {CustomerStorageValues.MaxNewGoods} neue Güter angeben.");
        }
    }

    private Guid RequireTenant()
    {
        var tenantId = context.CurrentTenantId;
        return tenantId != Guid.Empty
            ? tenantId
            : throw new InvalidOperationException("Ohne Mandant kann keine Nummer eines Guts vergeben werden.");
    }
}
