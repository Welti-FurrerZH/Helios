using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Printing;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Warehouse.Application.Wms.Printing;

/// <summary>
/// Etiketten und Infoblatt als Druckdokumente (WR-M60, WR-M62, WR-M63), rein und getestet: ein Etikett je Seite im
/// Format aus <see cref="WmsDeskSettings"/>, ohne Briefkopf; das Infoblatt A4 mit dem Drucklayout. Einträge, deren Code
/// sich nicht drucken lässt, prüft der Aufrufer vorher (<see cref="PrintBarcodeRules"/>) und meldet sie als Hinweis.
/// </summary>
public static class WmsLabelFactory
{
    /// <summary>Kante des QR-Codes auf dem Seriennummer-Etikett.</summary>
    public const double SerialQrMm = 20;

    /// <summary>Breite und Höhe des Code 128 der Lagerplatz-Etikette (<c>RPT/LagerortEtikettenWMS.lbl:109-110</c>).</summary>
    public const double BinBarcodeWidthMm = 169;

    /// <summary>Höhe des Code 128 der Lagerplatz-Etikette.</summary>
    public const double BinBarcodeHeightMm = 31;

    /// <summary>Kante des QR-Codes auf dem Infoblatt.</summary>
    public const double InfoSheetQrMm = 30;

    /// <summary>Höchste Kante des Vorschaubilds auf dem Infoblatt.</summary>
    public const double InfoSheetPictureMm = 100;

    /// <summary>Bezeichnung auf dem Seriennummer-Etikett: eine Zeile, gekürzt (WR-M60).</summary>
    public const int SerialNameLength = 40;

    /// <summary>Höchstens so viele Bausteine je Seriennummer-Etikett (Seitenwechsel, QR-Code, Abstand, Nummer, Abstand, Angaben).</summary>
    public const int SerialBlocksPerLabel = 6;

    /// <summary>Höchstens so viele Bausteine je Lagerplatz-Etikette (Seitenwechsel, Platzcode, Abstand, Code 128).</summary>
    public const int BinBlocksPerLabel = 4;

    /// <summary>Höchstens so viele Bausteine je Infoblatt (Seitenwechsel, QR-Code, Nummer, Angaben, Abstand, Bild).</summary>
    public const int InfoSheetBlocksPerSheet = 6;

    /// <summary>Pfeil nach oben (Ebene ungleich «00»).</summary>
    public const string ArrowUp = "\x2191";

    /// <summary>Pfeil nach unten (Ebene «00»).</summary>
    public const string ArrowDown = "\x2193";

    /// <summary>Seriennummer-Etiketten (WR-M60): QR-Code der Seriennummer, darunter die Nummer gross, Artikelnr., Bezeichnung, Kürzel.</summary>
    public static PrintDocument SerialLabels(IReadOnlyList<WmsSerialLabel> labels, WmsLabelSize size)
    {
        ArgumentNullException.ThrowIfNull(labels);
        ArgumentNullException.ThrowIfNull(size);
        var page = new PrintPageSetup(size.WidthMm, size.HeightMm, 3, 4, 3, 4, "Arial", 9);
        var blocks = new List<PrintBlock>(labels.Count * SerialBlocksPerLabel);
        foreach (var label in labels)
        {
            if (blocks.Count > 0)
            {
                blocks.Add(new PrintPageBreak());
            }

            var number = label.SerialNumber.Trim();
            if (PrintBarcodeRules.TextProblem(number, PrintBarcodeSymbology.QrCode) is null)
            {
                blocks.Add(new PrintBarcode(number, PrintBarcodeSymbology.QrCode, SerialQrMm, SerialQrMm));
                blocks.Add(new PrintSpacer(1));
            }

            blocks.Add(new PrintHeading(number, 2));
            blocks.Add(new PrintSpacer(0.5));
            var lines = new List<PrintInfoLine>();
            Add(lines, "Artikel", label.ItemNumber);
            Add(lines, "Bezeichnung", Shorten(label.ItemName, SerialNameLength));
            Add(lines, "Lagerkunde", label.ClientAbbreviation);
            if (lines.Count > 0)
            {
                blocks.Add(new PrintKeyValues(lines));
            }
        }

        return new PrintDocument { Title = "Seriennummer-Etiketten", Page = page, Blocks = blocks };
    }

    /// <summary>
    /// Lagerplatz-Etiketten (WR-M62): Platzcode gross mit Pfeil (nach unten bei Ebene «00», sonst nach oben), darunter
    /// Code 128 des Platzcodes (169 × 31 mm, an kleinere Etiketten angepasst).
    /// </summary>
    public static PrintDocument BinLabels(IReadOnlyList<WmsBinLabel> labels, WmsLabelSize size)
    {
        ArgumentNullException.ThrowIfNull(labels);
        ArgumentNullException.ThrowIfNull(size);
        var page = BinPage(size);
        var (width, height) = BinBarcodeSize(size);
        var blocks = new List<PrintBlock>(labels.Count * BinBlocksPerLabel);
        foreach (var label in labels)
        {
            if (blocks.Count > 0)
            {
                blocks.Add(new PrintPageBreak());
            }

            var code = label.BinCode.Trim();
            var arrow = WmsPrintRules.PointsDown(label.Level) ? ArrowDown : ArrowUp;
            blocks.Add(new PrintHeading($"{arrow}  {code}  {arrow}", 1));
            blocks.Add(new PrintSpacer(2));
            blocks.Add(new PrintBarcode(code, PrintBarcodeSymbology.Code128, width, height, Alignment: PrintAlignment.Center));
        }

        return new PrintDocument { Title = "Lagerplatz-Etiketten", Page = page, Blocks = blocks };
    }

