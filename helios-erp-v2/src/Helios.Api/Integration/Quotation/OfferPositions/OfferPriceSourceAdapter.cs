using FluentResults;
using Helios.Modules.Customer.Application.Customers;
using Helios.Modules.Item.Application.Prices;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.SystemAdmin.Application.Companies;
using MediatR;

namespace Helios.Api.Integration.Quotation.OfferPositions;

/// <summary>
/// Adapter des Ports <see cref="IOfferPriceSource"/> (Offerte → Artikel, Kunden, Systemverwaltung;
/// Geschäftskern-Vertrag M-4): <see cref="FindItemPrice"/>, <see cref="GetCustomerOption"/> und
/// <see cref="GetCompanyPricingDefaults"/>. Welche Preisliste gilt, entscheidet die Offerte; der
/// Adapter reicht nur weiter und gibt Fehler unverändert zurück.
/// </summary>
internal sealed class OfferPriceSourceAdapter(ISender sender) : IOfferPriceSource
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<OfferPriceListRef>> GetFallbackPriceListAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        var defaults = await sender.Send(new GetCompanyPricingDefaults(departmentId), cancellationToken);
        return defaults.IsFailed
            ? Result.Fail<OfferPriceListRef>(defaults.Errors)
            : Result.Ok(new OfferPriceListRef(defaults.Value.FallbackPriceListId, defaults.Value.FallbackPriceListLegacyId));
    }

    /// <inheritdoc />
    public async Task<Result<OfferPriceListRef>> GetCustomerPriceListAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var customer = await sender.Send(new GetCustomerOption(customerId), cancellationToken);
        return customer.IsFailed
            ? Result.Fail<OfferPriceListRef>(customer.Errors)
            : Result.Ok(new OfferPriceListRef(customer.Value.PriceListId, customer.Value.PriceListLegacyId));
    }

    /// <inheritdoc />
    public async Task<Result<OfferPriceQuote>> FindPriceAsync(OfferPriceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var quote = await sender.Send(
            new FindItemPrice(
                request.ItemId,
                request.Date,
                request.Quantity,
                PriceListId: request.PriceList.PriceListId,
                PriceListLegacyId: request.PriceList.PriceListLegacyId,
                FallbackPriceListId: request.FallbackPriceList.PriceListId,
                FallbackPriceListLegacyId: request.FallbackPriceList.PriceListLegacyId),
            cancellationToken);
        return quote.IsFailed
            ? Result.Fail<OfferPriceQuote>(quote.Errors)
            : Result.Ok(new OfferPriceQuote(quote.Value.HasPrice, quote.Value.UnitPrice, quote.Value.Source, quote.Value.PriceListId));
    }
}
