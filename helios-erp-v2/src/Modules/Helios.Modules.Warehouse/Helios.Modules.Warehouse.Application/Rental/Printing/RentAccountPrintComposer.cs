using System.Globalization;
using Helios.Modules.Warehouse.Application.Rental.Accounts;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Transfers;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Warehouse.Application.Rental.Printing;

/// <summary>Was der Druck braucht: die geladene Auswahl, das Journal je Position und (R-72) die Seriennummern.</summary>
/// <param name="Selection">Konten wie in der Maske (R-70).</param>
/// <param name="Journal">Journalzeilen je Position (Id der Position).</param>
/// <param name="SerialNumbers">Seriennummern je Position; <c>null</c> = ohne Seriennummern.</param>
/// <param name="PrintDate">Tag des Drucks.</param>
public sealed record RentPrintInput(
    RentLoadedSelection Selection,
    IReadOnlyDictionary<Guid, IReadOnlyList<RentJournalEntry>> Journal,
    IReadOnlyDictionary<Guid, IReadOnlyList<RentSerialNumberEntry>>? SerialNumbers,
    DateOnly PrintDate);

/// <summary>
/// Eine Zeile des Journals im Druck (R-71): zusammengefasst je Art, Valuta und Minute, mit laufendem Saldo. Spalten
/// «Datum» und «Zeit» zeigen die Bewegung (wie «Datum», «Zeit» im Journal der Maske); die Valuta steht beim Text, wenn
/// sie vom Datum der Bewegung abweicht.
/// </summary>
/// <param name="MoveType">Lieferung oder Rücknahme.</param>
/// <param name="Label">«Lieferung», «Verkauf» oder «Rücknahme».</param>
/// <param name="ValueDate">Valuta.</param>
/// <param name="Minute">Minute der Bewegung in Schweizer Zeit (Datum und Zeit).</param>
/// <param name="Quantity">Summe der zusammengefassten Mengen.</param>
/// <param name="RunningBalance">Saldo nach dieser Zeile (Summe mit Vorzeichen, F-07).</param>
public sealed record RentPrintJournalRow(RentMoveType MoveType, string Label, DateOnly ValueDate, DateTime Minute, decimal Quantity, decimal RunningBalance);

/// <summary>
/// Druckbild «Mietkonto» (R-70 bis R-73; die Berichtsdatei des Originals liegt nicht vor, das Bild ist neu):
/// je Kunde eine Seite mit der Übersicht je Artikel (Menge, Rücknahme, Saldo, Anzahl Positionen), dann je Auftrag
/// und Artikel die Positionen «Auftrag-M&lt;Etappe&gt;» mit ihrem Journal und der Summe. Ohne Seiteneinrichtung und
/// Briefkopf; beides setzt der Handler aus <c>IWarehousePrintLayoutSource</c> ein.
/// </summary>
public static class RentAccountPrintComposer
{
    /// <summary>Titel des Dokuments.</summary>
    public const string Title = "Mietkonto";

    /// <summary>Text einer Lieferung im Druck.</summary>
    public const string DeliveryLabel = "Lieferung";

    /// <summary>Text eines Verkaufs (auch der automatischen Rücknahme, die das Original als Verkauf führt) im Druck.</summary>
    public const string SaleLabel = "Verkauf";

    /// <summary>Text einer Rücknahme im Druck (Original: «Rückname»).</summary>
    public const string ReturnLabel = "Rücknahme";

    private static readonly CultureInfo _swiss = CultureInfo.GetCultureInfo("de-CH");

    private static readonly PrintTableColumn[] _overviewColumns =
    [
        new("Artikelnr.", 28),
        new("Artikel", 67),
        new("Menge", 18, PrintAlignment.Right),
        new("Rücknahme", 20, PrintAlignment.Right),
        new("Saldo", 18, PrintAlignment.Right),
        new("Positionen", 14, PrintAlignment.Right),
    ];

