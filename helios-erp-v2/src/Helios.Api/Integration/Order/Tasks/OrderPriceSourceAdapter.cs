using FluentResults;
using Helios.Modules.Item.Application.Prices;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.SystemAdmin.Application.Companies;
using MediatR;

namespace Helios.Api.Integration.Order.Tasks;

/// <summary>
/// Adapter des Ports <see cref="IOrderPriceSource"/> (Auftrag → Artikel, Systemverwaltung;
/// Geschäftskern-Vertrag M-4): Standardpreisliste des Bereichs, sonst der Firma, aus
/// <see cref="GetCompanyPricingDefaults"/>, dann <see cref="FindItemPrice"/> mit der Preisliste des
/// Belegs, die der Auftrag bestimmt. Fehler gehen unverändert zurück; eine Fachregel enthält er nicht.
/// Gleich wie die Offerte (<c>OfferPriceSourceAdapter</c>).
/// </summary>
internal sealed class OrderPriceSourceAdapter(ISender sender) : IOrderPriceSource
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<OrderPriceQuote>> FindPriceAsync(OrderPriceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var defaults = await sender.Send(new GetCompanyPricingDefaults(request.DepartmentId), cancellationToken);
        if (defaults.IsFailed)
        {
            return Result.Fail<OrderPriceQuote>(defaults.Errors);
        }

        var quote = await sender.Send(
            new FindItemPrice(
                request.ItemId,
                request.Date,
                PriceListId: request.PriceListId,
                FallbackPriceListId: defaults.Value.FallbackPriceListId,
                FallbackPriceListLegacyId: defaults.Value.FallbackPriceListLegacyId),
            cancellationToken);
        if (quote.IsFailed)
        {
            return Result.Fail<OrderPriceQuote>(quote.Errors);
        }

        return Result.Ok(quote.Value.HasPrice ? new OrderPriceQuote(true, quote.Value.UnitPrice) : OrderPriceQuote.None);
    }
}
