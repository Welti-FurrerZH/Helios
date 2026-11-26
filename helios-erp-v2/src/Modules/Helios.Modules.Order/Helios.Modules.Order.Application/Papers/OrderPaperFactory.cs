using System.Globalization;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Pricing;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Order.Application.Papers;

/// <summary>Ein zusammengestelltes Papier, noch ohne Briefkopf.</summary>
/// <param name="Document">Das Druckdokument.</param>
/// <param name="FileName">Vorgeschlagener Dateiname, z. B. «Auftragsschein-300-00001-M1.pdf».</param>
/// <param name="Unresolved">Platzhalter der Texte, die sich nicht ersetzen liessen (sie stehen im PDF, wie sie sind).</param>
public sealed record OrderPaperDocument(PrintDocument Document, string FileName, IReadOnlyList<string> Unresolved);

/// <summary>
/// Stellt die Auftragspapiere als <see cref="PrintDocument"/> zusammen (Entwurf Auftrag 5.9, Paket 7;
/// <c>docs/druck/druckgrundlage.md</c>): <see cref="PrintInfoLine"/> für Nummern und Datum,
/// <see cref="PrintKeyValues"/> für Etappe und Kontakt, <see cref="PrintTable"/> für Adressen,
/// Positionen und Ressourcen, <see cref="PrintRichText"/> für die formatierten Texte. Reine Funktion:
/// liest nur, was in <see cref="OrderPaperSource"/> steht, und rechnet keine Beträge.
/// </summary>
/// <remarks>
/// <para>
/// Inhalt nach Entwurf 5.9 (laut A09 4.1, 4.3): Auftragsschein mit Kopf, Etappe, Lade- und
/// Abladeadressen, Mitarbeitern und Fahrzeugen mit Funktion, Zusammenzug der bestellten Leistungen
/// (Positionen der Art Dienstleistung) und Volumen der Verkehrsträger; Rüst- und Lieferschein mit
/// den Positionen der Arten Verkauf und Miete und den Adressen mit Kennzeichen «Materialschein»;
/// Auftragsbestätigung wie die Offerte mit Kopftexten, Positionen je Art, Optionen getrennt,
/// Verkehrsträgern und Zusammenzug mit MwSt.
/// </para>
/// <para>
/// Beschriftungen in Deutsch (Arbeitssprache, Reg. C-010); Beschriftungen in der Sprache des
/// Auftrags folgen mit der Druckvorlage des Auftrags. In Fremdwährung stehen Preise und Beträge der
/// Bestätigung in ihr; die MwSt. rechnet der Rechenkern nur in Hauswährung und steht dann nicht da.
/// </para>
/// </remarks>
public static class OrderPaperFactory
{
    private const double QuantityWidthMm = 16;
    private const double FactorWidthMm = 22;
    private const double PriceWidthMm = 26;
    private const double AmountWidthMm = 28;
    private const double KindWidthMm = 26;
    private const double SmallWidthMm = 18;
    private const double PhoneWidthMm = 28;
    private const double DateWidthMm = 22;
    private const double TimeWidthMm = 24;
    private const double CurrencyWidthMm = 14;
    private const double ItemNumberWidthMm = 22;

    /// <summary>Arten der Positionen auf Rüst- und Lieferschein (Entwurf 5.9: Verkauf und Miete).</summary>
    private static readonly IReadOnlyList<(string Label, PriceLineKind[] Kinds)> _materialGroups =
    [
        ("Verkauf", [PriceLineKind.Sales]),
        ("Miete", [PriceLineKind.Rent, PriceLineKind.WarehouseRent]),
    ];

    /// <summary>Baut das Papier.</summary>
    /// <exception cref="ArgumentException">Ein Papier je Etappe ohne genau eine Etappe.</exception>
    public static OrderPaperDocument Build(OrderPaperSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var isTaskPaper = OrderPaperKinds.IsTaskPaper(source.Kind);
        if (isTaskPaper && source.Tasks.Count != 1)
        {
            throw new ArgumentException("Ein Papier je Etappe braucht genau eine Etappe.", nameof(source));
        }

        var order = source.Order;
        var title = OrderPaperKinds.Title(source.Kind);
        var number = OrderNumbering.Format(order.Number);
        var task = isTaskPaper ? source.Tasks[0] : null;
        var reference = task is null ? number : string.Create(CultureInfo.InvariantCulture, $"{number}-M{task.Task.Number}");
        var unresolved = new List<string>();

        var blocks = source.Kind switch
        {
            OrderPaperKind.OrderSlip => OrderSlip(source, task!),
            OrderPaperKind.PickingSlip or OrderPaperKind.DeliveryNote => MaterialSlip(source, task!),
            _ => Confirmation(source, unresolved),
        };

        var document = new PrintDocument
        {
            Title = $"{title} {reference}".Trim(),
            Language = OrderLanguages.Normalize(order.Language),
            Address = Recipient(source),
            Info = Info(source, task),
            Blocks = blocks,
        };

        return new OrderPaperDocument(
            document,
            OrderPaperFormat.FileName($"{title}-{reference}.pdf"),
            unresolved.Distinct(StringComparer.Ordinal).ToList());
    }

