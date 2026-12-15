using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Text;
using Helios.Shared.Printing.Barcodes;
using Helios.Shared.Printing.PaymentSlip;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

namespace Helios.Shared.Printing;

/// <summary>Marken an den Teilen des Dokuments der PDF-Bibliothek; Tests finden daran die Lage eines Teils.</summary>
internal static class PrintTags
{
    public const string Letterhead = "helios:letterhead";
    public const string Address = "helios:address";
    public const string Info = "helios:info";
    public const string Footer = "helios:footer";
    public const string Table = "helios:table";
    public const string KeyValues = "helios:keyvalues";
    public const string Spacer = "helios:spacer";
    public const string Signature = "helios:signature";
    public const string FlowImage = "helios:flowimage";
}

/// <summary>
/// Übersetzt ein <see cref="PrintDocument"/> in ein Dokument der PDF-Bibliothek nach den «Regeln
/// der Darstellung» in <c>docs/druck/druckgrundlage.md</c>.
/// </summary>
/// <remarks>
/// <para>
/// Erste Seite: Briefkopf am oberen Rand, darunter der Adressblock im Fensterbereich des Couverts
/// (Oberkante <see cref="AddressTopMm"/>) und auf der anderen Seite die Infozeilen, dann die
/// Bausteine im Fluss. Kopf und Adresse sind Tabellen ohne Linien mit Mindesthöhe: Ist der
/// Briefkopf höher als der Platz über dem Fenster, rückt die Adresse nach unten, statt dass sich
/// etwas überdeckt. Folgeseiten beginnen am oberen Rand; der Fusstext steht auf jeder Seite.
/// </para>
/// <para>
/// Abstände zwischen den Bausteinen: Jeder Baustein bringt einen Abstand nach oben und nach unten
/// mit; zwischen zwei Bausteinen gilt der grössere. Ein <see cref="PrintSpacer"/> legt den Abstand
/// zwischen seinen Nachbarn genau fest.
/// </para>
/// </remarks>
internal sealed class PrintDocumentBuilder
{
    /// <summary>Oberkante des Adressfensters ab oberem Seitenrand.</summary>
    public const double AddressTopMm = 45;

    /// <summary>Linke Kante der Adresse beim Fenster links.</summary>
    public const double AddressLeftMm = 25;

    /// <summary>Abstand der linken Kante der Adresse vom rechten Seitenrand beim Fenster rechts (A4: 118 mm von links).</summary>
    public const double AddressRightInsetMm = 92;

    /// <summary>Breite der Adresse beim Fenster links.</summary>
    public const double AddressWidthMm = 78;

    /// <summary>Höhe des Fensterbereichs, den die Adresse mindestens belegt.</summary>
    public const double AddressZoneHeightMm = 40;

    /// <summary>Höhe der Absenderzeile über der Adresse samt Abstand.</summary>
    public const double SenderZoneMm = 5;

    /// <summary>Was im PDF als Ersteller steht.</summary>
    public const string Producer = "Helios ERP";

    private const double HeadGapMm = 12;
    private const double LetterheadGapMm = 8;
    private const double LogoTextGapMm = 6;
    private const double LogoZoneGapMm = 3;
    private const double InfoMaxWidthMm = 72;
    private const double InfoMinWidthMm = 30;
    private const double InfoMinGapMm = 8;
    private const double LabelGapMm = 3;
    private const double FooterGapMm = 4;
    private const double PageNumberWidthMm = 32;
    private const double MinFlexibleColumnMm = 10;

    private readonly PrintDocument _source;
    private readonly PrintPageSetup _page;
    private readonly string _fontName;
    private readonly double _fontSize;
    private readonly PrintLabels _labels;
    private readonly PrintTextMeasurer _measurer;
    private readonly Document _document = new();
    private Section _section = null!;

    private double _gapMm;
    private bool _gapExact;
    private bool _atTop = true;
    private bool _pageBreakPending;

    private PrintDocumentBuilder(PrintDocument source, string fontName, PrintTextMeasurer measurer)
    {
        _source = source;
        _page = source.Page ?? PrintPageSetup.A4Portrait;
        _fontName = fontName;
        _fontSize = _page.FontSizePt;
        _labels = PrintLabels.For(source.Language);
        _measurer = measurer;
    }

    private double ContentWidthMm => _page.WidthMm - _page.MarginLeftMm - _page.MarginRightMm;

    /// <summary>Baut das Dokument der PDF-Bibliothek. Das Druckdokument ist bereits geprüft.</summary>
    /// <param name="source">Das Druckdokument.</param>
    /// <param name="fontName">Die aufgelöste Schriftfamilie.</param>
    /// <param name="measurer">Misst Textbreiten in dieser Schrift.</param>
    public static Document Build(PrintDocument source, string fontName, PrintTextMeasurer measurer) =>
        new PrintDocumentBuilder(source, fontName, measurer).Build();

    private static Unit Mm(double value) => Unit.FromMillimeter(value);

