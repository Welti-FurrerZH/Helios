namespace Helios.Modules.Finance.Domain.Banks;

/// <summary>Eine verletzte Regel einer Bankverbindung.</summary>
/// <param name="Property">Betroffenes Feld, z. B. <c>Iban</c>.</param>
/// <param name="Rule">Name der Regel, z. B. <c>finance.bank.iban_invalid</c>.</param>
/// <param name="Message">Meldung für den Benutzer. Sie enthält nie die Kontonummer selbst.</param>
public sealed record BankRuleViolation(string Property, string Rule, string Message);

/// <summary>
/// Regeln für die Angaben einer Bankverbindung. Dieselben Regeln gelten in den Befehlen
/// (als Eingabeprüfung je Feld), im Aggregat (beim Anlegen und Ändern) und in der
/// Datenübernahme (dort nur als Hinweis im Bericht, siehe <see cref="Bank.ImportLegacy"/>).
/// </summary>
public static class BankRules
{
    /// <summary>Grösste Gruppengrösse beim Druck einer Referenznummer (eine QR-Referenz hat 27 Stellen).</summary>
    public const int ReferenceGroupSizeMax = 27;

    /// <summary>Grösste Belegart (zweistellig).</summary>
    public const int EsrRecordTypeMax = 99;

    /// <summary>Grösste Clearing-Nummer bzw. Instituts-Identifikation (fünfstellig).</summary>
    public const int ClearingNumberMax = 99_999;

    /// <summary>Alle Regeln: Längen und Formate.</summary>
    public static IReadOnlyList<BankRuleViolation> Check(BankDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        var normalized = details.Normalized();
        return [.. LengthViolations(normalized), .. FormatViolations(normalized)];
    }

    /// <summary>Nur die Längen: was die Tabelle gar nicht aufnehmen könnte.</summary>
    public static IReadOnlyList<BankRuleViolation> CheckLengths(BankDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        return [.. LengthViolations(details.Normalized())];
    }

    /// <summary>Nur die fachlichen Regeln: Pflichtfeld, IBAN, QR-IBAN, BIC, Zahlenbereiche.</summary>
    public static IReadOnlyList<BankRuleViolation> CheckFormats(BankDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        return [.. FormatViolations(details.Normalized())];
    }

    private static IEnumerable<BankRuleViolation> LengthViolations(BankDetails details)
    {
        (string Property, string? Value, int MaxLength, string Rule, string Label)[] limits =
        [
            (nameof(BankDetails.Name), details.Name, Bank.NameMaxLength, "name_too_long", "Der Name"),
            (nameof(BankDetails.AccountHolder), details.AccountHolder, Bank.AccountHolderMaxLength, "account_holder_too_long", "Der Kontoinhaber"),
            (nameof(BankDetails.Street), details.Street, Bank.AddressLineMaxLength, "street_too_long", "Die Strasse"),
            (nameof(BankDetails.AddressLine2), details.AddressLine2, Bank.AddressLineMaxLength, "address_line2_too_long", "Die zweite Adresszeile"),
            (nameof(BankDetails.PostalCode), details.PostalCode, Bank.PostalCodeMaxLength, "postal_code_too_long", "Die Postleitzahl"),
            (nameof(BankDetails.City), details.City, Bank.CityMaxLength, "city_too_long", "Der Ort"),
            (nameof(BankDetails.Canton), details.Canton, Bank.CantonMaxLength, "canton_too_long", "Der Kanton"),
            (nameof(BankDetails.Phone), details.Phone, Bank.PhoneMaxLength, "phone_too_long", "Die Telefonnummer"),
            (nameof(BankDetails.AccountNumber), details.AccountNumber, Bank.AccountNumberMaxLength, "account_number_too_long", "Die Kontonummer"),
            (nameof(BankDetails.Iban), details.Iban, Bank.IbanMaxLength, "iban_too_long", "Die IBAN"),
            (nameof(BankDetails.Bic), details.Bic, Bank.BicMaxLength, "bic_too_long", "Der BIC"),
            (nameof(BankDetails.QrIban), details.QrIban, Bank.IbanMaxLength, "qr_iban_too_long", "Die QR-IBAN"),
            (nameof(BankDetails.ReferenceCustomerId), details.ReferenceCustomerId, Bank.ReferenceCustomerIdMaxLength, "reference_customer_id_too_long", "Die Creditor-Referenz-ID"),
            (nameof(BankDetails.PostalAccountNumber), details.PostalAccountNumber, Bank.PostalAccountNumberMaxLength, "postal_account_too_long", "Die Postkonto-Nummer"),
        ];

        foreach (var (property, value, maxLength, rule, label) in limits)
        {
            if ((value ?? string.Empty).Length > maxLength)
            {
                yield return new BankRuleViolation(
                    property,
                    $"finance.bank.{rule}",
                    $"{label} darf höchstens {maxLength} Zeichen lang sein.");
            }
        }
    }

