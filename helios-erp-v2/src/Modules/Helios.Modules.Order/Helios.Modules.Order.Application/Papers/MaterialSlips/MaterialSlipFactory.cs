using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Domain.Papers;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Order.Application.Papers.MaterialSlips;

/// <summary>
/// Stellt das Formular «Materialschein» als <see cref="PrintDocument"/> zusammen (Entwurf Materialschein
/// 4.2, Reihenfolge wie <c>Materialschein.lst</c>): Rüst- und Lieferschein einer Etappe und den leeren
/// Schein. Ohne Adressfenster (das Formular ist ein Arbeitspapier, N-05); der Briefkopf kommt aus dem
/// Drucklayout (<see cref="OrderPaperBuilder"/>). Reine Funktion: liest nur, was übergeben wird.
/// </summary>
/// <remarks>
/// Aufbau: Infozeilen (Dossier-Nr. und Nummer ohne Beschriftung, Sachbearbeiter/Tel., Auftraggeber,
/// Referenz, Ausstelldatum, Kontakt, Telefon, Formular), Titel (MS-06), Transportgut mit Volumen,
/// alle Adressen der Etappe (N-02), Ausführung (MS-08 bis MS-10), Material zweispaltig «Liefern · Retour
/// · Artikel» (MS-05, N-04), Unterschriften «Absender», Firmenname, «Empfänger», «Bemerkung». Die
/// Seitenzahl «Seite n/m» druckt der Briefkopf.
/// </remarks>
public static class MaterialSlipFactory
{
    /// <summary>Dateiname des leeren Scheins.</summary>
    public const string BlankFileName = "Materialschein-leer.pdf";

    private const double DeliverWidthMm = 14;
    private const double ReturnWidthMm = 12;

    /// <summary>Punktlinie hinter «Bemerkung» (Original <c>Materialschein.lst:7048</c>).</summary>
    private static readonly string _dottedLine = new('.', 110);

    /// <summary>
    /// Rüst- oder Lieferschein einer Etappe (<paramref name="source"/> mit <see cref="OrderPaperKind.PickingSlip"/>
    /// oder <see cref="OrderPaperKind.DeliveryNote"/> und genau einer Etappe).
    /// </summary>
    /// <param name="source">Die Daten des Papiers.</param>
    /// <param name="signatures">Unterschriften der Rückdatei (Paket X6); ohne: leere Felder zum Unterschreiben.</param>
    /// <exception cref="ArgumentException">Kein Materialschein oder nicht genau eine Etappe.</exception>
    public static OrderPaperDocument Build(OrderPaperSource source, MaterialSlipSignatures? signatures = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        var variant = MaterialSlipVariants.From(source.Kind)
            ?? throw new ArgumentException("Das Papier ist kein Materialschein.", nameof(source));
        if (source.Tasks.Count != 1)
        {
            throw new ArgumentException("Ein Materialschein braucht genau eine Etappe.", nameof(source));
        }

        var order = source.Order;
        var task = source.Tasks[0];
        var settings = source.MaterialSlipSettings ?? MaterialSlipSettings.Original;
        var orderNumber = OrderNumbering.Format(order.Number);
        var slipNumber = MaterialSlipRules.SlipNumber(orderNumber, task.Task.Number);
        var title = MaterialSlipRules.Title(variant, task.Task.IsReturn);

        // MS-07: Referenz nur, wenn der Referenzauftrag zu einem anderen Dossier gehört (der Lader setzt dann SourceDossierNumber).
        var hasReference = !string.IsNullOrWhiteSpace(source.SourceDossierNumber);
        var referenceSlip = hasReference && source.SourceOrderNumber is { } referenceNumber
            ? MaterialSlipRules.SlipNumber(OrderNumbering.Format(referenceNumber), task.Task.Number)
            : null;
        var dossierLine = MaterialSlipRules.WithReference(source.DossierNumber ?? string.Empty, hasReference ? source.SourceDossierNumber : null);

        var info = new List<PrintInfoLine>();
        AddInfo(info, string.Empty, dossierLine);
        AddInfo(info, string.Empty, MaterialSlipRules.WithReference(slipNumber, referenceSlip));
        AddInfo(info, "Sachbearbeiter/Tel.", Clerk(source));
        AddInfo(info, "Auftraggeber", Principal(source));
        AddInfo(info, "Referenz", order.CustomerReference);
        AddInfo(info, "Ausstelldatum", OrderPaperFormat.Date(source.PrintedOn));
        AddInfo(info, "Kontakt", order.Contact1);
        AddInfo(info, "Telefon", order.Phone1);
        AddForm(info, settings);

        var blocks = new List<PrintBlock> { new PrintHeading(title) };
        AddFreight(blocks, task.Task);
        AddAddresses(blocks, task.Addresses);
        AddExecution(blocks, task.Task);
        var lines = MaterialSlipLayout.Lines(variant, source.ShowOrderedQuantity, task.Positions);
        AddMaterial(blocks, lines, lines.Count == 0 ? EmptyText(variant, source.ShowOrderedQuantity) : null);
        AddClosing(blocks, settings, signatures);

        var document = new PrintDocument
        {
            Title = $"{title} {slipNumber}".Trim(),
            Language = OrderLanguages.Normalize(order.Language),
            Address = null,
            Info = info,
            Blocks = blocks,
        };

        return new OrderPaperDocument(document, OrderPaperFormat.FileName($"{OrderPaperKinds.Title(source.Kind)}-{slipNumber}.pdf"), []);
    }