    private Document Build()
    {
        _document.Info.Title = SingleLine(_source.Title);
        _document.Info.Author = Producer;
        PrintStyles.Define(_document, _fontName, _fontSize);

        _section = _document.AddSection();
        var setup = _section.PageSetup;
        setup.PageWidth = Mm(_page.WidthMm);
        setup.PageHeight = Mm(_page.HeightMm);
        setup.TopMargin = Mm(_page.MarginTopMm);
        setup.LeftMargin = Mm(_page.MarginLeftMm);
        setup.RightMargin = Mm(_page.MarginRightMm);
        setup.HeaderDistance = Mm(Math.Min(_page.MarginTopMm, 10) / 2);
        setup.DifferentFirstPageHeaderFooter = false;
        setup.OddAndEvenPagesHeaderFooter = false;

        BuildFooter();
        BuildHead();
        BuildBlocks();

        if (_section.Elements.Count == 0)
        {
            // Auch ein leeres Dokument ergibt eine Seite.
            _section.AddParagraph();
        }

        return _document;
    }

    // ---------------------------------------------------------------------------
    // Fusszeile: Fusstext und Seitenzahl auf jeder Seite
    // ---------------------------------------------------------------------------

    private void BuildFooter()
    {
        var letterhead = _source.Letterhead;
        var text = letterhead?.FooterRichText;
        var hasText = letterhead is not null && !RichText.IsEmpty(text);
        var hasNumbers = letterhead is { ShowPageNumbers: true };
        var setup = _section.PageSetup;
        var bottom = _page.MarginBottomMm;

        if (hasText || hasNumbers)
        {
            // Die Fusszeile steht mit ihrer Unterkante im unteren Rand und wächst nach oben. Der
            // Inhalt der Seite muss darüber enden: Der untere Rand wird so gross wie nötig.
            var distance = Math.Clamp(_page.MarginBottomMm * 0.4, Math.Min(5, _page.MarginBottomMm), 10);
            var height = MeasureHeightMm(elements => WriteFooter(elements, hasText ? text : null, hasNumbers));
            var highest = Math.Max(_page.MarginBottomMm, _page.HeightMm * 0.4);
            bottom = Math.Min(highest, Math.Max(bottom, distance + height + FooterGapMm));
            bottom = Math.Min(bottom, _page.HeightMm - _page.MarginTopMm - PrintDocumentChecker.MinContentMm);

            setup.FooterDistance = Mm(distance);
            WriteFooter(_section.Footers.Primary.Elements, hasText ? text : null, hasNumbers);
        }

        setup.BottomMargin = Mm(bottom);
    }

    private void WriteFooter(DocumentElements target, string? text, bool withNumbers)
    {
        var table = AddLayoutTable(target);
        table.Tag = PrintTags.Footer;
        var content = ContentWidthMm;
        var numberWidth = withNumbers ? Math.Min(PageNumberWidthMm, content / 2) : 0;
        if (text is not null)
        {
            table.AddColumn(Mm(content - numberWidth));
        }

        if (withNumbers)
        {
            table.AddColumn(Mm(text is null ? content : numberWidth));
        }

        var row = table.AddRow();
        if (text is not null)
        {
            row.Borders.Top.Width = PrintStyles.RuleWidth;
            row.Borders.Top.Color = PrintStyles.SoftRule;
            row.TopPadding = Mm(1.8);
            var rightIndent = withNumbers ? 4 : 0;
            row.Cells[0].Format.RightIndent = Mm(rightIndent);
            RichTextWriter.Write(
                row.Cells[0].Elements,
                text,
                PrintStyles.FooterText,
                PrintStyles.FontSizeOf(PrintStyles.FooterText, _fontSize),
                content - numberWidth - rightIndent,
                _measurer);
        }

        if (withNumbers)
        {
            var paragraph = row.Cells[text is null ? 0 : 1].AddParagraph();
            paragraph.Style = PrintStyles.FooterText;
            paragraph.Format.Alignment = ParagraphAlignment.Right;
            paragraph.Elements.Add(new Text(_labels.PageWord + "\x00A0"));
            paragraph.AddPageField();
            paragraph.Elements.Add(new Text("\x00A0" + _labels.OfWord + "\x00A0"));
            paragraph.AddNumPagesField();
        }
    }

    /// <summary>
    /// Misst die Höhe von Inhalt in der Breite des Satzspiegels, indem die PDF-Bibliothek ihn in
    /// einem Hilfsdokument umbricht.
    /// </summary>
    private double MeasureHeightMm(Action<DocumentElements> write)
    {
        const double probeTopMm = 10;
        var probe = new Document();
        PrintStyles.Define(probe, _fontName, _fontSize);
        var section = probe.AddSection();
        section.PageSetup.PageWidth = Mm(_page.WidthMm);
        section.PageSetup.PageHeight = Mm(PrintDocumentChecker.MaxPageMm);
        section.PageSetup.LeftMargin = Mm(_page.MarginLeftMm);
        section.PageSetup.RightMargin = Mm(_page.MarginRightMm);
        section.PageSetup.TopMargin = Mm(probeTopMm);
        section.PageSetup.BottomMargin = Mm(probeTopMm);
        write(section.Elements);

        var renderer = new DocumentRenderer(probe);
        renderer.PrepareDocument();
        var top = Mm(probeTopMm).Point;
        var lowest = top;
        foreach (var info in renderer.GetRenderInfoFromPage(1) ?? [])
        {
            var area = info.LayoutInfo.ContentArea;
            lowest = Math.Max(lowest, area.Y.Point + area.Height.Point);
        }

        return Unit.FromPoint(lowest - top).Millimeter;
    }

    // ---------------------------------------------------------------------------
    // Kopf der ersten Seite: Briefkopf, Adresse im Fenster, Infozeilen
    // ---------------------------------------------------------------------------

