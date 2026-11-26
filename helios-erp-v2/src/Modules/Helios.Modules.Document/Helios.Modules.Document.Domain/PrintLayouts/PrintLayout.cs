using System.Globalization;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Document.Domain.PrintLayouts;

/// <summary>Die Angaben eines Drucklayouts, wie die Maske sie erfasst (ohne das Logo).</summary>
/// <param name="DepartmentId">Bereich (Modul Systemverwaltung); leer für alle Bereiche.</param>
/// <param name="Name">Bezeichnung; unter ihr steht das Layout zur Auswahl.</param>
/// <param name="IsDefault">Vorgabe des Bereichs bzw. (ohne Bereich) der Firma.</param>
/// <param name="LogoPosition">Lage des Logos.</param>
/// <param name="LogoWidthMm">Breite des Logos; die Höhe folgt aus dem Seitenverhältnis.</param>
/// <param name="SenderLine">Kleine Absenderzeile über der Adresse (reiner Text, eine Zeile).</param>
/// <param name="HeaderText">Kopftext neben oder unter dem Logo (formatierter Text).</param>
/// <param name="FooterText">Fusstext jeder Seite (formatierter Text).</param>
/// <param name="MarginTopMm">Oberer Rand.</param>
/// <param name="MarginRightMm">Rechter Rand.</param>
/// <param name="MarginBottomMm">Unterer Rand; der Fusstext steht darin.</param>
/// <param name="MarginLeftMm">Linker Rand.</param>
/// <param name="AddressWindow">Seite des Adressfensters.</param>
/// <param name="FontName">Schriftfamilie; eine unbekannte Schrift ersetzt der Druck durch die Vorgabe.</param>
/// <param name="FontSizePt">Grösse der Grundschrift in Punkt.</param>
/// <param name="ShowPageNumbers">Seitenzahl «Seite 1 von 3» in der Fusszeile.</param>
public sealed record PrintLayoutSettings(
    Guid? DepartmentId,
    string? Name,
    bool IsDefault,
    PrintLayoutLogoPosition LogoPosition,
    decimal LogoWidthMm,
    string? SenderLine,
    string? HeaderText,
    string? FooterText,
    decimal MarginTopMm,
    decimal MarginRightMm,
    decimal MarginBottomMm,
    decimal MarginLeftMm,
    PrintLayoutAddressWindow AddressWindow,
    string? FontName,
    decimal FontSizePt,
    bool ShowPageNumbers)
{
    /// <summary>Die eingebaute Vorgabe (A4 hoch, Ränder 20/20/20/25 mm, Arial 10 Punkt, Seitenzahlen) unter einer Bezeichnung.</summary>
    public static PrintLayoutSettings Standard(string? name, Guid? departmentId = null, bool isDefault = false) =>
        new(
            departmentId,
            name,
            isDefault,
            PrintLayoutLogoPosition.Left,
            PrintLayout.DefaultLogoWidthMm,
            string.Empty,
            string.Empty,
            string.Empty,
            PrintLayout.DefaultMarginTopMm,
            PrintLayout.DefaultMarginRightMm,
            PrintLayout.DefaultMarginBottomMm,
            PrintLayout.DefaultMarginLeftMm,
            PrintLayoutAddressWindow.Left,
            PrintLayout.DefaultFontName,
            PrintLayout.DefaultFontSizePt,
            ShowPageNumbers: true);
}

