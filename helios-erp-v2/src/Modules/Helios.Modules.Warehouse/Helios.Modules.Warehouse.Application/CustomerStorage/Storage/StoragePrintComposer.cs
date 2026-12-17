using System.Globalization;
using Helios.Modules.Warehouse.Application.Rental.Transfers;
using Helios.Modules.Warehouse.Domain.CustomerStorage.Rules;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Storage;

/// <summary>Was die Listen 1 bis 3 eines Auftrags brauchen (Entwurf Kundenlager 5.7).</summary>
/// <param name="Kind">Liste.</param>
/// <param name="Header">Kopf des Auftrags.</param>
/// <param name="CutoffDate">Stichtag der Listen 1 und 2 (leer: heute, aktueller Stand).</param>
/// <param name="PrintDate">Tag des Drucks.</param>
/// <param name="Lines">Lagermiete-Zeilen (Saldo am Stichtag bzw. heute).</param>
/// <param name="Goods">Güter an Lager (am Stichtag bzw. heute).</param>
/// <param name="RentJournal">Journal der Lagermiete (nur Liste 3).</param>
/// <param name="GoodsJournal">Journal der Güter (nur Liste 3).</param>
public sealed record StorageListInput(
    CustomerStorageListKind Kind,
    StorageOrderHeaderDto Header,
    DateOnly? CutoffDate,
    DateOnly PrintDate,
    IReadOnlyList<StorageListLine> Lines,
    IReadOnlyList<StorageListGood> Goods,
    IReadOnlyList<StorageListRentEntry> RentJournal,
    IReadOnlyList<StorageListGoodsEntry> GoodsJournal);

/// <summary>Lagermiete-Zeile im Druck.</summary>
public sealed record StorageListLine(string ItemNumber, string ItemName, decimal Quantity, decimal ReturnedQuantity, decimal Balance, bool IsClosed);

/// <summary>Gut an Lager im Druck.</summary>
public sealed record StorageListGood(int UniqueNumber, int? LabelNumber, string Description, string Owner, string LocationPath, decimal Quantity);

/// <summary>Journalzeile der Lagermiete im Druck.</summary>
public sealed record StorageListRentEntry(string ItemNumber, string ItemName, RentMoveType MoveType, decimal Quantity, string Text, DateOnly ValueDate, DateTimeOffset MovedAt);

/// <summary>Journalzeile eines Guts im Druck.</summary>
public sealed record StorageListGoodsEntry(
    int? LabelNumber,
    int UniqueNumber,
    string Description,
    int Movement,
    decimal Quantity,
    string FromPath,
    string ToPath,
    string Text,
    DateOnly ValueDate,
    DateTimeOffset MovedAt);

/// <summary>Was Liste 12 braucht.</summary>
/// <param name="DepartmentLabel">Gewählter Bereich («alle» ohne Filter).</param>
/// <param name="WarehouseLabel">Gewähltes Lager («alle» ohne Filter).</param>
/// <param name="PrintDate">Tag des Drucks.</param>
/// <param name="Groups">Je Bereich des Auftrags die Zeilen.</param>
public sealed record OccupancyListInput(string DepartmentLabel, string WarehouseLabel, DateOnly PrintDate, IReadOnlyList<OccupancyListGroup> Groups);

/// <summary>Zeilen eines Bereichs (Liste 12).</summary>
public sealed record OccupancyListGroup(string DepartmentName, IReadOnlyList<OccupancyListRow> Rows);

/// <summary>Zeile der Liste 12.</summary>
public sealed record OccupancyListRow(
    long? DossierNumber,
    int OrderNumber,
    string CustomerName,
    string ItemName,
    string LocationPath,
    decimal Quantity,
    decimal ReturnedQuantity,
    decimal Balance);

/// <summary>
/// Druckbilder des Kundenlagers (5.7; die alten Berichtsdateien liegen nicht vor, das Bild ist neu, Annahme KE 10):
/// Listen 1 «Inventarliste ohne Lagerort», 2 «Inventarliste mit Lagerort», 3 «Kundenlager Lagerjournal und Inventar»
/// und 12 «Kundenlager Lagerliste». Ohne Seiteneinrichtung und Briefkopf; beides setzt der Handler aus
/// <c>IWarehousePrintLayoutSource</c> ein.
/// </summary>
public static class StoragePrintComposer
{
    /// <summary>«alle» für einen leeren Filter.</summary>
    public const string All = "alle";

    private static readonly CultureInfo _swiss = CultureInfo.GetCultureInfo("de-CH");

    private static readonly PrintTableColumn[] _lineColumns =
    [
        new("Artikelnr.", 28),
        new("Artikel", 0),
        new("Menge", 20, PrintAlignment.Right),
        new("Rücknahme", 22, PrintAlignment.Right),
        new("Saldo", 20, PrintAlignment.Right),
    ];

