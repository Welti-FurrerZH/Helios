using Helios.Api.Integration.Order.Tasks;
using Helios.Modules.Item.Application.Prices;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Shared.Application.Errors;
using MediatR;
using Microsoft.Extensions.Options;

namespace Helios.Api.Integration.Order.Feedback;

/// <summary>
/// Adapter des Ports <see cref="IAmortizationPriceSource"/> (Auftrag → Artikel; Entwurf Rückmeldung
/// 6.2, RF-04): der Preis eines Artikels in der internen Preisliste der Firma
/// (<see cref="OrderFeedbackOptions.InternalPriceListLegacyId"/>) am Stichtag, über die vorhandene
/// Preisfindung <see cref="FindItemPrice"/>. Eine Fachregel enthält er nicht.
/// </summary>
/// <remarks>
/// <para>
/// Übergangslösung (Entwurf 6.2, «Was fehlt»): Das Modul Artikel bietet noch keine Preisabfrage für
/// mehrere Artikel in einem Aufruf. Der Adapter ruft deshalb <see cref="FindItemPrice"/> je
/// verschiedenem Artikel, höchstens <see cref="AmortizationPriceLimits.MaxItemsPerCall"/>; weitere
/// Artikel bleiben ohne Preis (der Aufrufer meldet es dem Benutzer).
/// </para>
/// <para>
/// «Kein Preis» ist kein Fehler: Ein unbekannter Artikel und eine Preisfindung, die an einer Regel
/// scheitert (etwa eine nicht mehr vorhandene Preisliste), fehlen im Ergebnis und gelten als 0.
/// Jeder andere Fehler (etwa eine fehlende Anmeldung) ist unerwartet und bricht mit einer Ausnahme
/// ab, wie bei <c>ItemCatalogAdapter</c>.
/// </para>
/// </remarks>
internal sealed class AmortizationPriceSourceAdapter(ISender sender, IOptions<OrderFeedbackOptions> options) : IAmortizationPriceSource
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, decimal>> FindAsync(IReadOnlyCollection<Guid> itemIds, DateOnly date, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itemIds);

        var priceList = options.Value.InternalPriceListLegacyId;
        var prices = new Dictionary<Guid, decimal>();
        foreach (var itemId in itemIds.Where(id => id != Guid.Empty).Distinct().Take(AmortizationPriceLimits.MaxItemsPerCall))
        {
            var quote = await sender.Send(new FindItemPrice(itemId, date, PriceListLegacyId: priceList), cancellationToken);
            if (quote.IsSuccess)
            {
                if (quote.Value.HasPrice)
                {
                    prices[itemId] = quote.Value.UnitPrice;
                }

                continue;
            }

            if (quote.HasError<NotFoundError>() || quote.HasError<BusinessRuleError>())
            {
                continue;
            }

            throw OrderTaskIntegrationFailure.Of(nameof(FindItemPrice), quote);
        }

        return prices;
    }
}
