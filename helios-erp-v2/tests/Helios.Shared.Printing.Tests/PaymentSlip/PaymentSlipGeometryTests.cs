using FluentAssertions;
using Helios.Shared.Printing.PaymentSlip;
using static Helios.Shared.Printing.PaymentSlip.PaymentSlipGeometry;

namespace Helios.Shared.Printing.Tests.PaymentSlip;

/// <summary>Die Masse der Norm, wie sie der Zahlteil benutzt: Sie hängen zusammen und dürfen sich nicht still verschieben.</summary>
public sealed class PaymentSlipGeometryTests
{
    [Fact]
    public void Empfangsschein_und_Zahlteil_fuellen_den_Fuss_einer_A4_Seite()
    {
        HeightMm.Should().Be(105);
        WidthMm.Should().Be(210);
        ReceiptWidthMm.Should().Be(62);
        (WidthMm - ReceiptWidthMm).Should().Be(148, "Breite des Zahlteils");
        MarginMm.Should().Be(5);
    }

    [Fact]
    public void Bereiche_des_Empfangsscheins()
    {
        // Titel 7 mm, Angaben 56 mm, Betrag 14 mm, Annahmestelle 18 mm, rundum 5 mm Rand.
        ReceiptTextWidthMm.Should().Be(52);
        (ReceiptInformationTopMm - TitleTopMm).Should().Be(7);
        ReceiptInformationHeightMm.Should().Be(56);
        ReceiptAmountTopMm.Should().Be(ReceiptInformationTopMm + ReceiptInformationHeightMm);
        (ReceiptAcceptanceTopMm - ReceiptAmountTopMm).Should().Be(14);
        (HeightMm - MarginMm - ReceiptAcceptanceTopMm).Should().Be(18);
    }

    [Fact]
    public void Bereiche_des_Zahlteils()
    {
        // QR-Code 46 mm mit 5 mm Rand rundum unter dem Titel; rechts davon die Angaben (87 × 85 mm).
        PaymentLeftMm.Should().Be(67);
        QrSizeMm.Should().Be(46);
        QrTopMm.Should().Be(TitleTopMm + 7 + MarginMm);
        PaymentAmountTopMm.Should().Be(QrTopMm + QrSizeMm + MarginMm);
        (PaymentAmountTopMm + PaymentAmountHeightMm).Should().Be(FurtherInformationTopMm);
        (FurtherInformationTopMm + 10).Should().Be(HeightMm - MarginMm);
        InformationLeftMm.Should().Be(PaymentLeftMm + QrSizeMm + MarginMm);
        (InformationLeftMm + InformationWidthMm).Should().Be(WidthMm - MarginMm);
        (InformationTopMm + InformationHeightMm).Should().Be(FurtherInformationTopMm);
        CrossSizeMm.Should().Be(7);
    }

    [Fact]
    public void Leere_Felder_haben_die_Masse_der_Norm_und_liegen_in_ihrem_Bereich()
    {
        new[] { ReceiptAmountBoxWidthMm, ReceiptAmountBoxHeightMm }.Should().Equal(30, 10);
        new[] { PaymentAmountBoxWidthMm, PaymentAmountBoxHeightMm }.Should().Equal(40, 15);
        new[] { ReceiptDebtorBoxWidthMm, ReceiptDebtorBoxHeightMm }.Should().Equal(52, 20);
        new[] { PaymentDebtorBoxWidthMm, PaymentDebtorBoxHeightMm }.Should().Equal(65, 25);
        CornerLengthMm.Should().Be(3);
        CornerLinePt.Should().Be(0.75);

        // Das Betragsfeld des Zahlteils lässt links Platz für die Währung und bleibt vor den Angaben.
        PaymentAmountBoxLeftMm.Should().BeGreaterThan(8);
        (PaymentLeftMm + PaymentAmountBoxLeftMm + PaymentAmountBoxWidthMm).Should().BeLessThan(InformationLeftMm);
    }

    [Fact]
    public void Schriftgroessen_der_Norm()
    {
        TitlePt.Should().Be(11);
        new[] { ReceiptHeadingPt, ReceiptValuePt, ReceiptPitchPt }.Should().Equal(6, 8, 9);
        new[] { PaymentHeadingPt, PaymentValuePt, PaymentPitchPt }.Should().Equal(8, 10, 11);
        AcceptancePt.Should().Be(6);
        FurtherInformationPt.Should().Be(7);
        PaymentSlipPainter.PaymentStyles.Should().OnlyContain(style => style.HeadingPt >= 6 && style.ValuePt >= 8 && style.ValuePt <= 10);
    }
}
