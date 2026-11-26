using System.Text;
using Helios.Modules.Finance.Domain.Banks;
using Helios.Modules.Finance.Domain.Currencies;

namespace Helios.Modules.Finance.Application.Banks;

/// <summary>
/// Angaben einer Bankverbindung, wie sie die Maske sendet. IBAN, QR-IBAN und BIC dürfen
/// Leerzeichen und Kleinbuchstaben enthalten; gespeichert wird die bereinigte Form.
/// </summary>
public record BankInput
{
    public string? Name { get; init; }

    public string? AccountHolder { get; init; }

    public string? Street { get; init; }

    public string? AddressLine2 { get; init; }

    public string? PostalCode { get; init; }

    public string? City { get; init; }

    public string? Canton { get; init; }

    public string? Phone { get; init; }

    /// <summary>Währung des Kontos; ohne Angabe gilt das Konto für jede Währung.</summary>
    public Guid? CurrencyId { get; init; }

    public string? AccountNumber { get; init; }

    public string? Iban { get; init; }

    public string? Bic { get; init; }

    public int? ClearingNumber { get; init; }

    public string? QrIban { get; init; }

    /// <summary>Kundenkennung am Anfang der Zahlungsreferenz (Maske: «Creditor Referenz ID»).</summary>
    public string? ReferenceCustomerId { get; init; }

    /// <summary><c>true</c>: QR-Referenz; <c>false</c>: Creditor Reference (SCOR).</summary>
    public bool UseQrReference { get; init; }

    public string? PostalAccountNumber { get; init; }

    public int? EsrCustomerId { get; init; }

    public int? EsrRecordType { get; init; }

    public int? ReferenceGroupSize { get; init; }

    /// <summary>
    /// «Vorgabe für Rechnungen» (Reg. C-012). Beim Speichern verlieren die anderen Banken mit
    /// derselben Währung des Kontos das Kennzeichen.
    /// </summary>
    public bool IsInvoiceDefault { get; init; }

    /// <summary>Die Angaben als Wert der Domäne.</summary>
    public BankDetails ToDetails() =>
        new()
        {
            Name = Name,
            AccountHolder = AccountHolder,
            Street = Street,
            AddressLine2 = AddressLine2,
            PostalCode = PostalCode,
            City = City,
            Canton = Canton,
            Phone = Phone,
            CurrencyId = CurrencyId is { } currencyId && currencyId != Guid.Empty
                ? CurrencyDefinitionId.From(currencyId)
                : null,
            AccountNumber = AccountNumber,
            Iban = Iban,
            Bic = Bic,
            ClearingNumber = ClearingNumber,
            QrIban = QrIban,
            ReferenceCustomerId = ReferenceCustomerId,
            UseQrReference = UseQrReference,
            PostalAccountNumber = PostalAccountNumber,
            EsrCustomerId = EsrCustomerId,
            EsrRecordType = EsrRecordType,
            ReferenceGroupSize = ReferenceGroupSize,
        };

    // Kontoangaben gehören nicht in Protokolle: Die Textform nennt nur den Namen der Bank.
    protected virtual bool PrintMembers(StringBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Append("Name = ").Append(Name);
        return true;
    }
}

/// <summary>Bankverbindung, wie sie die Maske anzeigt.</summary>
/// <param name="Iban">IBAN ohne Leerzeichen (Speicherform).</param>
/// <param name="IbanFormatted">IBAN in Vierergruppen.</param>
/// <param name="QrIban">QR-IBAN ohne Leerzeichen (Speicherform).</param>
/// <param name="QrIbanFormatted">QR-IBAN in Vierergruppen.</param>
/// <param name="CurrencyId">Währung des Kontos oder <c>null</c>.</param>
/// <param name="CurrencyIsoCode">ISO-Code der Währung; leer ohne Währung oder wenn sie inzwischen gelöscht wurde.</param>
/// <param name="CurrencyName">Bezeichnung der Währung; leer ohne Währung oder wenn sie inzwischen gelöscht wurde.</param>
/// <param name="IsInvoiceDefault">«Vorgabe für Rechnungen» (Reg. C-012).</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record BankDto(
    Guid Id,
    string Name,
    string AccountHolder,
    string Street,
    string AddressLine2,
    string PostalCode,
    string City,
    string Canton,
    string Phone,
    Guid? CurrencyId,
    string CurrencyIsoCode,
    string CurrencyName,
    string AccountNumber,
    string Iban,
    string IbanFormatted,
    string Bic,
    int? ClearingNumber,
    string QrIban,
    string QrIbanFormatted,
    string ReferenceCustomerId,
    bool UseQrReference,
    string PostalAccountNumber,
    int? EsrCustomerId,
    int? EsrRecordType,
    int? ReferenceGroupSize,
    bool IsInvoiceDefault,
    uint Version)
{
    // Kontoangaben gehören nicht in Protokolle: Die Textform nennt nur Id und Namen.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Id = ").Append(Id).Append(", Name = ").Append(Name);
        return true;
    }
}

internal static class BankMapping
{
    public static BankDto ToDto(this Bank bank, CurrencyDefinition? currency) =>
        new(
            bank.Id.Value,
            bank.Name,
            bank.AccountHolder,
            bank.Street,
            bank.AddressLine2,
            bank.PostalCode,
            bank.City,
            bank.Canton,
            bank.Phone,
            bank.CurrencyId?.Value,
            currency?.IsoCode ?? string.Empty,
            currency?.Name ?? string.Empty,
            bank.AccountNumber,
            bank.Iban,
            bank.IbanFormatted,
            bank.Bic,
            bank.ClearingNumber,
            bank.QrIban,
            bank.QrIbanFormatted,
            bank.ReferenceCustomerId,
            bank.UseQrReference,
            bank.PostalAccountNumber,
            bank.EsrCustomerId,
            bank.EsrRecordType,
            bank.ReferenceGroupSize,
            bank.IsInvoiceDefault,
            bank.Version);
}