    private void BuildHead()
    {
        var letterhead = _source.Letterhead;
        var logo = letterhead?.Logo is { } logoImage ? PrintImages.Load(logoImage, "Das Logo") : null;
        var headerText = letterhead is not null && !RichText.IsEmpty(letterhead.HeaderRichText)
            ? letterhead.HeaderRichText
            : null;
        var address = AddressLines();
        var info = InfoLines(_source.Info);
        var hasAddress = address.Count > 0;
        var hasLetterhead = logo is not null || headerText is not null;

        // Mit Adresse reicht der Briefkopf bis zur Oberkante des Fensters.
        var zoneMm = hasAddress ? Math.Max(0, AddressTopMm - _page.MarginTopMm) : 0;
        if (hasLetterhead || zoneMm > 0)
        {
            AddLetterhead(letterhead, logo, headerText, zoneMm, hasAddress);
        }

        if (hasAddress || info.Count > 0)
        {
            AddAddressAndInfo(address, info, letterhead?.SenderLine);
            After(HeadGapMm);
        }
        else if (hasLetterhead)
        {
            After(LetterheadGapMm);
        }
    }

    private void AddLetterhead(PrintLetterhead? letterhead, LoadedImage? logo, string? headerText, double zoneMm, bool hasAddress)
    {
        var table = AddLayoutTable(_section.Elements);
        table.Tag = PrintTags.Letterhead;
        var content = ContentWidthMm;
        var position = letterhead?.LogoPosition ?? PrintLogoPosition.Left;
        var textSize = PrintStyles.FontSizeOf(PrintStyles.HeaderText, _fontSize);

        double logoWidth = 0;
        double logoHeight = 0;
        if (logo is not null)
        {
            // Über dem Adressfenster ist nur so viel Platz, wie der Rand oben lässt: Ein hohes Logo
            // wird kleiner, damit die Adresse im Fenster bleibt.
            var highest = hasAddress && zoneMm > LogoZoneGapMm + 8
                ? zoneMm - LogoZoneGapMm
                : Math.Max(15, (_page.HeightMm - _page.MarginTopMm - _page.MarginBottomMm) / 5);
            logoWidth = Math.Min(letterhead!.LogoWidthMm, content);
            logoHeight = logo.HeightFor(logoWidth);
            if (logoHeight > highest)
            {
                logoHeight = highest;
                logoWidth = logo.WidthFor(highest);
            }
        }

        var sideBySide = logo is not null
            && headerText is not null
            && position != PrintLogoPosition.Center
            && content - logoWidth - LogoTextGapMm >= 35;

        Row row;
        if (sideBySide)
        {
            var textWidth = content - logoWidth - LogoTextGapMm;
            var logoLeft = position == PrintLogoPosition.Left;
            table.AddColumn(Mm(logoLeft ? logoWidth : textWidth));
            table.AddColumn(Mm(LogoTextGapMm));
            table.AddColumn(Mm(logoLeft ? textWidth : logoWidth));
            row = table.AddRow();
            AddImage(row.Cells[logoLeft ? 0 : 2].Elements, logo!, logoWidth, logoHeight, logoLeft ? ParagraphAlignment.Left : ParagraphAlignment.Right);
            RichTextWriter.Write(
                row.Cells[logoLeft ? 2 : 0].Elements,
                headerText,
                PrintStyles.HeaderText,
                textSize,
                textWidth,
                _measurer,
                logoLeft ? ParagraphAlignment.Right : ParagraphAlignment.Left);
        }
        else
        {
            var alignment = position switch
            {
                PrintLogoPosition.Center => ParagraphAlignment.Center,
                PrintLogoPosition.Right => ParagraphAlignment.Right,
                _ => ParagraphAlignment.Left,
            };
            table.AddColumn(Mm(content));
            row = table.AddRow();
            var cell = row.Cells[0];
            if (logo is not null)
            {
                AddImage(cell.Elements, logo, logoWidth, logoHeight, alignment);
            }

            if (headerText is not null)
            {
                var paragraphs = RichTextWriter.Write(cell.Elements, headerText, PrintStyles.HeaderText, textSize, content, _measurer, alignment);
                if (logo is not null && paragraphs.Count > 0)
                {
                    paragraphs[0].Format.SpaceBefore = Mm(2);
                }
            }
        }

        row.VerticalAlignment = VerticalAlignment.Top;
        if (zoneMm > 0)
        {
            row.HeightRule = RowHeightRule.AtLeast;
            row.Height = Mm(zoneMm);
        }

        _atTop = false;
    }

