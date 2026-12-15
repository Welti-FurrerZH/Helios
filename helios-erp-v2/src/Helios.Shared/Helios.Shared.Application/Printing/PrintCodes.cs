using System.Globalization;
using System.Text;

namespace Helios.Shared.Application.Printing;

/// <summary>Art eines Strichcodes.</summary>
public enum PrintBarcodeSymbology
{
    /// <summary>Code 128, Zeichensatz B: Zeichen 32 bis 126, höchstens 80; Prüfziffer Modulo 103.</summary>
    Code128 = 1,

    /// <summary>QR-Code: Inhalt UTF-8, höchstens 500 Zeichen, Fehlerkorrektur M.</summary>
    QrCode = 2,
}

/// <summary>
/// Strichcode im Fluss. Code 128: Zeichen 32 bis 126, höchstens 80 (Zeichensatz B, Prüfziffer Modulo 103); QR: höchstens
/// 500 Zeichen UTF-8, Fehlerkorrektur M. Die Fläche ist <paramref name="WidthMm"/> × <paramref name="HeightMm"/> (QR:
/// Quadrat mit der kleineren Seite); die Ruhezone liegt innerhalb der Fläche (Code 128 je 10 Module links und rechts,
/// QR 4 Module rundum). Gezeichnet wird ohne Glättung, damit die Kanten scharf bleiben. Ein Modul (schmalster Strich,
/// kleinstes Quadrat) muss mindestens <see cref="PrintBarcodeRules.MinModuleWidthMm"/> breit sein
/// (<see cref="PrintBarcodeRules.ModuleProblem"/>).
/// </summary>
/// <param name="Text">Der Inhalt; Regeln in <see cref="PrintBarcodeRules"/>.</param>
/// <param name="Symbology">Code 128 oder QR.</param>
/// <param name="WidthMm">Breite der Fläche samt Ruhezone; höchstens die Breite des Satzspiegels.</param>
/// <param name="HeightMm">Höhe der Fläche; höchstens die Höhe des Satzspiegels.</param>
/// <param name="ShowText">Klartext darunter in 8 Punkt, mittig unter dem Code, immer eine Zeile: Zeilenumbrüche und
/// Tabulatoren werden Leerzeichen, was breiter ist als der Code, wird mit «…» gekürzt.</param>
/// <param name="Alignment">Lage der Fläche im Satzspiegel.</param>
public sealed record PrintBarcode(
    string Text,
    PrintBarcodeSymbology Symbology,
    double WidthMm,
    double HeightMm,
    bool ShowText = false,
    PrintAlignment Alignment = PrintAlignment.Left) : PrintBlock;

/// <summary>
/// Bild im Fluss (PNG, JPEG), eingepasst in <paramref name="MaxWidthMm"/> × <paramref name="MaxHeightMm"/>: Das
/// Seitenverhältnis bleibt, das Bild füllt die Fläche in einer Richtung ganz aus (auch ein kleines Bild wird so gross
/// gezeichnet). Inhalt höchstens 10 MB (<see cref="PrintBarcodeRules.PictureMaxBytes"/>), anders als Logo und Unterschrift
/// (2 MB).
/// </summary>
/// <param name="Image">Das Bild.</param>
/// <param name="MaxWidthMm">Höchste Breite; höchstens die Breite des Satzspiegels.</param>
/// <param name="MaxHeightMm">Höchste Höhe; höchstens die Höhe des Satzspiegels.</param>
/// <param name="Alignment">Lage des Bilds im Satzspiegel.</param>
public sealed record PrintPicture(
    PrintImage Image,
    double MaxWidthMm,
    double MaxHeightMm,
    PrintAlignment Alignment = PrintAlignment.Left) : PrintBlock;

/// <summary>
/// Regeln für den Inhalt eines Strichcodes, die Breite seiner Module und die Grösse eines Bilds im Fluss. Der Druck
/// prüft sie selbst (<see cref="PrintDocumentException"/>); ein Aufrufer, der viele Codes druckt (Etiketten), prüft
/// vorher mit <see cref="TextProblem"/> und <see cref="ModuleProblem"/> und lässt ungeeignete Einträge mit Hinweis weg,
/// statt den ganzen Druck scheitern zu lassen.
/// </summary>
public static class PrintBarcodeRules
{
    /// <summary>Höchste Anzahl Zeichen eines Code 128.</summary>
    public const int Code128MaxLength = 80;

    /// <summary>Höchste Anzahl Zeichen (UTF-16-Einheiten) eines QR-Codes.</summary>
    public const int QrCodeMaxLength = 500;

    /// <summary>Höchste Grösse eines Bilds im Fluss in Bytes (10 MB).</summary>
    public const int PictureMaxBytes = 10 * 1024 * 1024;

