using FluentAssertions;
using Helios.Shared.Application.Printing;
using Helios.Shared.Printing.PaymentSlip;
using MigraDoc.DocumentObjectModel;
using PdfSharp.Pdf.Content;
using PdfSharp.Pdf.Content.Objects;

namespace Helios.Shared.Printing.Tests.PaymentSlip;

/// <summary>Der Zahlteil im Druckdokument: Stellung am Fuss der Seite, Texte im PDF, Prüfung vor dem Druck.</summary>
public sealed class PaymentSlipRenderTests
{
    private const double SlipHeightMm = 105;

    private static PrintDocument Document(params PrintBlock[] blocks) => PrintTestKit.Document(blocks);

    // ---------------------------------------------------------------------------
    // Texte im PDF
    // ---------------------------------------------------------------------------

    [Fact]
    public async Task PDF_enthaelt_die_Texte_von_Empfangsschein_und_Zahlteil()
    {
        var pdf = await PrintTestKit.RenderAsync(Document(new PrintHeading("Rechnung 1256965"), PaymentSlipSamples.Qrr));

        pdf.PageCount.Should().Be(1);
        using var probe = PrintTestKit.Open(pdf);
        var text = probe.PageText(1);

        text.Should().Contain("Rechnung1256965");
        text.Should().Contain("Empfangsschein").And.Contain("Zahlteil").And.Contain("Annahmestelle");
        text.Should().Contain("ZusätzlicheInformationenRechnung1256965");

        // Konto, Referenz und Zahlungspflichtiger stehen auf dem Empfangsschein und auf dem Zahlteil.
        Count(text, "Konto/ZahlbaranCH7330999000000012345HeliosMusterAGWerkstrasse58000Zürich").Should().Be(2);
        Count(text, "Referenz123456000125696500200000017").Should().Be(2);
        Count(text, "ZahlbardurchMusterImmobilienAGBeispielstrasse123000Bern").Should().Be(2);
        Count(text, "WährungBetragCHF1949.75").Should().Be(2);
    }

    [Theory]
    [InlineData("de", "Empfangsschein", "Zahlteil", "Konto/Zahlbaran", "Referenz", "ZusätzlicheInformationen", "Zahlbardurch", "Währung", "Betrag", "Annahmestelle")]
    [InlineData("fr", "Récépissé", "Sectionpaiement", "Compte/Payableà", "Référence", "Informationssupplémentaires", "Payablepar", "Monnaie", "Montant", "Pointdedépôt")]
    [InlineData("it", "Ricevuta", "Sezionepagamento", "Conto/Pagabilea", "Riferimento", "Informazionisupplementari", "Pagabileda", "Valuta", "Importo", "Puntodiaccettazione")]
    [InlineData("en", "Receipt", "Paymentpart", "Account/Payableto", "Reference", "Additionalinformation", "Payableby", "Currency", "Amount", "Acceptancepoint")]
    [InlineData("fr-CH", "Récépissé", "Sectionpaiement", "Compte/Payableà", "Référence", "Informationssupplémentaires", "Payablepar", "Monnaie", "Montant", "Pointdedépôt")]
    public async Task Beschriftungen_in_der_Sprache_des_Dokuments(string language, params string[] labels)
    {
        var pdf = await PrintTestKit.RenderAsync(Document(PaymentSlipSamples.Qrr) with { Language = language });

        using var probe = PrintTestKit.Open(pdf);
        var text = probe.PageText(1);
        foreach (var label in labels)
        {
            text.Should().Contain(label);
        }
    }

    [Theory]
    [InlineData("de", "Zahlbardurch(Name/Adresse)")]
    [InlineData("fr", "Payablepar(nom/adresse)")]
    [InlineData("it", "Pagabileda(nome/indirizzo)")]
    [InlineData("en", "Payableby(name/address)")]
    public async Task Ohne_Zahlungspflichtigen_und_ohne_Betrag_stehen_leere_Felder(string language, string payableBy)
    {
        var pdf = await PrintTestKit.RenderAsync(Document(PaymentSlipSamples.Blank) with { Language = language });

        using var probe = PrintTestKit.Open(pdf);
        var text = probe.PageText(1);
        Count(text, payableBy).Should().Be(2, "auf dem Empfangsschein und auf dem Zahlteil");
        text.Should().NotContain("1949.75").And.NotContain("Referenz").And.NotContain("Riferimento").And.NotContain("Reference");
        text.Should().Contain("CH4699999000000012345").And.Contain("Spende");

        // Je Feld acht Striche für die Eckmarken: zwei Felder für den Zahlungspflichtigen, zwei für den Betrag.
        var with = Operators(await PrintTestKit.RenderAsync(Document(PaymentSlipSamples.Scor)), 1);
        var without = Operators(pdf, 1);
        (Count(without, OpCodeName.S) - Count(with, OpCodeName.S)).Should().Be(32);
    }

