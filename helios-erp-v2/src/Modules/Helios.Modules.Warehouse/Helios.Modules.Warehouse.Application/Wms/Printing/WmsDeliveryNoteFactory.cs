using System.Globalization;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Printing;
using Helios.Modules.Warehouse.Application.Rental.Transfers;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Printing.Ports;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Warehouse.Application.Wms.Printing;

/// <summary>
/// Lieferschein WMS als Druckdokument (WR-M50 bis WR-M59; Vorlage <c>RPT/MaterialscheinWMS.lst:176-8250</c>), rein und
/// getestet; auch für die Bestätigungen des Portals (Varianten 2 bis 4).
/// </summary>
public static class WmsDeliveryNoteFactory
{
    /// <summary>Satz unter dem Wunschdatum (<c>MaterialscheinWMS.lst:2762</c>).</summary>
    public const string DesiredDateNotice =
        "Achtung, Wunschdatum entspricht nicht zwingend dem Lieferdatum. Bitte Avisierung per Kalendereinladung beachten.";

    /// <summary>Legende der Typen (Fuss der Vorlage).</summary>
    public const string Legend = "L = Lieferung, LN = Lieferung Neumobiliar, R = Rücknahme, E = Entsorgung, S = Service, T = Transport";

    /// <summary>Unterschriftslinie der drei Spalten.</summary>
    public const string SignatureLine = "_________________________";

    /// <summary>Art der Ladeadresse (sonst Lieferadresse, WR-M53).</summary>
    public const int LoadingAddressKind = 1;

    private static readonly string _dottedLine = new('.', 110);

    /// <summary>
    /// Baut den Lieferschein: Kopf (Dossier, Auftrag, Sachbearbeiter, Auftraggeber, Bestellung), Titel, Adressen,
    /// Wunschdatum mit Hinweis, Zeitrahmen, Bemerkung, Instruktionen, Positionen (WR-M52), Unterschriften (WR-M59),
    /// Bemerkungszeile, Ausstelldatum/Kontakt/Telefon, Legende. Kopf und Fuss des Lagerkunden ersetzen die des
    /// Drucklayouts (WR-M56); ohne Layout A4 hoch.
    /// </summary>
    public static PrintDocument Build(WmsDeliveryNotePaper paper, WmsDeliveryNoteVariant variant, WarehousePrintLayout? layout, DateOnly printDate)
    {
        ArgumentNullException.ThrowIfNull(paper);
        var task = paper.Task;
        var title = WmsPrintRules.DeliveryNoteTitle(variant, task.IsShownInScheduling);
        var reference = WmsPrintRules.TaskReference(task.OrderNumber, task.TaskNumber);

        var info = new List<PrintInfoLine>();
        Add(info, string.Empty, RentTransferRules.DossierNumber(task.DossierNumber));
        Add(info, string.Empty, reference);
        Add(info, "Sachbearbeiter/Tel.", JoinComma(task.ResponsibleName, task.ResponsiblePhone));
        Add(info, "Auftraggeber", task.OrderingPartyName);
        Add(info, "Bestellung", task.OrderTitle);

        var blocks = new List<PrintBlock> { new PrintHeading(title, 1) };
        AddAddresses(blocks, task.Addresses);

        var schedule = new List<PrintInfoLine>();
        Add(schedule, "Wunschdatum", WmsPrintRules.DesiredDate(task.DateFrom, task.DateTo, printDate, paper.Language));
        schedule.Add(new PrintInfoLine(string.Empty, DesiredDateNotice));
        Add(schedule, "Zeitrahmen", WmsPrintRules.TimeFrame(task.DepotTimeFrom, task.CustomerTimeFrom, task.DateTimeText));
        blocks.Add(new PrintKeyValues(schedule));

        if (!RichText.IsEmpty(task.RemarkRichText))
        {
            blocks.Add(new PrintHeading("Bemerkung", 3));
            blocks.Add(new PrintRichText(task.RemarkRichText));
        }

        if (!string.IsNullOrWhiteSpace(task.Instruction))
        {
            blocks.Add(new PrintKeyValues([new PrintInfoLine("Instruktionen", task.Instruction.Trim())]));
        }

        AddPositions(blocks, paper.Lines);
        AddClosing(blocks, CompanyOf(layout));

        var footer = new List<PrintInfoLine> { new("Ausstelldatum", WarehouseListFormat.Date(printDate)) };
        Add(footer, "Kontakt", task.ContactName);
        Add(footer, "Telefon", task.ContactPhone);
        blocks.Add(new PrintKeyValues(footer));
        blocks.Add(new PrintKeyValues([new PrintInfoLine("Legende", Legend)]));

        var document = new PrintDocument
        {
            Title = $"{title} {reference}".Trim(),
            Language = string.IsNullOrWhiteSpace(paper.Language) ? "de" : paper.Language.Trim().ToLowerInvariant(),
            Info = info,
            Blocks = blocks,
        };
        return WithLayout(document, layout, paper.Client);
    }

