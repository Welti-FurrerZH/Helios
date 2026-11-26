using System.Text;
using Helios.Modules.Finance.Domain.Currencies;

namespace Helios.Modules.Finance.Domain.Banks;

/// <summary>
/// Die Angaben einer Bankverbindung, wie sie erfasst oder aus dem Altsystem übernommen
/// werden. <see cref="Normalized"/> bringt sie in die Speicherform; die Regeln dazu stehen
/// in <see cref="BankRules"/>.
/// </summary>
public sealed record BankDetails
{
    /// <summary>Name der Bank (Altsystem: <c>strBankName</c>).</summary>
    public string? Name { get; init; }

    /// <summary>Kontoinhaber (<c>strAccountHolder</c>).</summary>
    public string? AccountHolder { get; init; }

    /// <summary>Strasse der Bank (<c>strAddress1</c>).</summary>
    public string? Street { get; init; }

    /// <summary>Zweite Adresszeile (<c>strAddress2</c>).</summary>
    public string? AddressLine2 { get; init; }

    /// <summary>Postleitzahl (<c>strZip</c>). Banken im Ausland sind möglich, deshalb freier Text.</summary>
    public string? PostalCode { get; init; }

    /// <summary>Ort (<c>strCity</c>).</summary>
    public string? City { get; init; }

    /// <summary>Kanton (<c>strState</c>).</summary>
    public string? Canton { get; init; }

    /// <summary>Telefon der Bank (<c>strPhone</c>).</summary>
    public string? Phone { get; init; }

    /// <summary>Währung des Kontos (<c>intCurrencyID</c>); ohne Angabe gilt das Konto für jede Währung.</summary>
    public CurrencyDefinitionId? CurrencyId { get; init; }

    /// <summary>Kontonummer bei der Bank (<c>strAcountNo</c>), freier Text.</summary>
    public string? AccountNumber { get; init; }

    /// <summary>IBAN (<c>strIBANNo</c>).</summary>
    public string? Iban { get; init; }

    /// <summary>BIC bzw. SWIFT-Code (<c>strBICNo</c>, <c>strSwiftNo</c>).</summary>
    public string? Bic { get; init; }

    /// <summary>Clearing-Nummer bzw. Instituts-Identifikation (<c>intClearingNo</c>).</summary>
    public int? ClearingNumber { get; init; }

    /// <summary>QR-IBAN für die QR-Rechnung mit QR-Referenz (<c>strQRIBAN</c>).</summary>
    public string? QrIban { get; init; }

    /// <summary>
    /// Kundenkennung, mit der die Zahlungsreferenz beginnt (<c>strQRBankID</c>, Maske:
    /// «Creditor Referenz ID»). Höchstens sechs Ziffern.
    /// </summary>
    public string? ReferenceCustomerId { get; init; }

    /// <summary>
    /// <c>true</c>: QR-Referenz (27 Stellen, wie ESR); <c>false</c>: Creditor Reference nach
    /// ISO 11649 (SCOR). Altsystem: <c>IsSCORorQRR</c>.
    /// </summary>
    public bool UseQrReference { get; init; }

    /// <summary>Postkonto-Nummer für den Einzahlungsschein (<c>strBankAccountNo</c>, <c>intBankAccountNo</c>).</summary>
    public string? PostalAccountNumber { get; init; }

    /// <summary>BESR-ID: Kundennummer der Bank für den Einzahlungsschein (<c>intBESRID</c>).</summary>
    public int? EsrCustomerId { get; init; }

    /// <summary>Belegart in der Codierzeile des Einzahlungsscheins (<c>intRecordType</c>).</summary>
    public int? EsrRecordType { get; init; }

    /// <summary>Anzahl Ziffern je Gruppe beim Druck der Referenznummer (<c>intFormat</c>).</summary>
    public int? ReferenceGroupSize { get; init; }

    /// <summary>
    /// Die Angaben in Speicherform: Texte ohne Leerraum am Rand, IBAN, QR-IBAN und BIC ohne
    /// Leerzeichen und in Grossbuchstaben, eine gültige Postkonto-Nummer in der Form
    /// «01-12345-6», Zahlenfelder mit 0 als «leer».
    /// </summary>
    public BankDetails Normalized() =>
        this with
        {
            Name = Trim(Name),
            AccountHolder = Trim(AccountHolder),
            Street = Trim(Street),
            AddressLine2 = Trim(AddressLine2),
            PostalCode = Trim(PostalCode),
            City = Trim(City),
            Canton = Trim(Canton),
            Phone = Trim(Phone),
            CurrencyId = CurrencyId is { IsEmpty: false } ? CurrencyId : null,
            AccountNumber = Trim(AccountNumber),
            Iban = BankFormats.Compact(Iban),
            Bic = BankFormats.Compact(Bic),
            ClearingNumber = EmptyIfZero(ClearingNumber),
            QrIban = BankFormats.Compact(QrIban),
            ReferenceCustomerId = Trim(ReferenceCustomerId),
            PostalAccountNumber = BankFormats.TryNormalizePostalAccount(PostalAccountNumber, out var account)
                ? account
                : Trim(PostalAccountNumber),
            EsrCustomerId = EmptyIfZero(EsrCustomerId),
            EsrRecordType = EmptyIfZero(EsrRecordType),
            ReferenceGroupSize = EmptyIfZero(ReferenceGroupSize),
        };

    // Kontoangaben gehören nicht in Protokolle: Die Textform nennt nur den Namen der Bank.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Name = ").Append(Name);
        return true;
    }

    private static string Trim(string? value) => (value ?? string.Empty).Trim();

    private static int? EmptyIfZero(int? value) => value == 0 ? null : value;
}