    [Fact]
    public async Task Creditor_Reference_in_EUR_mit_Zahlungspflichtigem_im_Ausland()
    {
        var pdf = await PrintTestKit.RenderAsync(Document(PaymentSlipSamples.Scor));

        using var probe = PrintTestKit.Open(pdf);
        var text = probe.PageText(1);
        Count(text, "ReferenzRF6000012300000001256965").Should().Be(2);
        Count(text, "ZahlbardurchBeispielGmbHMusterweg7aDE-10115Berlin").Should().Be(2);
        Count(text, "WährungBetragEUR1234567.80").Should().Be(2);
        text.Should().NotContain("ZusätzlicheInformationen", "ohne Mitteilung entfällt der Abschnitt");
    }

    [Fact]
    public void Gedruckte_Schreibweisen_IBAN_in_Vierergruppen_Referenz_in_Gruppen_Betrag_mit_Leerzeichen()
    {
        var qrr = PreparedPaymentSlip.Create(PaymentSlipSamples.Qrr with { ReferenceDisplay = "" }, "de");
        var scor = PreparedPaymentSlip.Create(PaymentSlipSamples.Scor, "de");
        var blank = PreparedPaymentSlip.Create(PaymentSlipSamples.Blank, "de");

        qrr.AccountDisplay.Should().Be("CH73 3099 9000 0000 1234 5");
        qrr.ReferenceDisplay.Should().Be("12 34560 00125 69650 02000 00017");
        qrr.AmountDisplay.Should().Be("1 949.75");
        qrr.CreditorLines.Should().Equal("Helios Muster AG", "Werkstrasse 5", "8000 Zürich");
        qrr.DebtorLines.Should().Equal("Muster Immobilien AG", "Beispielstrasse 12", "3000 Bern");

        scor.ReferenceDisplay.Should().Be("RF60 0001 2300 0000 0125 6965");
        scor.AmountDisplay.Should().Be("1 234 567.80");
        scor.DebtorLines.Should().Equal("Beispiel GmbH", "Musterweg 7a", "DE-10115 Berlin");

        blank.ReferenceDisplay.Should().BeEmpty();
        blank.AmountDisplay.Should().BeNull();
        blank.DebtorLines.Should().BeEmpty();
    }

    [Fact]
    public void Mitgegebene_Schreibweise_der_Referenz_wird_gedruckt()
    {
        var slip = PreparedPaymentSlip.Create(PaymentSlipSamples.Qrr with { ReferenceDisplay = " 123456  00012 56965 00200 00001 7 " }, "de");

        slip.ReferenceDisplay.Should().Be("123456 00012 56965 00200 00001 7");
    }

    [Fact]
    public void Adresse_ohne_Strasse_hat_zwei_Zeilen()
    {
        var party = new PrintPaymentParty("Muster AG", "", "", "9490", "Vaduz", "li");

        PreparedPaymentSlip.PartyLines(party).Should().Equal("Muster AG", "LI-9490 Vaduz");
    }

    // ---------------------------------------------------------------------------
    // QR-Code als Vektor
    // ---------------------------------------------------------------------------

    [Fact]
    public async Task QR_Code_und_Schweizer_Kreuz_sind_gefuellte_Rechtecke_kein_Bild()
    {
        var pdf = await PrintTestKit.RenderAsync(Document(PaymentSlipSamples.Qrr));

        using var probe = PrintTestKit.Open(pdf);
        probe.ImageCount(1).Should().Be(0);

        // Je Zeile der Matrix ein Rechteck für jede zusammenhängende Folge dunkler Module, dazu vier für das Kreuz.
        var code = SwissQrMatrix.Create(SwissQrPayload.Build(PaymentSlipSamples.Qrr));
        var runs = 0;
        for (var row = 0; row < code.Size; row++)
        {
            for (var column = 0; column < code.Size; column++)
            {
                if (code.Modules[row, column] && (column == 0 || !code.Modules[row, column - 1]))
                {
                    runs++;
                }
            }
        }

        // Die Rechtecke des QR-Codes stehen als geschlossene Linienzüge in einem Pfad, die des Kreuzes einzeln.
        var operators = Operators(pdf, 1);
        Count(operators, OpCodeName.h).Should().Be(runs + 4, "dazu die vier Griffe der zwei Scherensymbole");
        Count(operators, OpCodeName.re).Should().Be(4);
    }

