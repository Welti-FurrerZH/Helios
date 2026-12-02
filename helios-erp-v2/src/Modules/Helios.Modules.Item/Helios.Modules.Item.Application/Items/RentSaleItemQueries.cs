using FluentResults;
using Helios.Modules.Item.Domain.Items;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Item.Application.Items;

// Angebot der Artikel an das Mietkonto (Entwurf Mietkonto 6.4 VM-6, Signaturen 8.6; Paket MV der
// Lager-Welle W1). Ohne Route, nur über ISender (Adapter RentItemPricingAdapter im Host):
//
//   var sale = await sender.Send(new ListRentSaleItems(rentItemIds), cancellationToken);   // höchstens 200 Ids
//
// Wird Mietgut verkauft, verrechnet das Mietkonto den Verkaufsartikel: den Artikel, dessen 4.
// Nummer die Nummer des Mietartikels trägt (Original usp_CUST_RENT_SaleItemBalanceRentAccountDetail,
// «LTRIM(RTRIM(strItemNo4)) = LTRIM(RTRIM(strItemNo))», dbStatus <> 'D'). Die Abfrage verlangt wie
// die Artikelsuche nur eine Anmeldung (Vertrag M-9).

/// <summary>Die Verkaufsartikel eines Mietartikels.</summary>
/// <param name="RentItemId">Der Mietartikel.</param>
/// <param name="SaleItemIds">
/// Die nicht gelöschten Artikel, deren 4. Nummer (getrimmt, ohne Rücksicht auf Gross- und
/// Kleinschreibung) gleich der Nummer des Mietartikels ist; nach Nummer, Bezeichnung, Id. Leer, wenn
/// es keinen gibt; inaktive Artikel zählen mit (wie im Original).
/// </param>
public sealed record RentSaleItemDto(Guid RentItemId, IReadOnlyList<Guid> SaleItemIds);

/// <summary>
/// Je Mietartikel seine Verkaufsartikel. Die Antwort folgt der Reihenfolge der Anfrage, jede Id
/// einmal; unbekannte Ids (auch die leere Id, gelöschte Artikel und Artikel anderer Mandanten)
/// fehlen. Ein Mietartikel ohne Nummer hat keinen Verkaufsartikel.
/// </summary>
/// <param name="RentItemIds">Höchstens <see cref="ItemBatchLimits.MaxIds"/> Ids, doppelte mitgezählt.</param>
public sealed record ListRentSaleItems(IReadOnlyList<Guid> RentItemIds) : IQuery<IReadOnlyList<RentSaleItemDto>>;

/// <summary>Regeln von <see cref="ListRentSaleItems"/>, rein und getestet.</summary>
public static class RentSaleItemRules
{
    /// <summary>Seitengrösse der Suche nach Verkaufsartikeln.</summary>
    public const int PageSize = 200;

    /// <summary>
    /// Ob <paramref name="candidate"/> ein Verkaufsartikel zur Nummer <paramref name="rentNumber"/>
    /// ist: beide getrimmt gleich, ohne Rücksicht auf Gross- und Kleinschreibung (wie der Vergleich
    /// des Originals). Eine leere Nummer trifft nie: Im Original hätte sie jeden Artikel ohne 4.
    /// Nummer getroffen und die Buchung mit «mehr als ein Wert» abgebrochen.
    /// </summary>
    /// <param name="rentNumber">Nummer des Mietartikels.</param>
    /// <param name="candidate">Der geprüfte Artikel.</param>
    public static bool IsSaleItemOf(string? rentNumber, ItemDefinition candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var number = (rentNumber ?? string.Empty).Trim();
        return number.Length > 0
            && !candidate.IsDeleted
            && string.Equals(candidate.Number4.Trim(), number, StringComparison.OrdinalIgnoreCase);
    }
}

public sealed class ListRentSaleItemsHandler(
    IItemBatchReader reader,
    IItemRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListRentSaleItems, IReadOnlyList<RentSaleItemDto>>
{
    public async Task<Result<IReadOnlyList<RentSaleItemDto>>> Handle(ListRentSaleItems query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<RentSaleItemDto>>(new UnauthorizedError());
        }

        var requested = query.RentItemIds ?? [];
        if (requested.Count > ItemBatchLimits.MaxIds)
        {
            return Result.Fail<IReadOnlyList<RentSaleItemDto>>(ItemBatchLimits.TooManyIds(nameof(ListRentSaleItems.RentItemIds), requested.Count));
        }

        var ids = requested.Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0)
        {
            return Result.Ok<IReadOnlyList<RentSaleItemDto>>([]);
        }

        var rentItems = (await reader.ListByIdsAsync([.. ids.Select(ItemId.From)], cancellationToken).ConfigureAwait(false))
            .ToDictionary(item => item.Id.Value);

        // Je verschiedene Nummer eine Suche (der Artikelstamm hat keinen Index auf der 4. Nummer; im
        // Original 840 Artikel): Die Suche findet sie über «enthält», der genaue Vergleich folgt hier.
        var saleItems = new Dictionary<string, IReadOnlyList<Guid>>(StringComparer.OrdinalIgnoreCase);
        foreach (var number in rentItems.Values.Select(item => item.Number.Trim()).Where(number => number.Length > 0))
        {
            if (!saleItems.ContainsKey(number))
            {
                saleItems[number] = await FindSaleItemsAsync(number, cancellationToken).ConfigureAwait(false);
            }
        }

        IReadOnlyList<RentSaleItemDto> result =
        [
            .. ids
                .Where(rentItems.ContainsKey)
                .Select(id => new RentSaleItemDto(
                    id,
                    saleItems.GetValueOrDefault(rentItems[id].Number.Trim()) ?? [])),
        ];
        return Result.Ok(result);
    }

    private async Task<IReadOnlyList<Guid>> FindSaleItemsAsync(string number, CancellationToken cancellationToken)
    {
        var found = new List<Guid>();
        var skip = 0;
        while (true)
        {
            var page = await repository.SearchAsync(
                new ItemSearchCriteria(number, null, null, null, null, false, skip, RentSaleItemRules.PageSize),
                cancellationToken).ConfigureAwait(false);
            found.AddRange(page.Items.Where(item => RentSaleItemRules.IsSaleItemOf(number, item)).Select(item => item.Id.Value));
            skip += page.Items.Count;
            if (page.Items.Count == 0 || skip >= page.TotalCount)
            {
                return found;
            }
        }
    }
}
