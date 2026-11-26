using FluentResults;
using Helios.Modules.Finance.Domain.Currencies;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Finance.Application.Currencies;

// ---------------------------------------------------------------------------
// Kurs am Stichtag für andere Masken (Offerte, Auftrag, Rechnung, Preisabfrage)
// ---------------------------------------------------------------------------
//
//   var rate = await sender.Send(new GetExchangeRate(currencyId, documentDate), cancellationToken);
//   // rate.Value.Rate: Wert einer Einheit der Währung in Hauswährung
//   // rate.Value.Found: false, wenn am Stichtag keine Kursperiode gilt

/// <summary>Der Kurs einer Währung an einem Stichtag.</summary>
/// <remarks>
/// Der Name weicht vom Auftrag ab: <see cref="ExchangeRateDto"/> heisst in diesem Namensraum
/// bereits die Kursperiode der Maske «Währung».
/// </remarks>
/// <param name="CurrencyId">Die Währung.</param>
/// <param name="IsoCode">ISO-4217-Code der Währung; darf leer sein.</param>
/// <param name="IsBaseCurrency">Die Währung ist die Hauswährung; ihr Kurs ist immer 1.</param>
/// <param name="Rate">
/// Wert einer Einheit der Währung in Hauswährung, ungerundet mit allen Stellen, die die Maske
/// «Währung» führt (vier Nachkommastellen).
/// </param>
/// <param name="ValidFrom">Erster Tag der Kursperiode, aus der der Kurs stammt; sonst <c>null</c>.</param>
/// <param name="ValidTo">Letzter Tag der Kursperiode, aus der der Kurs stammt; sonst <c>null</c>.</param>
/// <param name="Found">
/// <c>true</c> für die Hauswährung und wenn am Stichtag eine Kursperiode gilt. <c>false</c>, wenn
/// keine gilt: <paramref name="Rate"/> ist dann der Kurs, den die Währung selbst führt (Feld
/// «Kurs» der Währung), als Rückfall; der Aufrufer entscheidet, ob er ihn verwendet.
/// </param>
public sealed record ExchangeRateOnDateDto(
    Guid CurrencyId,
    string IsoCode,
    bool IsBaseCurrency,
    decimal Rate,
    DateOnly? ValidFrom,
    DateOnly? ValidTo,
    bool Found);

/// <summary>
/// Der Kurs einer Währung am Stichtag (Altsystem: die Kursabfragen in <c>usp_COMM_GetCurrency</c>
/// und in den Prozeduren von Offerte, Auftrag und Rechnung).
/// </summary>
/// <remarks>
/// <para>
/// Die Abfrage setzt nur eine Anmeldung voraus, nicht das Leserecht der Maske «Währung»: Wer
/// einen Beleg in Fremdwährung erfasst, braucht den Kurs, ohne Währungen verwalten zu dürfen.
/// </para>
/// <para>
/// Regel: Die Hauswährung hat den Kurs 1. Sonst gilt die nicht gelöschte Kursperiode, die den
/// Stichtag einschliesst (gültig ab ≤ Stichtag UND gültig bis ≥ Stichtag, beide Tage
/// eingeschlossen). Das Altsystem sucht an mehreren Stellen mit ODER und trifft damit fast jede
/// Periode (Abweichung A-005); hier gilt überall UND. Perioden einer Währung überschneiden sich
/// nicht (Abweichung A-001), es gibt also höchstens eine.
/// </para>
/// </remarks>
/// <param name="CurrencyId">Die Währung.</param>
/// <param name="Date">Stichtag.</param>
public sealed record GetExchangeRate(Guid CurrencyId, DateOnly Date) : IQuery<ExchangeRateOnDateDto>;

public sealed class GetExchangeRateHandler(
    ICurrencyDefinitionRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetExchangeRate, ExchangeRateOnDateDto>
{
    /// <summary>Kurs der Hauswährung.</summary>
    public const decimal BaseCurrencyRate = 1m;

    public const string DateRequiredMessage = "Der Stichtag ist erforderlich.";

    public async Task<Result<ExchangeRateOnDateDto>> Handle(GetExchangeRate query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<ExchangeRateOnDateDto>(new UnauthorizedError());
        }

        // Fehlt der Stichtag in der Anfrage, kommt hier der Leerwert an.
        if (query.Date == default)
        {
            return Result.Fail<ExchangeRateOnDateDto>(
                new ValidationError(nameof(GetExchangeRate.Date), DateRequiredMessage, code: ErrorCodes.Validation.Required));
        }

        var currency = await repository.GetByIdAsync(CurrencyDefinitionId.From(query.CurrencyId), cancellationToken);
        return currency is null
            ? Result.Fail<ExchangeRateOnDateDto>(CurrencySupport.CurrencyNotFound(query.CurrencyId))
            : Result.Ok(RateOn(currency, query.Date));
    }

    /// <summary>Der Kurs der Währung am Stichtag nach der Regel von <see cref="GetExchangeRate"/>.</summary>
    internal static ExchangeRateOnDateDto RateOn(CurrencyDefinition currency, DateOnly date)
    {
        if (currency.IsBaseCurrency)
        {
            return new ExchangeRateOnDateDto(currency.Id.Value, currency.IsoCode, true, BaseCurrencyRate, null, null, Found: true);
        }

        var period = currency.ActiveRates.FirstOrDefault(rate => rate.IsValidOn(date));
        return period is null
            ? new ExchangeRateOnDateDto(currency.Id.Value, currency.IsoCode, false, currency.Rate, null, null, Found: false)
            : new ExchangeRateOnDateDto(currency.Id.Value, currency.IsoCode, false, period.Rate, period.ValidFrom, period.ValidTo, Found: true);
    }
}
