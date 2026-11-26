using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Invoice.Domain.Invoices;

/// <summary>Rechnungsart (Altsystem: <c>intPaymentType</c>, Typgruppe 1189; Entwurf 3.1).</summary>
public enum InvoiceKind
{
    /// <summary>Rechnung.</summary>
    Invoice = 1,

    /// <summary>Gutschrift (Beträge positiv; das Vorzeichen setzt die Übergabe).</summary>
    CreditNote = 2,
}

/// <summary>Art des Zahlteils (Altsystem: <c>IsISR</c>, Typgruppe 1630; Entwurf 3.1).</summary>
public enum PaymentSlipKind
{
    /// <summary>Kein Zahlteil; die Bankangaben stehen als Text auf der Rechnung.</summary>
    None = 0,

    /// <summary>Alter Einzahlungsschein «ESR»; nur aus Altdaten.</summary>
    LegacyEsr = 1,

    /// <summary>QR-Zahlteil.</summary>
    Qr = 2,
}

/// <summary>Art der Zahlungsreferenz (Entwurf 4.11, R-63).</summary>
public enum PaymentReferenceType
{
    /// <summary>Ohne Referenz («NON»).</summary>
    None = 0,

    /// <summary>QR-Referenz, 27 Ziffern (mit QR-IBAN).</summary>
    Qrr = 1,

    /// <summary>Creditor Reference nach ISO 11649 (mit IBAN).</summary>
    Scor = 2,
}

/// <summary>Stand der Übergabe an die Buchhaltung (Entwurf 3.7, 4.13).</summary>
public enum LedgerExportState
{
    /// <summary>Keine Übergabe nötig (Entwurf; Übergabe ausgeschaltet).</summary>
    NotRequired = 0,

    /// <summary>Wartet auf die Übergabe.</summary>
    Pending = 1,

    /// <summary>Von der Buchhaltung übernommen.</summary>
    Exported = 2,

    /// <summary>Übergabe gescheitert; wird erneut versucht.</summary>
    Failed = 3,

    /// <summary>Übernommene Rechnung im Status 45: gilt als übergeben und wird nie erneut geliefert.</summary>
    LegacyAssumed = 9,
}

/// <summary>Herkunft einer Rechnungsposition (Entwurf 3.2).</summary>
public enum InvoiceLineOrigin
{
    /// <summary>Von Hand erfasst.</summary>
    Manual = 0,

    /// <summary>Aus einer Auftragsposition.</summary>
    OrderPosition = 1,

    /// <summary>Aus den rückgemeldeten Stunden.</summary>
    Feedback = 2,

    /// <summary>Aus dem Mietkonto.</summary>
    RentAccount = 3,

    /// <summary>Abschrift für eine Gutschrift; der Verweis auf die Auftragsposition dient nur der Anzeige (R-76).</summary>
    Copy = 4,
}

/// <summary>Art eines Journaleintrags der Rechnung (Entwurf 3.3).</summary>
public enum InvoiceJournalKind
{
    Created = 1,
    Finalized = 2,
    Printed = 3,
    Mailed = 4,
    CreditNoteCreated = 5,
    ClosedTasks = 6,
    LedgerQueued = 7,
    LedgerExported = 8,
    LedgerFailed = 9,
    Deleted = 10,
}

/// <summary>Was eine Rechnung aus den Stammdaten verwendet; für die Löschprüfung der Stammdaten (Entwurf 8.3).</summary>
public enum InvoiceReferenceKind
{
    Currency = 1,
    Bank = 2,
    VatCode = 3,
    Customer = 4,
}

/// <summary>
/// Status der Rechnung (Altsystem: <c>intStatus</c>, Typgruppe 1092; Entwurf 3.7). Die Zahlenwerte
/// sind dieselben wie beim Auftrag, weil Listen und der Auftrag darauf vergleichen.
/// </summary>
public static class InvoiceStatus
{
    /// <summary>«Rechnung erfasst»: Entwurf, änderbar, ohne Nummer.</summary>
    public const int Draft = 35;

    /// <summary>«Rechnung abgeschlossen»: nur in Altdaten; nicht änderbar.</summary>
    public const int LegacyClosed = 40;

    /// <summary>«Rechnung transferiert (abgeschlossen)»: definitiv, unveränderlich.</summary>
    public const int Final = 45;
}

/// <summary>Grenzen und Prüfungen der Felder einer Rechnung (Entwurf 3.1 bis 3.4).</summary>
public static class InvoiceValues
{
    public const int MoneyPrecision = 18;
    public const int MoneyScale = 2;
    public const decimal MoneyMax = 9_999_999_999_999_999.99m;

    public const int QuantityPrecision = 18;
    public const int QuantityScale = 2;

    public const int PeriodPrecision = 10;
    public const int PeriodScale = 2;
    public const decimal PeriodMax = 99_999_999.99m;

    public const int PercentPrecision = 5;
    public const int PercentScale = 2;

    public const int RatePrecision = 18;
    public const int RateScale = 6;
    public const decimal RateMax = 999_999_999_999.999999m;

    /// <summary><c>RoundingDifference</c>: <c>decimal(5,2)</c>.</summary>
    public const decimal RoundingMax = 999.99m;