    private static IEnumerable<BankRuleViolation> FormatViolations(BankDetails details)
    {
        if (string.IsNullOrEmpty(details.Name))
        {
            yield return new BankRuleViolation(
                nameof(BankDetails.Name), "finance.bank.name_required", "Der Name ist erforderlich.");
        }

        if (!string.IsNullOrEmpty(details.Iban))
        {
            if (!BankFormats.IsValidIban(details.Iban))
            {
                yield return new BankRuleViolation(
                    nameof(BankDetails.Iban),
                    "finance.bank.iban_invalid",
                    "Die IBAN ist ungültig (Länge oder Prüfziffer stimmen nicht).");
            }
            else if (BankFormats.LooksLikeQrIban(details.Iban))
            {
                yield return new BankRuleViolation(
                    nameof(BankDetails.Iban),
                    "finance.bank.iban_is_qr_iban",
                    "Das ist eine QR-IBAN. Sie gehört in das Feld «QR-IBAN».");
            }
        }

        if (!string.IsNullOrEmpty(details.QrIban))
        {
            if (!BankFormats.IsValidIban(details.QrIban))
            {
                yield return new BankRuleViolation(
                    nameof(BankDetails.QrIban),
                    "finance.bank.qr_iban_invalid",
                    "Die QR-IBAN ist ungültig (Länge oder Prüfziffer stimmen nicht).");
            }
            else if (!BankFormats.IsValidQrIban(details.QrIban))
            {
                yield return new BankRuleViolation(
                    nameof(BankDetails.QrIban),
                    "finance.bank.qr_iban_not_qr",
                    "Das ist keine QR-IBAN: Sie beginnt mit CH oder LI und trägt an den Stellen 5 bis 9 eine Nummer von 30000 bis 31999.");
            }
        }

        if (!string.IsNullOrEmpty(details.Bic) && !BankFormats.IsValidBic(details.Bic))
        {
            yield return new BankRuleViolation(
                nameof(BankDetails.Bic),
                "finance.bank.bic_invalid",
                "Der BIC ist ungültig: 8 oder 11 Zeichen, die ersten sechs davon Buchstaben.");
        }

        if (!string.IsNullOrEmpty(details.ReferenceCustomerId)
            && (!BankFormats.IsDigits(details.ReferenceCustomerId)
                || details.ReferenceCustomerId.Length > Bank.ReferenceCustomerIdDigits))
        {
            yield return new BankRuleViolation(
                nameof(BankDetails.ReferenceCustomerId),
                "finance.bank.reference_customer_id_invalid",
                $"Die Creditor-Referenz-ID besteht aus höchstens {Bank.ReferenceCustomerIdDigits} Ziffern.");
        }

        if (!string.IsNullOrEmpty(details.PostalAccountNumber)
            && !BankFormats.TryNormalizePostalAccount(details.PostalAccountNumber, out _))
        {
            yield return new BankRuleViolation(
                nameof(BankDetails.PostalAccountNumber),
                "finance.bank.postal_account_invalid",
                "Die Postkonto-Nummer ist ungültig. Erwartet wird die Form 01-12345-6 mit gültiger Prüfziffer.");
        }

        if (details.ClearingNumber is < 0 or > ClearingNumberMax)
        {
            yield return new BankRuleViolation(
                nameof(BankDetails.ClearingNumber),
                "finance.bank.clearing_number_out_of_range",
                $"Die Clearing-Nummer muss zwischen 1 und {ClearingNumberMax} liegen.");
        }

        if (details.EsrCustomerId is < 0)
        {
            yield return new BankRuleViolation(
                nameof(BankDetails.EsrCustomerId),
                "finance.bank.esr_customer_id_negative",
                "Die BESR-ID darf nicht negativ sein.");
        }

        if (details.EsrRecordType is < 0 or > EsrRecordTypeMax)
        {
            yield return new BankRuleViolation(
                nameof(BankDetails.EsrRecordType),
                "finance.bank.esr_record_type_out_of_range",
                $"Der Eintragstyp muss zwischen 1 und {EsrRecordTypeMax} liegen.");
        }

        if (details.ReferenceGroupSize is < 0 or > ReferenceGroupSizeMax)
        {
            yield return new BankRuleViolation(
                nameof(BankDetails.ReferenceGroupSize),
                "finance.bank.reference_group_size_out_of_range",
                $"Das Format (Ziffern je Gruppe) muss zwischen 1 und {ReferenceGroupSizeMax} liegen.");
        }
    }
}
