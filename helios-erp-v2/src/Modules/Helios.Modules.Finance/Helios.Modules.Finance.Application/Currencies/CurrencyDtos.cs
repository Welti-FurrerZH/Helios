using Helios.Modules.Finance.Domain.Currencies;

namespace Helios.Modules.Finance.Application.Currencies;

/// <summary>Kursperiode einer Währung.</summary>
public sealed record ExchangeRateDto(
    Guid Id,
    string Label,
    decimal Rate,
    DateOnly ValidFrom,
    DateOnly ValidTo,
    uint Version);

/// <summary>Währung mit ihren aktiven Kursperioden.</summary>
/// <param name="Rate">Eigener Kurs der Währung (Feld «Kurs» auf der Währung).</param>
/// <param name="CurrentRate">
/// Am Stichtag gültiger Kurs aus den Kursperioden; 0, wenn keine Periode den
/// Stichtag abdeckt (wie im Altsystem).
/// </param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record CurrencyDto(
    Guid Id,
    string Name,
    string IsoCode,
    string Symbol,
    bool IsBaseCurrency,
    decimal Rate,
    DateOnly ValidFrom,
    DateOnly ValidTo,
    decimal CurrentRate,
    uint Version,
    IReadOnlyList<ExchangeRateDto> Rates);

internal static class CurrencyMapping
{
    public static CurrencyDto ToDto(this CurrencyDefinition currency, DateOnly rateDate) =>
        new(
            currency.Id.Value,
            currency.Name,
            currency.IsoCode,
            currency.Symbol,
            currency.IsBaseCurrency,
            currency.Rate,
            currency.ValidFrom,
            currency.ValidTo,
            currency.RateOn(rateDate) ?? 0m,
            currency.Version,
            currency.ActiveRates
                .OrderBy(rate => rate.ValidFrom)
                .ThenBy(rate => rate.ValidTo)
                .Select(rate => new ExchangeRateDto(
                    rate.Id.Value,
                    rate.Label,
                    rate.Rate,
                    rate.ValidFrom,
                    rate.ValidTo,
                    rate.Version))
                .ToList());
}