    [Fact]
    public async Task Mitgegebener_Inhalt_des_QR_Codes_wird_verwendet_wenn_er_den_Angaben_entspricht()
    {
        var given = string.Join("\n", SwissQrPayload.Lines(PaymentSlipSamples.Qrr)) + "\n//S1/10/1256965";
        var slip = PaymentSlipSamples.Qrr with { QrPayload = given };

        PreparedPaymentSlip.Create(slip, "de").Content.Payload.Should().Be(given);
        var pdf = await PrintTestKit.RenderAsync(Document(slip));

        using var probe = PrintTestKit.Open(pdf);
        probe.PageText(1).Should().Contain("ZusätzlicheInformationenRechnung1256965//S1/10/1256965");
    }

    // ---------------------------------------------------------------------------
    // Stellung auf der Seite
    // ---------------------------------------------------------------------------

    [Fact]
    public void Zahlteil_steht_auf_der_letzten_Seite_wenn_der_Platz_reicht()
    {
        var prepared = PrintTestKit.Renderer.Prepare(Document(new PrintHeading("Rechnung"), new PrintSpacer(100), new PrintHeading("Schluss", 3), PaymentSlipSamples.Qrr));

        prepared.PageCount.Should().Be(1);
        PaymentSlipPages.Find(prepared.Renderer, 1).Should().NotBeNull();
        ShouldReserveTheFoot(prepared, 1, PrintPageSetup.A4Portrait);
    }

    [Fact]
    public void Zahlteil_beginnt_eine_neue_Seite_wenn_der_Platz_nicht_reicht()
    {
        // Seite 297 mm, Ränder 20 mm: 257 mm für den Inhalt. Nach 160 mm bleiben keine 105 mm.
        var prepared = PrintTestKit.Renderer.Prepare(Document(new PrintHeading("Rechnung"), new PrintSpacer(160), new PrintHeading("Schluss", 3), PaymentSlipSamples.Qrr));

        prepared.PageCount.Should().Be(2);
        PaymentSlipPages.Find(prepared.Renderer, 1).Should().BeNull();
        PaymentSlipPages.Find(prepared.Renderer, 2).Should().NotBeNull();
        ShouldReserveTheFoot(prepared, 2, PrintPageSetup.A4Portrait);
    }

