using System.Globalization;
using System.Text;
using Helios.Shared.Application.Printing;
using Helios.Shared.Printing.Barcodes;
using Helios.Shared.Printing.PaymentSlip;

namespace Helios.Shared.Printing;

/// <summary>
/// Prüft ein Druckdokument, bevor etwas dargestellt wird: Masse und die Grenzen gegen Missbrauch
/// (Regel 8 der Druckgrundlage). Jeder Mangel führt zu einer <see cref="PrintDocumentException"/>
/// mit deutscher Meldung. Der Inhalt von Texten wird nicht beurteilt.
/// </summary>
internal static class PrintDocumentChecker
{
    /// <summary>
    /// Höchste Anzahl Tabellenzeilen je Dokument, alle Tabellen zusammen. Dieselbe Grenze gilt für
    /// sich für die Zeilen aller Listen aus Bezeichnung und Wert.
    /// </summary>
    public const int MaxTableRows = 5000;

    /// <summary>Höchste Anzahl Bausteine je Dokument.</summary>
    public const int MaxBlocks = 2000;

    /// <summary>Höchste Grösse eines formatierten Textes in Bytes (UTF-8).</summary>
    public const int MaxRichTextBytes = 1024 * 1024;

    /// <summary>Höchste Anzahl Spalten einer Tabelle.</summary>
    public const int MaxColumns = 60;

    /// <summary>Höchste Anzahl Zeilen der Adresse und, getrennt davon, der Infozeilen.</summary>
    public const int MaxHeadLines = 100;

    public const double MinPageMm = 50;
    public const double MaxPageMm = 2000;
    public const double MinContentMm = 30;
    public const double MinFontSizePt = 4;
    public const double MaxFontSizePt = 72;

    public static void Check(PrintDocument document)
    {
        var page = document.Page ?? PrintPageSetup.A4Portrait;
        CheckPage(page);

        var letterhead = document.Letterhead;
        if (letterhead is not null)
        {
            if (letterhead.Logo is not null)
            {
                RequireRange(letterhead.LogoWidthMm, 1, MaxPageMm, "Die Breite des Logos", "mm");
            }

            CheckRichText(letterhead.HeaderRichText, "Der Kopftext");
            CheckRichText(letterhead.FooterRichText, "Der Fusstext");
        }

        var blocks = document.Blocks ?? [];
        if (blocks.Count > MaxBlocks)
        {
            throw new PrintDocumentException(
                $"Das Dokument hat {Number(blocks.Count)} Bausteine; erlaubt sind höchstens {Number(MaxBlocks)}.");
        }

        // Adresse und Infozeilen sind keine Tabellenzeilen: Sie zählen nicht zu den 5'000, haben
        // aber eine eigene Grenze, denn sie stehen auf der ersten Seite und werden nicht umbrochen.
        CheckHeadLines(document.Address?.Lines?.Count ?? 0, "Die Adresse");
        CheckHeadLines(document.Info?.Count ?? 0, "Die Liste der Infozeilen");

        // Ein Zahlteil steht am Fuss seiner Seite: Danach darf nur ein Seitenwechsel folgen.
        PaymentSlipChecker.CheckPlacement(blocks);

        // Regel 8 zählt die Zeilen der Tabellen. Listen aus Bezeichnung und Wert sind keine
        // Tabellen, ihre Zeilen haben aber dieselbe Grenze für sich.
        long rows = 0;
        long keyValueLines = 0;
        var tableNumber = 0;
        foreach (var block in blocks)
        {
            switch (block)
            {
                case null:
                case PrintHeading:
                case PrintPageBreak:
                case PrintSignature:
                    break;
                case PrintRichText richText:
                    CheckRichText(richText.RichText, "Ein formatierter Text");
                    break;
                case PrintKeyValues keyValues:
                    keyValueLines += keyValues.Lines?.Count ?? 0;
                    if (keyValueLines > MaxTableRows)
                    {
                        throw new PrintDocumentException(
                            $"Das Dokument hat mehr als {Number(MaxTableRows)} Zeilen in Listen aus Bezeichnung und Wert; erlaubt sind höchstens {Number(MaxTableRows)}.");
                    }

                    break;
                case PrintSpacer spacer:
                    RequireRange(spacer.HeightMm, 0, page.HeightMm, "Die Höhe eines Abstands", "mm");
                    break;
                case PrintTable table:
                    tableNumber++;
                    rows += table.Rows?.Count ?? 0;
                    CheckTable(table, tableNumber);
                    break;
                case PrintPaymentSlip paymentSlip:
                    PaymentSlipChecker.Check(paymentSlip, page);
                    break;
                case PrintBarcode barcode:
                    PrintCodeChecker.CheckBarcode(barcode, page);
                    break;
                case PrintPicture picture:
                    PrintCodeChecker.CheckPicture(picture, page);
                    break;
                default:
                    throw new PrintDocumentException(
                        $"Der Baustein «{block.GetType().Name}» ist dem Druck nicht bekannt.");
            }

            if (rows > MaxTableRows)
            {
                throw new PrintDocumentException(
                    $"Das Dokument hat mehr als {Number(MaxTableRows)} Tabellenzeilen; erlaubt sind höchstens {Number(MaxTableRows)}.");
            }
        }
    }

