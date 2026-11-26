using Helios.Modules.Finance.Application.Currencies;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Shared.Application.Errors;
using MediatR;

namespace Helios.Api.Integration.Order.Tasks;

/// <summary>
/// Adapter des Ports <see cref="ICurrencyRates"/> (Auftrag → Finanzen; Geschäftskern-Vertrag M-4):
/// Kurs am Stichtag über <see cref="GetExchangeRate"/> (Vertrag 5, VA-2), Hauswährung aus
/// <see cref="ListCurrencyOptions"/>. Eine Fachregel enthält er nicht.
/// </summary>
/// <remarks>
/// Der Port verlangt ohne gültige Kursperiode den Kurs 1 mit <see cref="CurrencyRate.HasValidPeriod"/>
/// = <c>false</c> (Reg. A-047); den Rückfallkurs der Währung, den <see cref="GetExchangeRate"/> dann
/// liefert, gibt der Adapter deshalb nicht weiter. Eine unbekannte Währung gilt ebenso als «ohne
/// Kurs». Ohne erfasste Hauswährung liefert er sie leer (Id leer, ISO-Code leer); der Auftrag
/// behandelt sie dann wie CHF. Jeder andere Fehler ist unerwartet und bricht mit einer Ausnahme ab.
/// </remarks>
internal sealed class CurrencyRatesAdapter(ISender sender) : ICurrencyRates
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<CurrencyRate> GetRateAsync(Guid currencyId, DateOnly date, CancellationToken cancellationToken)
    {
        var rate = await sender.Send(new GetExchangeRate(currencyId, date), cancellationToken);
        if (rate.IsSuccess)
        {
            var found = rate.Value;
            return new CurrencyRate(found.CurrencyId, found.IsoCode, found.Found ? found.Rate : 1m, found.Found);
        }

        if (rate.HasError<NotFoundError>())
        {
            return new CurrencyRate(currencyId, string.Empty, 1m, HasValidPeriod: false);
        }

        throw OrderTaskIntegrationFailure.Of(nameof(GetExchangeRate), rate);
    }

    /// <inheritdoc />
    public async Task<BaseCurrency> GetBaseCurrencyAsync(CancellationToken cancellationToken)
    {
        var options = await sender.Send(new ListCurrencyOptions(), cancellationToken);
        if (options.IsFailed)
        {
            throw OrderTaskIntegrationFailure.Of(nameof(ListCurrencyOptions), options);
        }

        var home = options.Value.FirstOrDefault(option => option.IsBaseCurrency);
        return home is null ? new BaseCurrency(Guid.Empty, string.Empty) : new BaseCurrency(home.Id, home.IsoCode);
    }
}