    // ---------------------------------------------------------------------------------------
    // Kopf: Adressfenster und Infozeilen
    // ---------------------------------------------------------------------------------------

    /// <summary>Kundenadresse im Adressfenster; ohne Adresse der Name des Debitors, sonst nichts.</summary>
    internal static PrintAddressBlock? Recipient(OrderPaperSource source)
    {
        var names = source.Names;
        if (source.RecipientAddressId is not { } addressId || !names.Addresses.TryGetValue(addressId, out var address))
        {
            return string.IsNullOrWhiteSpace(source.CustomerName) ? null : new PrintAddressBlock([source.CustomerName.Trim()]);
        }

        var lines = new List<string>();
        Add(lines, JoinWords(address.Title, address.FirstName, address.Name));
        var contact = source.Order.CustomerContactId is { } contactId
            ? address.Contacts.FirstOrDefault(candidate => candidate.Id == contactId)
            : null;
        if (contact is not null)
        {
            Add(lines, contact.DisplayName);
        }

        Add(lines, address.AddressLine1);
        Add(lines, address.AddressLine2);
        Add(lines, address.Street);
        Add(lines, address.PostBox);
        Add(lines, JoinWords(address.Zip, address.City));
        Add(lines, names.ForeignCountryName(address.CountryId).ToUpper(CultureInfo.GetCultureInfo("de-CH")));
        return lines.Count == 0 ? null : new PrintAddressBlock(lines);
    }

    private static List<PrintInfoLine> Info(OrderPaperSource source, OrderPaperTaskSource? task)
    {
        var order = source.Order;
        var names = source.Names;
        var lines = new List<PrintInfoLine>();
        if (task is null)
        {
            AddInfo(lines, "Datum", OrderPaperFormat.Date(source.PrintedOn));
            AddInfo(lines, "Auftrag", OrderNumbering.Format(order.Number));
            AddInfo(lines, "Dossier", source.DossierNumber);
            AddInfo(lines, "Ihre Referenz", order.CustomerReference);
            AddInfo(lines, "Sachbearbeiter", names.UserName(order.ResponsibleUserId));
            if (order.ResponsibleUserId is { } responsible && names.Users.TryGetValue(responsible, out var person))
            {
                AddInfo(lines, "Telefon", person.Phone);
                AddInfo(lines, "E-Mail", person.Email);
            }

            return lines;
        }

        AddInfo(lines, "Auftrag", OrderNumbering.Format(order.Number));
        AddInfo(lines, "Bestellung", task.Task.Number.ToString(CultureInfo.InvariantCulture));
        AddInfo(lines, "Dossier", source.DossierNumber);
        AddInfo(lines, "Referenz-Auftrag", source.SourceOrderNumber is { } sourceNumber ? OrderNumbering.Format(sourceNumber) : null);
        AddInfo(lines, "Datum", OrderPaperFormat.DateRange(task.Task.DateFrom, task.Task.DateTo));
        AddInfo(lines, "Sachbearbeiter", names.UserName(order.ResponsibleUserId));
        AddInfo(lines, "Berater", names.UserName(order.ExternalUserId));
        AddInfo(lines, "Gedruckt", OrderPaperFormat.Date(source.PrintedOn));
        return lines;
    }

    // ---------------------------------------------------------------------------------------
    // Auftragsschein
    // ---------------------------------------------------------------------------------------

