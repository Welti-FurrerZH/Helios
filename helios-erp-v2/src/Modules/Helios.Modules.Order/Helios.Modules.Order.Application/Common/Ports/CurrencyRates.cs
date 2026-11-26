namespace Helios.Modules.Order.Application.Common.Ports;

/// <summary>
/// Kurs am Stichtag und Hauswährung aus dem Modul Finanzen (Entwurf Auftrag 6.1). Adapter (Paket 4):
/// <c>Integration/Order/Tasks/CurrencyRatesAdapter.cs</c> mit <c>GetExchangeRate</c> (Vertrag 5,
/// VA-2) und <c>ListCurrencyOptions</c>.
/// </summary>
public interface ICurrencyRates
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist (Vertrag 1.1, M-5).</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Kurs der Währung am Stichtag (R-15: Periode mit ab ≤ Stichtag und bis ≥ Stichtag); ohne gültige
    /// Periode Kurs 1 und <see cref="CurrencyRate.HasValidPeriod"/> = <c>false</c> (Reg. A-047).
    /// </summary>
    Task<CurrencyRate> GetRateAsync(Guid currencyId, DateOnly date, CancellationToken cancellationToken);

    /// <summary>Die Hauswährung der Firma.</summary>
    Task<BaseCurrency> GetBaseCurrencyAsync(CancellationToken cancellationToken);
}

/// <summary>Kurs einer Währung an einem Stichtag.</summary>
/// <param name="CurrencyId">Die Währung.</param>
/// <param name="IsoCode">ISO-Code, z. B. «EUR»; leer, wenn unbekannt.</param>
/// <param name="Rate">Voller Kurs: Wert einer Einheit Fremdwährung in Hauswährung; ohne gültige Periode 1.</param>
/// <param name="HasValidPeriod"><c>false</c>: am Stichtag gilt keine Periode, der Kurs ist 1 (die Summenabfrage meldet es).</param>
public sealed record CurrencyRate(Guid CurrencyId, string IsoCode, decimal Rate, bool HasValidPeriod);

/// <summary>Hauswährung der Firma.</summary>
/// <param name="CurrencyId">Die Währung; <see cref="Guid.Empty"/>, wenn unbekannt.</param>
/// <param name="IsoCode">ISO-Code, z. B. «CHF».</param>
public sealed record BaseCurrency(Guid CurrencyId, string IsoCode)
{
    /// <summary>ISO-Code der Schweizer Franken.</summary>
    public const string ChfIsoCode = "CHF";

    /// <summary>Hauswährung CHF: Summen werden auf 5 Rappen gerundet (R-11, Reg. C-005).</summary>
    public bool IsChf => string.Equals(IsoCode, ChfIsoCode, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Ersatz-Umsetzung, solange das Modul Finanzen nicht angeschlossen ist (Entwurf 6.1): Kurs 1 ohne
/// gültige Periode; die Hauswährung gilt als CHF, die 5-Rappen-Rundung bleibt.
/// </summary>
public sealed class UnavailableCurrencyRates : ICurrencyRates
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<CurrencyRate> GetRateAsync(Guid currencyId, DateOnly date, CancellationToken cancellationToken) =>
        Task.FromResult(new CurrencyRate(currencyId, string.Empty, 1m, HasValidPeriod: false));

    /// <inheritdoc />
    public Task<BaseCurrency> GetBaseCurrencyAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new BaseCurrency(Guid.Empty, BaseCurrency.ChfIsoCode));
}
