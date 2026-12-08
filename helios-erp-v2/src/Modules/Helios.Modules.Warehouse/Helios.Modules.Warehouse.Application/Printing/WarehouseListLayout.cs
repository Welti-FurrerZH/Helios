using System.Globalization;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Warehouse.Application.Printing;

/// <summary>Ein zusammengestelltes Listendokument mit vorgeschlagenem Dateinamen.</summary>
/// <param name="Document">Das Druckdokument.</param>
/// <param name="FileName">Dateiname.</param>
internal sealed record WarehouseListDocument(PrintDocument Document, string FileName);

/// <summary>Schreibweisen der Listen, unabhängig von der Einstellung des Servers.</summary>
internal static class WarehouseListFormat
{
    private const int OrderBlockSize = 100_000;

    private static readonly NumberFormatInfo _numbers = new()
    {
        NumberDecimalSeparator = ".",
        NumberGroupSeparator = "'",
        NumberGroupSizes = [3],
        NegativeSign = "-",
    };

    /// <summary>Reihenfolge von Bezeichnungen (de-CH, ohne Gross- und Kleinschreibung).</summary>
    public static StringComparer NameOrder { get; } = StringComparer.Create(CultureInfo.GetCultureInfo("de-CH"), ignoreCase: true);

    /// <summary>Datum <c>dd.MM.yyyy</c>.</summary>
    public static string Date(DateOnly value) => value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    /// <summary>Ein Tag oder «von – bis».</summary>
    public static string DateRange(DateOnly from, DateOnly to) => to == from ? Date(from) : $"{Date(from)} – {Date(to)}";

    /// <summary>Uhrzeit <c>HH:mm</c> in der Zeitzone.</summary>
    public static string Time(DateTimeOffset value, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(value, zone).ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Datum und Uhrzeit <c>dd.MM.yyyy HH:mm</c> in der Zeitzone.</summary>
    public static string Stamp(DateTimeOffset value, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(value, zone).ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Menge ohne überflüssige Nullen: «2», «1.5», «1'250».</summary>
    public static string Quantity(decimal value) => value.ToString("#,##0.##", _numbers);

    /// <summary>Auftragsnummer wie in der Oberfläche: «300-00001»; leer ohne Nummer.</summary>
    public static string OrderNumber(int number) =>
        number <= 0
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture, $"{number / OrderBlockSize}-{number % OrderBlockSize:00000}");

    /// <summary>Auftrag und Etappe wie auf den Auftragspapieren: «300-00001-M2».</summary>
    public static string TaskLabel(int orderNumber, int taskNumber) =>
        orderNumber <= 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"{OrderNumber(orderNumber)}-M{taskNumber}");

    /// <summary>Text der Art einer Bewegung (Wortlaut des Originals).</summary>
    public static string Kind(StockMovementKind kind) => kind switch
    {
        StockMovementKind.Inbound => "Einlagerung",
        StockMovementKind.Outbound => "Auslagerung",
        StockMovementKind.Transfer => "Umlagerung",
        _ => string.Empty,
    };

    /// <summary>Artikel als «Nummer Bezeichnung»; unbekannt «(Artikel unbekannt)».</summary>
    public static string Item(WarehouseItem? item) =>
        item is null ? "(Artikel unbekannt)" : $"{item.Number} {item.Name}".Trim();

    /// <summary>Dateiname ohne unzulässige Zeichen; Leerzeichen werden zu «-».</summary>
    public static string FileName(string name, string suffix)
    {
        var invalid = new HashSet<char>(Path.GetInvalidFileNameChars()) { '/', '\\', ':', '*', '?', '"', '<', '>', '|', '(', ')' };
        static string Clean(string text, HashSet<char> invalid)
        {
            var cleaned = new string(text.Select(character => invalid.Contains(character) || char.IsControl(character) ? ' ' : character).ToArray());
            return string.Join('-', cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(word => word.Trim('-'))
                .Where(word => word.Length > 0));
        }

        var stem = Clean(name, invalid);
        var tail = Clean(suffix, invalid);
        stem = stem.Length == 0 ? "Liste" : stem;
        return tail.Length == 0 ? $"{stem}.pdf" : $"{stem}-{tail}.pdf";
    }

