using FluentResults;
using Helios.Modules.Finance.Application.Vat;
using Helios.Modules.Order.Application.Calculation;
using MediatR;

namespace Helios.Api.Integration.Order.Tasks;

/// <summary>
/// Adapter des Ports <see cref="IOrderVatRates"/> (Auftrag → Finanzen; Geschäftskern-Vertrag M-4):
/// <see cref="ListVatRatesOn"/> für alle Codes in einem Aufruf. Fehler gehen unverändert zurück.
/// Gleich wie die Offerte (<c>OfferVatRatesAdapter</c>).
/// </summary>
internal sealed class OrderVatRatesAdapter(ISender sender) : IOrderVatRates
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
}