    private void AddAddressAndInfo(List<string> address, List<PrintInfoLine> info, string? senderLine)
    {
        var hasAddress = address.Count > 0;
        var windowRight = _page.AddressWindowSide == PrintAddressWindowSide.Right;
        var contentLeft = _page.MarginLeftMm;
        var contentRight = _page.WidthMm - _page.MarginRightMm;

        double addressLeft;
        double addressWidth;
        double infoLeft;
        double infoWidth;
        if (windowRight)
        {
            addressLeft = Math.Max(contentLeft, _page.WidthMm - AddressRightInsetMm);
            addressWidth = Math.Clamp(contentRight - addressLeft, 60, 80);
            infoLeft = contentLeft;
            infoWidth = Math.Min(AddressWidthMm, addressLeft - InfoMinGapMm - contentLeft);
        }
        else
        {
            addressLeft = AddressLeftMm;
            addressWidth = AddressWidthMm;
            infoLeft = Math.Max(addressLeft + addressWidth + InfoMinGapMm, contentRight - InfoMaxWidthMm);
            infoWidth = contentRight - infoLeft;
        }

        addressWidth = Math.Max(20, Math.Min(addressWidth, _page.WidthMm - 5 - addressLeft));
        var infoBeside = info.Count > 0 && infoWidth >= InfoMinWidthMm;

        var table = AddLayoutTable(_section.Elements);
        table.Tag = PrintTags.Address;
        int addressColumn;
        if (!infoBeside)
        {
            table.Rows.LeftIndent = Mm(addressLeft - contentLeft);
            table.AddColumn(Mm(addressWidth));
            addressColumn = 0;
        }
        else if (windowRight)
        {
            table.AddColumn(Mm(infoWidth));
            table.AddColumn(Mm(addressLeft - infoLeft - infoWidth));
            table.AddColumn(Mm(addressWidth));
            addressColumn = 2;
        }
        else
        {
            table.Rows.LeftIndent = Mm(addressLeft - contentLeft);
            table.AddColumn(Mm(addressWidth));
            table.AddColumn(Mm(infoLeft - addressLeft - addressWidth));
            table.AddColumn(Mm(infoWidth));
            addressColumn = 0;
        }

        var row = table.AddRow();
        row.VerticalAlignment = VerticalAlignment.Top;
        if (hasAddress)
        {
            row.HeightRule = RowHeightRule.AtLeast;
            row.Height = Mm(AddressZoneHeightMm);
            WriteAddress(row.Cells[addressColumn].Elements, address, senderLine, addressWidth);
        }

        if (infoBeside)
        {
            // Die erste Infozeile steht auf der Höhe der ersten Adresszeile.
            WriteInfo(row.Cells[addressColumn == 0 ? 2 : 0].Elements, info, infoWidth, hasAddress ? SenderZoneMm : 0, PrintStyles.Info, PrintTags.Info);
        }
        else if (info.Count > 0)
        {
            // Zu schmal für Adresse und Infozeilen nebeneinander: Die Infozeilen folgen darunter.
            var below = AddLayoutTable(_section.Elements);
            below.Tag = PrintTags.Info;
            below.AddColumn(Mm(ContentWidthMm));
            WriteInfo(below.AddRow().Cells[0].Elements, info, ContentWidthMm, hasAddress ? 4 : 0, PrintStyles.Info, null);
        }

        _atTop = false;
    }

    private void WriteAddress(DocumentElements target, List<string> address, string? senderLine, double widthMm)
    {
        var lineFit = new TextFit(_measurer, widthMm, _fontSize);
        var sender = SingleLine(senderLine);
        var senderSize = PrintStyles.FontSizeOf(PrintStyles.Sender, _fontSize);
        var senderParagraph = target.AddParagraph();
        senderParagraph.Style = PrintStyles.Sender;
        senderParagraph.Format.LineSpacingRule = LineSpacingRule.Exactly;
        if (sender.Length > 0)
        {
            // Kleine Absenderzeile mit feiner Linie darunter; zusammen SenderZoneMm hoch.
            var lineMm = Unit.FromPoint(senderSize * 1.25).Millimeter;
            senderParagraph.Format.LineSpacing = Mm(lineMm);
            senderParagraph.Format.Borders.Bottom.Width = PrintStyles.HairlineWidth;
            senderParagraph.Format.Borders.Bottom.Color = PrintStyles.SoftRule;
            senderParagraph.Format.Borders.DistanceFromBottom = Unit.FromPoint(1);
            senderParagraph.Format.SpaceAfter = Mm(Math.Max(0.5, SenderZoneMm - lineMm - Unit.FromPoint(1 + PrintStyles.HairlineWidth).Millimeter));
            PrintText.Append(senderParagraph, sender, new TextFit(_measurer, widthMm, senderSize));
        }
        else
        {
            senderParagraph.Format.LineSpacing = Mm(SenderZoneMm);
        }

        foreach (var line in address)
        {
            var paragraph = target.AddParagraph();
            if (line.Length == 0)
            {
                paragraph.Elements.Add(new Text("\x00A0"));
            }
            else
            {
                PrintText.Append(paragraph, line, lineFit);
            }
        }
    }

    /// <summary>Zeilen aus Bezeichnung und Wert als Absätze mit hängendem Einzug: Die Werte stehen bündig untereinander.</summary>
    private void WriteInfo(DocumentElements target, List<PrintInfoLine> lines, double widthMm, double topMm, string style, string? tag)
    {
        var size = PrintStyles.FontSizeOf(style, _fontSize);
        double labelWidth = 0;
        foreach (var line in lines)
        {
            labelWidth = Math.Max(labelWidth, _measurer.WidthMm(SingleLine(line.Label), size));
        }

        if (labelWidth > 0)
        {
            labelWidth = Math.Min(labelWidth + LabelGapMm, widthMm * 0.55);
        }

        var first = true;
        foreach (var line in lines)
        {
            var paragraph = target.AddParagraph();
            paragraph.Style = style;
            if (first)
            {
                paragraph.Format.SpaceBefore = Mm(topMm);
                paragraph.Tag = tag;
                first = false;
            }

            var atLineStart = true;
            if (labelWidth > 0)
            {
                paragraph.Format.LeftIndent = Mm(labelWidth);
                paragraph.Format.FirstLineIndent = Mm(-labelWidth);
                paragraph.Format.TabStops.ClearAll();
                paragraph.Format.TabStops.AddTabStop(Mm(labelWidth));
                var label = paragraph.AddFormattedText();
                label.Color = PrintStyles.Muted;
                PrintText.Append(label.Elements, SingleLine(line.Label), ref atLineStart, new TextFit(_measurer, widthMm, size));
                paragraph.AddTab();
                atLineStart = true;
            }

            PrintText.Append(paragraph.Elements, line.Value, ref atLineStart, new TextFit(_measurer, widthMm - labelWidth, size));
        }
    }