    /// <summary>Teil des Dateinamens für einen Zeitraum: «2026-12-01_2026-12-08» oder ein Tag.</summary>
    public static string FileRange(DateOnly from, DateOnly to) =>
        to == from
            ? from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : string.Create(CultureInfo.InvariantCulture, $"{from:yyyy-MM-dd}_{to:yyyy-MM-dd}");

    /// <summary>Teil des Dateinamens für einen Tag.</summary>
    public static string FileDay(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

/// <summary>
/// Gemeinsames Druckbild der Listen: Titel, eine Kopfzeile mit der Auswahl und der Druckzeit, Inhalt;
/// ohne Drucklayout eine Fusszeile mit Titel und Seitenzahl. Mit Drucklayout des Bereichs gelten
/// dessen Ränder, Schrift und Briefkopf; die Ausrichtung (hoch oder quer) bestimmt die Liste.
/// </summary>
internal static class WarehouseListLayout
{
    /// <summary>A4 hoch, schmale Ränder, Schrift 9 Punkt.</summary>
    public static PrintPageSetup Portrait { get; } = new(210, 297, 14, 12, 14, 15, "Arial", 9);

    /// <summary>A4 quer, schmale Ränder, Schrift 9 Punkt.</summary>
    public static PrintPageSetup Landscape { get; } = new(297, 210, 12, 12, 12, 12, "Arial", 9);

    /// <summary>Text einer Liste ohne Einträge.</summary>
    public const string NoEntries = "Keine Einträge.";

    /// <summary>Setzt Titel, Kopfzeile, Inhalt und Fusszeile zum Dokument zusammen.</summary>
    /// <param name="title">Titel, z. B. «Lagerjournal».</param>
    /// <param name="head">Angaben der Auswahl (leere entfallen).</param>
    /// <param name="printed">Druckzeit als Text.</param>
    /// <param name="page">Seite.</param>
    /// <param name="body">Inhalt.</param>
    public static PrintDocument Compose(string title, IEnumerable<string> head, string printed, PrintPageSetup page, IReadOnlyList<PrintBlock> body)
    {
        ArgumentNullException.ThrowIfNull(head);
        ArgumentNullException.ThrowIfNull(body);
        var parts = head.Where(part => !string.IsNullOrWhiteSpace(part)).Select(part => part.Trim()).ToList();
        parts.Add($"Gedruckt: {printed}");

        var blocks = new List<PrintBlock>(body.Count + 2)
        {
            new PrintHeading(title, 1),
            new PrintRichText(RichText.FromPlainText(string.Join("   ·   ", parts))),
        };
        blocks.AddRange(body);

        return new PrintDocument
        {
            Title = title,
            Language = "de",
            Page = page,
            Letterhead = new PrintLetterhead
            {
                FooterRichText = RichText.FromPlainText($"{title}   ·   gedruckt {printed}"),
                ShowPageNumbers = true,
            },
            Blocks = blocks,
        };
    }

    /// <summary>Ein Hinweis als Text (z. B. «Keine Einträge.»).</summary>
    public static PrintRichText Note(string text) => new(RichText.FromPlainText(text));

    /// <summary>
    /// Setzt das Drucklayout ein (Kopf über <see cref="IWarehousePrintLayoutSource"/>): Ränder, Schrift
    /// und Briefkopf des Layouts; eine Liste quer bleibt quer.
    /// </summary>
    public static PrintDocument WithLayout(PrintDocument document, WarehousePrintLayout? layout)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (layout is null)
        {
            return document;
        }

        var applied = layout.ApplyTo(document);
        var page = applied.Page;
        var wantsLandscape = document.Page.WidthMm > document.Page.HeightMm;
        var isLandscape = page.WidthMm > page.HeightMm;
        if (wantsLandscape != isLandscape)
        {
            page = page with { WidthMm = page.HeightMm, HeightMm = page.WidthMm };
        }

        return applied with { Page = page };
    }

    /// <summary>Anzahl Tabellenzeilen des Dokuments (Grenze von <c>PrintTable</c> je Dokument).</summary>
    public static int TableRows(IEnumerable<PrintBlock> blocks) =>
        blocks.OfType<PrintTable>().Sum(table => table.Rows.Count);
}
