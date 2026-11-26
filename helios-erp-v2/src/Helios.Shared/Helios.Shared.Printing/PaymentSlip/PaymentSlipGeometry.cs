namespace Helios.Shared.Printing.PaymentSlip;

/// <summary>
/// Masse von Empfangsschein und Zahlteil nach den Gestaltungsvorgaben der Schweizer QR-Rechnung, in Millimetern ab der
/// linken oberen Ecke des Zahlteils (Schriftgrössen in Punkt).
/// </summary>
internal static class PaymentSlipGeometry
{
    /// <summary>Höhe von Empfangsschein und Zahlteil.</summary>
    public const double HeightMm = 105;

    /// <summary>Breite von Empfangsschein und Zahlteil zusammen (Breite der Seite A4).</summary>
    public const double WidthMm = 210;

    /// <summary>Erlaubte Abweichung der Seitenbreite.</summary>
    public const double WidthToleranceMm = 0.5;

    /// <summary>Breite des Empfangsscheins; rechts davon steht der Zahlteil (148 mm).</summary>
    public const double ReceiptWidthMm = 62;

    /// <summary>Rand rund um Empfangsschein und Zahlteil.</summary>
    public const double MarginMm = 5;

    // ---- Empfangsschein ----
    public const double ReceiptLeftMm = MarginMm;
    public const double ReceiptRightMm = ReceiptWidthMm - MarginMm;
    public const double ReceiptTextWidthMm = ReceiptRightMm - ReceiptLeftMm;
    public const double TitleTopMm = MarginMm;
    public const double ReceiptInformationTopMm = 12;
    public const double ReceiptInformationHeightMm = 56;
    public const double ReceiptAmountTopMm = 68;
    public const double ReceiptAcceptanceTopMm = 82;
    public const double ReceiptAmountColumnMm = 12;
    public const double ReceiptAmountBoxWidthMm = 30;
    public const double ReceiptAmountBoxHeightMm = 10;
    public const double ReceiptDebtorBoxWidthMm = 52;
    public const double ReceiptDebtorBoxHeightMm = 20;

    // ---- Zahlteil ----
    public const double PaymentLeftMm = ReceiptWidthMm + MarginMm;
    public const double QrTopMm = 17;
    public const double QrSizeMm = 46;
    public const double CrossSizeMm = 7;
    public const double PaymentAmountTopMm = 68;
    public const double PaymentAmountHeightMm = 22;
    public const double PaymentAmountWidthMm = 51;
    public const double PaymentAmountColumnMm = 15;

    /// <summary>Linke Kante des leeren Betragsfelds ab dem linken Rand des Zahlteils: neben der Währung, 2 mm vor den Angaben.</summary>
    public const double PaymentAmountBoxLeftMm = PaymentAmountWidthMm - PaymentAmountBoxWidthMm - 2;
    public const double PaymentAmountBoxWidthMm = 40;
    public const double PaymentAmountBoxHeightMm = 15;
    public const double InformationLeftMm = 118;
    public const double InformationTopMm = MarginMm;
    public const double InformationWidthMm = 87;
    public const double InformationHeightMm = 85;
    public const double PaymentDebtorBoxWidthMm = 65;
    public const double PaymentDebtorBoxHeightMm = 25;
    public const double FurtherInformationTopMm = 90;
    public const double FurtherInformationWidthMm = WidthMm - MarginMm - PaymentLeftMm;

    // ---- Eckmarken leerer Felder ----
    public const double CornerLengthMm = 3;
    public const double CornerLinePt = 0.75;

    // ---- Trennlinien ----
    public const double SeparatorLinePt = 0.5;

    // ---- Schrift ----
    public const double TitlePt = 11;
    public const double ReceiptHeadingPt = 6;
    public const double ReceiptValuePt = 8;
    public const double ReceiptPitchPt = 9;
    public const double PaymentHeadingPt = 8;
    public const double PaymentValuePt = 10;
    public const double PaymentPitchPt = 11;

    /// <summary>Abstand von der Überschrift zum Wert im Betragsbereich: Schriftgrösse des Werts und 3 Punkt.</summary>
    public const double ReceiptAmountPitchPt = ReceiptValuePt + 3;
    public const double PaymentAmountPitchPt = PaymentValuePt + 3;
    public const double AcceptancePt = 6;
    public const double FurtherInformationPt = 7;
    public const double FurtherInformationPitchPt = 8;
}