    private static readonly PrintTableColumn[] _rentJournalColumns =
    [
        new("Valuta", 20),
        new("Artikel", 40),
        new("Typ", 22),
        new("Menge", 16, PrintAlignment.Right),
        new("Text", 0),
    ];

    private static readonly PrintTableColumn[] _goodsJournalColumns =
    [
        new("Valuta", 18),
        new("Etikett", 13, PrintAlignment.Right),
        new("Beschreibung", 0),
        new("Typ", 20),
        new("Menge", 13, PrintAlignment.Right),
        new("von", 30),
        new("nach", 30),
    ];

    private static readonly PrintTableColumn[] _occupancyColumns =
    [
        new("Dossier", 15),
        new("Auftrag", 17),
        new("Kunde", 0),
        new("Artikel", 24),
        new("Lagerort", 0),
        new("Menge", 13, PrintAlignment.Right),
        new("Rücknahme", 17, PrintAlignment.Right),
        new("Saldo", 13, PrintAlignment.Right),
    ];

    /// <summary>Titel der Liste.</summary>
    public static string TitleOf(CustomerStorageListKind kind) =>
        kind switch
        {
            CustomerStorageListKind.InventoryWithoutLocation => "Inventarliste ohne Lagerort",
            CustomerStorageListKind.InventoryWithLocation => "Inventarliste mit Lagerort",
            CustomerStorageListKind.JournalAndInventory => "Kundenlager Lagerjournal und Inventar",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unbekannte Liste."),
        };

    /// <summary>Titel der Liste 12.</summary>
    public const string OccupancyTitle = "Kundenlager Lagerliste";

    /// <summary>Die Listen 1 bis 3.</summary>
    public static PrintDocument ComposeList(StorageListInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var withLocation = input.Kind != CustomerStorageListKind.InventoryWithoutLocation;
        var info = new List<PrintInfoLine>
        {
            new("Dossier", RentTransferRules.DossierNumber(input.Header.DossierNumber)),
            new("Auftrag", OrderNumber(input.Header.Number)),
            new("Kunde", input.Header.CustomerName),
            new("Adresse", input.Header.Address),
        };
        if (input.Kind != CustomerStorageListKind.JournalAndInventory)
        {
            info.Add(new PrintInfoLine("Stichtag", Date(input.CutoffDate ?? input.PrintDate)));
        }

        info.Add(new PrintInfoLine("Gedruckt am", Date(input.PrintDate)));

        var blocks = new List<PrintBlock>
        {
            new PrintHeading("Lagermiete", 2),
            new PrintTable(_lineColumns, LineRows(input.Lines)),
            new PrintHeading("Güter an Lager", 2),
            new PrintTable(GoodsColumns(withLocation), GoodsRows(input.Goods, withLocation)),
        };

        if (input.Kind == CustomerStorageListKind.JournalAndInventory)
        {
            blocks.Add(new PrintHeading("Journal Lagermiete", 2));
            blocks.Add(new PrintTable(_rentJournalColumns, RentJournalRows(input.RentJournal)));
            blocks.Add(new PrintHeading("Journal Güter", 2));
            blocks.Add(new PrintTable(_goodsJournalColumns, GoodsJournalRows(input.GoodsJournal)));
        }

        return new PrintDocument
        {
            Title = TitleOf(input.Kind),
            Info = info,
            Blocks = blocks,
        };
    }

    /// <summary>Liste 12: je Bereich des Auftrags eine Tabelle, nach Kunde sortiert.</summary>
    public static PrintDocument ComposeOccupancy(OccupancyListInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var blocks = new List<PrintBlock>();
        foreach (var group in input.Groups)
        {
            blocks.Add(new PrintHeading(group.DepartmentName.Length > 0 ? group.DepartmentName : "(ohne Bereich)", 2));
            var rows = group.Rows
                .Select(row => new PrintTableRow(
                [
                    RentTransferRules.DossierNumber(row.DossierNumber),
                    OrderNumber(row.OrderNumber),
                    row.CustomerName,
                    row.ItemName,
                    row.LocationPath,
                    Quantity(row.Quantity),
                    Quantity(row.ReturnedQuantity),
                    Quantity(row.Balance),
                ]))
                .ToList();
            rows.Add(new PrintTableRow(
                ["Anzahl", group.Rows.Count.ToString(CultureInfo.InvariantCulture), string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty],
                PrintRowStyle.Subtotal));
            blocks.Add(new PrintTable(_occupancyColumns, rows));
        }

        if (blocks.Count == 0)
        {
            blocks.Add(new PrintHeading("Keine Lagermiete-Zeilen mit Saldo.", 3));
        }

        return new PrintDocument
        {
            Title = OccupancyTitle,
            Info =
            [
                new PrintInfoLine("Bereich", input.DepartmentLabel),
                new PrintInfoLine("Lager", input.WarehouseLabel),
                new PrintInfoLine("Gedruckt am", Date(input.PrintDate)),
            ],
            Blocks = blocks,
        };
    }