    private static List<PrintBlock> OrderSlip(OrderPaperSource source, OrderPaperTaskSource task)
    {
        var order = source.Order;
        var names = source.Names;
        var blocks = new List<PrintBlock> { new PrintHeading(OrderPaperKinds.Title(source.Kind)) };
        AddHeading(blocks, TaskTitle(task.Task), 2);
        AddKeyValues(blocks, TaskLines(task.Task, names));

        // Kunde und Kontakt (Kopf: Kunde, Kontakt, Sachbearbeiter, Berater; Entwurf 5.9).
        var recipient = source.RecipientAddressId is { } addressId && names.Addresses.TryGetValue(addressId, out var address) ? address : null;
        var contact = recipient is not null && order.CustomerContactId is { } contactId
            ? recipient.Contacts.FirstOrDefault(candidate => candidate.Id == contactId)
            : null;
        var customerLines = new List<PrintInfoLine>();
        AddInfo(customerLines, "Name", recipient is not null ? JoinWords(recipient.FirstName, recipient.Name) : source.CustomerName);
        AddInfo(customerLines, "Kontakt", FirstText(contact?.DisplayName, order.Contact1));
        AddInfo(customerLines, "Telefon", FirstText(order.Phone1, contact?.Phone, recipient?.Phone));
        AddInfo(customerLines, "Mobile", FirstText(order.Mobile, contact?.Mobile, recipient?.Mobile));
        AddInfo(customerLines, "2. Kontakt", JoinWords(order.Contact2, order.Phone2));
        AddInfo(customerLines, "Objekt", order.ObjectDescription);
        AddInfo(customerLines, "Volumen", order.Volume);
        if (customerLines.Count > 0)
        {
            AddHeading(blocks, "Kunde", 3);
            blocks.Add(new PrintKeyValues(customerLines));
        }

        AddAddresses(blocks, task.Addresses, names, withDetails: true);
        AddAssignments(blocks, task.Assignments, names);
        AddOrderedServices(blocks, task.Positions);
        AddTaskTexts(blocks, task.Task);
        AddCarrierVolumes(blocks, source.Carriers, names);
        return blocks;
    }

