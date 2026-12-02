using FluentResults;
using Helios.Api.Integration.Warehouse.Core;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.SystemAdmin.Application.Companies;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Shared.Application.Errors;
using MediatR;

namespace Helios.Api.Integration.Warehouse.Rental;

/// <summary>
/// <see cref="IRentItemPricing"/> (Entwurf Mietkonto 6.3; Gesamtplan 3.2): Verkaufsartikel über
/// <see cref="ListRentSaleItems"/> (VM-6), Preise über <see cref="FindItemPrices"/> mit der Preisliste nach
/// altem Schlüssel und der Standardpreisliste der Firma (<see cref="GetCompanyPricingDefaults"/>) als
/// Rückfall; je Abfrage höchstens 200 Ids. Eine Fachregel enthält er nicht.
/// </summary>
/// <remarks>
/// Der Port kennt kein <c>Result</c>: Ein unerwarteter Fehler bricht mit einer Ausnahme ab. «Kein Preis» ist
/// kein Fehler (<c>HasPrice = false</c>, Muster <c>AmortizationPriceSourceAdapter</c>). Meldet die
/// Preisfindung eine fehlende Liste (Regelfehler, für beide Listen derselbe), versucht der Adapter der Reihe
/// nach: allein die Standardpreisliste, dann allein die verlangte Liste ohne Rückfall; fehlen beide, hat kein
/// Artikel einen Preis. Die Stufe, die gilt, behält er für die übrigen Teile der Abfrage.
/// </remarks>
internal sealed class RentItemPricingAdapter(ISender sender) : IRentItemPricing
{
    /// <summary>Eine Stufe der Preisfindung: verlangte Liste (alter Schlüssel) und ob die Standardpreisliste mitgilt.</summary>
    private sealed record Attempt(int? PriceListLegacyId, bool WithFallback);

    public bool IsAvailable => true;

    public async Task<IReadOnlyList<RentSaleItem>> FindSaleItemsAsync(IReadOnlyCollection<Guid> rentItemIds, CancellationToken cancellationToken)
    {
        var result = new List<RentSaleItem>();
        foreach (var chunk in WarehouseIntegrationIds.Chunks(rentItemIds))
        {
            var items = await sender.Send(new ListRentSaleItems(chunk), cancellationToken);
            if (items.IsFailed)
            {
                throw WarehouseIntegrationFailure.Of(nameof(ListRentSaleItems), items);
            }

            result.AddRange(items.Value.Select(item => new RentSaleItem(item.RentItemId, item.SaleItemIds)));
        }

        return result;
    }

    public async Task<IReadOnlyList<RentItemRate>> GetRatesAsync(
        IReadOnlyCollection<Guid> itemIds,
        DateOnly date,
        int? priceListLegacyId,
        CancellationToken cancellationToken)
    {
        var chunks = WarehouseIntegrationIds.Chunks(itemIds).ToList();
        if (chunks.Count == 0)
        {
            return [];
        }

        var defaults = await sender.Send(new GetCompanyPricingDefaults(), cancellationToken);
        if (defaults.IsFailed)
        {
            throw WarehouseIntegrationFailure.Of(nameof(GetCompanyPricingDefaults), defaults);
        }

        var attempts = Attempts(priceListLegacyId is > 0 ? priceListLegacyId : null, defaults.Value);
        var start = 0;
        var result = new List<RentItemRate>();
        foreach (var chunk in chunks)
        {
            Result<IReadOnlyList<ItemPriceQuoteDto>>? quotes = null;
            var index = start;
            for (; index < attempts.Count; index++)
            {
                quotes = await QuoteAsync(chunk, date, attempts[index], defaults.Value, cancellationToken);
                if (!(quotes.IsFailed && quotes.HasError<BusinessRuleError>()))
                {
                    break;
                }
            }

            // Die gültige Stufe gilt auch für die übrigen Teile (dieselben Listen).
            start = index;
            if (quotes is null || index == attempts.Count)
            {
                result.AddRange(chunk.Select(itemId => new RentItemRate(itemId, false, 0m)));
                continue;
            }

            if (quotes.IsFailed)
            {
                throw WarehouseIntegrationFailure.Of(nameof(FindItemPrices), quotes);
            }

            result.AddRange(quotes.Value.Select(quote => new RentItemRate(quote.ItemId, quote.HasPrice, quote.HasPrice ? quote.UnitPrice : 0m)));
        }

        return result;
    }

    /// <summary>
    /// Die Stufen: verlangte Liste mit Standardpreisliste; fehlt eine der beiden, allein die
    /// Standardpreisliste, dann allein die verlangte Liste (ohne Rückfall). Ohne verlangte Liste nur die
    /// Standardpreisliste; ohne Standardpreisliste nur die verlangte Liste.
    /// </summary>
    private static List<Attempt> Attempts(int? listLegacyId, CompanyPricingDefaultsDto defaults)
    {
        var hasFallback = (defaults.FallbackPriceListId is { } fallbackId && fallbackId != Guid.Empty) || defaults.FallbackPriceListLegacyId is > 0;
        if (listLegacyId is null || !hasFallback)
        {
            return [new Attempt(listLegacyId, hasFallback)];
        }

        return [new Attempt(listLegacyId, true), new Attempt(null, true), new Attempt(listLegacyId, false)];
    }

    private Task<Result<IReadOnlyList<ItemPriceQuoteDto>>> QuoteAsync(
        Guid[] itemIds,
        DateOnly date,
        Attempt attempt,
        CompanyPricingDefaultsDto defaults,
        CancellationToken cancellationToken) =>
        sender.Send(
            new FindItemPrices(
                itemIds,
                date,
                PriceListLegacyId: attempt.PriceListLegacyId,
                FallbackPriceListId: attempt.WithFallback ? defaults.FallbackPriceListId : null,
                FallbackPriceListLegacyId: attempt.WithFallback ? defaults.FallbackPriceListLegacyId : null),
            cancellationToken);
}
