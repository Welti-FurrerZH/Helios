using PdfSharp.Drawing;
using static Helios.Shared.Printing.PaymentSlip.PaymentSlipGeometry;

namespace Helios.Shared.Printing.PaymentSlip;

/// <summary>
/// Zeichnet Empfangsschein und Zahlteil als Vektor an den Fuss einer Seite: Trennlinien mit Scherensymbol, Titel,
/// Abschnitte mit Überschrift und Wert, QR-Code aus gefüllten Rechtecken mit dem Schweizer Kreuz in der Mitte, leere
/// Felder mit Eckmarken. Alle Masse stehen in <see cref="PaymentSlipGeometry"/>.
/// </summary>
internal sealed class PaymentSlipPainter
{
    private const double PointsPerMillimeter = 72 / 25.4;

    /// <summary>Stufen des Zahlteils: Überschrift 8 und Wert 10 Punkt; wird der Platz knapp, kleiner bis 6 und 8, zuletzt eine Zeile je Wert.</summary>
    internal static readonly SlipTextStyle[] PaymentStyles =
    [
        new(PaymentHeadingPt, PaymentValuePt, PaymentPitchPt, false),
        new(7, 9, 10, false),
        new(6, 8, 9, false),
        new(6, 8, 9, true),
    ];

    /// <summary>Stufen des Empfangsscheins: Überschrift 6 und Wert 8 Punkt; wird der Platz knapp, eine Zeile je Wert.</summary>
    internal static readonly SlipTextStyle[] ReceiptStyles =
    [
        new(ReceiptHeadingPt, ReceiptValuePt, ReceiptPitchPt, false),
        new(ReceiptHeadingPt, ReceiptValuePt, ReceiptPitchPt, true),
    ];

    private readonly XGraphics _graphics;
    private readonly double _top;
    private readonly string _fontName;
    private readonly Dictionary<(double Size, bool Bold), XFont> _fonts = [];

    private PaymentSlipPainter(XGraphics graphics, double topPt, string fontName)
    {
        _graphics = graphics;
        _top = topPt;
        _fontName = fontName;
    }

    /// <summary>Zeichnet den Zahlteil an den Fuss der Seite.</summary>
    /// <param name="graphics">Die Zeichenfläche der Seite (Einheit Punkt, Ursprung oben links).</param>
    /// <param name="pageHeightPt">Höhe der Seite in Punkt.</param>
    /// <param name="slip">Der vorbereitete Zahlteil.</param>
    /// <param name="fontName">Die Schrift (Arial oder ihr Ersatz).</param>
    public static void Draw(XGraphics graphics, double pageHeightPt, PreparedPaymentSlip slip, string fontName)
    {
        var painter = new PaymentSlipPainter(graphics, pageHeightPt - Pt(HeightMm), fontName);
        painter.DrawSeparators();
        painter.DrawReceipt(slip);
        painter.DrawPaymentPart(slip);
    }

    /// <summary>Die Abschnitte des Empfangsscheins: Konto und Zahlungsempfänger, Referenz, Zahlungspflichtiger.</summary>
    internal static List<SlipSection> ReceiptSections(PreparedPaymentSlip slip)
    {
        var sections = new List<SlipSection> { AccountSection(slip) };
        if (slip.ReferenceDisplay.Length > 0)
        {
            sections.Add(new SlipSection(slip.Labels.Reference, [slip.ReferenceDisplay]));
        }

        sections.Add(slip.DebtorLines.Count > 0
            ? new SlipSection(slip.Labels.PayableBy, slip.DebtorLines)
            : new SlipSection(slip.Labels.PayableByBlank, [], ReceiptDebtorBoxWidthMm, ReceiptDebtorBoxHeightMm));
        return sections;
    }