    /// <summary>
    /// Der leere Schein ohne Auftrag (MS-11, 4.2 «Leerer Schein»): dieselbe Ordnung mit leeren Werten zum
    /// Ausfüllen von Hand, genau eine leere «Ladeadresse» und «Abladeadresse», Material aus dem Katalog
    /// ohne Mengen; Titel «Material».
    /// </summary>
    /// <param name="items">Der Katalog (Artikel mit «drucken auf Materialschein (leer)»).</param>
    /// <param name="settings">Formular und Firmenname.</param>
    /// <param name="printedOn">Ausstelldatum.</param>
    public static OrderPaperDocument BuildBlank(IReadOnlyList<MaterialSlipCatalogItem> items, MaterialSlipSettings settings, DateOnly printedOn)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(settings);
        var title = MaterialSlipRules.Title(MaterialSlipVariant.Blank, isReturn: false);

        var info = new List<PrintInfoLine>
        {
            new("Sachbearbeiter/Tel.", string.Empty),
            new("Auftraggeber", string.Empty),
            new("Referenz", string.Empty),
            new("Ausstelldatum", OrderPaperFormat.Date(printedOn)),
            new("Kontakt", string.Empty),
            new("Telefon", string.Empty),
        };
        AddForm(info, settings);

        var blocks = new List<PrintBlock>
        {
            new PrintHeading(title),
            new PrintKeyValues([new PrintInfoLine("Transportgut", "\n")]),
            new PrintKeyValues(
            [
                new PrintInfoLine(OrderPaperFactory.AddressKindLabel(OrderTaskAddressKinds.Loading), "\n"),
                new PrintInfoLine(OrderPaperFactory.AddressKindLabel(OrderTaskAddressKinds.Unloading), "\n"),
            ]),
            new PrintKeyValues(
            [
                new PrintInfoLine("Ausführungsdatum", string.Empty),
                new PrintInfoLine("Zeitrahmen", string.Empty),
                new PrintInfoLine("Dauer", string.Empty),
            ]),
        };
        var lines = MaterialSlipLayout.CatalogueLines(items);
        AddMaterial(blocks, lines, lines.Count == 0 ? "Keine Artikel mit «drucken auf Materialschein (leer)»." : null);
        AddClosing(blocks, settings, signatures: null);

