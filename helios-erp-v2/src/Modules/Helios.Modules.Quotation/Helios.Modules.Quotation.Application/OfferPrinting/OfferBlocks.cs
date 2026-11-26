using System.Globalization;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Application.OfferPrinting;

/// <summary>
/// Die Blockmarken der Offerte als Bausteine des Druckdokuments: Positionsblöcke («Bestellung»)
/// und Kostenzusammenstellungen als <see cref="PrintTable"/> mit Titelzeile, Zwischensummen und
/// Total, dazu der Platz für Unterschriften (Entwurf «Offerte» 5.7, Tabelle «Blockmarken»).
/// </summary>
/// <remarks>
/// <para>
/// Ersetzt <c>Bestellung</c> (<c>FW:2247-3152</c>), <c>Kostenzusammenstellung</c>
/// (<c>FW:6591-7137</c>) und <c>KostenzusammenstellungKomplex</c> (<c>FW:8176-8384</c>). Der Druck
/// liest die gespeicherten Beträge und rechnet nicht selbst nach; er zählt nur Zeilen einer Art
/// zusammen (F-18).
/// </para>
/// <para>
/// Spalten der Positionstabelle wie im Original: Menge · Bezeichnung · Stunden/Periode · «à» ·
/// Preis · Betrag, ohne Kopfzeile. Betrag ist der Nettobetrag der Zeile. In Fremdwährung stehen
/// Preise und Beträge in ihr (<c>FW:2758-2789</c>).
/// </para>
/// </remarks>
public static class OfferBlocks
{
    /// <summary>Breite der Spalte «Menge».</summary>
    private const double QuantityWidthMm = 14;
    private const double PeriodWidthMm = 30;
    private const double AtWidthMm = 7;
    private const double PriceWidthMm = 28;
    private const double AmountWidthMm = 26;
    private const double CurrencyWidthMm = 14;
    private const double SummaryAmountWidthMm = 30;

    private static readonly IReadOnlyList<PriceLineKind> _allKinds = PriceLineKinds.DisplayOrder;

    private static readonly IReadOnlyList<PriceLineKind> _withoutFlat =
        [PriceLineKind.Service, PriceLineKind.Sales, PriceLineKind.Rent, PriceLineKind.WarehouseRent, PriceLineKind.Fee];

    private static readonly IReadOnlyList<PriceLineKind> _withoutWarehouse =
        [.. PriceLineKinds.DisplayOrder.Where(kind => kind != PriceLineKind.WarehouseRent)];

    /// <summary>Die Spalten der Positionstabelle.</summary>
    private static readonly IReadOnlyList<PrintTableColumn> _positionColumns =
    [
        new("", QuantityWidthMm, PrintAlignment.Right),
        new("", 0),
        new("", PeriodWidthMm),
        new("", AtWidthMm, PrintAlignment.Center),
        new("", PriceWidthMm, PrintAlignment.Right),
        new("", AmountWidthMm, PrintAlignment.Right),
    ];

    /// <summary>Die Spalten der Kostenzusammenstellung: Bezeichnung · Währung · Betrag.</summary>
    private static readonly IReadOnlyList<PrintTableColumn> _summaryColumns =
    [
        new("", 0),
        new("", CurrencyWidthMm, PrintAlignment.Right),
        new("", SummaryAmountWidthMm, PrintAlignment.Right),
    ];

    /// <summary>Die Spalten der Kostenzusammenstellung mit MwSt.: Bezeichnung · Basis · Währung · Betrag.</summary>
    private static readonly IReadOnlyList<PrintTableColumn> _complexColumns =
    [
        new("", 0),
        new("", SummaryAmountWidthMm, PrintAlignment.Right),
        new("", CurrencyWidthMm, PrintAlignment.Right),
        new("", SummaryAmountWidthMm, PrintAlignment.Right),
    ];