    /// <summary>Seite der Lagerplatz-Etikette: schmale Ränder, grosse Schrift für den Platzcode.</summary>
    public static PrintPageSetup BinPage(WmsLabelSize size)
    {
        ArgumentNullException.ThrowIfNull(size);
        return new PrintPageSetup(size.WidthMm, size.HeightMm, 4, 5, 3, 5, "Arial", size.HeightMm >= 60 ? 24 : 14);
    }

    /// <summary>
    /// Masse des Code 128: 169 × 31 mm wie die Vorlage, höchstens die Breite des Satzspiegels und drei Fünftel seiner Höhe
    /// (der Rest bleibt dem Platzcode in grosser Schrift; so passt jede Etikette auf eine Seite).
    /// </summary>
    public static (double WidthMm, double HeightMm) BinBarcodeSize(WmsLabelSize size)
    {
        var page = BinPage(size);
        var contentWidth = page.WidthMm - page.MarginLeftMm - page.MarginRightMm;
        var contentHeight = page.HeightMm - page.MarginTopMm - page.MarginBottomMm;
        return (Math.Min(BinBarcodeWidthMm, contentWidth), Math.Min(BinBarcodeHeightMm, Math.Round(contentHeight * 0.6, 1)));
    }

    /// <summary>
    /// Infoblätter (WR-M63): je Kundenartikel eine Seite mit QR-Code der Artikelnummer (statt PDF417, A-WM-08),
    /// Artikelnummer, Lagerkunde, Bezeichnung, «L / B / H», Farbe, Material und Vorschaubild; Seite und Briefkopf aus
    /// dem Drucklayout, sonst A4 hoch.
    /// </summary>
    public static PrintDocument InfoSheets(IReadOnlyList<WmsInfoSheet> sheets, WarehousePrintLayout? layout)
    {
        ArgumentNullException.ThrowIfNull(sheets);
        var blocks = new List<PrintBlock>(sheets.Count * InfoSheetBlocksPerSheet);
        foreach (var sheet in sheets)
        {
            if (blocks.Count > 0)
            {
                blocks.Add(new PrintPageBreak());
            }

            var number = sheet.ItemNumber.Trim();
            if (PrintBarcodeRules.TextProblem(number, PrintBarcodeSymbology.QrCode) is null)
            {
                blocks.Add(new PrintBarcode(number, PrintBarcodeSymbology.QrCode, InfoSheetQrMm, InfoSheetQrMm));
            }

            blocks.Add(new PrintHeading(number, 1));
            var lines = new List<PrintInfoLine>();
            Add(lines, "Lagerkunde", sheet.ClientName);
            Add(lines, "Bezeichnung", sheet.ItemName);
            Add(lines, "L / B / H", Dimensions(sheet.LengthCm, sheet.WidthCm, sheet.HeightCm));
            Add(lines, "Farbe", sheet.Color);
            Add(lines, "Material", sheet.Material);
            if (lines.Count > 0)
            {
                blocks.Add(new PrintKeyValues(lines));
            }

            if (sheet.Picture is { } picture)
            {
                blocks.Add(new PrintSpacer(4));
                blocks.Add(new PrintPicture(picture, InfoSheetPictureMm, InfoSheetPictureMm));
            }
        }

        var document = new PrintDocument { Title = "Artikelinfoblatt", Page = WarehouseListLayout.Portrait, Blocks = blocks };
        return layout?.ApplyTo(document) ?? document;
    }

    /// <summary>«120 / 60 / 75 cm»; fehlende Masse als «-»; ohne Masse leer.</summary>
    public static string Dimensions(decimal? length, decimal? width, decimal? height)
    {
        if (length is null && width is null && height is null)
        {
            return string.Empty;
        }

        static string Part(decimal? value) => value is { } number ? WarehouseListFormat.Quantity(number) : "-";
        return $"{Part(length)} / {Part(width)} / {Part(height)} cm";
    }

    /// <summary>Text auf höchstens <paramref name="length"/> Zeichen, gekürzt mit «…».</summary>
    public static string Shorten(string? text, int length)
    {
        var value = (text ?? string.Empty).Trim().ReplaceLineEndings(" ");
        return value.Length <= length ? value : $"{value[..(length - 1)].TrimEnd()}\x2026";
    }

    private static void Add(List<PrintInfoLine> lines, string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            lines.Add(new PrintInfoLine(label, value.Trim()));
        }
    }
}