    private List<string> AddressLines()
    {
        var lines = new List<string>();
        foreach (var line in _source.Address?.Lines ?? [])
        {
            var clean = SingleLine(line).Trim();
            if (clean.Length > 0 || lines.Count > 0)
            {
                lines.Add(clean);
            }
        }

        while (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines;
    }

    private static List<PrintInfoLine> InfoLines(IReadOnlyList<PrintInfoLine>? source)
    {
        var lines = new List<PrintInfoLine>();
        foreach (var line in source ?? [])
        {
            if (line is null || (PrintText.IsBlank(line.Label) && PrintText.IsBlank(line.Value)))
            {
                continue;
            }

            lines.Add(line);
        }

        return lines;
    }

    // ---------------------------------------------------------------------------
    // Bausteine im Fluss
    // ---------------------------------------------------------------------------

    private void BuildBlocks()
    {
        var tableNumber = 0;
        foreach (var block in _source.Blocks ?? [])
        {
            switch (block)
            {
                case PrintHeading heading:
                    AddHeading(heading);
                    break;
                case PrintRichText richText:
                    AddRichText(richText);
                    break;
                case PrintKeyValues keyValues:
                    AddKeyValues(keyValues);
                    break;
                case PrintTable table:
                    AddTable(table, ++tableNumber);
                    break;
                case PrintSpacer spacer:
                    _gapMm = (_gapExact ? _gapMm : 0) + Math.Max(0, spacer.HeightMm);
                    _gapExact = true;
                    break;
                case PrintPageBreak:
                    // Erst gesetzt, wenn danach etwas kommt: kein leeres Blatt am Anfang oder am
                    // Ende, und mehrere Umbrüche hintereinander ergeben einen.
                    _pageBreakPending = _section.Elements.Count > 0;
                    _gapMm = 0;
                    _gapExact = false;
                    _atTop = true;
                    break;
                case PrintSignature signature:
                    AddSignature(signature);
                    break;
                case PrintPaymentSlip paymentSlip:
                    AddPaymentSlip(paymentSlip);
                    break;
                case PrintBarcode barcode:
                    AddFlowImage(BarcodeDrawing.Draw(barcode, FlowHeightMm), barcode.Alignment, barcode.ShowText ? barcode.Text : null);
                    break;
                case PrintPicture picture:
                    AddFlowImage(PrintPictures.Fit(picture, FlowHeightMm), picture.Alignment, null);
                    break;
            }
        }
    }

    /// <summary>Höhe zwischen dem oberen Rand und der Fusszeile, die ein Baustein höchstens haben kann.</summary>
    private double FlowHeightMm => _page.HeightMm - _page.MarginTopMm - _section.PageSetup.BottomMargin.Millimeter;

    /// <summary>
    /// Strichcode oder Bild im Fluss: eine Tabelle ohne Linien mit einer Spalte in der Breite des Bilds, im Satzspiegel
    /// ausgerichtet; der Klartext steht mittig darunter in derselben Zeile, die nie auf zwei Seiten geteilt wird. Der
    /// Klartext ist immer eine Zeile (<see cref="BarcodeCaption"/>), denn die Prüfung rechnet nur mit einer.
    /// </summary>
    private void AddFlowImage(FlowImage image, PrintAlignment alignment, string? caption)
    {
        var width = Math.Min(image.WidthMm, ContentWidthMm);
        StartContent();
        BeforeTable(PrintStyles.BlockGapMm);
        var table = AddLayoutTable(_section.Elements);
        table.Tag = PrintTags.FlowImage;
        table.Rows.Alignment = alignment switch
        {
            PrintAlignment.Center => RowAlignment.Center,
            PrintAlignment.Right => RowAlignment.Right,
            _ => RowAlignment.Left,
        };
        table.AddColumn(Mm(width));
        var cell = table.AddRow().Cells[0];

        // Schrift 1 Punkt: Die Zeile ist so hoch wie das Bild, ohne Unterlänge darunter.
        var paragraph = cell.AddParagraph();
        paragraph.Format.Alignment = ParagraphAlignment.Center;
        paragraph.Format.Font.Size = Unit.FromPoint(1);
        var picture = paragraph.AddImage(image.Image.Name);
        picture.LockAspectRatio = false;
        picture.Width = Mm(width);
        picture.Height = Mm(image.HeightMm);
        picture.Interpolate = image.Interpolate;

        if (caption is not null)
        {
            var text = cell.AddParagraph();
            text.Format.Alignment = ParagraphAlignment.Center;
            text.Format.Font.Size = Unit.FromPoint(PrintBarcodeRules.TextSizePt);
            text.Format.SpaceBefore = Mm(1);
            PrintText.Append(text, BarcodeCaption.Line(caption, _measurer, width));
        }

        After(PrintStyles.BlockGapMm);
    }

    /// <summary>
    /// Zahlteil mit Empfangsschein: Im Fluss steht nur ein leerer Platzhalter von 105 mm Höhe mit dem vorbereiteten
    /// Zahlteil als Marke. Er hält den Platz am Fuss der Seite frei und wandert auf eine neue Seite, wenn der Platz
    /// nicht reicht; gezeichnet wird der Zahlteil beim Schreiben der Seite (<see cref="PaymentSlipPages"/>).
    /// </summary>
    private void AddPaymentSlip(PrintPaymentSlip paymentSlip)
    {
        var availableMm = _page.HeightMm - _page.MarginTopMm - _section.PageSetup.BottomMargin.Millimeter;
        if (availableMm < PaymentSlipGeometry.HeightMm + 1)
        {
            throw new PrintDocumentException(
                "Die Seite ist zu niedrig für den Zahlteil: Zwischen dem oberen Rand und der Fusszeile braucht er 105 mm.");
        }

        StartContent();
        var placeholder = AddExactSpace(_section.Elements, PaymentSlipGeometry.HeightMm);
        placeholder.Tag = PreparedPaymentSlip.Create(paymentSlip, _labels.Language);
        After(0);
    }

    private void AddHeading(PrintHeading heading)
    {
        if (PrintText.IsBlank(heading.Text))
        {
            return;
        }

        var (top, bottom) = heading.Level switch
        {
            <= 1 => (6.0, 4.5),
            2 => (6.0, 2.5),
            _ => (4.5, 1.5),
        };
        StartContent();
        var style = PrintStyles.HeadingStyle(heading.Level);
        var paragraph = _section.AddParagraph();
        paragraph.Style = style;
        Before(paragraph, top);
        PrintText.Append(paragraph, heading.Text, new TextFit(_measurer, ContentWidthMm, PrintStyles.FontSizeOf(style, _fontSize), Bold: true));
        After(bottom);
    }

    private void AddRichText(PrintRichText richText)
    {
        if (RichText.IsEmpty(richText.RichText))
        {
            return;
        }

        StartContent();
        var paragraphs = RichTextWriter.Write(_section.Elements, richText.RichText, PrintStyles.Body, _fontSize, ContentWidthMm, _measurer);
        if (paragraphs.Count == 0)
        {
            return;
        }

        Before(paragraphs[0], PrintStyles.BlockGapMm);
        After(PrintStyles.BlockGapMm);
    }

    private void AddKeyValues(PrintKeyValues keyValues)
    {
        var lines = InfoLines(keyValues.Lines);
        if (lines.Count == 0)
        {
            return;
        }

        double labelWidth = 0;
        foreach (var line in lines)
        {
            labelWidth = Math.Max(labelWidth, _measurer.WidthMm(SingleLine(line.Label), _fontSize));
        }

        var content = ContentWidthMm;
        labelWidth = Math.Clamp(labelWidth + 6, Math.Min(25, content * 0.45), content * 0.45);

        StartContent();
        BeforeTable(PrintStyles.BlockGapMm);
        var table = AddLayoutTable(_section.Elements);
        table.Tag = PrintTags.KeyValues;
        table.TopPadding = Mm(0.5);
        table.BottomPadding = Mm(0.5);
        table.AddColumn(Mm(labelWidth));
        table.AddColumn(Mm(content - labelWidth));
        table.Columns[0].RightPadding = Mm(3);
        var labelFit = new TextFit(_measurer, labelWidth - 3, _fontSize);
        var valueFit = new TextFit(_measurer, content - labelWidth, _fontSize);
        foreach (var line in lines)
        {
            var row = table.AddRow();
            var label = row.Cells[0].AddParagraph();
            label.Format.Font.Color = PrintStyles.Muted;
            PrintText.Append(label, line.Label, labelFit);
            PrintText.Append(row.Cells[1].AddParagraph(), line.Value, valueFit);
        }

        After(PrintStyles.BlockGapMm);
    }

    private void AddSignature(PrintSignature signature)
    {
        var image = signature.Image is null ? null : PrintImages.Load(signature.Image, "Das Bild der Unterschrift");
        StartContent();
        var first = true;
        if (!PrintText.IsBlank(signature.Caption))
        {
            var caption = _section.AddParagraph();
            caption.Style = PrintStyles.Body;
            caption.Tag = PrintTags.Signature;
            caption.Format.KeepWithNext = true;
            caption.Format.KeepTogether = true;
            Before(caption, PrintStyles.SignatureGapMm);
            PrintText.Append(caption, signature.Caption, new TextFit(_measurer, ContentWidthMm, _fontSize));
            first = false;
        }

        Paragraph space;
        if (image is null)
        {
            // Freier Platz zum Unterschreiben.
            space = AddExactSpace(_section.Elements, PrintStyles.SignatureSpaceMm);
        }
        else
        {
            var height = Math.Min(PrintStyles.SignatureImageMaxHeightMm, image.HeightFor(PrintStyles.SignatureImageMaxWidthMm));
            space = AddImage(_section.Elements, image, image.WidthFor(height), height, ParagraphAlignment.Left);
            space.Format.SpaceBefore = Mm(1.5);
        }

        space.Format.KeepWithNext = true;
        if (first)
        {
            space.Tag = PrintTags.Signature;
            Before(space, PrintStyles.SignatureGapMm);
        }

        After(0);
    }

    // ---------------------------------------------------------------------------
    // Tabelle
    // ---------------------------------------------------------------------------

    private void AddTable(PrintTable source, int number)
    {
        var columns = source.Columns ?? [];
        if (columns.Count == 0)
        {
            return;
        }

        var widths = ColumnWidths(columns, ContentWidthMm);
        StartContent();
        BeforeTable(PrintStyles.TableGapMm);

        var table = _section.Elements.AddTable();
        table.Tag = PrintTags.Table + ":" + number;
        table.Style = PrintStyles.Table;
        table.TopPadding = Mm(PrintStyles.CellPaddingVerticalMm);
        table.BottomPadding = Mm(PrintStyles.CellPaddingVerticalMm);
        table.LeftPadding = Mm(PrintStyles.CellPaddingHorizontalMm);
        table.RightPadding = Mm(PrintStyles.CellPaddingHorizontalMm);

        for (var index = 0; index < columns.Count; index++)
        {
            var column = table.AddColumn(Mm(widths[index]));
            column.Format.Alignment = columns[index]?.Alignment switch
            {
                PrintAlignment.Right => ParagraphAlignment.Right,
                PrintAlignment.Center => ParagraphAlignment.Center,
                _ => ParagraphAlignment.Left,
            };
        }

        // Text und Linien schliessen bündig mit dem Satzspiegel ab.
        table.Columns[0].LeftPadding = Unit.Zero;
        table.Columns[columns.Count - 1].RightPadding = Unit.Zero;

        // Platz für den Text je Spalte: Breite ohne Innenabstand. Überlange Wörter werden umbrochen.
        var textSize = PrintStyles.FontSizeOf(PrintStyles.Table, _fontSize);
        var regularFits = new TextFit[columns.Count];
        var boldFits = new TextFit[columns.Count];
        for (var index = 0; index < columns.Count; index++)
        {
            var padding = (index == 0 ? 0 : PrintStyles.CellPaddingHorizontalMm) + (index == columns.Count - 1 ? 0 : PrintStyles.CellPaddingHorizontalMm);
            regularFits[index] = new TextFit(_measurer, widths[index] - padding, textSize);
            boldFits[index] = regularFits[index] with { Bold = true };
        }

        var groupFit = new TextFit(_measurer, widths.Sum() - PrintStyles.CellPaddingHorizontalMm, textSize, Bold: true);

        if (columns.Any(column => !PrintText.IsBlank(column?.Header)))
        {
            var header = table.AddRow();
            header.HeadingFormat = source.RepeatHeaderOnEachPage;
            header.VerticalAlignment = VerticalAlignment.Bottom;
            header.Format.Font.Bold = true;
            header.Borders.Bottom.Width = PrintStyles.HeaderRuleWidth;
            header.Borders.Bottom.Color = PrintStyles.Rule;
            for (var index = 0; index < columns.Count; index++)
            {
                PrintText.Append(header.Cells[index].AddParagraph(), columns[index]?.Header, boldFits[index]);
            }
        }

        var rows = source.Rows ?? [];
        Row? previous = null;
        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            var sourceRow = rows[rowIndex];
            if (sourceRow is null)
            {
                continue;
            }

            var cells = sourceRow.Cells ?? [];
            var style = sourceRow.Style;
            var nextStyle = NextRowStyle(rows, rowIndex);
            var row = table.AddRow();

            if (style == PrintRowStyle.GroupHeader)
            {
                // Titel der Gruppe: fett über die ganze Breite, zusammen mit der ersten Zeile der Gruppe.
                row.Format.Font.Bold = true;
                row.Format.Alignment = ParagraphAlignment.Left;
                row.TopPadding = Mm(previous is null ? PrintStyles.CellPaddingVerticalMm : 3);
                row.Borders.Bottom.Width = PrintStyles.RuleWidth;
                row.Borders.Bottom.Color = PrintStyles.SoftRule;
                row.KeepWith = nextStyle is null ? 0 : 1;
                var cell = row.Cells[0];
                cell.MergeRight = columns.Count - 1;
                PrintText.Append(cell.AddParagraph(), cells.Count > 0 ? cells[0] : null, groupFit);
                previous = row;
                continue;
            }

            var fits = style == PrintRowStyle.Total ? boldFits : regularFits;
            for (var index = 0; index < columns.Count && index < cells.Count; index++)
            {
                var text = cells[index];
                if (!string.IsNullOrEmpty(text))
                {
                    PrintText.Append(row.Cells[index].AddParagraph(), text, fits[index]);
                }
            }

            switch (style)
            {
                case PrintRowStyle.Subtotal:
                    // Linie darüber; die Summe bleibt bei der letzten Zeile, zu der sie gehört.
                    row.Borders.Top.Width = PrintStyles.RuleWidth;
                    row.Borders.Top.Color = PrintStyles.Rule;
                    row.BottomPadding = Mm(nextStyle is null ? PrintStyles.CellPaddingVerticalMm : 2.2);
                    KeepWithNext(previous);
                    break;

                case PrintRowStyle.Total:
                    // Fett, Linie darüber, doppelte Linie darunter. Die doppelte Linie ist eine eigene,
                    // sehr niedrige Zeile mit Linie oben und unten.
                    row.Format.Font.Bold = true;
                    row.Borders.Top.Width = PrintStyles.HeaderRuleWidth;
                    row.Borders.Top.Color = PrintStyles.Rule;
                    row.KeepWith = 1;
                    KeepWithNext(previous);
                    var rule = table.AddRow();
                    rule.HeightRule = RowHeightRule.Exactly;
                    rule.Height = Unit.FromPoint(PrintStyles.DoubleRuleGapPt);
                    rule.TopPadding = Unit.Zero;
                    rule.BottomPadding = Unit.Zero;
                    rule.Borders.Top.Width = PrintStyles.RuleWidth;
                    rule.Borders.Top.Color = PrintStyles.Rule;
                    rule.Borders.Bottom.Width = PrintStyles.RuleWidth;
                    rule.Borders.Bottom.Color = PrintStyles.Rule;
                    rule.Cells[0].MergeRight = columns.Count - 1;
                    previous = rule;
                    continue;

                default:
                    // Feine Linie darunter – ausser die nächste Zeile bringt ihre eigene Linie mit.
                    if (nextStyle is not (PrintRowStyle.Subtotal or PrintRowStyle.Total))
                    {
                        row.Borders.Bottom.Width = PrintStyles.HairlineWidth;
                        row.Borders.Bottom.Color = PrintStyles.Hairline;
                    }

                    break;
            }

            previous = row;
        }

        _atTop = false;
        After(PrintStyles.TableGapMm);
    }