    private static void AddAssignments(List<PrintBlock> blocks, IReadOnlyList<OrderTaskAssignment> assignments, OrderPaperNames names)
    {
        var ordered = assignments
            .Where(assignment => !assignment.IsDeleted)
            .OrderBy(assignment => OrderResourceKinds.IsPerson(assignment.ResourceKind) ? 0 : 1)
            .ThenByDescending(assignment => assignment.IsLeader)
            .ThenBy(assignment => names.ResourceName(assignment.ResourceKind, assignment.ResourceId), StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        if (ordered.Count == 0)
        {
            return;
        }

        AddHeading(blocks, "Mitarbeiter und Fahrzeuge", 3);
        var rows = ordered
            .Select(assignment => new PrintTableRow(
            [
                ResourceKindLabel(assignment.ResourceKind),
                names.ResourceName(assignment.ResourceKind, assignment.ResourceId),
                names.FunctionName(assignment.FunctionId),
                OrderPaperFormat.DateRange(assignment.DateFrom, assignment.DateTo),
                OrderPaperFormat.CompactTimeRange(assignment.DepotTimeFrom, assignment.DepotTimeTo),
                OrderPaperFormat.CompactTimeRange(assignment.CustomerTimeFrom, assignment.CustomerTimeTo),
                assignment.IsLeader ? "Leiter" : string.Empty,
            ]))
            .ToList();
        blocks.Add(new PrintTable(
            [
                new("Art", 22),
                new("Name", 0),
                new("Funktion", 28),
                new("Datum", DateWidthMm),
                new("Depot", TimeWidthMm),
                new("Kunde", TimeWidthMm),
                new(string.Empty, 12),
            ],
            rows));
    }

    /// <summary>Zusammenzug der bestellten Mitarbeiter und Fahrzeuge aus den Positionen der Art Dienstleistung.</summary>
    private static void AddOrderedServices(List<PrintBlock> blocks, IReadOnlyList<OrderPosition> positions)
    {
        var services = positions
            .Where(position => !position.IsDeleted && position.Kind == PriceLineKind.Service)
            .OrderBy(position => position.Sequence)
            .ToList();
        if (services.Count == 0)
        {
            return;
        }

        AddHeading(blocks, "Bestellte Leistungen", 3);
        blocks.Add(new PrintTable(
            [
                new("Menge", QuantityWidthMm, PrintAlignment.Right),
                new("Leistung", 0),
                new("Std.", FactorWidthMm, PrintAlignment.Right),
            ],
            services
                .Select(position => new PrintTableRow(
                [
                    OrderPaperFormat.Number(position.Quantity),
                    position.ItemName,
                    position.IsFlatPrice ? string.Empty : OrderPaperFormat.Number(position.Factor),
                ]))
                .ToList()));
    }

    private static void AddCarrierVolumes(List<PrintBlock> blocks, IReadOnlyList<OrderCarrier> carriers, OrderPaperNames names)
    {
        var shown = carriers.Where(carrier => !carrier.IsDeleted).ToList();
        if (shown.Count == 0)
        {
            return;
        }

        AddHeading(blocks, "Verkehrsträger", 3);
        var rows = shown
            .Select(carrier => new PrintTableRow(
            [
                names.TypeText(OrderTypeGroups.CarrierType, carrier.CarrierTypeNumber),
                carrier.ContainerNo,
                OrderPaperFormat.Number(carrier.VolumeM3),
                OrderPaperFormat.Number(carrier.WeightKg),
            ]))
            .ToList();
        if (shown.Count > 1)
        {
            rows.Add(new PrintTableRow(
                ["Total", string.Empty, OrderPaperFormat.Number(shown.Sum(carrier => carrier.VolumeM3)), OrderPaperFormat.Number(shown.Sum(carrier => carrier.WeightKg))],
                PrintRowStyle.Subtotal));
        }

        blocks.Add(new PrintTable(
            [
                new("Verkehrsträger", 0),
                new("Container Nr.", 34),
                new("Volumen (m³)", 26, PrintAlignment.Right),
                new("Gewicht (kg)", 26, PrintAlignment.Right),
            ],
            rows));
    }

    // ---------------------------------------------------------------------------------------
    // Rüst- und Lieferschein
    // ---------------------------------------------------------------------------------------

    private static List<PrintBlock> MaterialSlip(OrderPaperSource source, OrderPaperTaskSource task)
    {
        var blocks = new List<PrintBlock> { new PrintHeading(OrderPaperKinds.Title(source.Kind)) };
        AddHeading(blocks, TaskTitle(task.Task), 2);
        var lines = new List<PrintInfoLine>();
        AddInfo(lines, "Datum", OrderPaperFormat.DateRange(task.Task.DateFrom, task.Task.DateTo));
        AddInfo(lines, "Zeit", task.Task.DateTimeText);
        AddInfo(lines, "Kunden-Zeit", OrderPaperFormat.TimeRange(task.Task.CustomerTimeFrom, task.Task.CustomerTimeTo));
        AddKeyValues(blocks, lines);

        AddAddresses(blocks, task.Addresses.Where(address => address.PrintOnMaterialSlip).ToList(), source.Names, withDetails: false);

        var rows = new List<PrintTableRow>();
        foreach (var (label, kinds) in _materialGroups)
        {
            var positions = MaterialPositions(task.Positions).Where(position => kinds.Contains(position.Kind)).ToList();
            if (positions.Count == 0)
            {
                continue;
            }

            rows.Add(new PrintTableRow([label, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty], PrintRowStyle.GroupHeader));
            rows.AddRange(positions.Select(position => new PrintTableRow(
            [
                position.ItemNumber,
                position.ItemName,
                OrderPaperFormat.Number(position.Quantity),
                PriceLineKinds.UsesFactor(position.Kind) && !position.IsFlatPrice ? OrderPaperFormat.Number(position.Factor) : string.Empty,
                position.Room,
                position.DeliveredQuantity == 0m ? string.Empty : OrderPaperFormat.Number(position.DeliveredQuantity),
            ])));
        }

        AddHeading(blocks, "Material", 3);
        if (rows.Count == 0)
        {
            blocks.Add(new PrintKeyValues([new PrintInfoLine(string.Empty, "Keine Positionen der Arten Verkauf und Miete.")]));
        }
        else
        {
            blocks.Add(new PrintTable(
                [
                    new("Art.-Nr.", ItemNumberWidthMm),
                    new("Bezeichnung", 0),
                    new("Menge", QuantityWidthMm, PrintAlignment.Right),
                    new("Periode", SmallWidthMm, PrintAlignment.Right),
                    new("Raum", 28),
                    new("geliefert", SmallWidthMm, PrintAlignment.Right),
                ],
                rows));
        }

        // Original: strVolume wird an das Transportgut angehängt (laut A06 4.3).
        if (!RichText.IsEmpty(task.Task.Freight) || !string.IsNullOrWhiteSpace(task.Task.Volume))
        {
            AddHeading(blocks, "Transportgut", 3);
            if (!RichText.IsEmpty(task.Task.Freight))
            {
                blocks.Add(new PrintRichText(task.Task.Freight));
            }

            if (!string.IsNullOrWhiteSpace(task.Task.Volume))
            {
                blocks.Add(new PrintKeyValues([new PrintInfoLine("Volumen", task.Task.Volume)]));
            }
        }

        if (source.Kind == OrderPaperKind.DeliveryNote)
        {
            blocks.Add(new PrintSpacer(8));
            blocks.Add(new PrintSignature("Ware erhalten: Datum und Unterschrift"));
        }

        return blocks;
    }

    /// <summary>Die Positionen der Arten Verkauf und Miete (auch Lagermiete) in der Reihenfolge der Erfassung.</summary>
    internal static IReadOnlyList<OrderPosition> MaterialPositions(IEnumerable<OrderPosition> positions) =>
        positions
            .Where(position => !position.IsDeleted && position.Kind is PriceLineKind.Sales or PriceLineKind.Rent or PriceLineKind.WarehouseRent)
            .OrderBy(position => position.Sequence)
            .ToList();

    // ---------------------------------------------------------------------------------------
    // Auftragsbestätigung
    // ---------------------------------------------------------------------------------------

    private static List<PrintBlock> Confirmation(OrderPaperSource source, List<string> unresolved)
    {
        var order = source.Order;
        var names = source.Names;
        var values = PlaceholderValues(source);
        var foreign = order.HasForeignCurrency;
        var currency = foreign ? source.ForeignCurrencyCode ?? string.Empty : source.HomeCurrencyCode;
        var blocks = new List<PrintBlock> { new PrintHeading(OrderPaperKinds.Title(source.Kind)) };
        AddHeading(blocks, order.Title, 2);
        AddText(blocks, null, order.TextIntroduction, values, unresolved);

        var fixedTasks = source.Tasks.Where(task => !task.Task.IsOption).ToList();
        var optionTasks = source.Tasks.Where(task => task.Task.IsOption).ToList();
        foreach (var task in fixedTasks)
        {
            AddConfirmationTask(blocks, task, order, foreign, names);
        }

        if (optionTasks.Count > 0)
        {
            AddHeading(blocks, "Optionen", 2);
            foreach (var task in optionTasks)
            {
                AddConfirmationTask(blocks, task, order, foreign, names);
            }
        }

        var carriers = source.Carriers.Where(carrier => !carrier.IsDeleted).ToList();
        if (carriers.Count > 0)
        {
            AddHeading(blocks, "Verkehrsträger", 3);
            blocks.Add(new PrintTable(
                [
                    new("Verkehrsträger", 0),
                    new("Volumen (m³)", 26, PrintAlignment.Right),
                    new("Gewicht (kg)", 26, PrintAlignment.Right),
                    new("Abholdatum", DateWidthMm + 4),
                    new("Lieferdatum", DateWidthMm + 4),
                ],
                carriers
                    .Select(carrier => new PrintTableRow(
                    [
                        names.TypeText(OrderTypeGroups.CarrierType, carrier.CarrierTypeNumber),
                        OrderPaperFormat.Number(carrier.VolumeM3),
                        OrderPaperFormat.Number(carrier.WeightKg),
                        OrderPaperFormat.Date(carrier.PickupDate),
                        OrderPaperFormat.Date(carrier.DeliveryDate),
                    ]))
                    .ToList()));
        }

        AddText(blocks, "Transportgut", order.TextFreight, values, unresolved);

        if (source.Amounts is { } amounts)
        {
            AddHeading(blocks, "Zusammenzug", 2);
            blocks.Add(new PrintTable(
                [new(string.Empty, 0), new(string.Empty, CurrencyWidthMm, PrintAlignment.Right), new(string.Empty, AmountWidthMm + 4, PrintAlignment.Right)],
                SummaryRows(source, amounts, foreign, currency),
                RepeatHeaderOnEachPage: false));
        }

        AddText(blocks, "Unsere Leistungen", order.TextOurServices, values, unresolved);
        AddText(blocks, "Ihre Leistungen", order.TextYourServices, values, unresolved);
        AddText(blocks, "Spezielles", order.TextSpecial, values, unresolved);
        AddText(blocks, "Bemerkungen", order.TextRemarks, values, unresolved);
        AddText(blocks, null, order.TextClosing, values, unresolved);

        var responsible = names.UserName(order.ResponsibleUserId);
        if (responsible.Length > 0)
        {
            blocks.Add(new PrintSpacer(6));
            blocks.Add(new PrintSignature(responsible));
        }

        return blocks;
    }

    private static void AddConfirmationTask(List<PrintBlock> blocks, OrderPaperTaskSource task, OrderEntry order, bool foreign, OrderPaperNames names)
    {
        AddHeading(blocks, $"{TaskTitle(task.Task)} – {OrderPaperFormat.DateRange(task.Task.DateFrom, task.Task.DateTo)}", 3);
        if (!RichText.IsEmpty(task.Task.Description))
        {
            blocks.Add(new PrintRichText(task.Task.Description));
        }

        var places = new List<PrintInfoLine>();
        foreach (var address in task.Addresses.Where(address => !address.IsDeleted && address.Kind != OrderTaskAddressKinds.Open).OrderBy(address => address.SortOrder))
        {
            AddInfo(places, AddressKindLabel(address.Kind), string.Join(", ", AddressLines(address, names).Where(line => line.Length > 0)));
        }

        if (places.Count > 0)
        {
            blocks.Add(new PrintKeyValues(places));
        }

        var positions = task.Positions.Where(position => !position.IsDeleted).ToList();
        if (positions.Count == 0)
        {
            return;
        }

        var flat = order.IsFlatRate;
        var columns = flat
            ? new List<PrintTableColumn>
            {
                new("Menge", QuantityWidthMm, PrintAlignment.Right),
                new("Bezeichnung", 0),
                new("Std./Periode", FactorWidthMm, PrintAlignment.Right),
            }
            : new List<PrintTableColumn>
            {
                new("Menge", QuantityWidthMm, PrintAlignment.Right),
                new("Bezeichnung", 0),
                new("Std./Periode", FactorWidthMm, PrintAlignment.Right),
                new("Preis", PriceWidthMm, PrintAlignment.Right),
                new("Betrag", AmountWidthMm, PrintAlignment.Right),
            };

        var rows = new List<PrintTableRow>();
        foreach (var kind in PriceLineKinds.DisplayOrder)
        {
            var ofKind = positions.Where(position => position.Kind == kind).OrderBy(position => position.Sequence).ToList();
            if (ofKind.Count == 0)
            {
                continue;
            }

            rows.Add(new PrintTableRow(Pad([KindLabel(kind)], columns.Count), PrintRowStyle.GroupHeader));
            foreach (var position in ofKind)
            {
                var factor = PriceLineKinds.UsesFactor(kind) && !position.IsFlatPrice ? OrderPaperFormat.Number(position.Factor) : string.Empty;
                string[] cells = flat
                    ? [OrderPaperFormat.Number(position.Quantity), position.ItemName, factor]
                    : [
                        OrderPaperFormat.Number(position.Quantity),
                        position.ItemName,
                        factor,
                        OrderPaperFormat.Amount(foreign ? position.UnitPriceForeign : position.UnitPrice),
                        OrderPaperFormat.Amount(foreign ? position.NetAmountForeign : position.NetAmount),
                    ];
                rows.Add(new PrintTableRow(cells));
            }
        }

        if (!flat)
        {
            var subtotal = positions.Sum(position => foreign ? position.NetAmountForeign : position.NetAmount);
            rows.Add(new PrintTableRow(
                [string.Empty, string.Create(CultureInfo.InvariantCulture, $"Total Bestellung {task.Task.Number}"), string.Empty, string.Empty, OrderPaperFormat.Amount(subtotal)],
                PrintRowStyle.Subtotal));
        }

        blocks.Add(new PrintTable(columns, rows));
    }

    /// <summary>
    /// Zusammenzug: Netto, Rabatt, Total exkl. MwSt. (bzw. Pauschal), MwSt. je Satz, Total inkl. MwSt.,
    /// davon Optionen; in Fremdwährung ohne MwSt., dafür das Total in Hauswährung.
    /// </summary>
    internal static IReadOnlyList<PrintTableRow> SummaryRows(OrderPaperSource source, OrderPaperAmounts amounts, bool foreign, string currency)
    {
        var order = source.Order;
        var prices = amounts.Prices;
        var totals = foreign ? prices.Totals.Foreign : prices.Totals.Home;
        var rows = new List<PrintTableRow>();
        if (order.IsFlatRate)
        {
            rows.Add(new PrintTableRow(["Pauschal exkl. MwSt.", currency, OrderPaperFormat.Amount(totals.Total)]));
        }
        else
        {
            // Netto und Rabatt nur, wenn ein Rabatt abgeht; sonst ist das Netto das Total.
            if (totals.Discount != 0m)
            {
                rows.Add(new PrintTableRow(["Netto", currency, OrderPaperFormat.Amount(totals.Net)]));
                rows.Add(new PrintTableRow(["Rabatt", currency, OrderPaperFormat.Amount(-totals.Discount)]));
            }

            rows.Add(new PrintTableRow(["Total exkl. MwSt.", currency, OrderPaperFormat.Amount(totals.Total)], rows.Count > 0 ? PrintRowStyle.Subtotal : PrintRowStyle.Normal));
        }

        if (foreign)
        {
            rows.Add(new PrintTableRow(
                [string.Create(CultureInfo.InvariantCulture, $"Total in {source.HomeCurrencyCode} (Kurs {order.ExchangeRate.ToString("0.######", CultureInfo.InvariantCulture)})"), source.HomeCurrencyCode, OrderPaperFormat.Amount(prices.Totals.Home.Total)],
                PrintRowStyle.Total));
        }
        else
        {
            foreach (var line in amounts.Vat.Lines)
            {
                rows.Add(new PrintTableRow(
                    [$"MwSt. {OrderPaperFormat.Number(line.RatePercent)} % auf {OrderPaperFormat.Amount(line.BaseAmount)}", currency, OrderPaperFormat.Amount(line.VatAmount)]));
            }

            rows.Add(new PrintTableRow(
                ["Total inkl. MwSt.", currency, OrderPaperFormat.Amount(amounts.Vat.TotalInclVat ?? totals.Total + amounts.Vat.VatAmount)],
                PrintRowStyle.Total));
        }

        var options = foreign ? prices.OptionTotals.Foreign : prices.OptionTotals.Home;
        if (options.Total != 0m)
        {
            rows.Add(new PrintTableRow(["davon Optionen (exkl. MwSt.)", currency, OrderPaperFormat.Amount(options.Total)]));
        }

        return rows;
    }

    /// <summary>Werte der Platzhalter <c>[[Name]]</c> in den Texten der Bestätigung.</summary>
    internal static IReadOnlyDictionary<string, string?> PlaceholderValues(OrderPaperSource source)
    {
        var order = source.Order;
        return new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["Auftragsnummer"] = OrderNumbering.Format(order.Number),
            ["Auftragsdatum"] = OrderPaperFormat.Date(order.OrderDate),
            ["Auftragstitel"] = order.Title,
            ["Titel"] = order.Title,
            ["Dossiernummer"] = source.DossierNumber,
            ["Kunde"] = source.CustomerName,
            ["Sachbearbeiter"] = source.Names.UserName(order.ResponsibleUserId),
            ["Datum"] = OrderPaperFormat.Date(source.PrintedOn),
            ["Referenz"] = order.CustomerReference,
        };
    }

    // ---------------------------------------------------------------------------------------
    // Gemeinsame Teile
    // ---------------------------------------------------------------------------------------

    private static string TaskTitle(OrderTask task) =>
        string.IsNullOrWhiteSpace(task.Name)
            ? string.Create(CultureInfo.InvariantCulture, $"Bestellung {task.Number}")
            : string.Create(CultureInfo.InvariantCulture, $"Bestellung {task.Number}: {task.Name.Trim()}");

    /// <summary>Datum, Zeiten, Pause, Versicherung und «Optionen» einer Etappe.</summary>
    private static List<PrintInfoLine> TaskLines(OrderTask task, OrderPaperNames names)
    {
        var lines = new List<PrintInfoLine>();
        AddInfo(lines, "Datum", OrderPaperFormat.DateRange(task.DateFrom, task.DateTo));
        AddInfo(lines, "Zeit", task.DateTimeText);
        AddInfo(lines, "Depot-Zeit", OrderPaperFormat.TimeRange(task.DepotTimeFrom, task.DepotTimeTo));
        AddInfo(lines, "Kunden-Zeit", OrderPaperFormat.TimeRange(task.CustomerTimeFrom, task.CustomerTimeTo));
        AddInfo(lines, "Pause", task.BreakHours == 0m ? null : $"{OrderPaperFormat.Number(task.BreakHours)} Std.");
        AddInfo(lines, "Versicherung", names.TypeText(OrderTypeGroups.TaskInsurance, task.InsuranceNumber));
        AddInfo(lines, "Optionen", task.IsOption ? "ja" : null);
        return lines;
    }

    private static void AddTaskTexts(List<PrintBlock> blocks, OrderTask task)
    {
        if (!RichText.IsEmpty(task.Description))
        {
            AddHeading(blocks, "Beschreibung", 3);
            blocks.Add(new PrintRichText(task.Description));
        }

        if (!RichText.IsEmpty(task.Freight))
        {
            AddHeading(blocks, "Transportgut", 3);
            blocks.Add(new PrintRichText(task.Freight));
        }

        var more = new List<PrintInfoLine>();
        AddInfo(more, "Volumen", task.Volume);
        AddInfo(more, "Bemerkung Dispo", task.DispoRemarks);
        AddInfo(more, "Schwercolis", task.HeavyItems);
        AddInfo(more, "Hilfsmaterial", task.AuxiliaryMaterial);
        AddInfo(more, "De-/Montage", task.Assembly);
        AddInfo(more, "Verpackung", task.Packing);
        AddInfo(more, "Anweisungen", task.Instructions);
        if (more.Count > 0)
        {
            AddHeading(blocks, "Weitere Angaben", 3);
            blocks.Add(new PrintKeyValues(more));
        }
    }

    private static void AddAddresses(List<PrintBlock> blocks, IReadOnlyList<OrderTaskAddress> addresses, OrderPaperNames names, bool withDetails)
    {
        var shown = addresses.Where(address => !address.IsDeleted).OrderBy(address => address.SortOrder).ToList();
        if (shown.Count == 0)
        {
            return;
        }

        AddHeading(blocks, "Adressen", 3);
        var rows = shown
            .Select(address =>
            {
                var lines = AddressLines(address, names).Where(line => line.Length > 0).ToList();
                if (withDetails && !string.IsNullOrWhiteSpace(address.Remarks))
                {
                    lines.Add(address.Remarks.Trim());
                }

                return new PrintTableRow(
                [
                    AddressKindLabel(address.Kind),
                    string.Join('\n', lines),
                    address.Floor,
                    address.Elevator,
                    withDetails ? address.Distance : FirstText(address.Phone1, address.Mobile),
                    withDetails ? FirstText(address.Phone1, address.Mobile) : address.Phone2,
                ]);
            })
            .ToList();
        blocks.Add(new PrintTable(
            [
                new("Art", KindWidthMm),
                new("Adresse", 0),
                new("Stockwerk", 21),
                new("Lift", SmallWidthMm),
                new(withDetails ? "Distanz" : "Telefon", withDetails ? SmallWidthMm : PhoneWidthMm),
                new(withDetails ? "Telefon" : "Telefon 2", PhoneWidthMm),
            ],
            rows));
    }

    /// <summary>Anschrift einer Etappenadresse: Firma, Name Vorname, Strasse, Zusatz, PLZ Ort, Land (ausser Schweiz).</summary>
    internal static IEnumerable<string> AddressLines(OrderTaskAddress address, OrderPaperNames names)
    {
        yield return address.Company.Trim();
        yield return JoinWords(address.FirstName, address.Name);
        yield return address.Street.Trim();
        yield return address.AddressLine2.Trim();
        yield return JoinWords(address.Zip, address.City);
        yield return names.ForeignCountryName(address.CountryId);
    }

    internal static string AddressKindLabel(int kind) => kind switch
    {
        OrderTaskAddressKinds.Loading => "Ladeadresse",
        OrderTaskAddressKinds.Unloading => "Abladeadresse",
        _ => "Adresse",
    };

    internal static string ResourceKindLabel(int kind) => kind switch
    {
        OrderResourceKinds.Employee => "Mitarbeiter",
        OrderResourceKinds.Vehicle => "Fahrzeug",
        OrderResourceKinds.AgencyEmployee => "Agentur-MA",
        OrderResourceKinds.AgencyVehicle => "Agentur-Fz.",
        _ => string.Empty,
    };

    internal static string KindLabel(PriceLineKind kind) => kind switch
    {
        PriceLineKind.Service => "Dienstleistung",
        PriceLineKind.Sales => "Verkauf",
        PriceLineKind.Rent => "Miete",
        PriceLineKind.WarehouseRent => "Lagermiete",
        PriceLineKind.Fee => "Gebühren",
        PriceLineKind.FlatNational => "Pauschal (National)",
        PriceLineKind.FlatInternational => "Pauschal (International)",
        _ => "Übrige",
    };

    private static void AddText(List<PrintBlock> blocks, string? heading, string richText, IReadOnlyDictionary<string, string?> values, List<string> unresolved)
    {
        if (RichText.IsEmpty(richText))
        {
            return;
        }

        var filled = RichTextPlaceholders.Fill(richText, values);
        unresolved.AddRange(filled.Unresolved);
        if (heading is not null)
        {
            AddHeading(blocks, heading, 3);
        }

        blocks.Add(new PrintRichText(filled.Text));
    }

    private static void AddHeading(List<PrintBlock> blocks, string? text, int level)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            blocks.Add(new PrintHeading(text.Trim(), level));
        }
    }

    private static void AddKeyValues(List<PrintBlock> blocks, List<PrintInfoLine> lines)
    {
        if (lines.Count > 0)
        {
            blocks.Add(new PrintKeyValues(lines));
        }
    }

    private static void AddInfo(List<PrintInfoLine> lines, string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            lines.Add(new PrintInfoLine(label, value.Trim()));
        }
    }

    private static void Add(List<string> lines, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            lines.Add(value.Trim());
        }
    }

    private static string JoinWords(params string?[] parts) =>
        string.Join(' ', parts.Where(part => !string.IsNullOrWhiteSpace(part)).Select(part => part!.Trim()));

    private static string FirstText(params string?[] candidates) =>
        candidates.FirstOrDefault(candidate => !string.IsNullOrWhiteSpace(candidate))?.Trim() ?? string.Empty;

    private static string[] Pad(string[] cells, int count) =>
        cells.Length >= count ? cells : [.. cells, .. Enumerable.Repeat(string.Empty, count - cells.Length)];
}
