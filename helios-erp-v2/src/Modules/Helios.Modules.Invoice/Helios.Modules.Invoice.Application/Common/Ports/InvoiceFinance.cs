namespace Helios.Modules.Invoice.Application.Common.Ports;

/// <summary>
/// Port P-R6 (Entwurf «Rechnung» 6.1): Währung und Kurs, MwSt.-Sätze am Stichtag, Buchungskonten,
/// Bank der Rechnung. Adapter: <c>Integration/Invoice/Finance/InvoiceFinanceAdapter.cs</c> (Paket R7)
/// mit <c>ListCurrencyOptions</c>, <c>GetExchangeRate</c>, <c>ListVatRatesOn</c>,
/// <c>ListLedgerAccountOptions</c>, <c>GetInvoiceBank</c>, <c>GetBankPaymentProfile</c>.
/// </summary>
public interface IInvoiceFinance
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Die Hauswährung; <c>null</c>, wenn keine bezeichnet ist.</summary>
    Task<InvoiceCurrency?> GetBaseCurrencyAsync(CancellationToken cancellationToken);

    /// <summary>Kurs der Währung am Stichtag (R-45); <c>null</c>, wenn es die Währung nicht gibt.</summary>
    Task<InvoiceRate?> GetRateAsync(Guid currencyId, DateOnly date, CancellationToken cancellationToken);

    /// <summary>
    /// Alle MwSt.-Codes mit ihrem am Stichtag gültigen Satz (R-42); ohne gültigen Satz ist
    /// <see cref="InvoiceVatRate.RatePercent"/> leer.
    /// </summary>
    Task<IReadOnlyList<InvoiceVatRate>> ListVatRatesAsync(DateOnly date, CancellationToken cancellationToken);

    /// <summary>Die Buchungskonten mit diesen Ids; unbekannte fehlen.</summary>
    Task<IReadOnlyList<InvoiceLedgerAccount>> GetLedgerAccountsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Die als «Vorgabe für Rechnungen» bezeichnete Bank mit leerer oder dieser Währung (R-06); <c>null</c> ohne.</summary>
    Task<Guid?> GetDefaultBankAsync(Guid? currencyId, CancellationToken cancellationToken);

    /// <summary>Kontoangaben der Bank für Referenz, Zahlteil und Druck; <c>null</c>, wenn es die Bank nicht gibt.</summary>
    Task<InvoiceBankProfile?> GetBankPaymentProfileAsync(Guid bankId, CancellationToken cancellationToken);
}

/// <summary>Eine Währung.</summary>
public sealed record InvoiceCurrency(Guid Id, string IsoCode, bool IsBaseCurrency);

/// <summary>Kurs einer Währung am Stichtag.</summary>
/// <param name="Rate">Wert einer Einheit in Hauswährung (voller Kurs); Hauswährung 1.</param>
/// <param name="IsPeriodValid">
/// <c>false</c>: am Stichtag gilt keine Kursperiode, geliefert ist der Kurs der Währung (Warnung, R-45).
/// </param>
public sealed record InvoiceRate(Guid CurrencyId, string IsoCode, bool IsBaseCurrency, decimal Rate, bool IsPeriodValid);

/// <summary>MwSt.-Code mit dem Satz am Stichtag.</summary>
/// <param name="VatKey">Schlüssel des Codes für die Übergabe an die Buchhaltung.</param>
/// <param name="RatePercent">Satz in Prozent; <c>null</c>, wenn am Stichtag keiner gilt (R-43).</param>
public sealed record InvoiceVatRate(Guid VatCodeId, string Name, string VatKey, decimal? RatePercent);

/// <summary>Ein Buchungskonto.</summary>
/// <param name="TypeNumber">Kontoart; die Rechnung bucht auf Konten der Art 1 (R-56).</param>
public sealed record InvoiceLedgerAccount(Guid Id, string AccountNumber, string Description, int TypeNumber);

/// <summary>Kontoangaben einer Bank für Zahlungsreferenz und Zahlteil (4.11).</summary>
/// <param name="ReferenceCustomerId">Kundenkennung der Bank für die SCOR-Referenz (R-64).</param>
/// <param name="EsrCustomerId">ESR-Kundennummer der Bank für die QR-Referenz (R-62).</param>
/// <param name="ReferenceGroupSize">Gruppierung der gedruckten Referenz (R-66).</param>
public sealed record InvoiceBankProfile(
    Guid Id,
    string Name,
    string Iban,
    string QrIban,
    string ReferenceCustomerId,
    int? EsrCustomerId,
    int? ReferenceGroupSize,
    Guid? CurrencyId,
    string CurrencyIsoCode,
    bool IsDeleted)
{
    /// <summary>Ohne Kontoangaben, damit sie nicht in Protokolle geraten.</summary>
    public override string ToString() => $"InvoiceBankProfile {{ Id = {Id}, Name = {Name} }}";
}

/// <summary>
/// Ersatz-Umsetzung: keine Hauswährung, kein Kurs, keine Sätze, keine Konten, keine Bank. Folge:
/// Speichern und Abschliessen werden abgelehnt.
/// </summary>
public sealed class UnavailableInvoiceFinance : IInvoiceFinance
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<InvoiceCurrency?> GetBaseCurrencyAsync(CancellationToken cancellationToken) =>
        Task.FromResult<InvoiceCurrency?>(null);

    /// <inheritdoc />
    public Task<InvoiceRate?> GetRateAsync(Guid currencyId, DateOnly date, CancellationToken cancellationToken) =>
        Task.FromResult<InvoiceRate?>(null);

    /// <inheritdoc />
    public Task<IReadOnlyList<InvoiceVatRate>> ListVatRatesAsync(DateOnly date, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InvoiceVatRate>>([]);

    /// <inheritdoc />
    public Task<IReadOnlyList<InvoiceLedgerAccount>> GetLedgerAccountsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InvoiceLedgerAccount>>([]);

    /// <inheritdoc />
    public Task<Guid?> GetDefaultBankAsync(Guid? currencyId, CancellationToken cancellationToken) =>
        Task.FromResult<Guid?>(null);

    /// <inheritdoc />
    public Task<InvoiceBankProfile?> GetBankPaymentProfileAsync(Guid bankId, CancellationToken cancellationToken) =>
        Task.FromResult<InvoiceBankProfile?>(null);
}
