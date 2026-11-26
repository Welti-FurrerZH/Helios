using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Order.Domain.Orders;

/// <summary>
/// Stellen, Längen und Prüfungen, die alle Entitäten des Auftrags teilen (Entwurf Auftrag,
/// Abschnitt 3: Geld <c>decimal(18,2)</c>, Mengen und Faktoren <c>decimal(10,2)</c>, Prozent
/// <c>decimal(10,2)</c>, Kurs <c>decimal(18,6)</c>).
/// </summary>
/// <remarks>
/// Zahlen werden kaufmännisch auf die Stellen ihrer Spalte gerundet (wie die Datenbank es beim
/// Speichern täte) und danach auf den Wertebereich der Spalte geprüft. Texte werden getrimmt und
/// auf ihre Länge geprüft; formatierte Texte laufen durch <see cref="RichText.Sanitize"/>
/// (<c>docs/druck/formatierte-texte.md</c>).
/// </remarks>
public static class OrderValues
{
    /// <summary>Gesamtstellen eines Geldbetrags.</summary>
    public const int MoneyPrecision = 18;

    /// <summary>Nachkommastellen eines Geldbetrags.</summary>
    public const int MoneyScale = 2;

    /// <summary>Grösster Betrag eines Geldbetrags, positiv wie negativ (<c>decimal(18,2)</c>).</summary>
    public const decimal MoneyMax = 9_999_999_999_999_999.99m;

    /// <summary>Gesamtstellen einer Menge, eines Faktors oder eines Prozentsatzes.</summary>
    public const int QuantityPrecision = 10;

    /// <summary>Nachkommastellen einer Menge, eines Faktors oder eines Prozentsatzes.</summary>
    public const int QuantityScale = 2;

    /// <summary>Grösster Betrag einer Menge oder eines Faktors (<c>decimal(10,2)</c>).</summary>
    public const decimal QuantityMax = 99_999_999.99m;

    /// <summary>Gesamtstellen eines Kurses.</summary>
    public const int RatePrecision = 18;

    /// <summary>Nachkommastellen eines Kurses.</summary>
    public const int RateScale = 6;

    /// <summary>Grösster Kurs (<c>decimal(18,6)</c>).</summary>
    public const decimal RateMax = 999_999_999_999.999999m;

    /// <summary>Höchstlänge eines formatierten Textes (wie in der Offerte).</summary>
    public const int RichTextMaxLength = 200_000;

    /// <summary>Höchstlänge der internen Notizen (reiner Text, wie in der Offerte).</summary>
    public const int NotesMaxLength = 20_000;

    /// <summary>Höchstlänge eines freien, mehrzeiligen Textes (Altsystem <c>nvarchar(max)</c>).</summary>
    public const int LongTextMaxLength = 4_000;

    /// <summary>Höchstlänge eines Namens oder einer Bezeichnung.</summary>
    public const int NameMaxLength = 255;

    /// <summary>Höchstlänge einer Telefonnummer (Altsystem <c>nvarchar(50)</c>).</summary>
    public const int PhoneMaxLength = 50;

    /// <summary>Höchstlänge einer E-Mail-Adresse.</summary>
    public const int EmailMaxLength = 254;

    /// <summary>Höchstlänge eines Benutzernamens in den Prüffeldern.</summary>
    public const int AuditUserMaxLength = 100;

    /// <summary>Getrimmter, einzeiliger Text; <c>null</c> wird zur leeren Zeichenkette.</summary>
    public static string Text(string? value, int maxLength, string rule, string fieldName)
    {
        var trimmed = (value ?? string.Empty).Trim();
        return trimmed.Length <= maxLength
            ? trimmed
            : throw new BusinessRuleViolationException(rule, $"{fieldName} darf höchstens {maxLength} Zeichen lang sein.");
    }

