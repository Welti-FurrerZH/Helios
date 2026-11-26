using System.Globalization;

namespace Helios.Modules.Invoice.Application.Printing;

/// <summary>
/// Schreibweise von Daten, Zahlen und Nummern im Druck der Rechnung: unabhängig von der
/// Einstellung des Servers; nur das ausgeschriebene Datum richtet sich nach der Sprache der
/// Rechnung (R-91).
/// </summary>
public static class InvoicePrintFormat
{
    /// <summary>Datum, das im Altsystem «leer» heisst.</summary>
    public static readonly DateOnly LegacyEmptyDate = new(1900, 1, 1);

    /// <summary>Die Auftragsnummer trägt die Bereichsnummer vor einem fünfstelligen Laufwert (30000001 = «300-00001»).</summary>
    private const int OrderNumberBlock = 100_000;

    private static readonly NumberFormatInfo _numbers = new()
    {
        NumberDecimalSeparator = ".",
        NumberGroupSeparator = "'",
        NumberGroupSizes = [3],
        NegativeSign = "-",
    };

    private static readonly string[] _monthsDe =
        ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"];

    private static readonly string[] _monthsFr =
        ["janvier", "février", "mars", "avril", "mai", "juin", "juillet", "août", "septembre", "octobre", "novembre", "décembre"];

    private static readonly string[] _monthsIt =
        ["gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno", "luglio", "agosto", "settembre", "ottobre", "novembre", "dicembre"];

    private static readonly string[] _monthsEn =
        ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];

    /// <summary>Sprache des Dokuments: <c>de</c>, <c>fr</c>, <c>it</c> oder <c>en</c>; alles andere gilt als Deutsch.</summary>
    public static string Language(string? language)
    {
        var code = (language ?? string.Empty).Trim().ToLowerInvariant();
        return code is "fr" or "it" or "en" ? code : "de";
    }

    /// <summary>Betrag mit Hochkomma und zwei Stellen: «1'234.50», «-12.00».</summary>
    public static string Amount(decimal value) => value.ToString("#,##0.00", _numbers);

    /// <summary>Menge oder Stunden mit zwei Stellen, wie im Muster: «1.00», «2.50».</summary>
    public static string Quantity(decimal value) => value.ToString("#,##0.00", _numbers);

    /// <summary>Prozentsatz ohne überflüssige Nullen: «8.1», «10», «2.5».</summary>
    public static string Percent(decimal value) => value.ToString("#,##0.##", _numbers);

    /// <summary>Datum <c>dd.MM.yyyy</c>; leer ohne Datum und für den 01.01.1900.</summary>
    public static string Date(DateOnly? value) =>
        value is { } date && date != LegacyEmptyDate
            ? date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
            : string.Empty;

    /// <summary>
    /// Ausgeschriebenes Datum in der Sprache des Dokuments: «20. November 2026», «20 novembre 2026»
    /// (französisch am Ersten «1er»), «20 novembre 2026» (italienisch am Ersten «1º»), «20 November 2026».
    /// </summary>
    public static string LongDate(DateOnly date, string? language)
    {
        var year = date.Year.ToString("0000", CultureInfo.InvariantCulture);
        var day = date.Day.ToString(CultureInfo.InvariantCulture);
        return Language(language) switch
        {
            "fr" => $"{(date.Day == 1 ? "1er" : day)} {_monthsFr[date.Month - 1]} {year}",
            "it" => $"{(date.Day == 1 ? "1º" : day)} {_monthsIt[date.Month - 1]} {year}",
            "en" => $"{day} {_monthsEn[date.Month - 1]} {year}",
            _ => $"{day}. {_monthsDe[date.Month - 1]} {year}",
        };
    }

    /// <summary>Ort und Datum der Rechnung: «Musterwil, 20. November 2026»; ohne Ort nur das Datum.</summary>
    public static string PlaceAndDate(string? city, DateOnly date, string? language)
    {
        var place = (city ?? string.Empty).Trim();
        var text = LongDate(date, language);
        if (place.Length == 0)
        {
            return text;
        }

        return Language(language) == "fr" ? $"{place}, le {text}" : $"{place}, {text}";
    }

    /// <summary>
    /// Dossier-Nummer mit Punkten wie <c>udf_PROJ_FormatProjectNo</c> und in der Maske «Dossier»:
    /// 2261104003 wird zu «226.11.04.003»; bis fünf Stellen bleibt die Zahl, wie sie ist. Ohne Nummer leer.
    /// </summary>
    public static string DossierNumber(long? number)
    {
        if (number is not { } value || value <= 0)
        {
            return string.Empty;
        }

        var text = value.ToString(CultureInfo.InvariantCulture);
        if (text.Length <= 5)
        {
            return text;
        }

        return text.Length <= 7
            ? $"{text[..3]}.{text[3..5]}.{text[5..]}"
            : $"{text[..3]}.{text[3..5]}.{text[5..7]}.{text[7..]}";
    }

    /// <summary>Auftragsnummer wie <c>udf_ORDE_FormatOrderNo</c>: 30000001 wird zu «300-00001»; ohne Nummer leer.</summary>
    public static string OrderNumber(int number)
    {
        if (number <= 0)
        {
            return string.Empty;
        }

        var department = number / OrderNumberBlock;
        var serial = number % OrderNumberBlock;
        return string.Create(CultureInfo.InvariantCulture, $"{department}-{serial:00000}");
    }

    /// <summary>Ganze Nummer ohne Trennzeichen (Rechnungs- und Kundennummer); ohne Nummer leer.</summary>
    public static string Number(long? number) =>
        number is { } value && value > 0 ? value.ToString(CultureInfo.InvariantCulture) : string.Empty;

    /// <summary>Kontonummer (IBAN) in Vierergruppen, wie sie gedruckt wird; anderes bleibt, wie es ist.</summary>
    public static string Account(string? account)
    {
        var compact = new string((account ?? string.Empty).Where(character => !char.IsWhiteSpace(character)).ToArray());
        if (compact.Length < 15 || !compact.All(char.IsAsciiLetterOrDigit))
        {
            return (account ?? string.Empty).Trim();
        }

        return string.Join(' ', Enumerable.Range(0, (compact.Length + 3) / 4)
            .Select(index => compact.Substring(index * 4, Math.Min(4, compact.Length - (index * 4)))));
    }
}