/// <summary>
/// Drucklayout (Briefkopf): Logo, Absenderzeile, Kopf- und Fusstext, Seitenränder, Lage des
/// Adressfensters, Schrift und Seitenzahlen – alles, was ein gedrucktes Dokument (Offerte, Auftrag,
/// Rechnung) unabhängig von seinem Inhalt trägt. Festlegung: <c>docs/druck/druckgrundlage.md</c>,
/// Abschnitt 4.
/// </summary>
/// <remarks>
/// <para>
/// Ersetzt im Altsystem die Word-Vorlagen mit ihrem Briefkopf, den Kopf- und Fusstext des Bereichs
/// (<c>tblCompanyDepartment</c>, Texte 1 und 3) und das Firmenlogo (<c>tblCompany.picLogo</c>), die
/// der Druck über <c>usp_COMM_LL_GetTemplate</c> las. Der Auftraggeber will die Vorlagen in der
/// Anwendung selbst anpassen (C-029).
/// </para>
/// <para>
/// Welches Layout gilt: das der Druckvorlage, sonst die Vorgabe des Bereichs, sonst die Vorgabe der
/// Firma (Layout ohne Bereich), sonst die eingebaute Vorgabe. Je Bereich und für die Firma gibt es
/// höchstens eine Vorgabe; das prüft der Anwendungsfall, ein eindeutiger Index sichert es ab.
/// </para>
/// <para>
/// Kopf- und Fusstext sind formatierter Text (<c>docs/druck/formatierte-texte.md</c>). Die PDF-Bibliothek
/// teilt Briefkopf und Fusszeile nie auf zwei Seiten; darum sind beide nach Zeilen und Zeichen so
/// begrenzt, dass sie auch bei grösster Schrift und schmalster Spalte sicher auf eine Seite passen.
/// </para>
/// </remarks>
public sealed class PrintLayout : AuditableEntity<PrintLayoutId>
{
    public const int NameMaxLength = 200;
    public const int SenderLineMaxLength = 120;
    public const int FontNameMaxLength = 64;

    /// <summary>Höchstlänge des gespeicherten Kopftexts (formatierter Text samt Elementen).</summary>
    public const int HeaderTextMaxLength = 4000;

    /// <summary>Höchste Anzahl sichtbarer Zeichen des Kopftexts (ohne Zeilenumbrüche).</summary>
    public const int HeaderTextMaxCharacters = 500;

    /// <summary>Höchste Anzahl Zeilen des Kopftexts (Absätze, Zeilenumbrüche, Einträge einer Liste).</summary>
    public const int HeaderTextMaxLines = 10;

    public const int FooterTextMaxLength = 3000;
    public const int FooterTextMaxCharacters = 400;
    public const int FooterTextMaxLines = 6;

    public const decimal MinMarginMm = 5;
    public const decimal MaxMarginMm = 60;
    public const decimal MinLogoWidthMm = 10;
    public const decimal MaxLogoWidthMm = 150;
    public const decimal MinFontSizePt = 7;
    public const decimal MaxFontSizePt = 16;

    public const string DefaultFontName = "Arial";
    public const decimal DefaultFontSizePt = 10;
    public const decimal DefaultLogoWidthMm = 45;
    public const decimal DefaultMarginTopMm = 20;
    public const decimal DefaultMarginRightMm = 20;
    public const decimal DefaultMarginBottomMm = 20;
    public const decimal DefaultMarginLeftMm = 25;

    /// <summary>Breite und Höhe der Seite: A4 hoch. Andere Formate kennt diese Fassung nicht.</summary>
    public const decimal PageWidthMm = 210;

    public const decimal PageHeightMm = 297;

    public const string NameRequiredRule = "document.print_layout.name_required";
    public const string NameTooLongRule = "document.print_layout.name_too_long";
    public const string ReferenceInvalidRule = "document.print_layout.reference_invalid";
    public const string LogoPositionInvalidRule = "document.print_layout.logo_position_invalid";
    public const string AddressWindowInvalidRule = "document.print_layout.address_window_invalid";
    public const string LogoWidthInvalidRule = "document.print_layout.logo_width_invalid";
    public const string MarginInvalidRule = "document.print_layout.margin_invalid";
    public const string FontNameRequiredRule = "document.print_layout.font_name_required";
    public const string FontNameInvalidRule = "document.print_layout.font_name_invalid";
    public const string FontSizeInvalidRule = "document.print_layout.font_size_invalid";
    public const string SenderLineTooLongRule = "document.print_layout.sender_line_too_long";
    public const string HeaderTextTooLongRule = "document.print_layout.header_text_too_long";
    public const string FooterTextTooLongRule = "document.print_layout.footer_text_too_long";

    /// <summary>Für den Bereich bzw. die Firma ist schon ein anderes Layout die Vorgabe; geprüft vom Anwendungsfall.</summary>
    public const string DefaultTakenRule = "document.print_layout.default_taken";

    /// <summary>Druckvorlagen verweisen auf das Layout; geprüft vom Anwendungsfall beim Löschen.</summary>
    public const string InUseRule = "document.print_layout.in_use";

    private PrintLayout(PrintLayoutId id)
        : base(id)
    {
    }

    private PrintLayout()
    {
    }

