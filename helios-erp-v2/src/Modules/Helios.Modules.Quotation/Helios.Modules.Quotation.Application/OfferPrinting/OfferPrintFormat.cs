using System.Globalization;

namespace Helios.Modules.Quotation.Application.OfferPrinting;

/// <summary>
/// Schreibweise von Daten und Zahlen im Druck der Offerte (Entwurf «Offerte» 5.7, Regel 4):
/// Daten als <c>dd.MM.yyyy</c>, Beträge mit Hochkomma als Tausendertrenner und zwei Stellen,
/// unabhängig von der Sprache des Dokuments und von der Einstellung des Servers.
/// </summary>
public static class OfferPrintFormat
{
    /// <summary>Datum, das im Altsystem «leer» heisst (nach A09 §5.3).</summary>
    public static readonly DateOnly LegacyEmptyDate = new(1900, 1, 1);

    private static readonly NumberFormatInfo _numbers = new()
    {
        NumberDecimalSeparator = ".",
        NumberGroupSeparator = "'",
        NumberGroupSizes = [3],
        NegativeSign = "-",
    };

    /// <summary>Betrag: «1'234.50», «-12.00».</summary>
    public static string Amount(decimal value) => value.ToString("#,##0.00", _numbers);

    /// <summary>Betrag für eine Wertmarke: 0 gilt als leer (Original setzt die Marke nur bei einem Wert ≠ 0, <c>FW:828-856</c>).</summary>
    public static string? AmountOrEmpty(decimal value) => value == 0m ? null : Amount(value);

    /// <summary>Menge, Stunden, Periode oder Prozentsatz ohne überflüssige Nullen: «2», «3.5», «1'000».</summary>
    public static string Number(decimal value) => value.ToString("#,##0.##", _numbers);

    /// <summary>Ganze Zahl mit Tausendertrenner: «1'250».</summary>
    public static string Whole(decimal value) => value.ToString("#,##0", _numbers);

    /// <summary>Zahl mit einer Stelle: «12.5» (Volumen in m³, Original <c>{0:0.0}</c>, <c>FW:932</c>).</summary>
    public static string OneDecimal(decimal value) => value.ToString("#,##0.0", _numbers);

    /// <summary>Datum <c>dd.MM.yyyy</c>; leer ohne Datum und für den 01.01.1900.</summary>
    public static string Date(DateOnly? value) =>
        value is { } date && date != LegacyEmptyDate
            ? date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
            : "";

    /// <summary>Datum für eine Wertmarke: ohne Datum <c>null</c> (die Marke entfällt).</summary>
    public static string? DateOrEmpty(DateOnly? value) => Empty(Date(value));

    /// <summary>Text für eine Wertmarke: ohne sichtbares Zeichen <c>null</c>.</summary>
    public static string? Empty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Sprache des Dokuments: <c>de</c>, <c>fr</c>, <c>it</c> oder <c>en</c>; alles andere gilt als Deutsch.</summary>
    public static string Language(string? language)
    {
        var code = (language ?? "").Trim().ToLowerInvariant();
        return code is "fr" or "it" or "en" ? code : "de";
    }
}
