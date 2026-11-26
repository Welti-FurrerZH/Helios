using FluentAssertions;
using Helios.Shared.Application.Printing;
using Helios.Shared.Printing.PaymentSlip;

namespace Helios.Shared.Printing.Tests.PaymentSlip;

/// <summary>Der Inhalt des QR-Codes Zeile für Zeile und der Vergleich eines mitgegebenen Inhalts mit den Angaben.</summary>
public sealed class SwissQrPayloadTests
{
    [Fact]
    public void QR_Referenz_mit_QR_IBAN()
    {
        SwissQrPayload.Lines(PaymentSlipSamples.Qrr).Should().Equal(
            "SPC",
            "0200",
            "1",
            "CH7330999000000012345",
            "S",
            "Helios Muster AG",
            "Werkstrasse",
            "5",
            "8000",
            "Zürich",
            "CH",
            "", "", "", "", "", "", "",
            "1949.75",
            "CHF",
            "S",
            "Muster Immobilien AG",
            "Beispielstrasse",
            "12",
            "3000",
            "Bern",
            "CH",
            "QRR",
            "123456000125696500200000017",
            "Rechnung 1256965",
            "EPD");
    }

    [Fact]
    public void Creditor_Reference_mit_IBAN_in_EUR_und_Zahlungspflichtigem_im_Ausland()
    {
        SwissQrPayload.Lines(PaymentSlipSamples.Scor).Should().Equal(
            "SPC",
            "0200",
            "1",
            "CH4699999000000012345",
            "S",
            "Helios Muster AG",
            "Werkstrasse",
            "5",
            "8000",
            "Zürich",
            "CH",
            "", "", "", "", "", "", "",
            "1234567.80",
            "EUR",
            "S",
            "Beispiel GmbH",
            "Musterweg",
            "7a",
            "10115",
            "Berlin",
            "DE",
            "SCOR",
            "RF6000012300000001256965",
            "",
            "EPD");
    }

    [Fact]
    public void Ohne_Referenz_ohne_Betrag_ohne_Zahlungspflichtigen()
    {
        SwissQrPayload.Lines(PaymentSlipSamples.Blank).Should().Equal(
            "SPC",
            "0200",
            "1",
            "CH4699999000000012345",
            "S",
            "Helios Muster AG",
            "Werkstrasse",
            "5",
            "8000",
            "Zürich",
            "CH",
            "", "", "", "", "", "", "",
            "",
            "CHF",
            "", "", "", "", "", "", "",
            "NON",
            "",
            "Spende",
            "EPD");
    }

    [Fact]
    public void Ohne_Betrag_bleibt_nur_die_Zeile_des_Betrags_leer()
    {
        var with = SwissQrPayload.Lines(PaymentSlipSamples.Qrr);
        var without = SwissQrPayload.Lines(PaymentSlipSamples.Qrr with { Amount = null });

        without.Should().HaveCount(31);
        without[18].Should().BeEmpty();
        without.Where((_, index) => index != 18).Should().Equal(with.Where((_, index) => index != 18));
    }

    [Fact]
    public void Ohne_Zahlungspflichtigen_bleiben_seine_sieben_Zeilen_leer()
    {
        var with = SwissQrPayload.Lines(PaymentSlipSamples.Qrr);
        var without = SwissQrPayload.Lines(PaymentSlipSamples.Qrr with { Debtor = null });

        without.Should().HaveCount(31);
        without.Skip(20).Take(7).Should().AllBe(string.Empty);
        without.Take(20).Should().Equal(with.Take(20));
        without.Skip(27).Should().Equal(with.Skip(27));
    }

    [Theory]
    [InlineData(0.01, "0.01")]
    [InlineData(5, "5.00")]
    [InlineData(1949.7, "1949.70")]
    [InlineData(999999999.99, "999999999.99")]
    public void Betrag_mit_zwei_Nachkommastellen_und_Punkt_ohne_Tausendertrenner(double amount, string expected)
    {
        SwissQrPayload.Lines(PaymentSlipSamples.Qrr with { Amount = (decimal)amount })[18].Should().Be(expected);
    }