    private static readonly PrintTableColumn[] _detailColumns =
    [
        new("Position", 30),
        new("Datum", 21),
        new("Zeit", 12),
        new("Artikel / Buchung", 54),
        new("Menge", 16, PrintAlignment.Right),
        new("Rücknahme", 18, PrintAlignment.Right),
        new("Saldo", 14, PrintAlignment.Right),
    ];

    /// <summary>Das Druckdokument der Auswahl.</summary>
    public static PrintDocument Compose(RentPrintInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var blocks = new List<PrintBlock>();
        foreach (var account in input.Selection.Accounts)
        {
            if (blocks.Count > 0)
            {
                blocks.Add(new PrintPageBreak());
            }

            AddAccount(blocks, account, input);
        }

        return new PrintDocument
        {
            Title = Title,
            Info = [new PrintInfoLine("Gedruckt am", Date(input.PrintDate))],
            Blocks = blocks,
        };
    }

    /// <summary>Dateiname: «Mietkonto-&lt;Kunden-Nr.&gt;.pdf» bei einem Konto, sonst «Mietkonto-&lt;Datum&gt;.pdf».</summary>
    public static string FileName(RentLoadedSelection selection, DateOnly printDate)
    {
        ArgumentNullException.ThrowIfNull(selection);
        return selection.Accounts is [{ CustomerNumber: > 0 } single]
            ? $"Mietkonto-{single.CustomerNumber.ToString(CultureInfo.InvariantCulture)}.pdf"
            : $"Mietkonto-{printDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.pdf";
    }

    /// <summary>
    /// R-71: Buchungen derselben Art, Valuta und Minute (Schweizer Zeit) zusammengefasst, in der Reihenfolge Datum und
    /// Zeit der Bewegung wie im Original (<c>ORDER BY dtmMoveDate, dtmMoveTime</c>; eine zurückdatierte Valuta ändert die
    /// Reihenfolge nicht), bei gleicher Minute nach Valuta; laufender Saldo als Summe mit Vorzeichen (Original beginnt
    /// nach Saldo 0 neu, F-07). «Verkauf» gilt für die Eintragsarten «Verkauf» und «automatische Rücknahme» (Original:
    /// Text enthält «Verkauf»).
    /// </summary>
    public static IReadOnlyList<RentPrintJournalRow> MergeJournal(IEnumerable<RentJournalEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var groups = entries
            .Select(entry => (Entry: entry, Minute: SwissMinute(entry.MovedAt), Label: LabelOf(entry)))
            .GroupBy(item => (item.Entry.MoveType, item.Label, item.Entry.ValueDate, item.Minute))
            .Select(group => (group.Key, Quantity: group.Sum(item => item.Entry.Quantity), First: group.Min(item => item.Entry.MovedAt)))
            .OrderBy(group => group.Key.Minute)
            .ThenBy(group => group.First)
            .ThenBy(group => group.Key.ValueDate)
            .ThenBy(group => group.Key.MoveType)
            .ToList();
        var balances = RentRunningBalance.Compute([.. groups.Select(group => (group.Key.MoveType, group.Quantity))]);
        return groups
            .Select((group, index) => new RentPrintJournalRow(group.Key.MoveType, group.Key.Label, group.Key.ValueDate, group.Key.Minute, group.Quantity, balances[index]))
            .ToList();
    }

    /// <summary>Auftragsnummer wie in der Maske: 30000001 → «300-00001».</summary>
    public static string OrderNumber(int number) =>
        number <= 0
            ? string.Empty
            : $"{(number / 100_000).ToString(CultureInfo.InvariantCulture)}-{(number % 100_000).ToString("D5", CultureInfo.InvariantCulture)}";

    /// <summary>R-70: Position «Auftrag-M&lt;Etappe&gt;», z. B. «300-00001-M1».</summary>
    public static string LineLabel(int orderNumber, int taskNumber) =>
        $"{OrderNumber(orderNumber)}-M{taskNumber.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>Menge mit Tausendertrennung und höchstens zwei Nachkommastellen.</summary>
    public static string Quantity(decimal value) => value.ToString("#,##0.##", _swiss);

