using MigraDoc.DocumentObjectModel;

namespace Helios.Shared.Printing;

/// <summary>
/// Das Erscheinungsbild des Drucks an einer Stelle: Farben, Linien, Abstände und die Absatzformate.
/// Alle Grössen leiten sich von der Grundschrift des Dokuments ab.
/// </summary>
internal static class PrintStyles
{
    // ---- Absatzformate ----
    public const string Body = "HeliosBody";
    public const string Heading1 = "HeliosHeading1";
    public const string Heading2 = "HeliosHeading2";
    public const string Heading3 = "HeliosHeading3";
    public const string Table = "HeliosTable";
    public const string Info = "HeliosInfo";
    public const string Sender = "HeliosSender";
    public const string HeaderText = "HeliosHeaderText";
    public const string FooterText = "HeliosFooterText";

    // ---- Verhältnis zur Grundschrift ----
    public const double Heading1Scale = 1.3;
    public const double Heading2Scale = 1.15;
    public const double TableScale = 0.9;
    public const double InfoScale = 0.9;
    public const double SenderScale = 0.7;
    public const double HeaderTextScale = 0.8;
    public const double FooterTextScale = 0.75;

    /// <summary>Zeilenabstand des Fliesstexts als Vielfaches des Abstands der Schrift.</summary>
    public const double BodyLineSpacing = 1.15;

    // ---- Linien (Punkt) ----
    public const double HairlineWidth = 0.25;
    public const double RuleWidth = 0.5;
    public const double HeaderRuleWidth = 0.75;

    /// <summary>Abstand der zwei Linien unter einem Total.</summary>
    public const double DoubleRuleGapPt = 1.5;

    // ---- Abstände (Millimeter) ----
    public const double CellPaddingVerticalMm = 1.15;
    public const double CellPaddingHorizontalMm = 1.5;
    public const double BlockGapMm = 3;
    public const double TableGapMm = 4.5;
    public const double SignatureGapMm = 6;
    public const double SignatureSpaceMm = 14;
    public const double SignatureImageMaxHeightMm = 18;
    public const double SignatureImageMaxWidthMm = 60;

    // ---- Farben ----
    public static readonly Color Text = new(0x1A, 0x1A, 0x1A);
    public static readonly Color Muted = new(0x5F, 0x63, 0x68);
    public static readonly Color Rule = new(0x3C, 0x40, 0x43);
    public static readonly Color SoftRule = new(0x9A, 0xA0, 0xA6);
    public static readonly Color Hairline = new(0xD2, 0xD5, 0xD9);

    /// <summary>Legt die Absatzformate eines Dokuments an.</summary>
    /// <param name="document">Das Dokument der PDF-Bibliothek.</param>
    /// <param name="fontName">Die aufgelöste Schriftfamilie.</param>
    /// <param name="fontSizePt">Grösse der Grundschrift.</param>
    public static void Define(Document document, string fontName, double fontSizePt)
    {
        var normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Name = fontName;
        normal.Font.Size = Unit.FromPoint(fontSizePt);
        normal.Font.Color = Text;
        normal.ParagraphFormat.SpaceBefore = Unit.Zero;
        normal.ParagraphFormat.SpaceAfter = Unit.Zero;
        normal.ParagraphFormat.WidowControl = true;

        var body = document.Styles.AddStyle(Body, StyleNames.Normal);
        body.ParagraphFormat.LineSpacingRule = LineSpacingRule.Multiple;
        body.ParagraphFormat.LineSpacing = Unit.FromPoint(BodyLineSpacing);

        AddHeading(document, Heading1, fontSizePt * Heading1Scale);
        AddHeading(document, Heading2, fontSizePt * Heading2Scale);
        AddHeading(document, Heading3, fontSizePt);

        var table = document.Styles.AddStyle(Table, StyleNames.Normal);
        table.Font.Size = Unit.FromPoint(fontSizePt * TableScale);

        var info = document.Styles.AddStyle(Info, StyleNames.Normal);
        info.Font.Size = Unit.FromPoint(fontSizePt * InfoScale);

        var sender = document.Styles.AddStyle(Sender, StyleNames.Normal);
        sender.Font.Size = Unit.FromPoint(Math.Max(5, fontSizePt * SenderScale));
        sender.Font.Color = Muted;

        var headerText = document.Styles.AddStyle(HeaderText, StyleNames.Normal);
        headerText.Font.Size = Unit.FromPoint(Math.Max(5, fontSizePt * HeaderTextScale));
        headerText.Font.Color = Muted;
        headerText.ParagraphFormat.LineSpacingRule = LineSpacingRule.Multiple;
        headerText.ParagraphFormat.LineSpacing = Unit.FromPoint(1.1);

        var footerText = document.Styles.AddStyle(FooterText, StyleNames.Normal);
        footerText.Font.Size = Unit.FromPoint(Math.Max(5, fontSizePt * FooterTextScale));
        footerText.Font.Color = Muted;
        footerText.ParagraphFormat.LineSpacingRule = LineSpacingRule.Multiple;
        footerText.ParagraphFormat.LineSpacing = Unit.FromPoint(1.1);
    }

    /// <summary>Format einer Überschrift der Stufe 1 bis 3; andere Stufen fallen auf die nächste gültige.</summary>
    public static string HeadingStyle(int level) => level switch
    {
        <= 1 => Heading1,
        2 => Heading2,
        _ => Heading3,
    };

    /// <summary>Schriftgrösse eines Absatzformats bei gegebener Grundschrift.</summary>
    public static double FontSizeOf(string style, double fontSizePt) => style switch
    {
        Heading1 => fontSizePt * Heading1Scale,
        Heading2 => fontSizePt * Heading2Scale,
        Table => fontSizePt * TableScale,
        Info => fontSizePt * InfoScale,
        Sender => Math.Max(5, fontSizePt * SenderScale),
        HeaderText => Math.Max(5, fontSizePt * HeaderTextScale),
        FooterText => Math.Max(5, fontSizePt * FooterTextScale),
        _ => fontSizePt,
    };

    private static void AddHeading(Document document, string name, double sizePt)
    {
        var style = document.Styles.AddStyle(name, StyleNames.Normal);
        style.Font.Size = Unit.FromPoint(sizePt);
        style.Font.Bold = true;
        style.ParagraphFormat.KeepWithNext = true;
        style.ParagraphFormat.KeepTogether = true;
    }
}
