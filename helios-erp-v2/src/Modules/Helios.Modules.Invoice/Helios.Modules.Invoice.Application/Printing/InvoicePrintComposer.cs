using System.Globalization;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Invoice.Application.Printing;

/// <summary>Ergebnis der Zusammenstellung.</summary>
/// <param name="Document">Das Druckdokument.</param>
/// <param name="Unresolved">Marken, die nicht ersetzt werden konnten; sie sind aus dem Druck entfernt.</param>
/// <param name="Warnings">Hinweise für den Dialog «Drucken».</param>
public sealed record InvoicePrintComposition(PrintDocument Document, IReadOnlyList<string> Unresolved, IReadOnlyList<string> Warnings)
{
    /// <summary>
    /// Anzahl Seiten, die die Titelzeile nennt («Seite 1/n»). Stimmt sie nicht mit dem gedruckten PDF
    /// überein, stellt <see cref="InvoicePdfBuilder"/> mit der richtigen Zahl neu zusammen; die Zeile
    /// bleibt gleich hoch, der Umbruch also gleich.
    /// </summary>
    public int StatedPageCount { get; init; } = 1;
}

/// <summary>
/// Stellt aus dem Druckmodell der Rechnung das <see cref="PrintDocument"/> zusammen (Entwurf
/// «Rechnung» 5.7). Reine Fabrik: kein Zugriff auf Datenbank, Ports oder Uhr; gleiche Eingabe,
/// gleiches Dokument. Das Druckbild folgt der Muster-Rechnung des Auftraggebers.
/// </summary>
/// <remarks>
/// <para>Seite 1:</para>
/// <list type="number">
/// <item>Briefkopf des Drucklayouts (Band mit Schriftzug, Adresszeile der Firma, Fusszeile, Seitenzahl).</item>
/// <item>Angabenblock als Infozeilen: Bereich, Sachbearbeiter, Tel. direkt, E-Mail, MwSt-Nr., Ort und
/// Datum, Kunden-Nr., Dossier-Nr. (mit Punkten); auf gleicher Höhe die Anschrift. Ohne Drucklayout
/// steht die Anschrift rechts wie im Muster; mit Drucklayout gilt dessen Adressfenster.</item>
/// <item>Titelzeile fett «Rechnungs-Nr.: n» (Gutschrift, Entwurf und Kopie nach R-94), rechts «Seite 1/2»
/// wie im Muster; Zeile «Betrifft: …», Kopftext.</item>
/// <item>Positionen: Menge · Bezeichnung · Einheit (Menge der Einheit und Einheit) · Preis · Betrag ·
/// MwSt; Gruppenkopf je Auftrag und Dokument (R-90). Mietzeitraum, Rabatt der Zeile und Textblock
/// stehen unter der Bezeichnung.</item>
/// <item>Summenblock rechts (R-93): bei Rabatt «Nettobetrag» und je Stufe eine Zeile; «Fakturawert
/// netto»; je MwSt.-Gruppe «8.1% MwSt von Basis»; «Rundung»; Gesamtbetrag fett und doppelt
/// unterstrichen mit der Währung; bei Akonto «Akonto» und «Zu bezahlen».</item>
/// <item>«Zahlungskonditionen: …», ohne Zahlteil die Bankangaben als Text (R-61), Fusstext der
/// Rechnung (Schlusssatz), Grussformel der Druckvorlage.</item>
/// </list>
/// <para>
/// Seite 2 (nur mit Werbetext oder Zahlteil): klein «Ihre Kunden-Nr.», «Ihre Dossier-Nr.»,
/// «Rechnungs-Nr.», der Werbetext und als letzter Baustein der Zahlteil (Paket R3 setzt ihn an den
/// Fuss der Seite).
/// </para>
/// <para>
/// Der Fusstext der Druckvorlage steht in der Fusszeile, wenn das Drucklayout keinen eigenen hat;
/// sonst am Ende der ersten Seite. Wertmarken (<see cref="InvoicePlaceholders"/>) werden in allen
/// formatierten Texten und in der Absenderzeile gefüllt; unbekannte entfallen und werden gemeldet.
/// </para>
/// </remarks>
public static class InvoicePrintComposer
{
    /// <summary>
    /// Hinweis, wenn die Rechnung einen Zahlteil hätte, aber keiner gedruckt wird (Druckbaustein fehlt
    /// oder die Angaben lässt die Norm nicht zu; den Grund meldet <see cref="InvoicePdfBuilder"/>).
    /// </summary>
    public const string PaymentSlipMissingWarning =
        "Der QR-Zahlteil wird nicht gedruckt; die Zahlungsangaben stehen als Text auf der Rechnung.";