    private static PrintRowStyle? NextRowStyle(IReadOnlyList<PrintTableRow> rows, int index)
    {
        for (var next = index + 1; next < rows.Count; next++)
        {
            if (rows[next] is { } row)
            {
                return row.Style;
            }
        }

        return null;
    }

    private static void KeepWithNext(Row? row)
    {
        if (row is not null && row.KeepWith < 1 && !row.HeadingFormat)
        {
            row.KeepWith = 1;
        }
    }

    /// <summary>
    /// Breiten der Spalten: feste wie angegeben, Spalten ohne Breite teilen sich den Rest. Was
    /// zusammen breiter ist als der Satzspiegel, wird im gleichen Verhältnis schmaler.
    /// </summary>
    internal static double[] ColumnWidths(IReadOnlyList<PrintTableColumn> columns, double availableMm)
    {
        var widths = new double[columns.Count];
        double fixedSum = 0;
        var flexible = 0;
        for (var index = 0; index < columns.Count; index++)
        {
            var width = columns[index]?.WidthMm ?? 0;
            if (width > 0)
            {
                widths[index] = width;
                fixedSum += width;
            }
            else
            {
                flexible++;
            }
        }

        if (flexible > 0)
        {
            var share = Math.Max(MinFlexibleColumnMm, (availableMm - fixedSum) / flexible);
            for (var index = 0; index < widths.Length; index++)
            {
                if (widths[index] <= 0)
                {
                    widths[index] = share;
                }
            }
        }

        var total = widths.Sum();
        if (total > availableMm)
        {
            var scale = availableMm / total;
            for (var index = 0; index < widths.Length; index++)
            {
                widths[index] *= scale;
            }
        }

        return widths;
    }