    /// <summary>
    /// Reiner, mehrzeiliger Text: Zeilenenden werden zu <c>\n</c>, Leerraum am Anfang und Ende
    /// entfällt; <c>null</c> wird zur leeren Zeichenkette.
    /// </summary>
    public static string PlainText(string? value, int maxLength, string rule, string fieldName)
    {
        var normalized = (value ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Trim();
        return normalized.Length <= maxLength
            ? normalized
            : throw new BusinessRuleViolationException(rule, $"{fieldName} darf höchstens {maxLength} Zeichen lang sein.");
    }

    /// <summary>Formatierter Text nach <c>docs/druck/formatierte-texte.md</c>: geprüft und normalisiert.</summary>
    public static string FormattedText(string? value, string rule, string fieldName)
    {
        var sanitized = RichText.Sanitize(value);
        return sanitized.Length <= RichTextMaxLength
            ? sanitized
            : throw new BusinessRuleViolationException(
                rule,
                $"{fieldName} darf höchstens {RichTextMaxLength} Zeichen lang sein.");
    }

    /// <summary>Geldbetrag: kaufmännisch auf zwei Stellen, im Wertebereich von <c>decimal(18,2)</c>.</summary>
    public static decimal Money(decimal value, string rule, string fieldName) =>
        Number(value, MoneyScale, MoneyMax, rule, fieldName);

    /// <summary>Menge oder Faktor: kaufmännisch auf zwei Stellen, im Wertebereich von <c>decimal(10,2)</c>.</summary>
    public static decimal Quantity(decimal value, string rule, string fieldName) =>
        Number(value, QuantityScale, QuantityMax, rule, fieldName);

    /// <summary>Prozentsatz von 0 bis 100, kaufmännisch auf zwei Stellen.</summary>
    public static decimal Percent(decimal value, string rule, string fieldName)
    {
        var rounded = Math.Round(value, QuantityScale, MidpointRounding.AwayFromZero);
        return rounded is >= 0m and <= 100m
            ? rounded
            : throw new BusinessRuleViolationException(rule, $"{fieldName} muss zwischen 0 und 100 liegen.");
    }

    /// <summary>Kurs: grösser als null, kaufmännisch auf sechs Stellen.</summary>
    public static decimal Rate(decimal value, string rule, string fieldName)
    {
        var rounded = Math.Round(value, RateScale, MidpointRounding.AwayFromZero);
        return rounded > 0m && rounded <= RateMax
            ? rounded
            : throw new BusinessRuleViolationException(
                rule,
                $"{fieldName} muss grösser als 0 und höchstens {RateMax} sein.");
    }

    /// <summary>Zahl mit vorgegebenen Stellen und Wertebereich, kaufmännisch gerundet.</summary>
    public static decimal Number(decimal value, int scale, decimal max, string rule, string fieldName)
    {
        var rounded = Math.Round(value, scale, MidpointRounding.AwayFromZero);
        return Math.Abs(rounded) <= max
            ? rounded
            : throw new BusinessRuleViolationException(rule, $"{fieldName} darf im Betrag nicht grösser als {max} sein.");
    }

    /// <summary>Zahl, die nicht negativ sein darf (Typnummern, Zähler, Kennzahlen).</summary>
    public static int NotNegative(int value, string rule, string fieldName) =>
        value >= 0
            ? value
            : throw new BusinessRuleViolationException(rule, $"{fieldName} darf nicht negativ sein.");

    /// <summary>Eine leere Id heisst «kein Verweis».</summary>
    public static Guid? OptionalId(Guid? value) => value is { } id && id != Guid.Empty ? id : null;
}

/// <summary>Sprachen der Texte und Papiere eines Auftrags (Vertrag 2.7).</summary>
public static class OrderLanguages
{
    /// <summary>Vorgabe ohne Offerte: Deutsch.</summary>
    public const string Default = "de";

    /// <summary>Die zulässigen Sprachen.</summary>
    public static IReadOnlyList<string> All { get; } = ["de", "fr", "it", "en"];

    /// <summary>
    /// Die Sprache in Kleinbuchstaben. Leer gilt als <see cref="Default"/>; eine andere als die vier
    /// zulässigen wird abgelehnt.
    /// </summary>
    public static string Normalize(string? language)
    {
        var normalized = string.IsNullOrWhiteSpace(language) ? Default : language.Trim().ToLowerInvariant();
        return All.Contains(normalized)
            ? normalized
            : throw new BusinessRuleViolationException(
                "order.order.language_invalid",
                "Die Sprache muss de, fr, it oder en sein.");
    }
}

/// <summary>
/// Typgruppen der Typenverwaltung, deren Nummern der Auftrag speichert (Entwurf Auftrag 3.2 bis
/// 3.6). Das Modul kennt die Typenverwaltung nicht; die Oberfläche lädt die Werte über
/// <c>GET api/v1/system/types/lookup/{groupKey}</c>.
/// </summary>
public static class OrderTypeGroups
{
    /// <summary>Auftragsart (<c>intOrderTyp</c>).</summary>
    public const int OrderType = 1087;

    /// <summary>Auftragsstatus, gemeinsam mit der Offerte (<c>intOrderStatus</c>).</summary>
    public const int OrderStatus = 1092;

    /// <summary>Art einer Etappenadresse: 1 Ladeadresse, 2 Abladeadresse.</summary>
    public const int AddressKind = 1106;

    /// <summary>Bewilligung (Führerschein) eines Bedarfs.</summary>
    public const int LicenseType = 1047;

    /// <summary>Kontaktart.</summary>
    public const int ContactType = 1226;

    /// <summary>Lieferart.</summary>
    public const int DeliveryType = 1217;

    /// <summary>Zahlungskondition.</summary>
    public const int PaymentTerm = 1273;

    /// <summary>Verkehrsträger.</summary>
    public const int CarrierType = 1240;

    /// <summary>Status der Reinigungsofferte.</summary>
    public const int CleaningStatus = 1244;

    /// <summary>Art des Schadenfalls.</summary>
    public const int ClaimType = 1335;

    /// <summary>Verursacher des Schadenfalls.</summary>
    public const int ClaimOriginator = 1338;

    /// <summary>Status des Schadenfalls.</summary>
    public const int ClaimStatus = 1342;

    /// <summary>Versicherungsart des Schadenfalls.</summary>
    public const int InsuranceType = 1428;

    /// <summary>Franchise des Schadenfalls.</summary>
    public const int FranchiseType = 1431;

    /// <summary>Deckung des Schadenfalls.</summary>
    public const int CoverageType = 1435;

    /// <summary>Versicherung einer Etappe.</summary>
    public const int TaskInsurance = 1545;
}