    /// <summary>Die Abschnitte des Zahlteils: wie der Empfangsschein, dazu «Zusätzliche Informationen».</summary>
    internal static List<SlipSection> PaymentSections(PreparedPaymentSlip slip)
    {
        var sections = new List<SlipSection> { AccountSection(slip) };
        if (slip.ReferenceDisplay.Length > 0)
        {
            sections.Add(new SlipSection(slip.Labels.Reference, [slip.ReferenceDisplay]));
        }

        if (slip.Message.Length > 0 || slip.Content.BillInformation.Length > 0)
        {
            sections.Add(new SlipSection(slip.Labels.AdditionalInformation, [slip.Message, slip.Content.BillInformation]));
        }

        sections.Add(slip.DebtorLines.Count > 0
            ? new SlipSection(slip.Labels.PayableBy, slip.DebtorLines)
            : new SlipSection(slip.Labels.PayableByBlank, [], PaymentDebtorBoxWidthMm, PaymentDebtorBoxHeightMm));
        return sections;
    }

    private static SlipSection AccountSection(PreparedPaymentSlip slip) =>
        new(slip.Labels.Account, [slip.AccountDisplay, .. slip.CreditorLines]);

    private static double Pt(double millimeters) => millimeters * PointsPerMillimeter;

    private double X(double millimeters) => Pt(millimeters);

    private double Y(double millimeters) => _top + Pt(millimeters);

    // ---------------------------------------------------------------------------
    // Trennlinien
    // ---------------------------------------------------------------------------

    private void DrawSeparators()
    {
        var pen = new XPen(XColors.Black, SeparatorLinePt);
        _graphics.DrawLine(pen, X(0), Y(0), X(WidthMm), Y(0));
        _graphics.DrawLine(pen, X(ReceiptWidthMm), Y(0), X(ReceiptWidthMm), Y(HeightMm));

        // Schere auf der waagrechten Linie nach rechts, auf der senkrechten nach unten.
        DrawScissors(MarginMm + 2, 0, 0);
        DrawScissors(ReceiptWidthMm, MarginMm + 2, 90);
    }

    /// <summary>Scherensymbol als Vektor: zwei Griffe, zwei gekreuzte Klingen; die Schnittlinie läuft durch die Mitte.</summary>
    private void DrawScissors(double xMm, double yMm, double angle)
    {
        var state = _graphics.Save();
        _graphics.TranslateTransform(X(xMm), Y(yMm));
        _graphics.RotateTransform(angle);

        var ring = new XPen(XColors.Black, 0.6);
        _graphics.DrawEllipse(ring, XBrushes.White, Pt(0), Pt(-1.65), Pt(1.7), Pt(1.3));
        _graphics.DrawEllipse(ring, XBrushes.White, Pt(0), Pt(0.35), Pt(1.7), Pt(1.3));

        var blade = new XPen(XColors.Black, 0.9) { LineCap = XLineCap.Round };
        _graphics.DrawLine(blade, Pt(1.55), Pt(-0.65), Pt(5.2), Pt(0.6));
        _graphics.DrawLine(blade, Pt(1.55), Pt(0.65), Pt(5.2), Pt(-0.6));
        _graphics.Restore(state);
    }

    // ---------------------------------------------------------------------------
    // Empfangsschein
    // ---------------------------------------------------------------------------

    private void DrawReceipt(PreparedPaymentSlip slip)
    {
        var labels = slip.Labels;
        Text(labels.Receipt, ReceiptLeftMm, Y(TitleTopMm) + Cap(TitlePt), TitlePt, true);

        var layout = PaymentSlipText.Fit(
            ReceiptSections(slip),
            Pt(ReceiptTextWidthMm),
            Pt(ReceiptInformationHeightMm),
            ReceiptStyles,
            Measure);
        DrawLayout(layout, ReceiptLeftMm, ReceiptInformationTopMm);

        // Währung und Betrag
        var labelBaseline = Y(ReceiptAmountTopMm) + Cap(ReceiptHeadingPt);
        var valueBaseline = labelBaseline + ReceiptAmountPitchPt;
        Text(labels.Currency, ReceiptLeftMm, labelBaseline, ReceiptHeadingPt, true);
        Text(labels.Amount, ReceiptLeftMm + ReceiptAmountColumnMm, labelBaseline, ReceiptHeadingPt, true);
        Text(slip.Currency, ReceiptLeftMm, valueBaseline, ReceiptValuePt, false);
        if (slip.AmountDisplay is not null)
        {
            Text(slip.AmountDisplay, ReceiptLeftMm + ReceiptAmountColumnMm, valueBaseline, ReceiptValuePt, false);
        }
        else
        {
            DrawCorners(ReceiptRightMm - ReceiptAmountBoxWidthMm, ReceiptAmountTopMm, ReceiptAmountBoxWidthMm, ReceiptAmountBoxHeightMm);
        }

        // Annahmestelle, rechtsbündig
        var width = Measure(labels.AcceptancePoint, AcceptancePt, true);
        _graphics.DrawString(
            labels.AcceptancePoint,
            Font(AcceptancePt, true),
            XBrushes.Black,
            X(ReceiptRightMm) - width,
            Y(ReceiptAcceptanceTopMm) + Cap(AcceptancePt));
    }

