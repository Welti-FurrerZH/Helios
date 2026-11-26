using Helios.Modules.Finance.Domain.Currencies;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Finance.Domain.Banks;

/// <summary>
/// Bankverbindung der Firma: Name und Adresse der Bank, Kontoangaben (IBAN, BIC), die
/// Angaben für die QR-Rechnung (QR-IBAN, Art und Beginn der Referenz) und die Angaben des
/// früheren Einzahlungsscheins (Postkonto, BESR-ID). Rechnungen und Zahlscheine drucken
/// diese Angaben.
/// </summary>
/// <remarks>
/// <para>Entspricht im Altsystem einer Zeile in <c>tblBank</c> (Context <c>Bank</c>).</para>
/// <para>
/// IBAN, QR-IBAN und BIC werden ohne Leerzeichen und in Grossbuchstaben gespeichert; für
/// die Anzeige gibt es <see cref="IbanFormatted"/> und <see cref="QrIbanFormatted"/>.
/// </para>
/// <para>
/// <see cref="Create"/> und <see cref="Change"/> setzen alle Regeln aus
/// <see cref="BankRules"/> durch. <see cref="ImportLegacy"/> übernimmt Altdaten auch dann,
/// wenn sie die fachlichen Regeln verletzen; solche Zeilen meldet die Datenübernahme und
/// sie müssen bei der nächsten Änderung in der Maske berichtigt werden.
/// </para>
/// </remarks>
public sealed class Bank : AuditableEntity<BankId>
{
    public const int NameMaxLength = 100;
    public const int AccountHolderMaxLength = 100;
    public const int AddressLineMaxLength = 100;
    public const int PostalCodeMaxLength = 20;
    public const int CityMaxLength = 100;
    public const int CantonMaxLength = 50;
    public const int PhoneMaxLength = 50;
    public const int AccountNumberMaxLength = 50;

    /// <summary>
    /// Spaltenbreite für IBAN und QR-IBAN. Eine gültige IBAN hat höchstens 34 Zeichen; die
    /// Reserve nimmt ungültige Altdaten auf.
    /// </summary>
    public const int IbanMaxLength = 50;

    /// <summary>Spaltenbreite für den BIC. Ein gültiger BIC hat 8 oder 11 Zeichen.</summary>
    public const int BicMaxLength = 20;

    /// <summary>Spaltenbreite für die Creditor-Referenz-ID (Reserve für ungültige Altdaten).</summary>
    public const int ReferenceCustomerIdMaxLength = 20;

    /// <summary>Anzahl Ziffern, mit denen die Creditor-Referenz-ID in die Referenz eingeht.</summary>
    public const int ReferenceCustomerIdDigits = 6;

    /// <summary>Spaltenbreite für die Postkonto-Nummer (Altsystem: <c>varchar(50)</c>).</summary>
    public const int PostalAccountNumberMaxLength = 50;

    private Bank(BankId id)
        : base(id)
    {
    }

    private Bank()
    {
    }

    /// <summary>Name der Bank, z. B. «Zürcher Kantonalbank».</summary>
    public string Name { get; private set; } = string.Empty;

    public string AccountHolder { get; private set; } = string.Empty;

    public string Street { get; private set; } = string.Empty;

    public string AddressLine2 { get; private set; } = string.Empty;

    public string PostalCode { get; private set; } = string.Empty;

    public string City { get; private set; } = string.Empty;

    public string Canton { get; private set; } = string.Empty;

    public string Phone { get; private set; } = string.Empty;

    /// <summary>
    /// Währung des Kontos. Ohne Währung steht das Konto in der Rechnung bei jeder Währung
    /// zur Auswahl (Altsystem: <c>intCurrencyID = 0</c>).
    /// </summary>
    public CurrencyDefinitionId? CurrencyId { get; private set; }

    /// <summary>Kontonummer bei der Bank, freier Text.</summary>
    public string AccountNumber { get; private set; } = string.Empty;

    /// <summary>IBAN ohne Leerzeichen, in Grossbuchstaben. Darf leer sein.</summary>
    public string Iban { get; private set; } = string.Empty;

    /// <summary>BIC (SWIFT-Code) ohne Leerzeichen, in Grossbuchstaben. Darf leer sein.</summary>
    public string Bic { get; private set; } = string.Empty;

    /// <summary>Clearing-Nummer bzw. Instituts-Identifikation der Bank.</summary>
    public int? ClearingNumber { get; private set; }

    /// <summary>QR-IBAN ohne Leerzeichen, in Grossbuchstaben. Darf leer sein.</summary>
    public string QrIban { get; private set; } = string.Empty;

    /// <summary>Kundenkennung am Anfang der Zahlungsreferenz, höchstens sechs Ziffern.</summary>
    public string ReferenceCustomerId { get; private set; } = string.Empty;

    /// <summary><c>true</c>: QR-Referenz; <c>false</c>: Creditor Reference (SCOR).</summary>
    public bool UseQrReference { get; private set; }