    private static void AddAccount(List<PrintBlock> blocks, RentLoadedAccount account, RentPrintInput input)
    {
        var customer = account.CustomerName.Length > 0 ? account.CustomerName : "(Kunde unbekannt)";
        blocks.Add(new PrintHeading(
            account.CustomerNumber > 0 ? $"{customer} (Kunden-Nr. {account.CustomerNumber.ToString(CultureInfo.InvariantCulture)})" : customer,
            2));

        blocks.Add(new PrintHeading("Übersicht je Artikel", 3));
        blocks.Add(new PrintTable(_overviewColumns, OverviewRows(account)));

        blocks.Add(new PrintHeading("Positionen und Journal", 3));
        blocks.Add(new PrintTable(_detailColumns, DetailRows(account, input)));
    }

    private static List<PrintTableRow> OverviewRows(RentLoadedAccount account)
    {
        var rows = account.Lines
            .GroupBy(line => line.Line.ItemId)
            .Select(group => (Item: group.First(), Quantity: group.Sum(line => line.Line.Quantity), Returned: group.Sum(line => line.Line.ReturnedQuantity), Count: group.Count()))
            .OrderBy(group => group.Item.ItemName, RentAccountSelection.TextOrder)
            .ThenBy(group => group.Item.ItemNumber, RentAccountSelection.TextOrder)
            .Select(group => new PrintTableRow(
            [
                group.Item.ItemNumber,
                group.Item.ItemName,
                Quantity(group.Quantity),
                Quantity(group.Returned),
                Quantity(group.Quantity - group.Returned),
                group.Count.ToString(CultureInfo.InvariantCulture),
            ]))
            .ToList();
        var quantity = account.Lines.Sum(line => line.Line.Quantity);
        var returned = account.Lines.Sum(line => line.Line.ReturnedQuantity);
        rows.Add(new PrintTableRow(
            ["Total", string.Empty, Quantity(quantity), Quantity(returned), Quantity(quantity - returned), account.Lines.Count.ToString(CultureInfo.InvariantCulture)],
            PrintRowStyle.Total));
        return rows;
    }

    private static List<PrintTableRow> DetailRows(RentLoadedAccount account, RentPrintInput input)
    {
        var rows = new List<PrintTableRow>();
        var groups = account.Lines
            .GroupBy(line => (line.Line.OrderId, line.Line.ItemId))
            .OrderBy(group => group.First().Line.OrderNumber)
            .ThenBy(group => group.First().ItemName, RentAccountSelection.TextOrder);
        foreach (var group in groups)
        {
            var first = group.First();
            var dossier = group.Select(line => line.Line.DossierNumber).FirstOrDefault(number => number is not null);
            var article = ItemText(first);
            rows.Add(new PrintTableRow(
            [
                OrderNumber(first.Line.OrderNumber),
                Date(first.Line.OrderDate),
                string.Empty,
                dossier is { } number ? $"Dossier {RentTransferRules.DossierNumber(number)} · {article}" : article,
                string.Empty,
                string.Empty,
                string.Empty,
            ],
            PrintRowStyle.GroupHeader));

            foreach (var loaded in group)
            {
                AddLine(rows, loaded, input);
            }

            var quantity = group.Sum(line => line.Line.Quantity);
            var returned = group.Sum(line => line.Line.ReturnedQuantity);
            rows.Add(new PrintTableRow(
                [$"Summe {OrderNumber(first.Line.OrderNumber)}", string.Empty, string.Empty, article, Quantity(quantity), Quantity(returned), Quantity(quantity - returned)],
                PrintRowStyle.Subtotal));
        }

        return rows;
    }

    /// <summary>Betrag in CHF mit Tausendertrennung und zwei Nachkommastellen.</summary>
    public static string Money(decimal value) => value.ToString("#,##0.00", _swiss);