    // ---------------------------------------------------------------------------
    // Zahlteil
    // ---------------------------------------------------------------------------

    private void DrawPaymentPart(PreparedPaymentSlip slip)
    {
        var labels = slip.Labels;
        Text(labels.PaymentPart, PaymentLeftMm, Y(TitleTopMm) + Cap(TitlePt), TitlePt, true);

        DrawQrCode(slip.Code, PaymentLeftMm, QrTopMm, QrSizeMm);

        // Währung und Betrag
        var labelBaseline = Y(PaymentAmountTopMm) + Cap(PaymentHeadingPt);
        var valueBaseline = labelBaseline + PaymentAmountPitchPt;
        Text(labels.Currency, PaymentLeftMm, labelBaseline, PaymentHeadingPt, true);
        Text(labels.Amount, PaymentLeftMm + PaymentAmountColumnMm, labelBaseline, PaymentHeadingPt, true);
        Text(slip.Currency, PaymentLeftMm, valueBaseline, PaymentValuePt, false);
        if (slip.AmountDisplay is not null)
        {
            Text(slip.AmountDisplay, PaymentLeftMm + PaymentAmountColumnMm, valueBaseline, PaymentValuePt, false);
        }
        else
        {
            // Das Feld steht unter «Betrag» neben der Währung, mit der Oberkante auf der Höhe ihrer Grossbuchstaben;
            // links bleibt Platz für die Währung, rechts Abstand zu den Angaben.
            DrawCorners(
                PaymentLeftMm + PaymentAmountBoxLeftMm,
                (valueBaseline - Cap(PaymentValuePt) - _top) / PointsPerMillimeter,
                PaymentAmountBoxWidthMm,
                PaymentAmountBoxHeightMm);
        }

        var layout = PaymentSlipText.Fit(
            PaymentSections(slip),
            Pt(InformationWidthMm),
            Pt(InformationHeightMm),
            PaymentStyles,
            Measure);
        DrawLayout(layout, InformationLeftMm, InformationTopMm);

        // Alternative Verfahren
        var baseline = Y(FurtherInformationTopMm) + Cap(FurtherInformationPt);
        foreach (var scheme in slip.Content.AlternativeSchemes)
        {
            var line = PaymentSlipText.Truncate(scheme, Pt(FurtherInformationWidthMm), FurtherInformationPt, false, Measure);
            Text(line, PaymentLeftMm, baseline, FurtherInformationPt, false);
            baseline += FurtherInformationPitchPt;
        }
    }