    /// <summary>Bereich (Id aus dem Modul Systemverwaltung); leer, wenn das Layout für alle Bereiche gilt.</summary>
    public Guid? DepartmentId { get; private set; }

    /// <summary>Bezeichnung, einzeilig.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Bezeichnung in Grossbuchstaben; über sie ist die Bezeichnung je Bereich eindeutig.</summary>
    public string NameKey { get; private set; } = string.Empty;

    /// <summary>Vorgabe des Bereichs, ohne Bereich die Vorgabe der Firma.</summary>
    public bool IsDefault { get; private set; }

    /// <summary>Die Bytes des Logos (PNG oder JPEG, geprüft); <c>null</c> ohne Logo.</summary>
    public byte[]? Logo { get; private set; }

    /// <summary><c>image/png</c> oder <c>image/jpeg</c>, erkannt an den ersten Bytes; leer ohne Logo.</summary>
    public string LogoContentType { get; private set; } = string.Empty;

    /// <summary>Breite des Logos in Bildpunkten; 0 ohne Logo.</summary>
    public int LogoPixelWidth { get; private set; }

    /// <summary>Höhe des Logos in Bildpunkten; 0 ohne Logo.</summary>
    public int LogoPixelHeight { get; private set; }

    /// <summary>Wahr, wenn ein Logo hinterlegt ist.</summary>
    public bool HasLogo => Logo is { Length: > 0 };

    public PrintLayoutLogoPosition LogoPosition { get; private set; }

    /// <summary>Breite des Logos auf dem Papier.</summary>
    public decimal LogoWidthMm { get; private set; }

    /// <summary>Absenderzeile über der Adresse; reiner Text, eine Zeile, leer ohne.</summary>
    public string SenderLine { get; private set; } = string.Empty;

    /// <summary>Kopftext: formatierter Text in der geprüften Form; leer ist die leere Zeichenkette.</summary>
    public string HeaderText { get; private set; } = string.Empty;

    /// <summary>Fusstext jeder Seite: formatierter Text in der geprüften Form.</summary>
    public string FooterText { get; private set; } = string.Empty;

    public decimal MarginTopMm { get; private set; }

    public decimal MarginRightMm { get; private set; }

    public decimal MarginBottomMm { get; private set; }

    public decimal MarginLeftMm { get; private set; }

    public PrintLayoutAddressWindow AddressWindow { get; private set; }

    public string FontName { get; private set; } = DefaultFontName;

    public decimal FontSizePt { get; private set; }

    public bool ShowPageNumbers { get; private set; }