    /// <summary>
    /// Die Bausteine einer Blockmarke. Liefert der Block nichts (keine passenden Positionen, keine
    /// Person für die Unterschrift), ist die Liste leer und der Absatz entfällt.
    /// </summary>
    /// <param name="blockName">Name der Blockmarke ohne Klammern (<see cref="OfferBlockNames"/>).</param>
    /// <param name="model">Die Offerte.</param>
    public static IReadOnlyList<PrintBlock> Build(string blockName, OfferPrintModel model) =>
        Build(blockName, model, new OfferPrintDiagnostics());

    internal static IReadOnlyList<PrintBlock> Build(string blockName, OfferPrintModel model, OfferPrintDiagnostics diagnostics)
    {
        ArgumentNullException.ThrowIfNull(blockName);
        ArgumentNullException.ThrowIfNull(model);
        return blockName switch
        {
            OfferBlockNames.Order => Order(model, _allKinds, options: false, diagnostics),
            OfferBlockNames.OrderWithoutFlat => Order(model, _withoutFlat, options: false, diagnostics),
            OfferBlockNames.OrderFlatNational => Order(model, [PriceLineKind.FlatNational], options: false, diagnostics),
            OfferBlockNames.OrderFlatInternational => Order(model, [PriceLineKind.FlatInternational], options: false, diagnostics),
            OfferBlockNames.OrderWarehouse => Order(model, [PriceLineKind.WarehouseRent], options: false, diagnostics),
            OfferBlockNames.OrderWithoutWarehouse => Order(model, _withoutWarehouse, options: false, diagnostics),
            OfferBlockNames.OrderOption => Order(model, _allKinds, options: true, diagnostics),
            OfferBlockNames.CostSummary => CostSummary(model),
            OfferBlockNames.CostSummaryComplex => CostSummaryComplex(model, diagnostics),
            OfferBlockNames.ClerkSignature => Signature(model.Clerk),
            OfferBlockNames.ConsultantSignature => Signature(model.Consultant),
            OfferBlockNames.SalesSignature => Signature(model.Sales),
            _ => [],
        };
    }

    // ---------------------------------------------------------------------------------------
    // Bestellung
    // ---------------------------------------------------------------------------------------

    private static List<PrintBlock> Order(
        OfferPrintModel model,
        IReadOnlyList<PriceLineKind> kinds,
        bool options,
        OfferPrintDiagnostics diagnostics)
    {
        var labels = OfferPrintLabels.For(model.Language);
        var blocks = new List<PrintBlock>();
        foreach (var stage in OfferPrintStages.Printed(model, options))
        {
            var tables = new List<PrintBlock>();
            foreach (var kind in kinds)
            {
                var positions = stage.Positions
                    .Where(position => position.Kind == kind)
                    .OrderBy(position => position.ItemNumber, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(position => position.SortOrder)
                    .ToList();
                if (positions.Count > 0)
                {
                    tables.Add(PositionTable(model, labels, kind, positions));
                }
            }

            // Eine Etappe ohne Positionen der gewählten Arten erscheint nicht (FW:2400-2414).
            if (tables.Count == 0)
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(stage.Name))
            {
                blocks.Add(new PrintHeading(stage.Name.Trim(), 2));
            }

            // Beschreibung der Etappe mit den Lade- und Abladeadressen dieser Etappe (FW:2482-2496).
            var description = OfferRichTextFill.Fill(stage.DescriptionText, OfferPlaceholderCatalog.ValuesForStage(model, stage), diagnostics);
            if (description.Length > 0)
            {
                blocks.Add(new PrintRichText(description));
            }

            blocks.AddRange(tables);
        }

        return blocks;
    }