    [Fact]
    public void Angaben_werden_bereinigt_Konto_ohne_Leerraum_Kuerzel_gross_Texte_ohne_Rand()
    {
        var slip = PaymentSlipSamples.Scor with
        {
            Account = "ch46 9999 9000 0000 1234 5",
            CurrencyIsoCode = " eur ",
            ReferenceType = "scor",
            Reference = "rf60 0001 2300 0000 0125 6965",
            Message = "  Besten Dank  ",
            Debtor = PaymentSlipSamples.ForeignDebtor with { Name = " Beispiel GmbH ", CountryIsoCode = "de" },
        };

        var lines = SwissQrPayload.Lines(slip);

        lines[3].Should().Be("CH4699999000000012345");
        lines[19].Should().Be("EUR");
        lines[21].Should().Be("Beispiel GmbH");
        lines[26].Should().Be("DE");
        lines[27].Should().Be("SCOR");
        lines[28].Should().Be("RF6000012300000001256965");
        lines[29].Should().Be("Besten Dank");
    }

    [Fact]
    public void Inhalt_hat_31_Zeilen_mit_CR_LF_und_endet_mit_EPD_ohne_Abschluss()
    {
        var payload = SwissQrPayload.Build(PaymentSlipSamples.Qrr);

        payload.Should().StartWith("SPC\r\n0200\r\n1\r\nCH7330999000000012345\r\nS\r\n").And.EndWith("\r\nRechnung 1256965\r\nEPD");
        payload.Split("\r\n").Should().HaveCount(31);
        payload.Replace("\r\n", string.Empty).Should().NotContain("\r").And.NotContain("\n");
    }

    [Fact]
    public void Ohne_mitgegebenen_Inhalt_wird_er_aus_den_Angaben_gebildet()
    {
        var findings = new List<string>();

        var content = SwissQrPayload.Resolve(PaymentSlipSamples.Qrr, findings);

        findings.Should().BeEmpty();
        content.Payload.Should().Be(SwissQrPayload.Build(PaymentSlipSamples.Qrr));
        content.BillInformation.Should().BeEmpty();
        content.AlternativeSchemes.Should().BeEmpty();
    }

    [Theory]
    [InlineData("\r\n")]
    [InlineData("\n")]
    public void Mitgegebener_Inhalt_der_den_Angaben_entspricht_wird_unveraendert_uebernommen(string separator)
    {
        var given = string.Join(separator, SwissQrPayload.Lines(PaymentSlipSamples.Qrr));
        var findings = new List<string>();

        var content = SwissQrPayload.Resolve(PaymentSlipSamples.Qrr with { QrPayload = given }, findings);

        findings.Should().BeEmpty();
        content.Payload.Should().Be(given);
    }

    [Fact]
    public void Mitgegebener_Inhalt_darf_Rechnungsinformationen_und_alternative_Verfahren_tragen()
    {
        var given = SwissQrPayload.Build(PaymentSlipSamples.Qrr)
            + "\r\n//S1/10/1256965/11/261120\r\nMUSTER/A/1\r\nMUSTER/B/2";
        var findings = new List<string>();

        var content = SwissQrPayload.Resolve(PaymentSlipSamples.Qrr with { QrPayload = given }, findings);

        findings.Should().BeEmpty();
        content.BillInformation.Should().Be("//S1/10/1256965/11/261120");
        content.AlternativeSchemes.Should().Equal("MUSTER/A/1", "MUSTER/B/2");
    }

    [Fact]
    public void Abweichung_zwischen_Inhalt_und_Angaben_ist_ein_Befund_mit_Zeile_und_Feld()
    {
        var lines = SwissQrPayload.Lines(PaymentSlipSamples.Qrr).ToList();
        lines[18] = "1949.70";
        lines[21] = "Andere AG";
        var findings = new List<string>();

        SwissQrPayload.Resolve(PaymentSlipSamples.Qrr with { QrPayload = string.Join("\r\n", lines) }, findings);

        findings.Should().Equal(
            "Der Inhalt des QR-Codes weicht in Zeile 19 (Betrag) von den Angaben des Zahlteils ab.",
            "Der Inhalt des QR-Codes weicht in Zeile 22 (Zahlungspflichtiger: Name) von den Angaben des Zahlteils ab.");
    }

