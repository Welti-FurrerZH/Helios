using FluentResults;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Quotation.Application.Common.Ports;

/// <summary>Kurs einer Währung am Stichtag (Anbieter: <c>GetExchangeRate</c> im Modul Finanzen, Vertrag VA-2).</summary>
/// <param name="CurrencyId">Die Währung.</param>
/// <param name="IsoCode">ISO-4217-Code; darf leer sein.</param>
/// <param name="IsBaseCurrency">Die Währung ist die Hauswährung; ihr Kurs ist 1.</param>
/// <param name="Rate">Voller Kurs: Wert einer Einheit der Währung in Hauswährung (vier Nachkommastellen).</param>
/// <param name="Found">
/// <c>false</c>, wenn am Stichtag keine Kursperiode gilt: <paramref name="Rate"/> ist dann der Kurs,
/// den die Währung selbst führt.
/// </param>
public sealed record OfferExchangeRate(Guid CurrencyId, string IsoCode, bool IsBaseCurrency, decimal Rate, bool Found);

/// <summary>Die Hauswährung der Firma.</summary>
/// <param name="CurrencyId">Die Währung.</param>
/// <param name="IsoCode">ISO-4217-Code; darf leer sein.</param>
public sealed record OfferHomeCurrency(Guid CurrencyId, string IsoCode);

/// <summary>
/// Währungen und Kurse für Offerte und Kalkulation (Port; Anbieter: Modul Finanzen). Benutzt von
/// den Paketen 2 und 3 der Offerte.
/// </summary>
public interface IOfferCurrencyRates
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>Der Kurs einer Währung am Stichtag.</summary>
    /// <param name="currencyId">Die Währung.</param>
    /// <param name="date">Stichtag: Offertdatum.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    /// <returns>Der Kurs; <c>NotFoundError</c>, wenn es die Währung nicht gibt.</returns>
    Task<Result<OfferExchangeRate>> GetRateAsync(Guid currencyId, DateOnly date, CancellationToken cancellationToken);

    /// <summary>Die Hauswährung; <c>null</c>, wenn keine Währung als Hauswährung gekennzeichnet ist.</summary>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<OfferHomeCurrency?>> GetHomeCurrencyAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung, solange kein Adapter angeschlossen ist (Vertrag M-5): Eine Fremdwährung
/// lässt sich nicht wählen (kein Kurs); die Hauswährung ist unbekannt und gilt als CHF.
/// </summary>
public sealed class UnavailableOfferCurrencyRates : IOfferCurrencyRates
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<OfferExchangeRate>> GetRateAsync(Guid currencyId, DateOnly date, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<OfferExchangeRate>(IntegrationErrors.Unavailable("offer_currency_rates")));

    /// <inheritdoc />
    public Task<Result<OfferHomeCurrency?>> GetHomeCurrencyAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<OfferHomeCurrency?>(null));
}