    /// <summary>Schriftgrösse des Klartexts unter dem Code in Punkt.</summary>
    public const double TextSizePt = 8;

    /// <summary>Höhe, die der Klartext unter dem Code mindestens braucht (eine Zeile samt Abstand).</summary>
    public const double TextLineMm = 5;

    /// <summary>Ruhezone des Code 128 links und rechts in Modulen.</summary>
    public const int Code128QuietModules = 10;

    /// <summary>Ruhezone des QR-Codes rundum in Modulen.</summary>
    public const int QrQuietModules = 4;

    /// <summary>
    /// Schmalste Breite eines Moduls (schmalster Strich des Code 128, kleinstes Quadrat des QR-Codes), die übliche
    /// Handscanner noch lesen. Für Etikettendrucker mit 203 dpi (0.125 mm je Punkt) sind 0.25 mm und mehr ratsam.
    /// </summary>
    public const double MinModuleWidthMm = 0.19;

    private const int ExcerptLength = 30;

    /// <summary>Module eines Zeichens des Code 128 (Startzeichen, Zeichen, Prüfziffer) und des Stoppzeichens.</summary>
    private const int Code128SymbolModules = 11;

    private const int Code128StopModules = 13;

    /// <summary>
    /// Bytes im Byte-Modus je QR-Version 1 bis 40 bei Fehlerkorrektur M (ISO/IEC 18004, Tabelle 7). Der Druck setzt den
    /// Inhalt immer als UTF-8 im Byte-Modus ohne ECI-Kopf (<c>QrCodeMatrix</c>); die kleinste Version, die alle Bytes fasst,
    /// wird gewählt.
    /// </summary>
    private static readonly int[] QrByteCapacityM =
    [
        14, 26, 42, 62, 84, 106, 122, 152, 180, 213, 251, 287, 331, 362, 412, 450, 504, 560, 624, 666,
        711, 779, 857, 911, 997, 1059, 1125, 1190, 1264, 1370, 1452, 1538, 1628, 1722, 1809, 1911, 1989, 2099, 2213, 2331,
    ];

    /// <summary>Wahr, wenn sich der Text mit dieser Art drucken lässt.</summary>
    public static bool IsValidText(string? text, PrintBarcodeSymbology symbology) => TextProblem(text, symbology) is null;

    /// <summary>Der Mangel des Texts als deutsche Meldung; <c>null</c> = druckbar.</summary>
    /// <param name="text">Der Inhalt des Codes.</param>
    /// <param name="symbology">Die Art des Codes.</param>
    public static string? TextProblem(string? text, PrintBarcodeSymbology symbology)
    {
        if (symbology is not (PrintBarcodeSymbology.Code128 or PrintBarcodeSymbology.QrCode))
        {
            return $"Die Art des Strichcodes ist unbekannt ({((int)symbology).ToString(CultureInfo.InvariantCulture)}).";
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return "Ein Strichcode hat keinen Text.";
        }

        return symbology == PrintBarcodeSymbology.Code128 ? Code128Problem(text) : QrCodeProblem(text);
    }

    /// <summary>
    /// Breite eines Moduls in mm, wenn Code und Ruhezone die Fläche ausfüllen: Code 128 die Breite geteilt durch
    /// 11 × (Zeichen + 2) + 13 + 20 Module; QR die kleinere Seite geteilt durch 17 + 4 × Version + 8 Module. <c>null</c>,
    /// wenn der Text (<see cref="TextProblem"/>) oder die Fläche ungültig ist.
    /// </summary>
    /// <param name="text">Der Inhalt des Codes.</param>
    /// <param name="symbology">Die Art des Codes.</param>
    /// <param name="widthMm">Breite der Fläche samt Ruhezone.</param>
    /// <param name="heightMm">Höhe der Fläche (beim QR-Code zählt die kleinere Seite).</param>
    public static double? ModuleWidthMm(string? text, PrintBarcodeSymbology symbology, double widthMm, double heightMm)
    {
        var modules = TotalModules(text, symbology);
        if (modules is null || !IsSize(widthMm))
        {
            return null;
        }

        if (symbology == PrintBarcodeSymbology.Code128)
        {
            return widthMm / modules.Value;
        }

        return IsSize(heightMm) ? Math.Min(widthMm, heightMm) / modules.Value : null;
    }