    [Fact]
    public async Task Fusstext_und_Seitenzahl_stehen_auch_auf_der_Seite_mit_dem_Zahlteil()
    {
        var document = Document(new PrintHeading("Rechnung"), new PrintSpacer(160), new PrintHeading("Schluss", 3), PaymentSlipSamples.Qrr) with
        {
            Letterhead = new PrintLetterhead { FooterRichText = "<p>Helios Muster AG · Fusstext</p>", ShowPageNumbers = true },
        };

        var pdf = await PrintTestKit.RenderAsync(document);

        pdf.PageCount.Should().Be(2);
        using var probe = PrintTestKit.Open(pdf);
        probe.PageText(1).Should().Contain("HeliosMusterAG·Fusstext").And.Contain("Seite1von2").And.NotContain("Zahlteil");
        probe.PageText(2).Should().Contain("HeliosMusterAG·Fusstext").And.Contain("Seite2von2").And.Contain("Zahlteil");

        // Die Fusszeile steht vor dem Zahlteil im Seiteninhalt: Sie ist über ihn gerückt, nicht von ihm überdeckt.
        var second = probe.PageText(2);
        second.IndexOf("Seite2von2", StringComparison.Ordinal).Should().BeLessThan(second.IndexOf("Empfangsschein", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Dokument_nur_aus_einem_Zahlteil_ergibt_eine_Seite()
    {
        var pdf = await PrintTestKit.RenderAsync(Document(PaymentSlipSamples.Scor));

        pdf.PageCount.Should().Be(1);
        using var probe = PrintTestKit.Open(pdf);
        probe.Document.Pages[0].Width.Millimeter.Should().BeApproximately(210, 0.1);
        probe.Document.Pages[0].Height.Millimeter.Should().BeApproximately(297, 0.1);
    }

    [Fact]
    public async Task Sammeldruck_ein_Zahlteil_je_Rechnung_vor_dem_Seitenwechsel()
    {
        var document = Document(
            new PrintHeading("Rechnung 1"),
            PaymentSlipSamples.Qrr,
            new PrintPageBreak(),
            new PrintHeading("Rechnung 2"),
            PaymentSlipSamples.Scor,
            new PrintPageBreak(),
            PaymentSlipSamples.Blank);

        var pdf = await PrintTestKit.RenderAsync(document);

        pdf.PageCount.Should().Be(3);
        using var probe = PrintTestKit.Open(pdf);
        probe.PageText(1).Should().Contain("Rechnung1").And.Contain("123456000125696500200000017").And.NotContain("RF60");
        probe.PageText(2).Should().Contain("Rechnung2").And.Contain("RF6000012300000001256965").And.NotContain("Rechnung1");
        probe.PageText(3).Should().Contain("Spende").And.Contain("Zahlbardurch(Name/Adresse)");
    }

    [Fact]
    public void Nach_einem_Zahlteil_darf_nur_ein_Seitenwechsel_folgen()
    {
        var act = () => PrintDocumentChecker.Check(Document(PaymentSlipSamples.Qrr, new PrintHeading("Nachsatz")));

        act.Should().Throw<PrintDocumentException>().WithMessage("Nach einem Zahlteil darf nur ein Seitenwechsel folgen*");

        var two = () => PrintDocumentChecker.Check(Document(PaymentSlipSamples.Qrr, PaymentSlipSamples.Scor));
        two.Should().Throw<PrintDocumentException>("zwei Zahlteile brauchen zwei Seiten");

        var allowed = () => PrintDocumentChecker.Check(Document(new PrintHeading("A"), PaymentSlipSamples.Qrr, new PrintPageBreak(), new PrintHeading("B")));
        allowed.Should().NotThrow();
    }

    // ---------------------------------------------------------------------------
    // Prüfung vor dem Druck
    // ---------------------------------------------------------------------------

    [Fact]
    public async Task Ungueltige_Angaben_fuehren_zu_einem_Befund_nie_zu_einem_Zahlteil()
    {
        var slip = PaymentSlipSamples.Qrr with { Account = PaymentSlipSamples.Iban, Amount = 0m };

        var act = () => PrintTestKit.RenderAsync(Document(new PrintHeading("Rechnung"), slip));

        (await act.Should().ThrowAsync<PrintDocumentException>())
            .WithMessage("Der Zahlteil ist ungültig: *0.01 und 999'999'999.99*QR-Referenz (QRR) verlangt eine QR-IBAN*");
    }

    [Theory]
    [InlineData("USD", "*Währung «USD» ist nicht erlaubt*")]
    [InlineData("", "*Die Währung fehlt*")]
    public void Waehrung_ausser_CHF_und_EUR_wird_abgelehnt(string currency, string message)
    {
        var act = () => PrintDocumentChecker.Check(Document(PaymentSlipSamples.Qrr with { CurrencyIsoCode = currency }));

        act.Should().Throw<PrintDocumentException>().WithMessage(message);
    }

    [Fact]
    public void Inhalt_des_QR_Codes_der_von_den_Angaben_abweicht_wird_abgelehnt()
    {
        var lines = SwissQrPayload.Lines(PaymentSlipSamples.Qrr).ToList();
        lines[18] = "2000.00";
        var slip = PaymentSlipSamples.Qrr with { QrPayload = string.Join("\r\n", lines) };

        var act = () => PrintDocumentChecker.Check(Document(slip));

        act.Should().Throw<PrintDocumentException>().WithMessage("Der Zahlteil ist ungültig: *Zeile 19 (Betrag)*");
    }

    [Fact]
    public void Zeichen_ausserhalb_des_Zeichenvorrats_werden_gemeldet()
    {
        var slip = PaymentSlipSamples.Qrr with { Debtor = PaymentSlipSamples.Debtor with { Name = "Жук AG" } };

        var act = () => PrintDocumentChecker.Check(Document(slip));

        act.Should().Throw<PrintDocumentException>().WithMessage("*Zahlungspflichtiger: Der Name enthält nicht erlaubte Zeichen*U+0416*");
    }

    [Fact]
    public void Seite_muss_210_mm_breit_und_hoch_genug_sein()
    {
        var narrow = Document(PaymentSlipSamples.Qrr) with { Page = PrintPageSetup.A4Portrait with { WidthMm = 148 } };
        var low = Document(PaymentSlipSamples.Qrr) with { Page = PrintPageSetup.A4Portrait with { HeightMm = 140 } };
        var slipOnly = Document(PaymentSlipSamples.Qrr) with { Page = new PrintPageSetup(210, 148, 10, 20, 10, 25, "Arial", 10) };

        ((Action)(() => PrintDocumentChecker.Check(narrow))).Should().Throw<PrintDocumentException>().WithMessage("*210 mm Breite*");
        ((Action)(() => PrintDocumentChecker.Check(low))).Should().Throw<PrintDocumentException>().WithMessage("*zu niedrig für den Zahlteil*");
        ((Action)(() => PrintDocumentChecker.Check(slipOnly))).Should().NotThrow();
        PrintTestKit.Renderer.Prepare(slipOnly).PageCount.Should().Be(1);
    }

    [Fact]
    public void Hohe_Fusszeile_die_dem_Zahlteil_keinen_Platz_laesst_wird_gemeldet()
    {
        // Die Ränder liessen 108 mm; der Fusstext braucht mehr als der untere Rand und nimmt dem Inhalt den Platz.
        var footer = string.Concat(Enumerable.Repeat("<p>Zeile des Fusstexts</p>", 12));
        var document = Document(PaymentSlipSamples.Qrr) with
        {
            Page = new PrintPageSetup(210, 148, 20, 20, 20, 25, "Arial", 10),
            Letterhead = new PrintLetterhead { FooterRichText = footer },
        };

        var act = () => PrintTestKit.Renderer.Prepare(document);

        act.Should().Throw<PrintDocumentException>().WithMessage("*zu niedrig für den Zahlteil*Fusszeile*");
    }

    // ---------------------------------------------------------------------------
    // Hilfen
    // ---------------------------------------------------------------------------

    /// <summary>Der Platzhalter ist 105 mm hoch und endet über dem unteren Rand: Der Fuss der Seite bleibt frei von Inhalt.</summary>
    private static void ShouldReserveTheFoot(PreparedPrint prepared, int page, PrintPageSetup setup)
    {
        var infos = prepared.Renderer.GetRenderInfoFromPage(page)!;
        var placeholder = infos.Single(info => info.DocumentObject is Paragraph { Tag: PreparedPaymentSlip });
        var area = placeholder.LayoutInfo.ContentArea;
        var top = Unit.FromPoint(area.Y.Point).Millimeter;
        var height = Unit.FromPoint(area.Height.Point).Millimeter;

        height.Should().BeApproximately(SlipHeightMm, 0.1);
        (top + height).Should().BeLessThanOrEqualTo(setup.HeightMm - setup.MarginBottomMm + 0.1);

        // Alles andere auf der Seite endet über dem Platzhalter, also mehr als 105 mm über dem unteren Rand.
        foreach (var info in infos.Where(info => !ReferenceEquals(info, placeholder)))
        {
            var other = info.LayoutInfo.ContentArea;
            Unit.FromPoint(other.Y.Point + other.Height.Point).Millimeter.Should().BeLessThanOrEqualTo(top + 0.1);
        }

        top.Should().BeLessThanOrEqualTo(setup.HeightMm - setup.MarginBottomMm - SlipHeightMm + 0.1);
    }

    private static int Count(string text, string part)
    {
        var count = 0;
        for (var index = text.IndexOf(part, StringComparison.Ordinal); index >= 0; index = text.IndexOf(part, index + part.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static int Count(List<OpCodeName> operators, OpCodeName name) => operators.Count(op => op == name);

    /// <summary>Die Zeichenbefehle einer Seite des PDF, in der Reihenfolge der Ausgabe.</summary>
    private static List<OpCodeName> Operators(RenderedPdf pdf, int pageNumber)
    {
        using var probe = new PdfProbe(pdf.Content);
        var result = new List<OpCodeName>();
        Collect(ContentReader.ReadContent(probe.Document.Pages[pageNumber - 1]), result);
        return result;
    }

    private static void Collect(CSequence sequence, List<OpCodeName> result)
    {
        foreach (var item in sequence)
        {
            if (item is COperator op)
            {
                result.Add(op.OpCode.OpCodeName);
            }
            else if (item is CSequence inner)
            {
                Collect(inner, result);
            }
        }
    }
}
