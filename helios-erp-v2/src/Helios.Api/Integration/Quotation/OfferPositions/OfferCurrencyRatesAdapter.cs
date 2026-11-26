using FluentResults;
using Helios.Modules.Finance.Application.Currencies;
using Helios.Modules.Quotation.Application.Common.Ports;
using MediatR;

namespace Helios.Api.Integration.Quotation.OfferPositions;

/// <summary>
/// Adapter des Ports <see cref="IOfferCurrencyRates"/> (Offerte → Finanzen; Geschäftskern-Vertrag
/// M-4): <see cref="GetExchangeRate"/> (Vertrag VA-2) und die Hauswährung aus
/// <see cref="ListCurrencyOptions"/>.
/// </summary>
internal sealed class OfferCurrencyRatesAdapter(ISender sender) : IOfferCurrencyRates
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<OfferExchangeRate>> GetRateAsync(Guid currencyId, DateOnly date, CancellationToken cancellationToken)
    {
        var rate = await sender.Send(new GetExchangeRate(currencyId, date), cancellationToken);
        return rate.IsFailed
            ? Result.Fail<OfferExchangeRate>(rate.Errors)
            : Result.Ok(new OfferExchangeRate(rate.Value.CurrencyId, rate.Value.IsoCode, rate.Value.IsBaseCurrency, rate.Value.Rate, rate.Value.Found));
    }

    /// <inheritdoc />
    public async Task<Result<OfferHomeCurrency?>> GetHomeCurrencyAsync(CancellationToken cancellationToken)
    {
        var options = await sender.Send(new ListCurrencyOptions(), cancellationToken);
        if (options.IsFailed)
        {
            return Result.Fail<OfferHomeCurrency?>(options.Errors);
        }

        var home = options.Value.FirstOrDefault(option => option.IsBaseCurrency);
        return Result.Ok<OfferHomeCurrency?>(home is null ? null : new OfferHomeCurrency(home.Id, home.IsoCode));
    }
}