    /// <summary>Hinweis ohne Anschrift.</summary>
    public const string AddressMissingWarning = "Die Rechnung hat keine Anschrift.";

    /// <summary>Hinweis ohne Positionen.</summary>
    public const string LinesMissingWarning = "Die Rechnung hat keine Positionen.";

    internal const double QuantityColumnMm = 17;
    internal const double UnitColumnMm = 24;
    internal const double PriceColumnMm = 22;
    internal const double AmountColumnMm = 26;
    internal const double VatColumnMm = 14;
    internal const double TotalLabelColumnMm = 62;
    internal const double PageColumnMm = 28;

    private const double TextGapMm = 2;
    private const double FooterGapMm = 6;
    private const string PartSeparator = " \x00B7 ";

    /// <summary>Stellt das Druckdokument der Rechnung zusammen.</summary>
    /// <param name="model">Die Rechnung.</param>
    /// <param name="texts">Die Texte der Druckvorlage; <c>null</c> = ohne Vorlage.</param>
    /// <param name="page">Seiteneinrichtung des wirksamen Drucklayouts; <c>null</c> = A4 mit Anschrift rechts.</param>
    /// <param name="letterhead">Briefkopf des wirksamen Drucklayouts; <c>null</c> = ohne (nur Seitenzahl).</param>
    /// <param name="paymentSlip">
    /// Druckbaustein des Zahlteils (<see cref="IInvoicePaymentSlipSource"/>); <c>null</c>, wenn keiner
    /// gedruckt werden kann. Bei Entwurf, Gutschrift und ohne Angaben des Zahlteils wird er nie gedruckt.
    /// </param>
    /// <param name="pageCount">
    /// Anzahl Seiten für «Seite 1/n» in der Titelzeile; <c>null</c> = geschätzt (2 mit zweiter Seite,
    /// sonst 1). Die wirkliche Zahl kennt erst das PDF (<see cref="InvoicePrintComposition.StatedPageCount"/>).
    /// </param>
    public static InvoicePrintComposition Compose(
        InvoicePrintModel model,
        InvoicePrintTexts? texts,
        PrintPageSetup? page,
        PrintLetterhead? letterhead,
        PrintBlock? paymentSlip,
        int? pageCount = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        texts ??= InvoicePrintTexts.None;

        var labels = InvoicePrintLabels.For(model.Language);
        var values = InvoicePlaceholders.Values(model);
        var unresolved = new List<string>();
        var warnings = new List<string>();

        var slipWanted = model.PaymentSlip is not null && !model.IsDraft && !model.IsCreditNote;
        var slip = slipWanted ? paymentSlip : null;
        if (slipWanted && slip is null)
        {
            warnings.Add(PaymentSlipMissingWarning);
        }

        var advertisement = InvoicePlaceholders.FillRichText(
            RichText.IsEmpty(texts.Advertisement) ? model.AdvertisementText : texts.Advertisement,
            values,
            unresolved);
        var hasSecondPage = advertisement.Length > 0 || slip is not null;
        var statedPages = Math.Max(1, pageCount ?? (hasSecondPage ? 2 : 1));

        var blocks = new List<PrintBlock> { TitleLine(Heading(model, labels), labels, statedPages) };

        if (!string.IsNullOrWhiteSpace(model.Subject))
        {
            blocks.Add(new PrintRichText($"<p>{RichText.Encode(labels.Subject)}: {RichText.Encode(SingleLine(model.Subject))}</p>"));
        }

        AddRichText(blocks, InvoicePlaceholders.FillRichText(model.HeaderText, values, unresolved));

        if (model.Lines.Count > 0)
        {
            blocks.Add(PositionsTable(model, labels));
            blocks.Add(TotalsTable(model, labels));
        }
        else
        {
            warnings.Add(LinesMissingWarning);
        }

        if (!string.IsNullOrWhiteSpace(model.PaymentTermText))
        {
            blocks.Add(new PrintSpacer(TextGapMm));
            blocks.Add(new PrintRichText($"<p>{RichText.Encode(labels.PaymentTerms)}: {RichText.Encode(SingleLine(model.PaymentTermText))}</p>"));
        }

        if (slip is null && !model.IsCreditNote && BankLines(model.Bank, labels) is { Count: > 0 } bankLines)
        {
            blocks.Add(new PrintKeyValues(bankLines));
        }

        AddRichText(blocks, InvoicePlaceholders.FillRichText(model.FooterText, values, unresolved));
        AddRichText(blocks, InvoicePlaceholders.FillRichText(texts.Closing, values, unresolved));

        var head = Letterhead(letterhead, texts.Footer, values, unresolved, out var footerInFlow);
        if (footerInFlow.Length > 0)
        {
            blocks.Add(new PrintSpacer(FooterGapMm));
            blocks.Add(new PrintRichText(footerInFlow));
        }

        if (hasSecondPage)
        {
            blocks.Add(new PrintPageBreak());
            if (SecondPageLines(model, labels) is { Count: > 0 } secondPageLines)
            {
                blocks.Add(new PrintKeyValues(secondPageLines));
            }

            AddRichText(blocks, advertisement);
            if (slip is not null)
            {
                // Der Zahlteil ist immer der letzte Baustein (Entwurf 8.5).
                blocks.Add(slip);
            }
        }

        var addressLines = model.AddressLines.Select(SingleLine).Where(line => line.Length > 0).ToList();
        if (addressLines.Count == 0)
        {
            warnings.Add(AddressMissingWarning);
        }

        var document = new PrintDocument
        {
            Title = DocumentTitle(model, labels),
            Language = labels.Language,
            Page = page ?? PrintPageSetup.A4Portrait with { AddressWindowSide = PrintAddressWindowSide.Right },
            Letterhead = head,
            Address = addressLines.Count > 0 ? new PrintAddressBlock(addressLines) : null,
            Info = InfoLines(model, labels),
            Blocks = blocks,
        };
        return new InvoicePrintComposition(document, unresolved, warnings) { StatedPageCount = statedPages };
    }