    private static PrintTable PositionTable(OfferPrintModel model, OfferPrintLabels labels, PriceLineKind kind, List<OfferPrintPosition> positions)
    {
        var foreign = model.Currency.IsForeign;
        var rows = new List<PrintTableRow> { new([labels.KindTitle(kind)], PrintRowStyle.GroupHeader) };
        foreach (var position in positions)
        {
            var price = foreign ? position.UnitPriceForeign : position.UnitPrice;
            var amount = foreign ? position.NetAmountForeign : position.NetAmount;
            rows.Add(new PrintTableRow(
            [
                OfferPrintFormat.Number(position.Quantity),
                position.ItemName,
                PeriodCell(labels, kind, position),
                labels.At,
                PriceCell(kind, position, price),
                OfferPrintFormat.Amount(amount),
            ]));
        }

        var net = positions.Sum(position => foreign ? position.NetAmountForeign : position.NetAmount);
        var discount = positions.Sum(position => foreign ? position.DiscountAmountForeign : position.DiscountAmount);
        var total = positions.Sum(position => foreign ? position.TotalAmountForeign : position.TotalAmount);

        // Gesamtrabatt: Die Art zeigt den Nettobetrag, der Rabatt steht in der Kostenzusammenstellung
        // (FW:2850-2854). Ohne Gesamtrabatt zeigt die Art die Rabatte ihrer Zeilen (FW:2855-3015).
        if (model.DiscountPercent != 0m)
        {
            rows.Add(TotalRow(labels, model.Currency.Code, net));
        }
        else if (discount != 0m)
        {
            rows.Add(new PrintTableRow(["", labels.Subtotal, "", "", "", OfferPrintFormat.Amount(net)], PrintRowStyle.Subtotal));
            rows.Add(new PrintTableRow(["", DiscountLabel(labels, positions), "", "", "", OfferPrintFormat.Amount(discount)]));
            rows.Add(TotalRow(labels, model.Currency.Code, total));
        }
        else
        {
            rows.Add(TotalRow(labels, model.Currency.Code, total));
        }

        return new PrintTable(_positionColumns, rows);
    }

    private static PrintTableRow TotalRow(OfferPrintLabels labels, string currencyCode, decimal amount) =>
        new(["", labels.EstimatedTotal, "", "", currencyCode, OfferPrintFormat.Amount(amount)], PrintRowStyle.Total);

    /// <summary>
    /// «10 % Rabatt», wenn alle rabattierten Zeilen denselben Satz tragen, sonst «Rabatt». Das
    /// Original rechnet hier mit dem ersten Satz neu und trifft bei verschiedenen Sätzen einen
    /// falschen Betrag (F-18); der Nachbau zeigt die Summe der gespeicherten Zeilenrabatte.
    /// </summary>
    private static string DiscountLabel(OfferPrintLabels labels, List<OfferPrintPosition> positions)
    {
        var rates = positions
            .Where(position => position.DiscountAmount != 0m || position.DiscountAmountForeign != 0m)
            .Select(position => position.DiscountPercent)
            .Distinct()
            .ToList();
        return rates.Count == 1
            ? string.Format(CultureInfo.InvariantCulture, labels.DiscountPercent, OfferPrintFormat.Number(rates[0]))
            : labels.Discount;
    }

    /// <summary>
    /// Spalte «Stunden/Periode»: Dienstleistung «ca. 3.5 Std.», Pauschalen «pauschal», Miete und
    /// Lagermiete «2 Monate», sonst die Einheit (<c>FW:2695-2736</c>). Miete zeigt im Original nur
    /// die Einheit; der Nachbau zeigt wie bei der Lagermiete die Periode, weil sie in den Betrag
    /// eingeht.
    /// </summary>
    private static string PeriodCell(OfferPrintLabels labels, PriceLineKind kind, OfferPrintPosition position)
    {
        var unit = position.UnitText.Trim();
        return kind switch
        {
            PriceLineKind.Service when position.Period != 0m =>
                Join(labels.Approximately, OfferPrintFormat.Number(position.Period), unit),
            PriceLineKind.FlatNational or PriceLineKind.FlatInternational => labels.FlatPrice,
            PriceLineKind.Rent or PriceLineKind.WarehouseRent when position.Period != 0m =>
                Join(OfferPrintFormat.Number(position.Period), unit),
            _ => unit,
        };
    }

    /// <summary>Spalte «Preis»: Dienstleistung «95.00/Std.», Pauschalen leer, sonst der Preis (<c>FW:2763-2776</c>).</summary>
    private static string PriceCell(PriceLineKind kind, OfferPrintPosition position, decimal price)
    {
        var unit = position.UnitText.Trim();
        return kind switch
        {
            PriceLineKind.Service => unit.Length > 0 ? OfferPrintFormat.Amount(price) + "/" + unit : OfferPrintFormat.Amount(price),
            PriceLineKind.FlatNational or PriceLineKind.FlatInternational => "",
            _ => OfferPrintFormat.Amount(price),
        };
    }

