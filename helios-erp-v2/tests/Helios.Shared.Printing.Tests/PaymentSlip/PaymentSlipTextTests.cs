using FluentAssertions;
using Helios.Shared.Printing.PaymentSlip;

namespace Helios.Shared.Printing.Tests.PaymentSlip;

/// <summary>Der Satz der Textbereiche von Empfangsschein und Zahlteil, mit einer einfachen Messung (jedes Zeichen halb so breit wie die Schrift hoch).</summary>
public sealed class PaymentSlipTextTests
{
    private static readonly SlipTextWidth Measure = (text, sizePt, _) => text.Length * sizePt * 0.5;

    private static readonly SlipTextStyle Large = new(8, 10, 11, false);
    private static readonly SlipTextStyle Small = new(6, 8, 9, false);
    private static readonly SlipTextStyle SmallSingleLine = new(6, 8, 9, true);

    [Fact]
    public void Umbruch_an_Leerzeichen()
    {
        // 10 Punkt: 5 Punkt je Zeichen, 35 Punkt fassen sieben Zeichen.
        PaymentSlipText.Wrap("aaa bbb ccc", 35, 10, false, Measure).Should().Equal("aaa bbb", "ccc");
        PaymentSlipText.Wrap("  aaa   bbb  ", 35, 10, false, Measure).Should().Equal("aaa bbb");
        PaymentSlipText.Wrap("kurz", 35, 10, false, Measure).Should().Equal("kurz");
        PaymentSlipText.Wrap("", 35, 10, false, Measure).Should().BeEmpty();
    }

    [Fact]
    public void Ueberlanges_Wort_wird_zerlegt_statt_ueber_den_Rand_zu_laufen()
    {
        var lines = PaymentSlipText.Wrap("ab abcdefghijklmnopq xy", 35, 10, false, Measure);

        lines.Should().Equal("ab", "abcdefg", "hijklmn", "opq xy");
        lines.Should().OnlyContain(line => Measure(line, 10, false) <= 35);
    }

    [Fact]
    public void Kuerzen_mit_Auslassungszeichen()
    {
        PaymentSlipText.Truncate("abcdefghij", 35, 10, false, Measure).Should().Be("abcdef\x2026");
        PaymentSlipText.Truncate("abc def ghi", 35, 10, false, Measure).Should().Be("abc de\x2026");
        PaymentSlipText.Truncate("abc    xyzxyz", 35, 10, false, Measure).Should().Be("abc\x2026", "kein Leerzeichen vor dem Auslassungszeichen");
        PaymentSlipText.Truncate("passt", 35, 10, false, Measure).Should().Be("passt");
    }

    [Fact]
    public void Abschnitte_stehen_auf_einem_Raster_mit_einer_Leerzeile_dazwischen()
    {
        SlipSection[] sections =
        [
            new("Konto", ["CH00", "Muster AG"]),
            new("Referenz", ["12 34567"]),
        ];

        var layout = PaymentSlipText.Compose(sections, 500, Large, Measure);

        // Die Grossbuchstaben der ersten Überschrift beginnen an der Oberkante; danach 11 Punkt je Zeile.
        var first = 8 * PaymentSlipText.CapHeight;
        layout.Lines.Select(line => line.Text).Should().Equal("Konto", "CH00", "Muster AG", "Referenz", "12 34567");
        layout.Lines.Select(line => line.IsHeading).Should().Equal(true, false, false, true, false);
        layout.Lines.Select(line => Math.Round(line.BaselinePt - first, 6)).Should().Equal(0, 11, 22, 44, 55);
        layout.Boxes.Should().BeEmpty();
        layout.HeightPt.Should().BeApproximately(first + 55 + (10 * PaymentSlipText.Descent), 1e-6);
    }

    [Fact]
    public void Leere_Werte_ergeben_keine_Zeile()
    {
        var layout = PaymentSlipText.Compose([new("Zusatz", ["", "Text", " "])], 500, Large, Measure);

        layout.Lines.Select(line => line.Text).Should().Equal("Zusatz", "Text");
    }

    [Fact]
    public void Leeres_Feld_steht_unter_seiner_Ueberschrift_und_zaehlt_zur_Hoehe()
    {
        SlipSection[] sections =
        [
            new("Konto", ["CH00"]),
            new("Zahlbar durch (Name/Adresse)", [], 65, 25),
        ];

        var layout = PaymentSlipText.Compose(sections, 500, Large, Measure);

        var box = layout.Boxes.Should().ContainSingle().Subject;
        box.TopPt.Should().Be(44, "zwei Zeilen, eine Leerzeile, die Überschrift");
        box.WidthMm.Should().Be(65);
        box.HeightMm.Should().Be(25);
        layout.HeightPt.Should().BeApproximately(44 + (25 * 72 / 25.4), 1e-6);
    }

    [Fact]
    public void Reicht_die_Hoehe_nicht_gilt_die_naechste_Stufe()
    {
        SlipSection[] sections =
        [
            new("Konto", ["CH00 0000 0000", "Ein sehr langer Name der umbrochen werden muss", "Strasse 1", "8000 Ort"]),
            new("Zahlbar durch", ["Noch ein langer Name der umbrochen wird", "Weg 2", "3000 Ort"]),
        ];
        SlipTextStyle[] styles = [Large, Small, SmallSingleLine];

        var roomy = PaymentSlipText.Fit(sections, 120, 400, styles, Measure);
        var tight = PaymentSlipText.Fit(sections, 120, 115, styles, Measure);
        var tightest = PaymentSlipText.Fit(sections, 120, 90, styles, Measure);

        roomy.Style.Should().Be(Large);
        tight.Style.Should().Be(Small);
        tight.HeightPt.Should().BeLessThanOrEqualTo(115);
        tightest.Style.Should().Be(SmallSingleLine);
        tightest.Lines.Should().HaveCount(9, "zwei Überschriften und sieben Werte, je eine Zeile");
        tightest.Lines.Should().Contain(line => line.Text.EndsWith('\x2026'));
        tightest.HeightPt.Should().BeLessThanOrEqualTo(90);
    }

    [Fact]
    public void Passt_keine_Stufe_gilt_die_letzte()
    {
        var layout = PaymentSlipText.Fit([new("Konto", ["a", "b", "c"])], 500, 5, [Large, SmallSingleLine], Measure);

        layout.Style.Should().Be(SmallSingleLine);
        layout.Lines.Should().HaveCount(4);
    }

    [Fact]
    public void Stufen_des_Zahlteils_und_des_Empfangsscheins_beginnen_mit_den_Groessen_der_Norm()
    {
        PaymentSlipPainter.PaymentStyles[0].Should().Be(new SlipTextStyle(8, 10, 11, false));
        PaymentSlipPainter.PaymentStyles[^1].Should().Be(new SlipTextStyle(6, 8, 9, true));
        PaymentSlipPainter.ReceiptStyles[0].Should().Be(new SlipTextStyle(6, 8, 9, false));
        PaymentSlipPainter.ReceiptStyles.Should().OnlyContain(style => style.HeadingPt == 6 && style.ValuePt == 8);
    }
}