    private static void CheckPage(PrintPageSetup page)
    {
        RequireRange(page.WidthMm, MinPageMm, MaxPageMm, "Die Seitenbreite", "mm");
        RequireRange(page.HeightMm, MinPageMm, MaxPageMm, "Die Seitenhöhe", "mm");
        RequireRange(page.MarginTopMm, 0, MaxPageMm, "Der obere Rand", "mm");
        RequireRange(page.MarginRightMm, 0, MaxPageMm, "Der rechte Rand", "mm");
        RequireRange(page.MarginBottomMm, 0, MaxPageMm, "Der untere Rand", "mm");
        RequireRange(page.MarginLeftMm, 0, MaxPageMm, "Der linke Rand", "mm");
        RequireRange(page.FontSizePt, MinFontSizePt, MaxFontSizePt, "Die Schriftgrösse", "Punkt");

        if (page.WidthMm - page.MarginLeftMm - page.MarginRightMm < MinContentMm)
        {
            throw new PrintDocumentException(
                $"Die seitlichen Ränder lassen bei einer Seitenbreite von {Number(page.WidthMm)} mm weniger als {Number(MinContentMm)} mm für den Inhalt.");
        }

        if (page.HeightMm - page.MarginTopMm - page.MarginBottomMm < MinContentMm)
        {
            throw new PrintDocumentException(
                $"Der obere und der untere Rand lassen bei einer Seitenhöhe von {Number(page.HeightMm)} mm weniger als {Number(MinContentMm)} mm für den Inhalt.");
        }
    }

    private static void CheckTable(PrintTable table, int tableNumber)
    {
        var columns = table.Columns ?? [];
        if (columns.Count > MaxColumns)
        {
            throw new PrintDocumentException(
                $"Die {tableNumber}. Tabelle hat {Number(columns.Count)} Spalten; erlaubt sind höchstens {Number(MaxColumns)}.");
        }

        foreach (var column in columns)
        {
            if (column is not null)
            {
                RequireRange(column.WidthMm, 0, MaxPageMm, $"Die Breite einer Spalte der {tableNumber}. Tabelle", "mm");
            }
        }

        var rowNumber = 0;
        foreach (var row in table.Rows ?? [])
        {
            rowNumber++;
            var cells = row?.Cells?.Count ?? 0;
            if (cells > columns.Count && row!.Style != PrintRowStyle.GroupHeader)
            {
                throw new PrintDocumentException(
                    $"Die {rowNumber}. Zeile der {tableNumber}. Tabelle hat {Number(cells)} Zellen, die Tabelle aber nur {Number(columns.Count)} Spalten.");
            }
        }
    }

    private static void CheckHeadLines(int count, string subject)
    {
        if (count > MaxHeadLines)
        {
            throw new PrintDocumentException(
                $"{subject} hat {Number(count)} Zeilen; erlaubt sind höchstens {Number(MaxHeadLines)}.");
        }
    }

    private static void CheckRichText(string? richText, string subject)
    {
        if (string.IsNullOrEmpty(richText) || richText.Length <= MaxRichTextBytes / 3)
        {
            return;
        }

        if (richText.Length > MaxRichTextBytes || Encoding.UTF8.GetByteCount(richText) > MaxRichTextBytes)
        {
            throw new PrintDocumentException($"{subject} ist grösser als 1 MB.");
        }
    }

    private static void RequireRange(double value, double minimum, double maximum, string subject, string unit)
    {
        if (!double.IsFinite(value) || value < minimum || value > maximum)
        {
            var shown = double.IsFinite(value) ? $"{Number(value)} {unit}" : "keine Zahl";
            throw new PrintDocumentException(
                $"{subject} ist ungültig ({shown}); erlaubt sind {Number(minimum)} bis {Number(maximum)} {unit}.");
        }
    }

    /// <summary>Zahl in Schweizer Schreibweise für Meldungen: 5'000, 12.5.</summary>
    private static string Number(double value) =>
        value.ToString("#,0.##", CultureInfo.InvariantCulture).Replace(',', '\'');
}