    /// <summary>Postkonto-Nummer des früheren Einzahlungsscheins in der Form «01-12345-6».</summary>
    public string PostalAccountNumber { get; private set; } = string.Empty;

    /// <summary>BESR-ID: Kundennummer der Bank für den früheren Einzahlungsschein.</summary>
    public int? EsrCustomerId { get; private set; }

    /// <summary>Belegart in der Codierzeile des früheren Einzahlungsscheins.</summary>
    public int? EsrRecordType { get; private set; }

    /// <summary>Anzahl Ziffern je Gruppe beim Druck der Referenznummer.</summary>
    public int? ReferenceGroupSize { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblBank.intBankID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>
    /// «Vorgabe für Rechnungen» (neu; Reg. C-012): Die Rechnung schlägt diese Bank vor. Je Währung
    /// des Kontos trägt höchstens eine Bank das Kennzeichen; das stellt der Befehl sicher, der
    /// speichert. Das Altsystem nahm die erste Bank mit der Währung des Kunden.
    /// </summary>
    public bool IsInvoiceDefault { get; private set; }

    /// <summary>IBAN in Vierergruppen für die Anzeige.</summary>
    public string IbanFormatted => BankFormats.FormatInGroupsOfFour(Iban);

    /// <summary>QR-IBAN in Vierergruppen für die Anzeige.</summary>
    public string QrIbanFormatted => BankFormats.FormatInGroupsOfFour(QrIban);

    /// <summary>Legt eine Bankverbindung an. Alle Regeln aus <see cref="BankRules"/> gelten.</summary>
    public static Bank Create(BankId id, BankDetails details)
    {
        EnsureId(id);
        var bank = new Bank(id);
        bank.Change(details);
        return bank;
    }

    /// <summary>Ändert die Angaben. Alle Regeln aus <see cref="BankRules"/> gelten.</summary>
    public void Change(BankDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        ThrowOnFirst(BankRules.Check(details));
        Apply(details.Normalized());
    }

    /// <summary>Setzt oder löscht das Kennzeichen «Vorgabe für Rechnungen» (Reg. C-012).</summary>
    public void SetInvoiceDefault(bool isInvoiceDefault) => IsInvoiceDefault = isInvoiceDefault;

    /// <summary>
    /// Übernimmt eine Zeile aus dem Altsystem. Nur die Längen werden durchgesetzt; Verstösse
    /// gegen die fachlichen Regeln (z. B. eine IBAN mit falscher Prüfziffer) verhindern die
    /// Übernahme nicht. Sie lassen sich mit <see cref="FindRuleViolations"/> abfragen.
    /// </summary>
    public static Bank ImportLegacy(BankId id, BankDetails details, int legacyId)
    {
        ArgumentNullException.ThrowIfNull(details);
        EnsureId(id);
        ThrowOnFirst(BankRules.CheckLengths(details));

        var bank = new Bank(id) { LegacyId = legacyId };
        bank.Apply(details.Normalized());
        return bank;
    }

    /// <summary>Die Angaben in der gespeicherten Form.</summary>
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
            CurrencyId = CurrencyId,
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

    /// <summary>
    /// Regeln, die der gespeicherte Stand verletzt. Leer bei allem, was über die Maske
    /// erfasst wurde; kann bei übernommenen Altdaten Einträge enthalten.
    /// </summary>
    public IReadOnlyList<BankRuleViolation> FindRuleViolations() => BankRules.CheckFormats(ToDetails());

    private void Apply(BankDetails normalized)
    {
        Name = normalized.Name ?? string.Empty;
        AccountHolder = normalized.AccountHolder ?? string.Empty;
        Street = normalized.Street ?? string.Empty;
        AddressLine2 = normalized.AddressLine2 ?? string.Empty;
        PostalCode = normalized.PostalCode ?? string.Empty;
        City = normalized.City ?? string.Empty;
        Canton = normalized.Canton ?? string.Empty;
        Phone = normalized.Phone ?? string.Empty;
        CurrencyId = normalized.CurrencyId;
        AccountNumber = normalized.AccountNumber ?? string.Empty;
        Iban = normalized.Iban ?? string.Empty;
        Bic = normalized.Bic ?? string.Empty;
        ClearingNumber = normalized.ClearingNumber;
        QrIban = normalized.QrIban ?? string.Empty;
        ReferenceCustomerId = normalized.ReferenceCustomerId ?? string.Empty;
        UseQrReference = normalized.UseQrReference;
        PostalAccountNumber = normalized.PostalAccountNumber ?? string.Empty;
        EsrCustomerId = normalized.EsrCustomerId;
        EsrRecordType = normalized.EsrRecordType;
        ReferenceGroupSize = normalized.ReferenceGroupSize;
    }

    private static void EnsureId(BankId id)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Bank darf nicht leer sein.", nameof(id));
        }
    }

    private static void ThrowOnFirst(IReadOnlyList<BankRuleViolation> violations)
    {
        if (violations.Count > 0)
        {
            throw new BusinessRuleViolationException(violations[0].Rule, violations[0].Message);
        }
    }
}