    /// <summary>Dateiname der Listen 1 bis 3: «Kundenlager-‹Auftrag›-‹Liste›.pdf».</summary>
    public static string FileName(CustomerStorageListKind kind, int orderNumber) =>
        $"Kundenlager-{OrderNumber(orderNumber)}-{((int)kind).ToString(CultureInfo.InvariantCulture)}.pdf";

    /// <summary>Dateiname der Liste 12.</summary>
    public static string OccupancyFileName(DateOnly printDate) =>
        $"Kundenlager-Lagerliste-{printDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.pdf";

    /// <summary>Auftragsnummer wie in der Maske: 30000001 → «300-00001».</summary>
    public static string OrderNumber(int number) =>
        number <= 0
            ? string.Empty
            : $"{(number / 100_000).ToString(CultureInfo.InvariantCulture)}-{(number % 100_000).ToString("D5", CultureInfo.InvariantCulture)}";

    /// <summary>Menge mit Tausendertrennung und höchstens zwei Nachkommastellen.</summary>
    public static string Quantity(decimal value) => value.ToString("#,##0.##", _swiss);

    /// <summary>Typ einer Buchung der Lagermiete (Liste 1009).</summary>
    public static string RentMoveName(RentMoveType moveType) =>
        moveType == RentMoveType.Delivery ? "Einlagerung" : "Auslagerung";

    private static string Date(DateOnly date) => date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    private static PrintTableColumn[] GoodsColumns(bool withLocation) =>
        withLocation
            ?
            [
                new("Nr.", 14, PrintAlignment.Right),
                new("Etikett", 14, PrintAlignment.Right),
                new("Beschreibung", 0),
                new("Eigentümer", 28),
                new("Lagerort", 40),
                new("Menge", 16, PrintAlignment.Right),
            ]
            :
            [
                new("Nr.", 16, PrintAlignment.Right),
                new("Etikett", 16, PrintAlignment.Right),
                new("Beschreibung", 0),
                new("Eigentümer", 36),
                new("Menge", 18, PrintAlignment.Right),
            ];

    private static List<PrintTableRow> LineRows(IReadOnlyList<StorageListLine> lines)
    {
        var rows = lines
            .Select(line => new PrintTableRow(
            [
                line.ItemNumber,
                line.IsClosed ? $"{line.ItemName} (geschlossen)" : line.ItemName,
                Quantity(line.Quantity),
                Quantity(line.ReturnedQuantity),
                Quantity(line.Balance),
            ]))
            .ToList();
        rows.Add(new PrintTableRow(
            [
                "Total",
                string.Empty,
                Quantity(lines.Sum(line => line.Quantity)),
                Quantity(lines.Sum(line => line.ReturnedQuantity)),
                Quantity(lines.Sum(line => line.Balance)),
            ],
            PrintRowStyle.Total));
        return rows;
    }

    private static List<PrintTableRow> GoodsRows(IReadOnlyList<StorageListGood> goods, bool withLocation)
    {
        var rows = goods
            .Select(good => new PrintTableRow(withLocation
                ?
                [
                    good.UniqueNumber.ToString(CultureInfo.InvariantCulture),
                    good.LabelNumber?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                    good.Description,
                    good.Owner,
                    good.LocationPath,
                    Quantity(good.Quantity),
                ]
                :
                [
                    good.UniqueNumber.ToString(CultureInfo.InvariantCulture),
                    good.LabelNumber?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                    good.Description,
                    good.Owner,
                    Quantity(good.Quantity),
                ]))
            .ToList();
        var total = Quantity(goods.Sum(good => good.Quantity));
        var count = $"Anzahl {goods.Count.ToString(CultureInfo.InvariantCulture)}";
        rows.Add(new PrintTableRow(
            withLocation
                ? [count, string.Empty, string.Empty, string.Empty, string.Empty, total]
                : [count, string.Empty, string.Empty, string.Empty, total],
            PrintRowStyle.Total));
        return rows;
    }

    private static List<PrintTableRow> RentJournalRows(IReadOnlyList<StorageListRentEntry> entries) =>
        entries
            .Select(entry => new PrintTableRow(
            [
                Date(entry.ValueDate),
                entry.ItemName.Length > 0 ? entry.ItemName : entry.ItemNumber,
                RentMoveName(entry.MoveType),
                Quantity(entry.Quantity),
                entry.Text,
            ]))
            .ToList();

    private static List<PrintTableRow> GoodsJournalRows(IReadOnlyList<StorageListGoodsEntry> entries) =>
        entries
            .Select(entry => new PrintTableRow(
            [
                Date(entry.ValueDate),
                entry.LabelNumber?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                entry.Description,
                StorageTexts.MovementName(entry.Movement),
                Quantity(entry.Quantity),
                entry.FromPath,
                entry.ToPath,
            ]))
            .ToList();
}