        var document = new PrintDocument
        {
            Title = title,
            Language = "de",
            Address = null,
            Info = info,
            Blocks = blocks,
        };
        return new OrderPaperDocument(document, BlankFileName, []);
    }

    /// <summary>
    /// Die Positionen, die der Schein druckt (MS-01, MS-02), in der Reihenfolge des Scheins: Grundlage des
    /// Vermerks (V-01, V-02). Andere Papiere: keine.
    /// </summary>
    public static IReadOnlyList<OrderPosition> PrintedPositions(OrderPaperSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (MaterialSlipVariants.From(source.Kind) is not { } variant)
        {
            return [];
        }

        return MaterialSlipLayout
            .Printed(variant, source.ShowOrderedQuantity, source.Tasks.SelectMany(task => task.Positions))
            .Select(entry => entry.Position)
            .ToList();
    }

    // ---------------------------------------------------------------------------------------
    // Kopf
    // ---------------------------------------------------------------------------------------

    /// <summary>«Sachbearbeiter/Tel.»: Name und Telefon des Sachbearbeiters des Auftrags.</summary>
    private static string Clerk(OrderPaperSource source)
    {
        var responsible = source.Order.ResponsibleUserId;
        if (responsible is not { } userId || !source.Names.Users.TryGetValue(userId, out var person))
        {
            return string.Empty;
        }

        return JoinComma(person.DisplayName, person.Phone);
    }

    /// <summary>
    /// «Auftraggeber»: Name, Vorname der Auftragsadresse (Original <c>strName + ', ' + strFirstName</c>);
    /// ohne Auftragsadresse die Adresse des Debitors (An-05), sonst sein Name.
    /// </summary>
    private static string Principal(OrderPaperSource source)
    {
        if (source.RecipientAddressId is { } addressId && source.Names.Addresses.TryGetValue(addressId, out var address))
        {
            var name = JoinComma(address.Name, address.FirstName);
            if (name.Length > 0)
            {
                return name;
            }
        }

        return source.CustomerName?.Trim() ?? string.Empty;
    }

    /// <summary>MS-12: Formularnummer und darunter der Ausgabestand, ohne Beschriftung.</summary>
    private static void AddForm(List<PrintInfoLine> info, MaterialSlipSettings settings)
    {
        AddInfo(info, string.Empty, settings.FormNumber);
        AddInfo(info, string.Empty, settings.FormEdition);
    }

    // ---------------------------------------------------------------------------------------
    // Inhalt
    // ---------------------------------------------------------------------------------------

    /// <summary>Transportgut: der formatierte Text der Etappe, darunter das Volumen (F-Ms-01: immer aus der Etappe).</summary>
    private static void AddFreight(List<PrintBlock> blocks, OrderTask task)
    {
        var hasFreight = !RichText.IsEmpty(task.Freight);
        var hasVolume = !string.IsNullOrWhiteSpace(task.Volume);
        if (!hasFreight && !hasVolume)
        {
            return;
        }

        blocks.Add(new PrintHeading("Transportgut", 3));
        if (hasFreight)
        {
            blocks.Add(new PrintRichText(task.Freight));
        }

        if (hasVolume)
        {
            blocks.Add(new PrintKeyValues([new PrintInfoLine("Volumen", task.Volume.Trim())]));
        }
    }

    /// <summary>
    /// Alle Adressen der Etappe (N-02, F-Ms-12: das Kennzeichen «Materialschein» wirkt nicht), je
    /// «Ladeadresse» oder «Abladeadresse» mit den gesetzten Angaben in der Reihenfolge des Originals.
    /// </summary>
    private static void AddAddresses(List<PrintBlock> blocks, IReadOnlyList<OrderTaskAddress> addresses)
    {
        var lines = addresses
            .Where(address => !address.IsDeleted)
            .OrderBy(address => address.SortOrder)
            .Select(address => new PrintInfoLine(AddressLabel(address.Kind), AddressText(address)))
            .Where(line => line.Value.Length > 0)
            .ToList();
        if (lines.Count > 0)
        {
            blocks.Add(new PrintKeyValues(lines));
        }
    }

    /// <summary>«Ladeadresse» für die Art 1, jede andere Art «Abladeadresse» (<c>Materialschein.lst</c>: <c>intType = 1</c>).</summary>
    private static string AddressLabel(int kind) =>
        OrderPaperFactory.AddressKindLabel(kind == OrderTaskAddressKinds.Loading ? OrderTaskAddressKinds.Loading : OrderTaskAddressKinds.Unloading);

    /// <summary>
    /// Text einer Adresse wie im Original: PLZ Ort, Strasse, Zusatz, Name Vorname, Firma, Stockwerk,
    /// Distanz, Lift; die Bemerkung auf einer neuen Zeile; danach Telefon 1, Telefon 2, Mobil. Leere
    /// Angaben entfallen.
    /// </summary>
    internal static string AddressText(OrderTaskAddress address)
    {
        var first = JoinComma(
            JoinWords(address.Zip, address.City),
            address.Street,
            address.AddressLine2,
            JoinWords(address.Name, address.FirstName),
            address.Company,
            address.Floor,
            address.Distance,
            address.Elevator);
        var phones = JoinComma(address.Phone1, address.Phone2, address.Mobile);
        var remark = address.Remarks?.Trim() ?? string.Empty;
        if (remark.Length == 0)
        {
            return JoinComma(first, phones);
        }

        var last = JoinComma(remark, phones);
        return first.Length == 0 ? last : $"{first}\n{last}";
    }

    /// <summary>Ausführung: Datum (MS-08), Zeitrahmen (MS-10) und Dauer (MS-09, nur wenn grösser als 0).</summary>
    private static void AddExecution(List<PrintBlock> blocks, OrderTask task)
    {
        var lines = new List<PrintInfoLine>();
        AddInfo(lines, "Ausführungsdatum", MaterialSlipRules.ExecutionDate(task.DateFrom, task.DateTo));
        AddInfo(lines, "Zeitrahmen", MaterialSlipRules.TimeFrame(task.DepotTimeFrom, task.CustomerTimeFrom, task.DateTimeText));
        if (MaterialSlipRules.DurationHours(task.DepotTimeFrom, task.DepotTimeTo, task.BreakHours) is { } hours)
        {
            AddInfo(lines, "Dauer", $"ca. {OrderPaperFormat.Amount(hours)} Std.");
        }

        if (lines.Count > 0)
        {
            blocks.Add(new PrintKeyValues(lines));
        }
    }

    /// <summary>Text, wenn ein Schein keine Zeile hat (das Original druckt dann eine leere Tabelle).</summary>
    private static string EmptyText(MaterialSlipVariant variant, bool showOrderedQuantity) =>
        variant == MaterialSlipVariant.Delivery && !showOrderedQuantity
            ? "Keine Positionen mit Liefermenge (Verkauf und Miete)."
            : "Keine Positionen der Arten Verkauf und Miete.";

    /// <summary>
    /// Material: Tabelle mit zwei Hälften «Liefern · Retour · Artikel» (14 · 12 · Rest mm), «Retour» leer
    /// zum Ausfüllen; Zeilen nach MS-05 gepaart, eine Menge 0 bleibt leer.
    /// </summary>
    private static void AddMaterial(List<PrintBlock> blocks, IReadOnlyList<MaterialSlipLine> lines, string? emptyText)
    {
        var rows = MaterialSlipLayout.Pair(lines)
            .Select(row => new PrintTableRow(
            [
                Quantity(row.Left), string.Empty, row.Left?.ItemText ?? string.Empty,
                Quantity(row.Right), string.Empty, row.Right?.ItemText ?? string.Empty,
            ]))
            .ToList();
        blocks.Add(new PrintTable(
            [
                new("Liefern", DeliverWidthMm, PrintAlignment.Right),
                new("Retour", ReturnWidthMm, PrintAlignment.Right),
                new("Artikel", 0),
                new("Liefern", DeliverWidthMm, PrintAlignment.Right),
                new("Retour", ReturnWidthMm, PrintAlignment.Right),
                new("Artikel", 0),
            ],
            rows));
        if (rows.Count == 0 && emptyText is not null)
        {
            blocks.Add(new PrintKeyValues([new PrintInfoLine(string.Empty, emptyText)]));
        }
    }

    private static string Quantity(MaterialSlipLine? line) =>
        line?.Quantity is { } quantity && quantity != 0m ? OrderPaperFormat.Number(quantity) : string.Empty;

    /// <summary>
    /// Abschluss: «Absender», Firmenname (MS-12; leer = ohne Beschriftung) und «Empfänger» als
    /// dreispaltige Tabelle mit je einem Feld zum Unterschreiben; mit Unterschriften (X6) untereinander
    /// mit Bild und Name. Danach «Bemerkung» mit Punktlinie.
    /// </summary>
    private static void AddClosing(List<PrintBlock> blocks, MaterialSlipSettings settings, MaterialSlipSignatures? signatures)
    {
        var company = settings.CompanyName?.Trim() ?? string.Empty;
        blocks.Add(new PrintSpacer(4));
        if (signatures is null)
        {
            // Zwei Zeilen Platz (rund 10 mm) zum Unterschreiben je Spalte.
            blocks.Add(new PrintTable(
                [new("Absender", 0), new(company, 0), new("Empfänger", 0)],
                [new PrintTableRow(["\n", "\n", "\n"])],
                RepeatHeaderOnEachPage: false));
        }
        else
        {
            blocks.Add(new PrintSignature(JoinLines("Absender", signatures.SenderName), signatures.SenderImage));
            if (company.Length > 0)
            {
                blocks.Add(new PrintSignature(company));
            }

            blocks.Add(new PrintSignature(JoinLines("Empfänger", signatures.RecipientName), signatures.RecipientImage));
        }

        blocks.Add(new PrintKeyValues([new PrintInfoLine("Bemerkung", _dottedLine)]));
    }

    // ---------------------------------------------------------------------------------------
    // Text
    // ---------------------------------------------------------------------------------------

    private static void AddInfo(List<PrintInfoLine> lines, string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            lines.Add(new PrintInfoLine(label, value.Trim()));
        }
    }

    private static string JoinWords(params string?[] parts) =>
        string.Join(' ', parts.Where(part => !string.IsNullOrWhiteSpace(part)).Select(part => part!.Trim()));

    private static string JoinComma(params string?[] parts) =>
        string.Join(", ", parts.Where(part => !string.IsNullOrWhiteSpace(part)).Select(part => part!.Trim()));

    private static string JoinLines(params string?[] parts) =>
        string.Join('\n', parts.Where(part => !string.IsNullOrWhiteSpace(part)).Select(part => part!.Trim()));
}