    /// <summary>
    /// Reg. C-091: Zusatz der Position mit «Festpreis je Periode», z. B. «Festpreis CHF 250.00 je Periode»; ohne
    /// Festpreis leer. Eine Periode ist wie beim Preis jeder Mietzeile ein Monat (Raster C-078: Lagermiete Monat = 1,
    /// Mietartikel Halbmonat = 0.5); verrechnet wird Festpreis × Periodenzahl.
    /// </summary>
    public static string FixedPriceText(RentAccountLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.FixedPricePerPeriod is { } price ? $"Festpreis CHF {Money(price)} je Periode" : string.Empty;
    }

    private static void AddLine(List<PrintTableRow> rows, RentLoadedLine loaded, RentPrintInput input)
    {
        var line = loaded.Line;
        var text = line.IsClosed ? $"{ItemText(loaded)} (geschlossen)" : ItemText(loaded);
        var fixedPrice = FixedPriceText(line);
        rows.Add(new PrintTableRow(
        [
            LineLabel(line.OrderNumber, line.TaskNumber),
            Date(RentalValues.SwissDate(line.EnteredAt)),
            string.Empty,
            fixedPrice.Length == 0 ? text : $"{text} \x00B7 {fixedPrice}",
            Quantity(line.Quantity),
            Quantity(line.ReturnedQuantity),
            Quantity(line.Balance),
        ]));

        var entries = input.Journal.TryGetValue(line.Id.Value, out var found) ? found : [];
        foreach (var entry in MergeJournal(entries))
        {
            var isDelivery = entry.MoveType == RentMoveType.Delivery;
            var movedOn = DateOnly.FromDateTime(entry.Minute);
            rows.Add(new PrintTableRow(
            [
                string.Empty,
                Date(movedOn),
                entry.Minute.ToString("HH:mm", CultureInfo.InvariantCulture),
                entry.ValueDate == movedOn ? $"\x2013 {entry.Label}" : $"\x2013 {entry.Label} \x00B7 Valuta {Date(entry.ValueDate)}",
                isDelivery ? Quantity(entry.Quantity) : string.Empty,
                isDelivery ? string.Empty : Quantity(entry.Quantity),
                Quantity(entry.RunningBalance),
            ]));
        }

        if (input.SerialNumbers is not null && input.SerialNumbers.TryGetValue(line.Id.Value, out var serials))
        {
            foreach (var serial in serials.OrderBy(serial => serial.CreatedAt))
            {
                var remarks = string.IsNullOrWhiteSpace(serial.Remarks) ? string.Empty : $" · {serial.Remarks.Trim()}";
                rows.Add(new PrintTableRow(
                [
                    string.Empty,
                    Date(RentalValues.SwissDate(serial.CreatedAt)),
                    string.Empty,
                    $"Seriennr. {serial.SerialNumber}{remarks}",
                    string.Empty,
                    string.Empty,
                    string.Empty,
                ]));
            }
        }
    }

    private static string ItemText(RentLoadedLine line) =>
        (line.ItemNumber.Length, line.ItemName.Length) switch
        {
            (0, 0) => "(Artikel unbekannt)",
            (0, _) => line.ItemName,
            (_, 0) => line.ItemNumber,
            _ => $"{line.ItemNumber} {line.ItemName}",
        };

    private static string LabelOf(RentJournalEntry entry) =>
        entry.MoveType == RentMoveType.Delivery
            ? DeliveryLabel
            : RentJournalEntry.RecordsInHistory(entry.Kind) ? SaleLabel : ReturnLabel;

    private static DateTime SwissMinute(DateTimeOffset value)
    {
        var local = TimeZoneInfo.ConvertTime(value, RentalValues.SwissTime).DateTime;
        return new DateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute, 0, DateTimeKind.Unspecified);
    }

    private static string Date(DateOnly value) => value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
}
