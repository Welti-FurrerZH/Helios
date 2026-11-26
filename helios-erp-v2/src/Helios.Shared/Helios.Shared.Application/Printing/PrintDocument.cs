namespace Helios.Shared.Application.Printing;

/// <summary>
/// Das neutrale Druckdokument: reine Daten, keine Abhängigkeit zur PDF-Bibliothek. Eine Maske
/// stellt es aus ihren Daten und der Druckvorlage zusammen; <see cref="IPdfRenderer"/> macht
/// daraus ein PDF. Festlegung: <c>docs/druck/druckgrundlage.md</c>.
/// </summary>
/// <remarks>
/// Längen stehen in Millimetern, Schriftgrössen in Punkt. Formatiert sind nur
/// <see cref="PrintRichText"/>, <see cref="PrintLetterhead.HeaderRichText"/> und
/// <see cref="PrintLetterhead.FooterRichText"/> (Format nach <c>docs/druck/formatierte-texte.md</c>);
/// alle übrigen Texte sind reiner Text und werden nie als Formatierung gedeutet.
/// </remarks>
public sealed record PrintDocument
{
    /// <summary>Titel des PDF (Metadaten).</summary>
    public required string Title { get; init; }

    /// <summary>Sprache des Dokuments: <c>de</c>, <c>fr</c>, <c>it</c> oder <c>en</c>.</summary>
    public string Language { get; init; } = "de";

    /// <summary>Seitenformat, Ränder und Grundschrift.</summary>
    public PrintPageSetup Page { get; init; } = PrintPageSetup.A4Portrait;

    /// <summary>Briefkopf; <c>null</c> = ohne Logo, Kopftext, Fusstext und Seitenzahl.</summary>
    public PrintLetterhead? Letterhead { get; init; }

    /// <summary>Empfänger im Fensterbereich der ersten Seite; <c>null</c> = kein Adressblock.</summary>
    public PrintAddressBlock? Address { get; init; }

    /// <summary>Infozeilen neben der Adresse (Datum, Nummer …).</summary>
    public IReadOnlyList<PrintInfoLine> Info { get; init; } = [];

    /// <summary>Die Bausteine des Inhalts in der Reihenfolge der Ausgabe.</summary>
    public IReadOnlyList<PrintBlock> Blocks { get; init; } = [];
}

/// <summary>Seitenformat, Ränder und Grundschrift.</summary>
/// <param name="WidthMm">Breite der Seite.</param>
/// <param name="HeightMm">Höhe der Seite.</param>
/// <param name="MarginTopMm">Oberer Rand.</param>
/// <param name="MarginRightMm">Rechter Rand.</param>
/// <param name="MarginBottomMm">Unterer Rand; der Fusstext steht innerhalb dieses Rands.</param>
/// <param name="MarginLeftMm">Linker Rand.</param>
/// <param name="FontName">Name der Schriftfamilie. Eine unbekannte Schrift fällt auf die Vorgabe zurück.</param>
/// <param name="FontSizePt">Grösse der Grundschrift in Punkt.</param>
public sealed record PrintPageSetup(
    double WidthMm,
    double HeightMm,
    double MarginTopMm,
    double MarginRightMm,
    double MarginBottomMm,
    double MarginLeftMm,
    string FontName,
    double FontSizePt)
{
    /// <summary>A4 hoch: 210 × 297 mm, Ränder oben/rechts/unten 20 mm, links 25 mm, Arial 10 Punkt.</summary>
    public static PrintPageSetup A4Portrait { get; } = new(210, 297, 20, 20, 20, 25, "Arial", 10);

    /// <summary>
    /// Seite, auf der das Adressfenster des Couverts liegt. Vorgabe links (Oberkante 45 mm,
    /// links 25 mm); rechts ist beim Schweizer Brief üblich (Oberkante 45 mm, 118 mm vom linken
    /// Rand bei A4). Die Infozeilen stehen jeweils auf der anderen Seite.
    /// </summary>
    public PrintAddressWindowSide AddressWindowSide { get; init; } = PrintAddressWindowSide.Left;
}

/// <summary>Seite des Adressfensters im Fenstercouvert C5/C6.</summary>
public enum PrintAddressWindowSide
{
    /// <summary>Fenster links.</summary>
    Left,

    /// <summary>Fenster rechts.</summary>
    Right,
}

/// <summary>Lage des Logos im Briefkopf.</summary>
public enum PrintLogoPosition
{
    /// <summary>Links; der Kopftext steht rechts daneben.</summary>
    Left,

    /// <summary>In der Mitte; der Kopftext steht darunter.</summary>
    Center,

    /// <summary>Rechts; der Kopftext steht links daneben.</summary>
    Right,
}

/// <summary>
/// Briefkopf: gilt für jede Seite (Logo und Kopftext auf der ersten Seite gross, Fusstext und
/// Seitenzahl auf jeder Seite).
/// </summary>
public sealed record PrintLetterhead
{
    /// <summary>Logo; <c>null</c> = ohne.</summary>
    public PrintImage? Logo { get; init; }

    /// <summary>Lage des Logos.</summary>
    public PrintLogoPosition LogoPosition { get; init; } = PrintLogoPosition.Left;

    /// <summary>Breite des Logos; die Höhe folgt aus dem Seitenverhältnis des Bilds.</summary>
    public double LogoWidthMm { get; init; } = 45;

    /// <summary>Kleine Absenderzeile über der Adresse (reiner Text).</summary>
    public string SenderLine { get; init; } = "";

    /// <summary>Formatierter Text neben oder unter dem Logo.</summary>
    public string HeaderRichText { get; init; } = "";

    /// <summary>Formatierter Text in der Fusszeile jeder Seite.</summary>
    public string FooterRichText { get; init; } = "";

    /// <summary>Seitenzahl «Seite 1 von 3» in der Sprache des Dokuments.</summary>
    public bool ShowPageNumbers { get; init; } = true;
}

/// <summary>Ein Bild.</summary>
/// <param name="Content">Die Bytes des Bilds: PNG oder JPEG, höchstens 2 MB.</param>
/// <param name="ContentType"><c>image/png</c> oder <c>image/jpeg</c>. Massgebend sind die ersten Bytes des Inhalts.</param>
public sealed record PrintImage(byte[] Content, string ContentType);

/// <summary>Empfänger, im Fensterbereich C5/C6 der ersten Seite.</summary>
/// <param name="Lines">Die Zeilen der Adresse (reiner Text).</param>
public sealed record PrintAddressBlock(IReadOnlyList<string> Lines);

/// <summary>Eine Zeile aus Bezeichnung und Wert (reiner Text), z. B. «Datum» und «25.11.2026».</summary>
/// <param name="Label">Bezeichnung.</param>
/// <param name="Value">Wert.</param>
public sealed record PrintInfoLine(string Label, string Value);