    public const int AddressTextMaxLength = 500;
    public const int LanguageMaxLength = 2;
    public const int PaymentReferenceMaxLength = 27;
    public const int RichTextMaxLength = 200_000;
    public const int OrderReferenceMaxLength = 100;
    public const int ItemNumberMaxLength = 50;
    public const int ItemNameMaxLength = 500;
    public const int LedgerAccountNumberMaxLength = 20;
    public const int VatKeyMaxLength = 20;
    public const int JournalTextMaxLength = 500;
    public const int LedgerErrorMaxLength = 1000;
    public const int ExternalReferenceMaxLength = 100;
    public const int SeriesMessageMaxLength = 500;
    public const int AuditUserMaxLength = 100;

    /// <summary>Text ohne Rand; zu lang → Regelverletzung.</summary>
    public static string Text(string? value, int maxLength, string rule, string fieldName)
    {
        var trimmed = (value ?? string.Empty).Trim();
        return trimmed.Length <= maxLength
            ? trimmed
            : throw new BusinessRuleViolationException(rule, $"{fieldName} darf höchstens {maxLength} Zeichen lang sein.");
    }

    /// <summary>Mehrzeiliger reiner Text: Zeilenenden vereinheitlicht, ohne Rand.</summary>
    public static string PlainText(string? value, int maxLength, string rule, string fieldName)
    {
        var normalized = (value ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Trim();
        return normalized.Length <= maxLength
            ? normalized
            : throw new BusinessRuleViolationException(rule, $"{fieldName} darf höchstens {maxLength} Zeichen lang sein.");
    }

    /// <summary>Formatierter Text (<c>docs/druck/formatierte-texte.md</c>): bereinigt und in der Länge geprüft.</summary>
    public static string FormattedText(string? value, string rule, string fieldName)
    {
        var sanitized = RichText.Sanitize(value);
        return sanitized.Length <= RichTextMaxLength
            ? sanitized
            : throw new BusinessRuleViolationException(rule, $"{fieldName} darf höchstens {RichTextMaxLength} Zeichen lang sein.");
    }

    /// <summary>Betrag mit zwei Stellen (kaufmännisch gerundet), im Betrag höchstens <see cref="MoneyMax"/>.</summary>
    public static decimal Money(decimal value, string rule, string fieldName)
    {
        var rounded = Math.Round(value, MoneyScale, MidpointRounding.AwayFromZero);
        return Math.Abs(rounded) <= MoneyMax
            ? rounded
            : throw new BusinessRuleViolationException(rule, $"{fieldName} darf im Betrag nicht grösser als {MoneyMax} sein.");
    }

    /// <summary>Prozentsatz 0 bis 100 mit zwei Stellen.</summary>
    public static decimal Percent(decimal value, string rule, string fieldName)
    {
        var rounded = Math.Round(value, PercentScale, MidpointRounding.AwayFromZero);
        return rounded is >= 0m and <= 100m
            ? rounded
            : throw new BusinessRuleViolationException(rule, $"{fieldName} muss zwischen 0 und 100 liegen.");
    }

    /// <summary>Kurs grösser als 0 mit sechs Stellen.</summary>
    public static decimal Rate(decimal value, string rule, string fieldName)
    {
        var rounded = Math.Round(value, RateScale, MidpointRounding.AwayFromZero);
        return rounded > 0m && rounded <= RateMax
            ? rounded
            : throw new BusinessRuleViolationException(rule, $"{fieldName} muss grösser als 0 und höchstens {RateMax} sein.");
    }

    /// <summary>Leere Id (<see cref="Guid.Empty"/>) gilt als nicht gesetzt.</summary>
    public static Guid? OptionalId(Guid? value) => value is { } id && id != Guid.Empty ? id : null;

    /// <summary>Pflicht-Verweis: leer → Regelverletzung.</summary>
    public static Guid RequiredId(Guid value, string rule, string fieldName) =>
        value != Guid.Empty
            ? value
            : throw new BusinessRuleViolationException(rule, $"{fieldName} ist ein Pflichtfeld.");

    /// <summary>Kürzt für die Übernahme: nie eine Ausnahme, höchstens <paramref name="maxLength"/> Zeichen.</summary>
    public static string Truncate(string? value, int maxLength)
    {
        var text = value ?? string.Empty;
        return text.Length <= maxLength ? text : text[..maxLength];
    }
}

/// <summary>Sprachen der Rechnung (Entwurf 3.1: <c>de</c>, <c>fr</c>, <c>it</c>, <c>en</c>).</summary>
public static class InvoiceLanguages
{
    public const string Default = "de";

    public static IReadOnlyList<string> All { get; } = ["de", "fr", "it", "en"];

    /// <summary>Kleinbuchstaben ohne Rand; leer → <c>de</c>; unbekannt → Regelverletzung.</summary>
    public static string Normalize(string? language)
    {
        var normalized = string.IsNullOrWhiteSpace(language) ? Default : language.Trim().ToLowerInvariant();
        return All.Contains(normalized)
            ? normalized
            : throw new BusinessRuleViolationException(
                "invoice.invoice.language_invalid",
                "Die Sprache der Rechnung muss de, fr, it oder en sein.");
    }

    /// <summary>Wie <see cref="Normalize"/>, aber ohne Ausnahme: unbekannt → <c>de</c> (Übernahme).</summary>
    public static string NormalizeOrDefault(string? language)
    {
        var normalized = string.IsNullOrWhiteSpace(language) ? Default : language.Trim().ToLowerInvariant();
        return All.Contains(normalized) ? normalized : Default;
    }
}