    [Fact]
    public void Feste_Waehrung_und_festes_Land_im_Inhalt_fallen_auf()
    {
        // Die Fehler des Originals (Währung fest CHF, Land fest CH) würden hier gemeldet statt gedruckt.
        var lines = SwissQrPayload.Lines(PaymentSlipSamples.Scor).ToList();
        lines[19] = "CHF";
        lines[26] = "CH";
        var findings = new List<string>();

        SwissQrPayload.Resolve(PaymentSlipSamples.Scor with { QrPayload = string.Join("\r\n", lines) }, findings);

        findings.Should().HaveCount(2);
        findings[0].Should().Contain("Zeile 20 (Währung)");
        findings[1].Should().Contain("Zeile 27 (Zahlungspflichtiger: Land)");
    }

    [Theory]
    [InlineData(30)]
    [InlineData(35)]
    public void Falsche_Anzahl_Zeilen_ist_ein_Befund(int count)
    {
        var lines = SwissQrPayload.Lines(PaymentSlipSamples.Qrr).ToList();
        while (lines.Count > count)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        while (lines.Count < count)
        {
            lines.Add("x");
        }

        var findings = new List<string>();

        SwissQrPayload.Resolve(PaymentSlipSamples.Qrr with { QrPayload = string.Join("\n", lines) }, findings);

        findings.Should().ContainSingle().Which.Should().Be($"Der Inhalt des QR-Codes hat {count} Zeilen; erwartet sind 31 bis 34.");
    }

    [Fact]
    public void Zu_lange_Zusaetze_und_nicht_erlaubte_Zeichen_im_Inhalt_sind_Befunde()
    {
        var basis = SwissQrPayload.Build(PaymentSlipSamples.Qrr);
        var findings = new List<string>();

        SwissQrPayload.Resolve(PaymentSlipSamples.Qrr with { QrPayload = basis + "\r\n" + new string('R', 125) }, findings);
        findings.Should().ContainSingle().Which.Should().Contain("zusammen länger als 140 Zeichen");

        findings.Clear();
        SwissQrPayload.Resolve(PaymentSlipSamples.Qrr with { QrPayload = basis + "\r\n\r\n" + new string('A', 101) }, findings);
        findings.Should().ContainSingle().Which.Should().Contain("Zeile 33").And.Contain("länger als 100 Zeichen");

        findings.Clear();
        SwissQrPayload.Resolve(PaymentSlipSamples.Qrr with { QrPayload = basis + "\r\nЖ" }, findings);
        findings.Should().ContainSingle().Which.Should().Be("Zeile 32 des QR-Codes enthält nicht erlaubte Zeichen (U+0416).");
    }

    [Fact]
    public void Hoechstens_997_Zeichen_im_QR_Code()
    {
        var longest = new PrintPaymentParty(new string('N', 70), new string('S', 70), new string('1', 16), new string('9', 16), new string('O', 35), "CH");
        var slip = PaymentSlipSamples.Qrr with { Creditor = longest, Debtor = longest, Message = new string('M', 40) };
        var basis = SwissQrPayload.Build(slip);
        var findings = new List<string>();

        // Alle Felder an ihrer Höchstlänge bleiben unter der Grenze …
        SwissQrPayload.Resolve(slip, findings);
        findings.Should().BeEmpty();
        basis.Length.Should().BeLessThan(SwissQrPayload.MaxLength);

        // … mit Rechnungsinformationen und zwei alternativen Verfahren kann sie überschritten werden.
        var given = basis + "\r\n" + new string('R', 100) + "\r\n" + new string('A', 100) + "\r\n" + new string('B', 100);
        given = given.PadRight(SwissQrPayload.MaxLength, 'B');
        given.Length.Should().Be(SwissQrPayload.MaxLength);
        SwissQrPayload.Resolve(slip with { QrPayload = given }, findings);
        findings.Should().NotContain(finding => finding.Contains("höchstens 997"));

        findings.Clear();
        SwissQrPayload.Resolve(slip with { QrPayload = given + "B" }, findings);
        findings.Should().Contain("Der Inhalt des QR-Codes hat 998 Zeichen; erlaubt sind höchstens 997.");
    }
}
