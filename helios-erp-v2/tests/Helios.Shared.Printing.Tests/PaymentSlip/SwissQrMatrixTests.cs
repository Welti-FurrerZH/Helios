using FluentAssertions;
using Helios.Shared.Application.Printing;
using Helios.Shared.Printing.PaymentSlip;

namespace Helios.Shared.Printing.Tests.PaymentSlip;

/// <summary>Die Matrix des QR-Codes: Grösse, Suchmuster, Fehlerkorrekturstufe M, höchstens Version 25.</summary>
public sealed class SwissQrMatrixTests
{
    private static readonly string[] Finder =
    [
        "#######",
        "#.....#",
        "#.###.#",
        "#.###.#",
        "#.###.#",
        "#.....#",
        "#######",
    ];

    [Fact]
    public void Matrix_ist_quadratisch_ohne_Ruhezone_und_passt_zur_Version()
    {
        var code = SwissQrMatrix.Create(SwissQrPayload.Build(PaymentSlipSamples.Qrr));

        code.Version.Should().BeInRange(1, SwissQrMatrix.MaxVersion);
        code.Size.Should().Be(21 + (4 * (code.Version - 1)));
        code.Modules.GetLength(1).Should().Be(code.Size);

        // Ohne Ruhezone beginnt die Matrix mit den drei Suchmustern in den Ecken.
        ShouldHaveFinderAt(code, 0, 0);
        ShouldHaveFinderAt(code, 0, code.Size - 7);
        ShouldHaveFinderAt(code, code.Size - 7, 0);
    }

    [Fact]
    public void Fehlerkorrekturstufe_ist_M()
    {
        // Die Formatangabe steht neben dem Suchmuster oben links; ihre zwei höchsten Bits nennen die
        // Fehlerkorrekturstufe (M = 00, mit der festen Maske 10 gelesen: dunkel, hell).
        foreach (var slip in new[] { PaymentSlipSamples.Qrr, PaymentSlipSamples.Scor, PaymentSlipSamples.Blank })
        {
            var code = SwissQrMatrix.Create(SwissQrPayload.Build(slip));

            code.Modules[8, 0].Should().BeTrue();
            code.Modules[8, 1].Should().BeFalse();

            // Dieselben zwei Bits stehen ein zweites Mal unten links.
            code.Modules[code.Size - 1, 8].Should().BeTrue();
            code.Modules[code.Size - 2, 8].Should().BeFalse();
        }
    }

    [Fact]
    public void Derselbe_Inhalt_ergibt_dieselbe_Matrix_anderer_Inhalt_eine_andere()
    {
        var payload = SwissQrPayload.Build(PaymentSlipSamples.Qrr);
        var first = SwissQrMatrix.Create(payload);
        var second = SwissQrMatrix.Create(payload);
        var other = SwissQrMatrix.Create(SwissQrPayload.Build(PaymentSlipSamples.Qrr with { Amount = 1949.70m }));

        Flatten(second).Should().Equal(Flatten(first));
        Flatten(other).Should().NotEqual(Flatten(first));
    }

    [Fact]
    public void Umlaute_werden_als_UTF_8_kodiert()
    {
        // Je Umlaut zwei Bytes: Zwei Inhalte gleicher Zeichenzahl brauchen mit Umlauten mehr Platz.
        var plain = SwissQrMatrix.Create(new string('a', 300));
        var umlauts = SwissQrMatrix.Create(new string('ä', 300));

        umlauts.Version.Should().BeGreaterThan(plain.Version);
    }

    [Fact]
    public void Der_laengste_Inhalt_aus_Feldern_an_ihrer_Hoechstlaenge_passt_in_Version_25()
    {
        var longest = new PrintPaymentParty(new string('N', 70), new string('S', 70), new string('1', 16), new string('9', 16), new string('O', 35), "CH");
        var slip = PaymentSlipSamples.Qrr with { Creditor = longest, Debtor = longest, Message = new string('M', 140) };

        var code = SwissQrMatrix.Create(SwissQrPayload.Build(slip));

        code.Version.Should().BeLessThanOrEqualTo(SwissQrMatrix.MaxVersion);
    }

    [Fact]
    public void Dieselben_Felder_nur_aus_Umlauten_sprengen_Version_25_und_werden_gemeldet()
    {
        // Die Norm zählt Zeichen (höchstens 997), der QR-Code Bytes: Umlaute belegen in UTF-8 zwei Bytes.
        var longest = new PrintPaymentParty(new string('Ü', 70), new string('ö', 70), new string('1', 16), new string('9', 16), new string('ä', 35), "CH");
        var slip = PaymentSlipSamples.Qrr with { Creditor = longest, Debtor = longest, Message = new string('é', 140) };
        PrintPaymentSlipRules.Validate(slip).Should().BeEmpty();

        var act = () => PreparedPaymentSlip.Create(slip, "de");

        act.Should().Throw<PrintDocumentException>().WithMessage("Der Zahlteil ist ungültig:*zu lang*");
    }

    [Fact]
    public void Inhalt_ueber_Version_25_fuehrt_zu_PrintDocumentException()
    {
        // 997 Zeichen aus je zwei Bytes sind mehr, als Version 25 mit Fehlerkorrektur M fasst.
        var act = () => SwissQrMatrix.Create(new string('ä', 997));

        act.Should().Throw<PrintDocumentException>().WithMessage("*zu lang*Version 25*");
    }

    [Fact]
    public void Inhalt_ueber_jeder_Version_fuehrt_ebenfalls_zu_PrintDocumentException()
    {
        var act = () => SwissQrMatrix.Create(new string('a', 5000));

        act.Should().Throw<PrintDocumentException>();
    }

    private static void ShouldHaveFinderAt(SwissQrCode code, int top, int left)
    {
        for (var row = 0; row < 7; row++)
        {
            for (var column = 0; column < 7; column++)
            {
                code.Modules[top + row, left + column].Should().Be(Finder[row][column] == '#', $"Suchmuster bei {top}/{left}, Zeile {row}, Spalte {column}");
            }
        }
    }

    private static List<bool> Flatten(SwissQrCode code)
    {
        var result = new List<bool>(code.Size * code.Size);
        foreach (var module in code.Modules)
        {
            result.Add(module);
        }

        return result;
    }
}
