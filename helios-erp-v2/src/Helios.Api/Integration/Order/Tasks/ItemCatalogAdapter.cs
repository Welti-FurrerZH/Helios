using Helios.Modules.Item.Application.Items;
using Helios.Modules.Item.Application.Prices;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.SystemAdmin.Application.Companies;
using Helios.Shared.Application.Errors;
using MediatR;

namespace Helios.Api.Integration.Order.Tasks;

/// <summary>
/// Adapter des Ports <see cref="IItemCatalog"/> (Auftrag → Artikel, Systemverwaltung;
/// Geschäftskern-Vertrag M-4): <see cref="GetItemOption"/> in der Sprache des Auftrags,
/// <see cref="FindItemPrice"/> mit der Standardpreisliste der Firma aus
/// <see cref="GetCompanyPricingDefaults"/>. Eine Fachregel enthält er nicht.
/// </summary>
/// <remarks>
/// Der Port meldet einen unbekannten Artikel als <c>null</c> und «kein Preis» als 0. Eine
/// Preisfindung, die an einer Regel scheitert (etwa eine nicht mehr vorhandene Preisliste), gilt
/// als «kein Preis»; jeder andere Fehler ist unerwartet und bricht mit einer Ausnahme ab. Den
/// Bereich kennt dieser Port nicht; die Positionen des Auftrags fragen deshalb
/// <c>IOrderPriceSource</c> (<see cref="OrderPriceSourceAdapter"/>).
/// </remarks>
internal sealed class ItemCatalogAdapter(ISender sender) : IItemCatalog
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<ItemSnapshot?> GetAsync(Guid itemId, string language, CancellationToken cancellationToken)
    {
        if (itemId == Guid.Empty)
        {
            return null;
        }

        var option = await sender.Send(new GetItemOption(itemId, language), cancellationToken);
        if (option.IsSuccess)
        {
            return ToSnapshot(option.Value);
        }

        if (option.HasError<NotFoundError>())
        {
            return null;
        }

        throw OrderTaskIntegrationFailure.Of(nameof(GetItemOption), option);
    }

    /// <inheritdoc />
    public async Task<decimal> FindUnitPriceAsync(Guid itemId, DateOnly date, Guid? priceListId, CancellationToken cancellationToken)
    {
        var defaults = await sender.Send(new GetCompanyPricingDefaults(), cancellationToken);
        if (defaults.IsFailed)
        {
            throw OrderTaskIntegrationFailure.Of(nameof(GetCompanyPricingDefaults), defaults);
        }

        var quote = await sender.Send(
            new FindItemPrice(
                itemId,
                date,
                PriceListId: priceListId,
                FallbackPriceListId: defaults.Value.FallbackPriceListId,
                FallbackPriceListLegacyId: defaults.Value.FallbackPriceListLegacyId),
            cancellationToken);
        if (quote.IsSuccess)
        {
            return quote.Value.HasPrice ? quote.Value.UnitPrice : 0m;
        }

        if (quote.HasError<NotFoundError>() || quote.HasError<BusinessRuleError>())
        {
            return 0m;
        }

        throw OrderTaskIntegrationFailure.Of(nameof(FindItemPrice), quote);
    }

    private static ItemSnapshot ToSnapshot(ItemOptionDto option) =>
        new(
            option.Id,
            option.Number,
            option.Name,
            option.GroupTypeNumber,
            option.IsWarehouseRent,
            option.IsDiscountAllowed,
            option.IsFlatPrice,
            option.IsActive,
            option.UnitNumber,
            option.VatCodeDomesticId);
}