    /// <summary>
    /// QR-Code als ein Pfad aus gefüllten Rechtecken (je Zeile zusammenhängende dunkle Module als ein Rechteck), darüber
    /// das Schweizer Kreuz: weisses Quadrat von 7 mm, darin ein schwarzes Quadrat mit weissem Kreuz.
    /// </summary>
    private void DrawQrCode(SwissQrCode code, double leftMm, double topMm, double sizeMm)
    {
        var size = code.Size;
        var module = Pt(sizeMm) / size;
        var left = X(leftMm);
        var top = Y(topMm);
        var path = new XGraphicsPath { FillMode = XFillMode.Winding };
        for (var row = 0; row < size; row++)
        {
            var column = 0;
            while (column < size)
            {
                if (!code.Modules[row, column])
                {
                    column++;
                    continue;
                }

                var start = column;
                while (column < size && code.Modules[row, column])
                {
                    column++;
                }

                path.AddRectangle(left + (start * module), top + (row * module), (column - start) * module, module);
            }
        }

        _graphics.DrawPath(XBrushes.Black, path);

        // Schweizer Kreuz nach der Vorlage von SIX (Masse im Verhältnis zu 7 mm).
        var cross = Pt(CrossSizeMm);
        var crossLeft = left + ((Pt(sizeMm) - cross) / 2);
        var crossTop = top + ((Pt(sizeMm) - cross) / 2);
        var border = cross * 1.42 / 19.8;
        var barLength = cross * 11 / 19.8;
        var barWidth = cross * 3.3 / 19.8;
        _graphics.DrawRectangle(XBrushes.White, crossLeft, crossTop, cross, cross);
        _graphics.DrawRectangle(XBrushes.Black, crossLeft + border, crossTop + border, cross - (2 * border), cross - (2 * border));
        _graphics.DrawRectangle(XBrushes.White, crossLeft + ((cross - barWidth) / 2), crossTop + ((cross - barLength) / 2), barWidth, barLength);
        _graphics.DrawRectangle(XBrushes.White, crossLeft + ((cross - barLength) / 2), crossTop + ((cross - barWidth) / 2), barLength, barWidth);
    }

    // ---------------------------------------------------------------------------
    // Hilfen
    // ---------------------------------------------------------------------------

    private void DrawLayout(SlipTextLayout layout, double leftMm, double topMm)
    {
        foreach (var line in layout.Lines)
        {
            var size = line.IsHeading ? layout.Style.HeadingPt : layout.Style.ValuePt;
            Text(line.Text, leftMm, Y(topMm) + line.BaselinePt, size, line.IsHeading);
        }

        foreach (var box in layout.Boxes)
        {
            DrawCorners(leftMm, topMm + (box.TopPt / PointsPerMillimeter), box.WidthMm, box.HeightMm);
        }
    }

    /// <summary>Eckmarken eines leeren Felds: an jeder Ecke zwei Striche von 3 mm, 0.75 Punkt stark.</summary>
    private void DrawCorners(double leftMm, double topMm, double widthMm, double heightMm)
    {
        var pen = new XPen(XColors.Black, CornerLinePt) { LineCap = XLineCap.Square };
        var left = X(leftMm);
        var top = Y(topMm);
        var right = X(leftMm + widthMm);
        var bottom = Y(topMm + heightMm);
        var length = Pt(CornerLengthMm);

        _graphics.DrawLine(pen, left, top, left + length, top);
        _graphics.DrawLine(pen, left, top, left, top + length);
        _graphics.DrawLine(pen, right, top, right - length, top);
        _graphics.DrawLine(pen, right, top, right, top + length);
        _graphics.DrawLine(pen, left, bottom, left + length, bottom);
        _graphics.DrawLine(pen, left, bottom, left, bottom - length);
        _graphics.DrawLine(pen, right, bottom, right - length, bottom);
        _graphics.DrawLine(pen, right, bottom, right, bottom - length);
    }

    private void Text(string text, double leftMm, double baselinePt, double sizePt, bool bold)
    {
        if (text.Length > 0)
        {
            _graphics.DrawString(text, Font(sizePt, bold), XBrushes.Black, X(leftMm), baselinePt);
        }
    }

    private static double Cap(double sizePt) => sizePt * PaymentSlipText.CapHeight;

    private double Measure(string text, double sizePt, bool bold) =>
        text.Length == 0 ? 0 : _graphics.MeasureString(text, Font(sizePt, bold)).Width;

    private XFont Font(double sizePt, bool bold)
    {
        if (!_fonts.TryGetValue((sizePt, bold), out var font))
        {
            font = new XFont(_fontName, sizePt, bold ? XFontStyleEx.Bold : XFontStyleEx.Regular, XPdfFontOptions.UnicodeDefault);
            _fonts.Add((sizePt, bold), font);
        }

        return font;
    }
}