    // ---------------------------------------------------------------------------
    // Hilfen
    // ---------------------------------------------------------------------------

    /// <summary>Setzt einen ausstehenden Seitenumbruch, bevor ein Baustein etwas ausgibt.</summary>
    private void StartContent()
    {
        if (_pageBreakPending)
        {
            _section.AddPageBreak();
            _pageBreakPending = false;
        }
    }

    /// <summary>Abstand vor einem Absatz: der grössere aus dem, was der Vorgänger verlangt, und dem eigenen.</summary>
    private void Before(Paragraph paragraph, double topMm)
    {
        var gap = TakeGap(topMm);
        if (gap > 0)
        {
            paragraph.Format.SpaceBefore = Mm(gap);
        }
    }

    /// <summary>Abstand vor einer Tabelle; sie kennt keinen eigenen, darum ein leerer Absatz genau dieser Höhe.</summary>
    private void BeforeTable(double topMm)
    {
        var gap = TakeGap(topMm);
        if (gap > 0)
        {
            AddExactSpace(_section.Elements, gap).Tag = PrintTags.Spacer;
        }
    }

    private double TakeGap(double topMm)
    {
        var gap = _gapExact ? _gapMm : _atTop ? 0 : Math.Max(_gapMm, topMm);
        _gapMm = 0;
        _gapExact = false;
        _atTop = false;
        return gap;
    }

