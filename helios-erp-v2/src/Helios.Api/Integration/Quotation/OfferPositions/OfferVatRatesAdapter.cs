using FluentResults;
using Helios.Modules.Finance.Application.Vat;
using Helios.Modules.Quotation.Application.Common.Ports;
using MediatR;

namespace Helios.Api.Integration.Quotation.OfferPositions;

/// <summary>
/// Adapter des Ports <see cref="IOfferVatRates"/> (Offerte → Finanzen; Geschäftskern-Vertrag M-4):
/// <see cref="ListVatRatesOn"/> für alle Codes in einem Aufruf, <see cref="GetVatRateOn"/> für einen.
/// </summary>
internal sealed class OfferVatRatesAdapter(ISender sender) : IOfferVatRates
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyDictionary<Guid, decimal?>>> GetRatesOnAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var rates = await sender.Send(new ListVatRatesOn(date), cancellationToken);
        if (rates.IsFailed)
        {
            return Result.Fail<IReadOnlyDictionary<Guid, decimal?>>(rates.Errors);
        }

        var byCode = new Dictionary<Guid, decimal?>();
        foreach (var rate in rates.Value)
        {
            byCode[rate.VatCodeId] = rate.HasRate ? rate.Percentage : null;
        }

        return Result.Ok<IReadOnlyDictionary<Guid, decimal?>>(byCode);
    }

    /// <inheritdoc />
    public async Task<Result<decimal?>> GetRateOnAsync(Guid vatCodeId, DateOnly date, CancellationToken cancellationToken)
    {
        var rate = await sender.Send(new GetVatRateOn(vatCodeId, date), cancellationToken);
        return rate.IsFailed
            ? Result.Fail<decimal?>(rate.Errors)
            : Result.Ok(rate.Value.HasRate ? rate.Value.Percentage : null);
    }
}