    /// <summary>
    /// Der Mangel der Modulbreite als deutsche Meldung: Ein Modul wäre schmaler als <see cref="MinModuleWidthMm"/>, der
    /// Code liesse sich gedruckt nicht lesen. <c>null</c> = breit genug, oder Text oder Fläche sind ungültig (das melden
    /// <see cref="TextProblem"/> und die Prüfung der Fläche).
    /// </summary>
    /// <param name="text">Der Inhalt des Codes.</param>
    /// <param name="symbology">Die Art des Codes.</param>
    /// <param name="widthMm">Breite der Fläche samt Ruhezone.</param>
    /// <param name="heightMm">Höhe der Fläche (beim QR-Code zählt die kleinere Seite).</param>
    public static string? ModuleProblem(string? text, PrintBarcodeSymbology symbology, double widthMm, double heightMm)
    {
        var module = ModuleWidthMm(text, symbology, widthMm, heightMm);
        if (module is null || module.Value + 1e-9 >= MinModuleWidthMm)
        {
            return null;
        }

        var modules = TotalModules(text, symbology)!.Value;
        var needed = Math.Ceiling(modules * MinModuleWidthMm * 10) / 10;
        return symbology == PrintBarcodeSymbology.Code128
            ? $"Der Strichcode «{Excerpt(text!)}» ist für {Millimeters(widthMm)} mm Breite zu lang: Ein Strich wäre {Module(module.Value)} mm schmal, Handscanner lesen erst ab {Module(MinModuleWidthMm)} mm. Nötig sind mindestens {Millimeters(needed)} mm Breite oder ein kürzerer Text."
            : $"Der QR-Code «{Excerpt(text!)}» hat für {Millimeters(Math.Min(widthMm, heightMm))} mm Seitenlänge zu viel Inhalt: Ein Modul wäre {Module(module.Value)} mm klein, Handscanner lesen erst ab {Module(MinModuleWidthMm)} mm. Nötig sind mindestens {Millimeters(needed)} mm Seitenlänge oder weniger Inhalt.";
    }

    /// <summary>Module des ganzen Codes samt Ruhezone (QR: je Seite); <c>null</c> bei ungültigem Text.</summary>
    private static int? TotalModules(string? text, PrintBarcodeSymbology symbology)
    {
        if (TextProblem(text, symbology) is not null)
        {
            return null;
        }

        if (symbology == PrintBarcodeSymbology.Code128)
        {
            return (Code128SymbolModules * (text!.Length + 2)) + Code128StopModules + (2 * Code128QuietModules);
        }

        var bytes = Encoding.UTF8.GetByteCount(text!);
        var version = Array.FindIndex(QrByteCapacityM, capacity => capacity >= bytes) + 1;
        return version == 0 ? null : 17 + (4 * version) + (2 * QrQuietModules);
    }

    private static bool IsSize(double value) => double.IsFinite(value) && value > 0;

    private static string? Code128Problem(string text)
    {
        if (text.Length > Code128MaxLength)
        {
            return $"Der Strichcode «{Excerpt(text)}» ist zu lang: {Number(text.Length)} Zeichen; Code 128 erlaubt höchstens {Number(Code128MaxLength)}.";
        }

        foreach (var character in text)
        {
            if (character is < ' ' or > '~')
            {
                return $"Der Strichcode «{Excerpt(text)}» enthält das Zeichen {Shown(character)}; Code 128 erlaubt nur Buchstaben ohne Umlaute, Ziffern, Leerzeichen und die Satzzeichen des ASCII-Zeichensatzes.";
            }
        }

        return null;
    }

    private static string? QrCodeProblem(string text)
    {
        if (text.Length > QrCodeMaxLength)
        {
            return $"Der Inhalt eines QR-Codes ist zu lang: {Number(text.Length)} Zeichen; erlaubt sind höchstens {Number(QrCodeMaxLength)}.";
        }

        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (char.IsHighSurrogate(character) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
            {
                index++;
                continue;
            }

            if (char.IsSurrogate(character))
            {
                return "Der Inhalt eines QR-Codes enthält ein unvollständiges Zeichen.";
            }

            if (char.IsControl(character) && character is not ('\t' or '\n' or '\r'))
            {
                return $"Der Inhalt eines QR-Codes enthält ein Steuerzeichen ({Code(character)}).";
            }
        }

        return null;
    }

    private static string Excerpt(string text)
    {
        var clean = new string(text.Select(character => char.IsControl(character) || char.IsSurrogate(character) ? ' ' : character).ToArray());
        return clean.Length <= ExcerptLength ? clean : clean[..ExcerptLength] + "…";
    }

    private static string Shown(char character) =>
        char.IsControl(character) || char.IsSurrogate(character) || char.IsWhiteSpace(character)
            ? Code(character)
            : $"«{character}» ({Code(character)})";

    private static string Code(char character) => "U+" + ((int)character).ToString("X4", CultureInfo.InvariantCulture);

    private static string Number(int value) => value.ToString("#,0", CultureInfo.InvariantCulture).Replace(',', '\'');

    private static string Millimeters(double value) => value.ToString("#,0.##", CultureInfo.InvariantCulture).Replace(',', '\'');

    private static string Module(double value) => value.ToString("0.00", CultureInfo.InvariantCulture);
}