    private void After(double bottomMm)
    {
        _gapMm = bottomMm;
        _gapExact = false;
        _atTop = false;
    }

    private static Paragraph AddExactSpace(DocumentElements target, double heightMm)
    {
        var paragraph = target.AddParagraph();
        paragraph.Format.LineSpacingRule = LineSpacingRule.Exactly;
        paragraph.Format.LineSpacing = Mm(heightMm);
        paragraph.Format.Font.Size = Unit.FromPoint(1);
        return paragraph;
    }

    private static Paragraph AddImage(DocumentElements target, LoadedImage image, double widthMm, double heightMm, ParagraphAlignment alignment)
    {
        var paragraph = target.AddParagraph();
        paragraph.Format.Alignment = alignment;
        var picture = paragraph.AddImage(image.Name);
        picture.LockAspectRatio = false;
        picture.Width = Mm(widthMm);
        picture.Height = Mm(heightMm);
        return paragraph;
    }

    /// <summary>Tabelle ohne Linien und ohne Innenabstand: ein Raster für die Anordnung.</summary>
    private static Table AddLayoutTable(DocumentElements target)
    {
        var table = target.AddTable();
        table.TopPadding = Unit.Zero;
        table.BottomPadding = Unit.Zero;
        table.LeftPadding = Unit.Zero;
        table.RightPadding = Unit.Zero;
        return table;
    }

    /// <summary>Bereinigter Text in einer Zeile: Zeilenumbrüche und Tabulatoren werden Leerzeichen.</summary>
    private static string SingleLine(string? text) =>
        PrintText.Clean(text).Replace('\n', ' ').Replace('\t', ' ');
}