    private static string Join(params string[] parts) =>
        string.Join(' ', parts.Where(part => !string.IsNullOrWhiteSpace(part)));

    // ---------------------------------------------------------------------------------------
    // Kostenzusammenstellung
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// Je Art ein Betrag, bei Gesamtrabatt «Zwischentotal» und «{R} % Rabatt», danach «Total
    /// Richtpreis» = Gesamtbetrag ohne MwSt. Die Arten erscheinen immer (die Bedingung
    /// <c>__decTotals.Length &gt; 1</c> in <c>FW:6705</c> ist stets erfüllt, das Feld hat sieben
    /// Einträge, <c>FW:2296</c>). Mit Gesamtrabatt zeigt jede Art ihren
    /// Nettobetrag, sonst ihr Zeilentotal; so ergeben die Zeilen das Total (bis auf die Rundung auf
    /// 5 Rappen). Im Modus «Pauschal» steht nur der Pauschalbetrag (Original: Summe der
    /// Positionen, F-23 sinngemäss).
    /// </summary>
    private static List<PrintBlock> CostSummary(OfferPrintModel model)
    {
        var labels = OfferPrintLabels.For(model.Language);
        var foreign = model.Currency.IsForeign;
        var code = model.Currency.Code;
        var amounts = model.Amounts;
        var rows = new List<PrintTableRow>();

        if (!model.IsFlatRate)
        {
            var kinds = KindAmounts(model, foreign);
            if (kinds.Count == 0)
            {
                return [];
            }

            rows.AddRange(kinds.Select(entry => new PrintTableRow([labels.KindTitle(entry.Kind), "", OfferPrintFormat.Amount(entry.Amount)])));

            if (model.DiscountPercent != 0m)
            {
                rows.Add(new PrintTableRow(
                    [labels.Subtotal, "", OfferPrintFormat.Amount(foreign ? amounts.SubtotalForeign : amounts.Subtotal)],
                    PrintRowStyle.Subtotal));
                rows.Add(new PrintTableRow(
                [
                    string.Format(CultureInfo.InvariantCulture, labels.DiscountPercent, OfferPrintFormat.Number(model.DiscountPercent)),
                    "",
                    OfferPrintFormat.Amount(foreign ? amounts.DiscountForeign : amounts.Discount),
                ]));
            }
        }

        rows.Add(new PrintTableRow(
            [labels.EstimatedTotal, code, OfferPrintFormat.Amount(foreign ? amounts.TotalExclVatForeign : amounts.TotalExclVat)],
            PrintRowStyle.Total));

        return [new PrintHeading(labels.CostSummary, 2), new PrintTable(_summaryColumns, rows)];
    }