    /// <summary>
    /// Sammeldruck: fügt die Dokumente mehrerer Rechnungen zu einem zusammen. Jede Rechnung beginnt
    /// auf einer neuen Seite; ihr Zahlteil steht als letzter Baustein vor dem Seitenwechsel, danach
    /// folgt nur der eine Seitenumbruch (Entwurf 8.5, Vorgabe des Pakets R3). Briefkopf und
    /// Seiteneinrichtung sind die der ersten Rechnung. Das Adressfenster kennt das Druckdokument nur
    /// auf seiner ersten Seite: Bei den folgenden Rechnungen stehen Anschrift und Angabenblock
    /// deshalb im Fluss über dem Titel. Die Seitenzahl der Fusszeile entfällt, denn sie zählte über
    /// alle Rechnungen; jede Rechnung nennt ihre eigenen Seiten in der Titelzeile («Seite 1/2»).
    /// </summary>
    /// <param name="parts">Die Dokumente in der Reihenfolge des Drucks, mindestens eines.</param>
    /// <param name="title">Titel des PDF.</param>
    public static InvoicePrintComposition Combine(IReadOnlyList<InvoicePrintComposition> parts, string title)
    {
        ArgumentNullException.ThrowIfNull(parts);
        if (parts.Count == 0)
        {
            throw new ArgumentException("Ein Sammeldruck braucht mindestens eine Rechnung.", nameof(parts));
        }

        if (parts.Count == 1)
        {
            return parts[0];
        }

        var blocks = new List<PrintBlock>(parts[0].Document.Blocks);
        foreach (var part in parts.Skip(1))
        {
            blocks.Add(new PrintPageBreak());
            blocks.AddRange(FollowingPartBlocks(part.Document));
        }

        return new InvoicePrintComposition(
            BatchDocument(parts[0].Document) with { Title = title, Blocks = blocks },
            parts.SelectMany(part => part.Unresolved).Distinct(StringComparer.Ordinal).ToList(),
            parts.SelectMany(part => part.Warnings).Distinct(StringComparer.Ordinal).ToList())
        {
            StatedPageCount = parts.Sum(part => part.StatedPageCount),
        };
    }