    /// <summary>Legt ein Layout ohne Logo an.</summary>
    public static PrintLayout Create(PrintLayoutId id, PrintLayoutSettings settings)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Drucklayouts darf nicht leer sein.", nameof(id));
        }

        var layout = new PrintLayout(id);
        layout.Change(settings);
        return layout;
    }

    /// <summary>Die Angaben des Layouts, wie <see cref="Change"/> sie entgegennimmt.</summary>
    public PrintLayoutSettings GetSettings() =>
        new(
            DepartmentId,
            Name,
            IsDefault,
            LogoPosition,
            LogoWidthMm,
            SenderLine,
            HeaderText,
            FooterText,
            MarginTopMm,
            MarginRightMm,
            MarginBottomMm,
            MarginLeftMm,
            AddressWindow,
            FontName,
            FontSizePt,
            ShowPageNumbers);

    /// <summary>Ändert alle Angaben ausser dem Logo.</summary>
    public void Change(PrintLayoutSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt das Layout unberührt.
        var name = NormalizeName(settings.Name);
        if (name.Length == 0)
        {
            throw new BusinessRuleViolationException(NameRequiredRule, "Die Bezeichnung ist erforderlich.");
        }

        if (name.Length > NameMaxLength)
        {
            throw new BusinessRuleViolationException(NameTooLongRule, $"Die Bezeichnung darf höchstens {NameMaxLength} Zeichen lang sein.");
        }

        if (settings.DepartmentId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(ReferenceInvalidRule, "Der Bereich ist ungültig. Ohne Auswahl bleibt das Feld leer.");
        }

        if (!Enum.IsDefined(settings.LogoPosition))
        {
            throw new BusinessRuleViolationException(LogoPositionInvalidRule, "Die Lage des Logos ist ungültig (erlaubt: links, Mitte, rechts).");
        }

        if (!Enum.IsDefined(settings.AddressWindow))
        {
            throw new BusinessRuleViolationException(AddressWindowInvalidRule, "Die Lage des Adressfensters ist ungültig (erlaubt: links, rechts).");
        }

        CheckMeasure(settings.LogoWidthMm, MinLogoWidthMm, MaxLogoWidthMm, 1, LogoWidthInvalidRule, "Die Breite des Logos", "mm");
        CheckMeasure(settings.MarginTopMm, MinMarginMm, MaxMarginMm, 1, MarginInvalidRule, "Der obere Rand", "mm");
        CheckMeasure(settings.MarginRightMm, MinMarginMm, MaxMarginMm, 1, MarginInvalidRule, "Der rechte Rand", "mm");
        CheckMeasure(settings.MarginBottomMm, MinMarginMm, MaxMarginMm, 1, MarginInvalidRule, "Der untere Rand", "mm");
        CheckMeasure(settings.MarginLeftMm, MinMarginMm, MaxMarginMm, 1, MarginInvalidRule, "Der linke Rand", "mm");
        CheckFontSize(settings.FontSizePt);

        var fontName = CheckFontName(settings.FontName);

        var senderLine = NormalizeSingleLine(settings.SenderLine);
        if (senderLine.Length > SenderLineMaxLength)
        {
            throw new BusinessRuleViolationException(
                SenderLineTooLongRule,
                $"Die Absenderzeile darf höchstens {SenderLineMaxLength} Zeichen lang sein.");
        }

        var headerText = CheckText(
            settings.HeaderText,
            HeaderTextMaxLength,
            HeaderTextMaxCharacters,
            HeaderTextMaxLines,
            HeaderTextTooLongRule,
            "Der Kopftext",
            "auf der ersten Seite");
        var footerText = CheckText(
            settings.FooterText,
            FooterTextMaxLength,
            FooterTextMaxCharacters,
            FooterTextMaxLines,
            FooterTextTooLongRule,
            "Der Fusstext",
            "in der Fusszeile");

        DepartmentId = settings.DepartmentId;
        Name = name;
        NameKey = name.ToUpperInvariant();
        IsDefault = settings.IsDefault;
        LogoPosition = settings.LogoPosition;
        LogoWidthMm = settings.LogoWidthMm;
        SenderLine = senderLine;
        HeaderText = headerText;
        FooterText = footerText;
        MarginTopMm = settings.MarginTopMm;
        MarginRightMm = settings.MarginRightMm;
        MarginBottomMm = settings.MarginBottomMm;
        MarginLeftMm = settings.MarginLeftMm;
        AddressWindow = settings.AddressWindow;
        FontName = fontName;
        FontSizePt = settings.FontSizePt;
        ShowPageNumbers = settings.ShowPageNumbers;
    }

    /// <summary>Ersetzt das Logo. Die Datei wird geprüft (<see cref="PrintLayoutLogoImage.Inspect"/>) und kopiert.</summary>
    /// <returns>Art und Grösse des Logos.</returns>
    public PrintLayoutLogoInfo ReplaceLogo(byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);

        var info = PrintLayoutLogoImage.Inspect(content);
        Logo = content.ToArray();
        LogoContentType = info.ContentType;
        LogoPixelWidth = info.PixelWidth;
        LogoPixelHeight = info.PixelHeight;
        return info;
    }

    /// <summary>Entfernt das Logo. Ohne Logo ändert sich nichts.</summary>
    public void RemoveLogo()
    {
        Logo = null;
        LogoContentType = string.Empty;
        LogoPixelWidth = 0;
        LogoPixelHeight = 0;
    }

    /// <summary>
    /// Bringt einen formatierten Text in die gespeicherte Form: geprüft (<see cref="RichText.Sanitize"/>),
    /// ohne sichtbares Zeichen die leere Zeichenkette. Die Grenzen prüft erst das Setzen.
    /// </summary>
    public static string NormalizeText(string? text)
    {
        var checkedText = RichText.Sanitize(text);
        return RichText.IsEmpty(checkedText) ? string.Empty : checkedText;
    }

    /// <summary>
    /// Sichtbare Zeichen (ohne Zeilenumbrüche) und Zeilen eines formatierten Textes, gemessen am
    /// reinen Text (<see cref="RichText.ToPlainText"/>): Absatz, Zeilenumbruch und Eintrag einer
    /// Liste beginnen je eine Zeile. Der leere Text hat keine Zeile.
    /// </summary>
    public static (int Characters, int Lines) MeasureText(string? richText)
    {
        var plain = RichText.ToPlainText(NormalizeText(richText));
        if (plain.Length == 0)
        {
            return (0, 0);
        }

        var breaks = plain.Count(character => character == '\n');
        return (plain.Length - breaks, breaks + 1);
    }

    /// <summary>
    /// Bezeichnung in der gespeicherten Form: ohne Leerraum am Rand, Zeilenumbrüche und mehrfacher
    /// Leerraum werden zu einem Leerzeichen.
    /// </summary>
    public static string NormalizeName(string? name) => NormalizeSingleLine(name);

    /// <summary>Vergleichsschlüssel einer Bezeichnung: normalisiert und in Grossbuchstaben.</summary>
    public static string NormalizeNameKey(string? name) => NormalizeName(name).ToUpperInvariant();

    /// <summary>
    /// Schriftname in der gespeicherten Form: normalisiert wie eine Bezeichnung. Zulässig sind
    /// Buchstaben, Ziffern, Leerzeichen und Bindestrich (z. B. «Times New Roman», «DejaVu Sans»).
    /// </summary>
    public static bool IsValidFontName(string? fontName)
    {
        var name = NormalizeSingleLine(fontName);
        return name.Length is > 0 and <= FontNameMaxLength
            && name.All(character => char.IsLetterOrDigit(character) || character is ' ' or '-');
    }

    /// <summary>Wahr, wenn der Wert zwischen den Grenzen liegt und höchstens so viele Nachkommastellen hat.</summary>
    public static bool IsInRange(decimal value, decimal minimum, decimal maximum, int decimals) =>
        value >= minimum && value <= maximum && decimal.Round(value, decimals) == value;

    /// <summary>Wahr für eine zulässige Schriftgrösse: 7 bis 16 Punkt in halben Punkten.</summary>
    public static bool IsValidFontSize(decimal value) =>
        IsInRange(value, MinFontSizePt, MaxFontSizePt, 1) && decimal.Round(value * 2, 0) == value * 2;

    private static string NormalizeSingleLine(string? text) =>
        string.Join(' ', (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string CheckFontName(string? fontName)
    {
        var name = NormalizeSingleLine(fontName);
        if (name.Length == 0)
        {
            throw new BusinessRuleViolationException(FontNameRequiredRule, "Die Schrift ist erforderlich.");
        }

        if (!IsValidFontName(name))
        {
            throw new BusinessRuleViolationException(
                FontNameInvalidRule,
                $"Der Name der Schrift darf höchstens {FontNameMaxLength} Zeichen lang sein und nur Buchstaben, Ziffern, Leerzeichen und Bindestriche enthalten.");
        }

        return name;
    }

    private static void CheckFontSize(decimal value)
    {
        if (!IsValidFontSize(value))
        {
            throw new BusinessRuleViolationException(
                FontSizeInvalidRule,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Die Schriftgrösse ist ungültig; erlaubt sind {MinFontSizePt} bis {MaxFontSizePt} Punkt in halben Punkten."));
        }
    }

    private static void CheckMeasure(decimal value, decimal minimum, decimal maximum, int decimals, string rule, string what, string unit)
    {
        if (!IsInRange(value, minimum, maximum, decimals))
        {
            throw new BusinessRuleViolationException(
                rule,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{what} ist ungültig; erlaubt sind {minimum} bis {maximum} {unit} mit höchstens einer Nachkommastelle."));
        }
    }

    private static string CheckText(
        string? text,
        int maxLength,
        int maxCharacters,
        int maxLines,
        string rule,
        string what,
        string where)
    {
        var cleaned = NormalizeText(text);
        var (characters, lines) = MeasureText(cleaned);
        if (cleaned.Length > maxLength || characters > maxCharacters || lines > maxLines)
        {
            throw new BusinessRuleViolationException(
                rule,
                $"{what} ist zu lang: Damit er sicher {where} Platz hat, sind höchstens {maxLines} Zeilen und {maxCharacters} Zeichen möglich (mit der Formatierung höchstens {maxLength} Zeichen).");
        }

        return cleaned;
    }
}