    /// <summary>
    /// Wie <see cref="CostSummary"/>, dazu je MwSt.-Code «Mehrwertsteuer ({Code}) {Satz} %» mit
    /// Basis und Betrag und «Total inkl. MwSt.». Immer in Hauswährung, weil die MwSt. nur dort
    /// gerechnet wird (Vertrag RK-12). Die Arten sind die Arten der Positionen, nicht die
    /// Artikelgruppen des Originals (<c>SP/usp_QUOT_WORD_InitQuotation.sql:1257-1421</c>; Abweichung
    /// im Entwurf).
    /// </summary>
    private static List<PrintBlock> CostSummaryComplex(OfferPrintModel model, OfferPrintDiagnostics diagnostics)
    {
        var labels = OfferPrintLabels.For(model.Language);
        var code = model.Currency.HomeCode;
        var amounts = model.Amounts;
        var rows = new List<PrintTableRow>();

        if (model.Currency.IsForeign)
        {
            diagnostics.AddWarning(
                $"Die Kostenzusammenstellung mit MwSt. steht in {code}, weil die MwSt. nur in der Hauswährung gerechnet wird.");
        }

        if (model.IsFlatRate)
        {
            rows.Add(new PrintTableRow([labels.FlatTotal, "", code, OfferPrintFormat.Amount(amounts.TotalExclVat)]));
        }
        else
        {
            var kinds = KindAmounts(model, foreign: false);
            if (kinds.Count == 0)
            {
                return [];
            }

            rows.AddRange(kinds.Select(entry => new PrintTableRow([labels.KindTitle(entry.Kind), "", "", OfferPrintFormat.Amount(entry.Amount)])));

            if (model.DiscountPercent != 0m)
            {
                rows.Add(new PrintTableRow([labels.Subtotal, "", "", OfferPrintFormat.Amount(amounts.Subtotal)], PrintRowStyle.Subtotal));
                rows.Add(new PrintTableRow(
                [
                    string.Format(CultureInfo.InvariantCulture, labels.DiscountPercent, OfferPrintFormat.Number(model.DiscountPercent)),
                    "",
                    "",
                    OfferPrintFormat.Amount(amounts.Discount),
                ]));
            }

            rows.Add(new PrintTableRow(
                [labels.TotalExclVat, "", code, OfferPrintFormat.Amount(amounts.TotalExclVat)],
                PrintRowStyle.Subtotal));
        }

        if (amounts.TotalInclVat is not { } totalInclVat)
        {
            // Ohne MwSt. (Pauschal ohne Positionen, Vertrag RK-12): nur der Betrag ohne MwSt.
            rows[^1] = new PrintTableRow([labels.EstimatedTotal, "", code, OfferPrintFormat.Amount(amounts.TotalExclVat)], PrintRowStyle.Total);
            return [new PrintHeading(labels.CostSummary, 2), new PrintTable(_complexColumns, rows)];
        }

        foreach (var vat in model.VatLines)
        {
            var vatCode = string.IsNullOrWhiteSpace(vat.Code) ? "" : $" ({vat.Code.Trim()})";
            rows.Add(new PrintTableRow(
            [
                string.Format(CultureInfo.InvariantCulture, labels.Vat, vatCode, OfferPrintFormat.Number(vat.RatePercent)),
                OfferPrintFormat.Amount(vat.BaseAmount),
                "",
                OfferPrintFormat.Amount(vat.VatAmount),
            ]));
        }

        rows.Add(new PrintTableRow([labels.TotalInclVat, "", code, OfferPrintFormat.Amount(totalInclVat)], PrintRowStyle.Total));
        return [new PrintHeading(labels.CostSummary, 2), new PrintTable(_complexColumns, rows)];
    }

    /// <summary>
    /// Betrag je Art über die zählenden Positionen, in der Reihenfolge der Anzeige; Arten mit
    /// Betrag 0 entfallen (<c>FW:6709</c>). Mit Gesamtrabatt der Nettobetrag, sonst das
    /// Zeilentotal.
    /// </summary>
    private static List<(PriceLineKind Kind, decimal Amount)> KindAmounts(OfferPrintModel model, bool foreign)
    {
        var positions = OfferPrintStages.CountingPositions(model).ToList();
        var useNet = model.DiscountPercent != 0m;
        var result = new List<(PriceLineKind Kind, decimal Amount)>();
        foreach (var kind in _allKinds)
        {
            var amount = positions
                .Where(position => position.Kind == kind)
                .Sum(position => useNet
                    ? (foreign ? position.NetAmountForeign : position.NetAmount)
                    : (foreign ? position.TotalAmountForeign : position.TotalAmount));
            if (amount != 0m)
            {
                result.Add((kind, amount));
            }
        }

        return result;
    }

    // ---------------------------------------------------------------------------------------
    // Unterschrift
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// Freier Platz für die Unterschrift, ohne eigene Grusszeile: Gruss und Name stehen in der
    /// Grussformel der Vorlage (<c>[[Sachbearbeiter]]</c> in der Zeile darunter). Das Bild der
    /// Unterschrift folgt mit dem Dateispeicher (Original: <c>FW</c> <c>FillRTFUserSignature</c>,
    /// <c>LLQ:397-421</c>).
    /// </summary>
    private static List<PrintBlock> Signature(OfferPrintPerson? person) =>
        person is null ? [] : [new PrintSignature("")];
}
