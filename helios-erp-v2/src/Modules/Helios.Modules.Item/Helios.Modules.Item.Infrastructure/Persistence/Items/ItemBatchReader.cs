using Helios.Modules.Item.Application.Items;
using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Domain.Prices;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Item.Infrastructure.Persistence.Items;

/// <summary>
/// Gebündelter Lesezugriff auf Artikel und Preise (Entwurf Rechnung 6.3, VR-3). Mandanten- und
/// Löschfilter sind im Modell hinterlegt; gelesen wird ohne Verfolgung, je Aufruf eine Abfrage.
/// </summary>
/// <remarks>
/// Artikel über den Primärschlüssel bzw. den Index (Mandant, Nummer), Preise über den Index
/// (Mandant, Artikel). Die Suche nach
/// Funktion liest die aktiven Artikel mit einer der Funktionen; die Tabelle der Artikel ist klein,
/// ein eigener Index ist dafür nicht nötig.
/// </remarks>
internal sealed class ItemBatchReader(ItemDbContext context) : IItemBatchReader
{
    public async Task<IReadOnlyList<ItemDefinition>> ListByIdsAsync(IReadOnlyCollection<ItemId> ids, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return [];
        }

        return await ByIds(ids).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ItemDefinition>> ListByNumbersAsync(IReadOnlyCollection<string> numbers, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(numbers);
        if (numbers.Count == 0)
        {
            return [];
        }

        return await ByNumbers(numbers).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ItemPrice>> ListPricesByItemsAsync(IReadOnlyCollection<ItemId> itemIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        if (itemIds.Count == 0)
        {
            return [];
        }

        return await PricesOf(itemIds).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ItemDefinition>> ListActiveByFunctionsAsync(
        IReadOnlyCollection<Guid> functionIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(functionIds);
        if (functionIds.Count == 0)
        {
            return [];
        }

        return await ActiveByFunctions(functionIds).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    internal IQueryable<ItemDefinition> ByIds(IReadOnlyCollection<ItemId> ids)
    {
        var wanted = ids.Distinct().ToList();
        return context.Set<ItemDefinition>().AsNoTracking().Where(item => wanted.Contains(item.Id));
    }

    internal IQueryable<ItemDefinition> ByNumbers(IReadOnlyCollection<string> numbers)
    {
        var wanted = numbers.Distinct(StringComparer.Ordinal).ToList();
        return context.Set<ItemDefinition>().AsNoTracking().Where(item => wanted.Contains(item.Number));
    }

    internal IQueryable<ItemPrice> PricesOf(IReadOnlyCollection<ItemId> itemIds)
    {
        var wanted = itemIds.Distinct().ToList();
        return context.Set<ItemPrice>().AsNoTracking().Where(price => wanted.Contains(price.ItemId));
    }

    internal IQueryable<ItemDefinition> ActiveByFunctions(IReadOnlyCollection<Guid> functionIds)
    {
        var wanted = functionIds.Distinct().Select(id => (Guid?)id).ToList();
        return context.Set<ItemDefinition>()
            .AsNoTracking()
            .Where(item => item.IsActive && (wanted.Contains(item.EmployeeFunctionId) || wanted.Contains(item.VehicleFunctionId)))
            .OrderBy(item => item.Number)
            .ThenBy(item => item.Id);
    }
}

/// <summary>
/// Registrierung des gebündelten Lesezugriffs. Aufgerufen aus <c>AddItemInfrastructure</c> (eine Zeile
/// bei der Zusammenführung): <c>services.AddItemBatchReader();</c>
/// </summary>
public static class ItemBatchReaderRegistration
{
    /// <summary>Trägt den gebündelten Lesezugriff ein (<see cref="IItemBatchReader"/>).</summary>
    public static IServiceCollection AddItemBatchReader(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IItemBatchReader, ItemBatchReader>();
        return services;
    }
}