    /// <summary>
    /// Eine Rechnung des Sammeldrucks so, wie sie darin steht, als eigenes Dokument: damit ihre
    /// Seiten gezählt werden können, bevor der Sammeldruck entsteht. Die erste Rechnung mit Briefkopf
    /// und Adressfenster, die folgenden ohne Logo und Kopftext, mit Anschrift und Angaben im Fluss;
    /// alle mit der Fusszeile der ersten Rechnung und ohne Seitenzahl in der Fusszeile.
    /// </summary>
    /// <param name="parts">Die Dokumente des Sammeldrucks.</param>
    /// <param name="index">Die Rechnung, deren Seiten gezählt werden.</param>
    public static PrintDocument BatchPartDocument(IReadOnlyList<InvoicePrintComposition> parts, int index)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, parts.Count);

        var first = BatchDocument(parts[0].Document);
        if (index == 0)
        {
            return first;
        }

        return first with
        {
            Letterhead = first.Letterhead is null
                ? null
                : first.Letterhead with { Logo = null, HeaderRichText = string.Empty, SenderLine = string.Empty },
            Address = null,
            Info = [],
            Blocks = FollowingPartBlocks(parts[index].Document),
        };
    }

    /// <summary>Das Dokument im Sammeldruck: ohne Seitenzahl in der Fusszeile.</summary>
    private static PrintDocument BatchDocument(PrintDocument document) =>
        document.Letterhead is null ? document : document with { Letterhead = document.Letterhead with { ShowPageNumbers = false } };

    /// <summary>Eine folgende Rechnung des Sammeldrucks: Anschrift und Angabenblock im Fluss, dann ihre Bausteine.</summary>
    private static List<PrintBlock> FollowingPartBlocks(PrintDocument document)
    {
        var blocks = new List<PrintBlock>();
        if (document.Address is { Lines.Count: > 0 } address)
        {
            blocks.Add(new PrintRichText("<p>" + string.Join("<br>", address.Lines.Select(RichText.Encode)) + "</p>"));
        }

        if (document.Info.Count > 0)
        {
            blocks.Add(new PrintKeyValues(document.Info));
        }

        blocks.AddRange(document.Blocks);
        return blocks;
    }

    /// <summary>
    /// Dateiname des PDF (R-95): «Rechnung-{Nr}.pdf», Entwurf «Rechnung-Entwurf.pdf»; Gutschrift
    /// entsprechend «Gutschrift-…», Kopie mit «-Kopie» vor der Endung.
    /// </summary>
    public static string FileName(InvoicePrintModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var word = model.IsCreditNote ? "Gutschrift" : "Rechnung";
        var number = InvoicePrintFormat.Number(model.Number);
        var stem = model.IsDraft || number.Length == 0 ? $"{word}-Entwurf" : $"{word}-{number}";
        return (model.IsCopy && !model.IsDraft ? stem + "-Kopie" : stem) + ".pdf";
    }

    /// <summary>Titel des PDF und Betreff der Mail: «Rechnung 123» in der Sprache der Rechnung; beim Entwurf «Rechnung (Entwurf)».</summary>
    public static string DocumentTitle(InvoicePrintModel model, InvoicePrintLabels labels)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(labels);
        var number = InvoicePrintFormat.Number(model.Number);
        if (model.IsDraft || number.Length == 0)
        {
            var word = model.IsCreditNote ? labels.CreditNoteWord : labels.InvoiceWord;
            return model.IsDraft ? $"{word} ({labels.Draft})" : word;
        }

        return string.Format(CultureInfo.InvariantCulture, model.IsCreditNote ? labels.CreditNoteDocumentTitle : labels.DocumentTitle, number);
    }

    /// <summary>
    /// Die Titelzeile wie im Muster: fett links die Überschrift, rechts «Seite 1/n», darunter eine
    /// Linie. Sie ist der Kopf einer Tabelle ohne Zeilen, denn nur so stehen zwei Texte auf einer
    /// Zeile; die Seitenangabe hat eine feste Breite, damit die Zeile mit jeder Zahl gleich hoch bleibt.
    /// </summary>
    internal static PrintTable TitleLine(string heading, InvoicePrintLabels labels, int pageCount) =>
        new(
            [
                new PrintTableColumn(heading, 0),
                new PrintTableColumn(string.Format(CultureInfo.InvariantCulture, labels.PageOf, 1, pageCount), PageColumnMm, PrintAlignment.Right),
            ],
            [],
            RepeatHeaderOnEachPage: false);

    /// <summary>Überschrift: «Rechnungs-Nr.: 123», «Gutschrift-Nr.: 5», «Rechnung (Entwurf)», «Rechnungs-Nr.: 123 (Kopie)» (R-94).</summary>
    internal static string Heading(InvoicePrintModel model, InvoicePrintLabels labels)
    {
        var number = InvoicePrintFormat.Number(model.Number);
        if (model.IsDraft || number.Length == 0)
        {
            var word = model.IsCreditNote ? labels.CreditNoteWord : labels.InvoiceWord;
            return model.IsDraft ? $"{word} ({labels.Draft})" : word;
        }

        var heading = string.Format(CultureInfo.InvariantCulture, model.IsCreditNote ? labels.CreditNoteHeading : labels.InvoiceHeading, number);
        return model.IsCopy ? $"{heading} ({labels.Copy})" : heading;
    }

    /// <summary>Der Angabenblock in der Reihenfolge des Musters; leere Zeilen entfallen.</summary>
    internal static List<PrintInfoLine> InfoLines(InvoicePrintModel model, InvoicePrintLabels labels)
    {
        var lines = new List<PrintInfoLine>();
        Add(lines, labels.Department, model.DepartmentName);
        Add(lines, labels.Clerk, model.Clerk?.DisplayName);
        Add(lines, labels.DirectPhone, model.Clerk?.Phone);
        Add(lines, labels.Email, model.Clerk?.Email);
        Add(lines, labels.VatNumber, model.CompanyVatNumber);
        Add(lines, labels.Date, InvoicePrintFormat.PlaceAndDate(model.CompanyCity, model.InvoiceDate, model.Language));
        Add(lines, labels.CustomerNumber, InvoicePrintFormat.Number(model.CustomerNumber));
        Add(lines, labels.DossierNumber, InvoicePrintFormat.DossierNumber(model.DossierNumber));
        return lines;
    }

    /// <summary>Die Tabelle der Positionen mit Gruppenkopf je Auftrag und Dokument (R-90).</summary>
    internal static PrintTable PositionsTable(InvoicePrintModel model, InvoicePrintLabels labels)
    {
        var columns = new List<PrintTableColumn>
        {
            new(labels.ColumnQuantity, QuantityColumnMm, PrintAlignment.Right),
            new(labels.ColumnDescription, 0),
            new(labels.ColumnUnit, UnitColumnMm),
            new(labels.ColumnPrice, PriceColumnMm, PrintAlignment.Right),
            new(labels.ColumnAmount, AmountColumnMm, PrintAlignment.Right),
            new(labels.ColumnVat, VatColumnMm, PrintAlignment.Right),
        };

        var rows = new List<PrintTableRow>();
        (int OrderNumber, string DocumentLabel)? group = null;
        foreach (var line in model.Lines)
        {
            var key = (line.OrderNumber, DocumentLabel: line.DocumentLabel.Trim());
            if (group != key)
            {
                group = key;
                var header = GroupHeader(line, labels);
                if (header.Length > 0)
                {
                    rows.Add(new PrintTableRow([header], PrintRowStyle.GroupHeader));
                }
            }

            rows.Add(new PrintTableRow(
            [
                InvoicePrintFormat.Quantity(line.Quantity),
                Description(line, labels),
                $"{InvoicePrintFormat.Quantity(line.Factor)} {line.UnitText.Trim()}".Trim(),
                InvoicePrintFormat.Amount(line.UnitPrice),
                InvoicePrintFormat.Amount(line.NetAmount),
                line.VatRatePercent is { } rate ? InvoicePrintFormat.Percent(rate) + "%" : string.Empty,
            ]));
        }

        return new PrintTable(columns, rows);
    }

    /// <summary>
    /// Der Summenblock (R-93) als eigene Tabelle ohne Kopfzeile: Die Beträge stehen unter der Spalte
    /// «Betrag» der Positionen, die Bezeichnungen rechtsbündig davor.
    /// </summary>
    internal static PrintTable TotalsTable(InvoicePrintModel model, InvoicePrintLabels labels)
    {
        var columns = new List<PrintTableColumn>
        {
            new(string.Empty, 0),
            new(string.Empty, TotalLabelColumnMm, PrintAlignment.Right),
            new(string.Empty, AmountColumnMm, PrintAlignment.Right),
            new(string.Empty, VatColumnMm),
        };
        return new PrintTable(columns, TotalRows(model, labels), RepeatHeaderOnEachPage: false);
    }

    /// <summary>Die Zeilen des Summenblocks; Zellen: leer, Bezeichnung, Betrag, leer.</summary>
    internal static List<PrintTableRow> TotalRows(InvoicePrintModel model, InvoicePrintLabels labels)
    {
        var totals = model.Totals;
        var currency = model.CurrencyIsoCode.Trim();
        var rows = new List<PrintTableRow>();

        void Row(string label, decimal amount, PrintRowStyle style = PrintRowStyle.Normal) =>
            rows.Add(new PrintTableRow([string.Empty, label, InvoicePrintFormat.Amount(amount), string.Empty], style));

        var discounts = totals.Discounts.Where(discount => discount.Amount != 0m).OrderBy(discount => discount.Level).ToList();
        if (discounts.Count > 0)
        {
            Row(labels.NetAmount, totals.NetAmount);
            foreach (var discount in discounts)
            {
                var name = labels.DiscountName(discount.Level);
                Row(discount.Percent is { } percent && percent != 0m ? $"{name} {InvoicePrintFormat.Percent(percent)}%" : name, -discount.Amount);
            }

            Row(labels.InvoiceValueNet, totals.NetAfterDiscount, PrintRowStyle.Subtotal);
        }
        else
        {
            Row(labels.InvoiceValueNet, totals.NetAmount);
        }

        foreach (var vat in totals.VatGroups)
        {
            var basis = InvoicePrintFormat.Amount(vat.BaseAmount);
            Row(
                vat.RatePercent is { } rate
                    ? string.Format(CultureInfo.InvariantCulture, labels.VatOf, InvoicePrintFormat.Percent(rate), basis)
                    : string.Format(CultureInfo.InvariantCulture, labels.VatNone, basis),
                vat.VatAmount);
        }

        if (totals.RoundingDifference != 0m)
        {
            Row(labels.Rounding, totals.RoundingDifference);
        }

        if (totals.AdvanceAmount > 0m)
        {
            Row(currency, totals.GrossAmount, PrintRowStyle.Subtotal);
            Row(labels.Advance, -totals.AdvanceAmount);
            Row(string.Format(CultureInfo.InvariantCulture, labels.Payable, currency).Trim(), totals.PayableAmount, PrintRowStyle.Total);
        }
        else
        {
            Row(currency, totals.GrossAmount, PrintRowStyle.Total);
        }

        return rows;
    }

    /// <summary>Gruppenkopf: «Auftrag 300-00001 · A1 · 20.11.2026 · Ihre Referenz: …»; leer für Positionen ohne Auftrag und Dokument.</summary>
    internal static string GroupHeader(InvoicePrintLine line, InvoicePrintLabels labels)
    {
        var order = InvoicePrintFormat.OrderNumber(line.OrderNumber);
        var document = line.DocumentLabel.Trim();
        if (order.Length == 0 && document.Length == 0)
        {
            return string.Empty;
        }

        var reference = SingleLine(line.OrderReference);
        var parts = new[]
        {
            order.Length > 0 ? string.Format(CultureInfo.InvariantCulture, labels.Order, order) : string.Empty,
            document,
            InvoicePrintFormat.Date(line.ServiceDate),
            reference.Length > 0 ? string.Format(CultureInfo.InvariantCulture, labels.YourReference, reference) : string.Empty,
        };
        return string.Join(PartSeparator, parts.Where(part => part.Length > 0));
    }

    /// <summary>Bezeichnung der Zeile, darunter Mietzeitraum, Rabatt der Zeile und Textblock.</summary>
    internal static string Description(InvoicePrintLine line, InvoicePrintLabels labels)
    {
        var parts = new List<string> { line.Name.Trim() };
        var from = InvoicePrintFormat.Date(line.DateFrom);
        var to = InvoicePrintFormat.Date(line.DateTo);
        if (from.Length > 0 || to.Length > 0)
        {
            parts.Add(from.Length > 0 && to.Length > 0 ? $"{from} \x2013 {to}" : from + to);
        }

        if (line.DiscountPercent != 0m)
        {
            parts.Add(string.Format(CultureInfo.InvariantCulture, labels.LineDiscount, InvoicePrintFormat.Percent(line.DiscountPercent)));
        }

        var text = line.TextBlock.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Trim();
        if (text.Length > 0)
        {
            parts.Add(text);
        }

        return string.Join('\n', parts.Where(part => part.Length > 0));
    }

    /// <summary>Bankangaben als Text (R-61): Bank, Konto, Zahlbar an, Referenz; leere entfallen.</summary>
    internal static List<PrintInfoLine> BankLines(InvoicePrintBank? bank, InvoicePrintLabels labels)
    {
        var lines = new List<PrintInfoLine>();
        if (bank is null || string.IsNullOrWhiteSpace(bank.Account))
        {
            return lines;
        }

        Add(lines, labels.Bank, bank.BankName);
        Add(lines, labels.Account, InvoicePrintFormat.Account(bank.Account));
        Add(lines, labels.PayableTo, bank.AccountHolder);
        Add(lines, labels.Reference, bank.ReferenceDisplay);
        return lines;
    }

    /// <summary>Kopf der zweiten Seite: «Ihre Kunden-Nr.», «Ihre Dossier-Nr.», «Rechnungs-Nr.».</summary>
    internal static List<PrintInfoLine> SecondPageLines(InvoicePrintModel model, InvoicePrintLabels labels)
    {
        var lines = new List<PrintInfoLine>();
        Add(lines, labels.YourCustomerNumber, InvoicePrintFormat.Number(model.CustomerNumber));
        Add(lines, labels.YourDossierNumber, InvoicePrintFormat.DossierNumber(model.DossierNumber));
        if (!model.IsDraft)
        {
            Add(lines, model.IsCreditNote ? labels.CreditNoteNumber : labels.InvoiceNumber, InvoicePrintFormat.Number(model.Number));
        }

        return lines;
    }

    /// <summary>
    /// Briefkopf mit gefüllten Marken. Der Fusstext der Vorlage kommt in die Fusszeile, wenn das
    /// Layout keinen eigenen hat; sonst liefert <paramref name="footerInFlow"/> ihn für das Ende der
    /// ersten Seite. Ohne Layout bleibt ein Briefkopf nur mit Fusstext und Seitenzahl.
    /// </summary>
    private static PrintLetterhead Letterhead(
        PrintLetterhead? letterhead,
        string? templateFooter,
        IReadOnlyDictionary<string, string?> values,
        List<string> unresolved,
        out string footerInFlow)
    {
        footerInFlow = string.Empty;
        var footer = InvoicePlaceholders.FillRichText(templateFooter, values, unresolved);
        if (letterhead is null)
        {
            return new PrintLetterhead { FooterRichText = footer };
        }

        var filled = letterhead with
        {
            SenderLine = InvoicePlaceholders.FillLine(letterhead.SenderLine, values, unresolved),
            HeaderRichText = InvoicePlaceholders.FillRichText(letterhead.HeaderRichText, values, unresolved),
            FooterRichText = InvoicePlaceholders.FillRichText(letterhead.FooterRichText, values, unresolved),
        };
        if (footer.Length == 0)
        {
            return filled;
        }

        if (filled.FooterRichText.Length == 0)
        {
            return filled with { FooterRichText = footer };
        }

        footerInFlow = footer;
        return filled;
    }

    private static void AddRichText(List<PrintBlock> blocks, string richText)
    {
        if (richText.Length > 0)
        {
            blocks.Add(new PrintRichText(richText));
        }
    }

    private static void Add(List<PrintInfoLine> lines, string label, string? value)
    {
        var text = SingleLine(value);
        if (text.Length > 0)
        {
            lines.Add(new PrintInfoLine(label, text));
        }
    }

    private static string SingleLine(string? text) =>
        string.Join(' ', (text ?? string.Empty).Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).Trim();
}