    /// <summary>Die gedruckten Zeilen (WR-M52): Kundenartikel und Positionen der Gruppenarten 1 und 3 ohne Lagermiete, nach Bezeichnung.</summary>
    public static IReadOnlyList<WmsDeliveryNoteLine> PrintedLines(IEnumerable<WmsDeliveryNoteLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return lines
            .Where(line => line.IsClientItem || (line.GroupTypeNumber is 1 or 3 && !line.IsWarehouseRent))
            .OrderBy(line => line.ItemName ?? string.Empty, WarehouseListFormat.NameOrder)
            .ThenBy(line => line.ItemNumber ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Dateiname der Ablage: «Lieferschein-300-00001-M1.pdf» (WR-M57).</summary>
    public static string FileName(int orderNumber, int taskNumber) =>
        WarehouseListFormat.FileName("Lieferschein", WmsPrintRules.TaskReference(orderNumber, taskNumber));

    /// <summary>
    /// Dateiname der Bestätigung wie im Original (<c>clsWMSApiAccount.cs:1099-1118</c>): «‹Firma› Auftragsbestaetigung_
    /// ‹TT.MM.JJJJ›_‹Auftrag›-A‹Etappe›.pdf» (Reservations-, Aenderungsbestaetigung); ohne Firma ohne Vorsatz.
    /// </summary>
    public static string ConfirmationFileName(WmsDeliveryNoteVariant variant, string? company, DateOnly date, int orderNumber, int taskNumber)
    {
        var kind = variant switch
        {
            WmsDeliveryNoteVariant.ReservationConfirmation => "Reservationsbestaetigung",
            WmsDeliveryNoteVariant.ChangeConfirmation => "Aenderungsbestaetigung",
            _ => "Auftragsbestaetigung",
        };
        var number = WarehouseListFormat.OrderNumber(orderNumber);
        var name = string.Create(CultureInfo.InvariantCulture, $"{kind}_{date:dd.MM.yyyy}_{number}-A{taskNumber}");
        var prefix = Clean(company);
        return prefix.Length == 0 ? $"{name}.pdf" : $"{prefix} {name}.pdf";
    }

    /// <summary>Firmenname des Drucklayouts: der Absender bis zum ersten Komma oder «·» (WR-M59); ohne Layout leer.</summary>
    public static string CompanyOf(WarehousePrintLayout? layout)
    {
        var sender = layout?.Letterhead?.SenderLine?.Trim() ?? string.Empty;
        var end = sender.IndexOfAny([',', '\x00B7', '\n']);
        return (end < 0 ? sender : sender[..end]).Trim();
    }

    private static void AddAddresses(List<PrintBlock> blocks, IReadOnlyList<WmsPaperAddress>? addresses)
    {
        var lines = (addresses ?? [])
            .Select(address => new PrintInfoLine(address.Kind == LoadingAddressKind ? "Ladeadresse" : "Lieferadresse", AddressLine(address)))
            .Where(line => line.Value.Length > 0)
            .ToList();
        if (lines.Count > 0)
        {
            blocks.Add(new PrintKeyValues(lines));
        }
    }

    /// <summary>WR-M53: «PLZ, Ort, Strasse» nur mit gesetzten Teilen.</summary>
    private static string AddressLine(WmsPaperAddress address) => JoinComma(address.PostalCode, address.City, address.Street);

    private static void AddPositions(List<PrintBlock> blocks, IReadOnlyList<WmsDeliveryNoteLine>? lines)
    {
        var printed = PrintedLines(lines ?? []);
        if (printed.Count == 0)
        {
            blocks.Add(new PrintKeyValues([new PrintInfoLine("Positionen", "keine")]));
            return;
        }

        var rows = printed
            .Select(line => new PrintTableRow(
            [
                WmsPrintRules.OrderTypeLetter(line.OrderType, line.OrderTypeText),
                (line.ItemNumber ?? string.Empty).Trim(),
                Description(line),
                line.Quantity == 0m ? string.Empty : WarehouseListFormat.Quantity(line.Quantity),
            ]))
            .ToList();
        blocks.Add(new PrintTable(
            [
                new PrintTableColumn("Typ", 12),
                new PrintTableColumn("Artikel", 38),
                new PrintTableColumn("Bezeichnung", 0),
                new PrintTableColumn("Menge", 22, PrintAlignment.Right),
            ],
            rows));
    }

    /// <summary>Bezeichnung, darunter «Raum: ‹Raum›», wenn ein Raum gesetzt ist.</summary>
    private static string Description(WmsDeliveryNoteLine line)
    {
        var name = (line.ItemName ?? string.Empty).Trim();
        var room = (line.Room ?? string.Empty).Trim();
        return room.Length == 0 ? name : $"{name}\nRaum: {room}";
    }

    /// <summary>WR-M59: «Absender» · Firmenname · «Empfänger», je mit Linie und «Datum - Unterschrift»; danach die Bemerkungszeile.</summary>
    private static void AddClosing(List<PrintBlock> blocks, string company)
    {
        const string cell = "\n\n" + SignatureLine + "\nDatum - Unterschrift";
        blocks.Add(new PrintSpacer(6));
        blocks.Add(new PrintTable(
            [new PrintTableColumn("Absender", 0), new PrintTableColumn(company, 0), new PrintTableColumn("Empfänger", 0)],
            [new PrintTableRow([cell, cell, cell])],
            RepeatHeaderOnEachPage: false));
        blocks.Add(new PrintKeyValues([new PrintInfoLine("Bemerkung", _dottedLine)]));
    }

    private static PrintDocument WithLayout(PrintDocument document, WarehousePrintLayout? layout, WmsClientPaperFacts? client)
    {
        var applied = layout?.ApplyTo(document) ?? document;
        var header = client?.HeaderRichText ?? string.Empty;
        var footer = client?.FooterRichText ?? string.Empty;
        var hasHeader = !RichText.IsEmpty(header);
        var hasFooter = !RichText.IsEmpty(footer);
        if (!hasHeader && !hasFooter)
        {
            return applied;
        }

        var letterhead = applied.Letterhead ?? new PrintLetterhead();
        return applied with
        {
            Letterhead = letterhead with
            {
                HeaderRichText = hasHeader ? header : letterhead.HeaderRichText,
                FooterRichText = hasFooter ? footer : letterhead.FooterRichText,
            },
        };
    }

    private static void Add(List<PrintInfoLine> lines, string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            lines.Add(new PrintInfoLine(label, value.Trim()));
        }
    }

    private static string JoinComma(params string?[] parts) =>
        string.Join(", ", parts.Where(part => !string.IsNullOrWhiteSpace(part)).Select(part => part!.Trim()));

    private static string Clean(string? text)
    {
        var invalid = new HashSet<char>(Path.GetInvalidFileNameChars()) { '/', '\\', ':', '*', '?', '"', '<', '>', '|' };
        var cleaned = new string((text ?? string.Empty).Select(character => invalid.Contains(character) || char.IsControl(character) ? ' ' : character).ToArray());
        return string.Join(' ', cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }
}
