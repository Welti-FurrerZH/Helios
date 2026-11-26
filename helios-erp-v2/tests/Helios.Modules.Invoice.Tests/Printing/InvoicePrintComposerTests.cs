using FluentAssertions;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Invoice.Tests.Printing;

/// <summary>Das Druckbild der Rechnung nach der Muster-Rechnung des Auftraggebers (Entwurf 5.7, R-90 bis R-95).</summary>
public sealed class InvoicePrintComposerTests
{
    private static readonly InvoicePrintTestData.FakePaymentSlip _slip = new(InvoicePrintTestData.QrReference);

    private static InvoicePrintComposition Compose(
        InvoicePrintModel? model = null,
        InvoicePrintTexts? texts = null,
        PrintLetterhead? letterhead = null,
        PrintBlock? slip = null) =>
        InvoicePrintComposer.Compose(model ?? InvoicePrintTestData.Model(), texts, null, letterhead, slip);

    private static IReadOnlyList<string> Cells(PrintTableRow row) => row.Cells;

    /// <summary>Die Titelzeile: Kopf einer Tabelle ohne Zeilen, immer der erste Baustein.</summary>
    private static PrintTable Title(PrintDocument document) => document.Blocks[0].Should().BeOfType<PrintTable>().Subject;

    private static string Heading(PrintDocument document) => Title(document).Columns[0].Header;

    private static PrintTable Positions(PrintDocument document) => document.Blocks.OfType<PrintTable>().Skip(1).First();

    private static PrintTable Totals(PrintDocument document) => document.Blocks.OfType<PrintTable>().Skip(2).First();

    /// <summary>Die Bausteine als Text mit ihrem Typ, um zwei Dokumente Baustein für Baustein zu vergleichen.</summary>
    private static List<string> Dump(IEnumerable<PrintBlock> blocks) =>
        [.. blocks.Select(block => block.GetType().Name + " " + System.Text.Json.JsonSerializer.Serialize<object>(block))];

    private static IEnumerable<string> RichTexts(PrintDocument document) => document.Blocks.OfType<PrintRichText>().Select(block => block.RichText);

    // ---- Kopf ------------------------------------------------------------------------------

    [Fact]
    public void Angabenblock_steht_in_der_Reihenfolge_des_Musters_und_die_Anschrift_rechts()
    {
        var document = Compose().Document;

        document.Info.Select(line => line.Label).Should().Equal(
            "Bereich", "Sachbearbeiter", "Tel. direkt", "E-Mail", "MwSt-Nr.", "Datum", "Kunden-Nr.", "Dossier-Nr.");
        document.Info.Select(line => line.Value).Should().Equal(
            "Privatumzüge",
            "Petra Beispiel",
            "+41 00 000 00 01",
            "petra.beispiel@example.ch",
            "CHE-000.000.000 MWST",
            "Musterwil, 20. November 2026",
            "20000001",
            "226.11.04.003");
        document.Address!.Lines.Should().Equal("Beispiel Handels GmbH", "Herr Hans Muster", "Testweg 3", "3999 Probedorf");
        document.Page.AddressWindowSide.Should().Be(PrintAddressWindowSide.Right, "im Muster steht die Anschrift rechts neben dem Angabenblock");
        document.Language.Should().Be("de");
        document.Title.Should().Be("Rechnung 1256965");
    }

    [Fact]
    public void Leere_Angaben_entfallen()
    {
        var model = InvoicePrintTestData.Model() with { Clerk = null, CompanyVatNumber = " ", CompanyCity = "", DossierNumber = null };

        var document = Compose(model).Document;

        document.Info.Select(line => line.Label).Should().Equal("Bereich", "Datum", "Kunden-Nr.");
        document.Info.Single(line => line.Label == "Datum").Value.Should().Be("20. November 2026");
    }

    [Fact]
    public void Mit_Drucklayout_gelten_dessen_Seite_und_Briefkopf()
    {
        var page = PrintPageSetup.A4Portrait with { MarginLeftMm = 20 };

        var composition = InvoicePrintComposer.Compose(InvoicePrintTestData.Model(), null, page, InvoicePrintTestData.Letterhead(), null);

        composition.Document.Page.Should().Be(page);
        composition.Document.Letterhead!.SenderLine.Should().Be("Muster Umzüge AG, 8999 Musterwil");
        composition.Document.Letterhead.HeaderRichText.Should().Contain("Beispielstrasse 12");
    }

    [Fact]
    public void Ohne_Drucklayout_bleibt_die_Seitenzahl()
    {
        var letterhead = Compose().Document.Letterhead;

        letterhead.Should().NotBeNull();
        letterhead!.ShowPageNumbers.Should().BeTrue();
        letterhead.Logo.Should().BeNull();
    }

    [Fact]
    public void Titel_Betrifft_und_Kopftext_stehen_vor_den_Positionen()
    {
        var model = InvoicePrintTestData.Model() with { HeaderText = "<p>Gemäss Auftrag verrechnen wir:</p>" };

        var blocks = Compose(model).Document.Blocks;

        Title(Compose(model).Document).Columns.Select(column => column.Header).Should().Equal("Rechnungs-Nr.: 1256965", "Seite 1/2");
        blocks[1].Should().Be(new PrintRichText("<p>Betrifft: Umzug Probedorf – Musterwil</p>"));
        blocks[2].Should().Be(new PrintRichText("<p>Gemäss Auftrag verrechnen wir:</p>"));
        blocks[3].Should().BeOfType<PrintTable>();
    }

    [Fact]
    public void Titelzeile_nennt_rechts_die_Seiten_wie_im_Muster()
    {
        var title = Title(Compose(slip: _slip).Document);

        title.Rows.Should().BeEmpty("die Titelzeile ist nur der fette Kopf mit Linie darunter");
        title.RepeatHeaderOnEachPage.Should().BeFalse();
        title.Columns[0].WidthMm.Should().Be(0, "die Überschrift erhält den Rest der Breite");
        title.Columns[1].Should().Be(new PrintTableColumn("Seite 1/2", InvoicePrintComposer.PageColumnMm, PrintAlignment.Right));
    }

    [Fact]
    public void Seitenzahl_der_Titelzeile_ist_geschätzt_bis_das_PDF_sie_kennt()
    {
        Compose(slip: _slip).StatedPageCount.Should().Be(2, "mit Werbetext oder Zahlteil gibt es eine zweite Seite");

        var onePage = Compose(InvoicePrintTestData.Model() with { AdvertisementText = "", PaymentSlip = null });
        onePage.StatedPageCount.Should().Be(1);
        Title(onePage.Document).Columns[1].Header.Should().Be("Seite 1/1");

        var known = InvoicePrintComposer.Compose(InvoicePrintTestData.Model(), null, null, null, _slip, pageCount: 3);
        known.StatedPageCount.Should().Be(3);
        Title(known.Document).Columns[1].Header.Should().Be("Seite 1/3");
        Dump(known.Document.Blocks.Skip(1)).Should().Equal(Dump(Compose(slip: _slip).Document.Blocks.Skip(1)), "nur die Zahl ändert, der Umbruch bleibt");
    }

    [Fact]
    public void Betrifft_wird_maskiert_und_nie_als_Formatierung_gedeutet()
    {
        var model = InvoicePrintTestData.Model() with { Subject = "A & B <strong>fett</strong>" };

        RichTexts(Compose(model).Document).Should().Contain("<p>Betrifft: A &amp; B &lt;strong&gt;fett&lt;/strong&gt;</p>");
    }

    // ---- Positionen ------------------------------------------------------------------------

    [Fact]
    public void Positionen_haben_die_Spalten_des_Musters()
    {
        var table = Positions(Compose().Document);

        table.Columns.Select(column => column.Header).Should().Equal("Menge", "Bezeichnung", "Einheit", "Preis", "Betrag", "MwSt");
        table.Columns.Select(column => column.Alignment).Should().Equal(
            PrintAlignment.Right, PrintAlignment.Left, PrintAlignment.Left, PrintAlignment.Right, PrintAlignment.Right, PrintAlignment.Right);
        table.Columns[1].WidthMm.Should().Be(0, "die Bezeichnung erhält den Rest der Breite");
        table.Columns.Sum(column => column.WidthMm).Should().BeLessThan(120, "bei 165 mm Satzspiegel bleibt der Bezeichnung genug Platz");
    }

    [Fact]
    public void Zeile_zeigt_Menge_Einheit_mit_Menge_der_Einheit_Preis_Betrag_und_Satz()
    {
        var rows = Positions(Compose().Document).Rows;

        rows[0].Style.Should().Be(PrintRowStyle.GroupHeader);
        Cells(rows[0]).Should().Equal("Auftrag 300-00001 \x00B7 A1 \x00B7 18.11.2026 \x00B7 Ihre Referenz: Bestellung 4711");
        Cells(rows[1]).Should().Equal("2.00", "Umzugsmitarbeiter", "5.00 Std.", "95.00", "950.00", "8.1%");
        Cells(rows[2]).Should().Equal("10.00", "Umzugskarton\nStandardgrösse", "1.00 Stk.", "5.00", "50.00", "8.1%");
        rows.Should().HaveCount(3, "ein Gruppenkopf je Auftrag und Dokument");
    }

    [Fact]
    public void Jede_Gruppe_aus_Auftrag_und_Dokument_bekommt_ihren_Kopf_und_Positionen_ohne_Auftrag_keinen()
    {
        var model = InvoicePrintTestData.Model();
        model = model with
        {
            Lines =
            [
                model.Lines[0],
                model.Lines[1] with { DocumentLabel = "M2", ServiceDate = new DateOnly(2026, 11, 19), OrderReference = "" },
                new InvoicePrintLine { Quantity = 1m, Name = "Verwaltungspauschale", UnitText = "Stk.", UnitPrice = 20m, NetAmount = 20m },
            ],
        };

        var rows = Positions(Compose(model).Document).Rows;

        rows.Select(row => row.Style).Should().Equal(
            PrintRowStyle.GroupHeader, PrintRowStyle.Normal, PrintRowStyle.GroupHeader, PrintRowStyle.Normal, PrintRowStyle.Normal);
        Cells(rows[2]).Should().Equal("Auftrag 300-00001 \x00B7 M2 \x00B7 19.11.2026");
        Cells(rows[4]).Should().Equal("1.00", "Verwaltungspauschale", "1.00 Stk.", "20.00", "20.00", "");
    }

    [Fact]
    public void Mietzeitraum_Rabatt_der_Zeile_und_Textblock_stehen_unter_der_Bezeichnung()
    {
        var line = new InvoicePrintLine
        {
            Name = "Kleiderbox",
            DateFrom = new DateOnly(2026, 11, 1),
            DateTo = new DateOnly(2026, 11, 30),
            DiscountPercent = 12.5m,
            TextBlock = "Zeile 1\r\nZeile 2",
        };

        InvoicePrintComposer.Description(line, InvoicePrintLabels.For("de"))
            .Should().Be("Kleiderbox\n01.11.2026 \x2013 30.11.2026\nRabatt 12.5%\nZeile 1\nZeile 2");
    }

    // ---- Summenblock (R-93) ----------------------------------------------------------------

    [Fact]
    public void Summenblock_ohne_Rabatt_folgt_dem_Muster()
    {
        var table = Totals(Compose().Document);

        table.RepeatHeaderOnEachPage.Should().BeFalse();
        table.Columns.Select(column => column.Header).Should().OnlyContain(header => header.Length == 0);
        table.Columns[2].WidthMm.Should().Be(InvoicePrintComposer.AmountColumnMm, "die Beträge stehen unter der Spalte «Betrag»");
        table.Columns[3].WidthMm.Should().Be(InvoicePrintComposer.VatColumnMm);
        table.Rows.Select(row => (row.Cells[1], row.Cells[2], row.Style)).Should().Equal(
            ("Fakturawert netto", "1'000.00", PrintRowStyle.Normal),
            ("8.1% MwSt von 1'000.00", "81.00", PrintRowStyle.Normal),
            ("CHF", "1'081.00", PrintRowStyle.Total));
    }

    [Fact]
    public void Summenblock_mit_Rabattstufen_Rundung_und_Akonto()
    {
        var model = InvoicePrintTestData.Model() with
        {
            Totals = new InvoicePrintTotals
            {
                NetAmount = 1_000m,
                Discounts =
                [
                    new InvoicePrintDiscount(2, 2m, 18m),
                    new InvoicePrintDiscount(1, 10m, 100m),
                    new InvoicePrintDiscount(3, null, 0m),
                ],
                VatGroups = [new InvoicePrintVatGroup(8.1m, 882m, 71.44m)],
                RoundingDifference = 0.01m,
                GrossAmount = 953.45m,
                AdvanceAmount = 400m,
                PayableAmount = 553.45m,
            },
        };

        var rows = InvoicePrintComposer.TotalRows(model, InvoicePrintLabels.For("de"));

        rows.Select(row => (row.Cells[1], row.Cells[2], row.Style)).Should().Equal(
            ("Nettobetrag", "1'000.00", PrintRowStyle.Normal),
            ("Rabatt 10%", "-100.00", PrintRowStyle.Normal),
            ("Projektrabatt 2%", "-18.00", PrintRowStyle.Normal),
            ("Fakturawert netto", "882.00", PrintRowStyle.Subtotal),
            ("8.1% MwSt von 882.00", "71.44", PrintRowStyle.Normal),
            ("Rundung", "0.01", PrintRowStyle.Normal),
            ("CHF", "953.45", PrintRowStyle.Subtotal),
            ("Akonto", "-400.00", PrintRowStyle.Normal),
            ("Zu bezahlen CHF", "553.45", PrintRowStyle.Total));
    }

    [Fact]
    public void Jede_MwSt_Gruppe_bekommt_eine_Zeile_ohne_Obergrenze()
    {
        // Das Original druckte höchstens drei Sätze und prüfte bei der dritten Zeile den zweiten Satz (Reg. A-007).
        var model = InvoicePrintTestData.Model() with
        {
            Totals = new InvoicePrintTotals
            {
                NetAmount = 500m,
                VatGroups =
                [
                    new InvoicePrintVatGroup(null, 100m, 0m),
                    new InvoicePrintVatGroup(2.6m, 100m, 2.6m),
                    new InvoicePrintVatGroup(3.8m, 100m, 3.8m),
                    new InvoicePrintVatGroup(7.7m, 100m, 7.7m),
                    new InvoicePrintVatGroup(8.1m, 100m, 8.1m),
                ],
                GrossAmount = 522.2m,
                PayableAmount = 522.2m,
            },
        };

        var rows = InvoicePrintComposer.TotalRows(model, InvoicePrintLabels.For("de"));

        rows.Select(row => row.Cells[1]).Should().Equal(
            "Fakturawert netto",
            "ohne MwSt von 100.00",
            "2.6% MwSt von 100.00",
            "3.8% MwSt von 100.00",
            "7.7% MwSt von 100.00",
            "8.1% MwSt von 100.00",
            "CHF");
        rows[^1].Cells[2].Should().Be("522.20");
    }

    // ---- Zahlungskondition, Bank, Schlusstext ----------------------------------------------

    [Fact]
    public void Nach_dem_Summenblock_folgen_Zahlungskonditionen_und_Schlusssatz()
    {
        var texts = RichTexts(Compose(slip: _slip).Document).ToList();

        texts.Should().ContainInOrder("<p>Zahlungskonditionen: 30 Tage netto</p>", "<p>Wir danken für Ihren Auftrag.</p>");
    }

    [Fact]
    public void Grussformel_der_Vorlage_folgt_dem_Schlusssatz()
    {
        var texts = new InvoicePrintTexts("", "", "<p>Freundliche Grüsse</p><p>[[Sachbearbeiter]]</p>");

        RichTexts(Compose(texts: texts, slip: _slip).Document)
            .Should().ContainInOrder("<p>Wir danken für Ihren Auftrag.</p>", "<p>Freundliche Grüsse</p><p>Petra Beispiel</p>");
    }

    // ---- Zahlteil (R-61) und zweite Seite ---------------------------------------------------

    [Fact]
    public void Zweite_Seite_trägt_die_Nummern_den_Werbetext_und_zuletzt_den_Zahlteil()
    {
        var composition = Compose(slip: _slip);
        var blocks = composition.Document.Blocks;
        var breakIndex = blocks.ToList().FindIndex(block => block is PrintPageBreak);

        breakIndex.Should().BeGreaterThan(0);
        blocks.Skip(breakIndex + 1).Should().HaveCount(3);
        blocks[breakIndex + 1].Should().BeOfType<PrintKeyValues>().Which.Lines.Should().Equal(
            new PrintInfoLine("Ihre Kunden-Nr.", "20000001"),
            new PrintInfoLine("Ihre Dossier-Nr.", "226.11.04.003"),
            new PrintInfoLine("Rechnungs-Nr.", "1256965"));
        blocks[breakIndex + 2].Should().Be(new PrintRichText("<p><strong>Lagern Sie bei uns:</strong> trocken, sicher, günstig.</p>"));
        blocks[^1].Should().BeSameAs(_slip, "der Zahlteil ist immer der letzte Baustein (Entwurf 8.5)");
        composition.Warnings.Should().BeEmpty();
        blocks.Take(breakIndex).OfType<PrintKeyValues>().Should().BeEmpty("mit Zahlteil stehen die Bankangaben nicht noch als Text da");
    }

    [Fact]
    public void Ohne_Druckbaustein_entsteht_das_PDF_ohne_Zahlteil_mit_Hinweis_und_Bankangaben_als_Text()
    {
        var composition = Compose(slip: null);

        composition.Warnings.Should().Equal(InvoicePrintComposer.PaymentSlipMissingWarning);
        var bank = composition.Document.Blocks.OfType<PrintKeyValues>().First();
        bank.Lines.Should().Equal(
            new PrintInfoLine("Bank", "Beispielbank AG"),
            new PrintInfoLine("Konto", "CH44 3199 9123 0008 8901 2"),
            new PrintInfoLine("Zahlbar an", "Muster Umzüge AG, 8999 Musterwil"),
            new PrintInfoLine("Referenz", "12 34560 00125 69650 02000 00017"));
        composition.Document.Blocks.Should().NotContain(block => block is InvoicePrintTestData.FakePaymentSlip);
    }

    [Fact]
    public void Ohne_Angaben_des_Zahlteils_wird_keiner_gedruckt_und_nichts_gemeldet()
    {
        // R-61: Art «kein Zahlteil», Fremdwährung ausser EUR, Betrag 0 oder Bank ohne Konto.
        var model = InvoicePrintTestData.Model() with { PaymentSlip = null };

        var composition = Compose(model, slip: _slip);

        composition.Warnings.Should().BeEmpty();
        composition.Document.Blocks.Should().NotContain(_slip);
        composition.Document.Blocks.OfType<PrintKeyValues>().First().Lines.Should().Contain(new PrintInfoLine("Konto", "CH44 3199 9123 0008 8901 2"));
    }

    [Fact]
    public void Ohne_Werbetext_und_ohne_Zahlteil_gibt_es_keine_zweite_Seite()
    {
        var model = InvoicePrintTestData.Model() with { AdvertisementText = "", PaymentSlip = null };

        Compose(model).Document.Blocks.Should().NotContain(block => block is PrintPageBreak);
    }

    [Fact]
    public void Werbetext_der_Vorlage_geht_dem_der_Firma_vor()
    {
        var texts = new InvoicePrintTexts("<p>Werbung der Vorlage</p>", "", "");

        var all = RichTexts(Compose(texts: texts).Document).ToList();

        all.Should().Contain("<p>Werbung der Vorlage</p>");
        all.Should().NotContain(text => text.Contains("Lagern Sie bei uns"));
    }

    // ---- Gutschrift, Entwurf, Kopie (R-94, R-95) -------------------------------------------

    [Fact]
    public void Gutschrift_hat_eigenen_Titel_und_weder_Zahlteil_noch_Bankangaben()
    {
        var model = InvoicePrintTestData.Model() with { IsCreditNote = true, Number = 77 };

        var composition = Compose(model, slip: _slip);

        Heading(composition.Document).Should().Be("Gutschrift-Nr.: 77");
        composition.Document.Title.Should().Be("Gutschrift 77");
        composition.Document.Blocks.Should().NotContain(_slip);
        composition.Document.Blocks.OfType<PrintKeyValues>().SelectMany(block => block.Lines).Select(line => line.Label)
            .Should().Equal("Ihre Kunden-Nr.", "Ihre Dossier-Nr.", "Gutschrift-Nr.");
        composition.Warnings.Should().BeEmpty();
        Totals(composition.Document).Rows[^1].Cells[2].Should().Be("1'081.00", "die Beträge der Gutschrift sind positiv");
        InvoicePrintComposer.FileName(model).Should().Be("Gutschrift-77.pdf");
    }

    [Fact]
    public void Entwurf_trägt_den_Vermerk_keine_Nummer_und_keinen_Zahlteil()
    {
        var model = InvoicePrintTestData.Model() with { IsDraft = true, Number = null };

        var composition = Compose(model, slip: _slip);

        Heading(composition.Document).Should().Be("Rechnung (Entwurf)");
        composition.Document.Title.Should().Be("Rechnung (Entwurf)");
        composition.Document.Blocks.Should().NotContain(_slip);
        composition.Warnings.Should().BeEmpty("beim Entwurf fehlt der Zahlteil mit Absicht");
        composition.Document.Blocks.OfType<PrintKeyValues>().Last().Lines.Select(line => line.Label)
            .Should().Equal("Ihre Kunden-Nr.", "Ihre Dossier-Nr.");
        InvoicePrintComposer.FileName(model).Should().Be("Rechnung-Entwurf.pdf");
    }

    [Fact]
    public void Kopie_trägt_den_Zusatz_im_Titel_und_ist_sonst_gleich()
    {
        var original = Compose(slip: _slip).Document;
        var copy = Compose(InvoicePrintTestData.Model() with { IsCopy = true }, slip: _slip).Document;

        Heading(copy).Should().Be("Rechnungs-Nr.: 1256965 (Kopie)");
        Dump(copy.Blocks.Skip(1)).Should().Equal(Dump(original.Blocks.Skip(1)));
        InvoicePrintComposer.FileName(InvoicePrintTestData.Model() with { IsCopy = true }).Should().Be("Rechnung-1256965-Kopie.pdf");
        InvoicePrintComposer.FileName(InvoicePrintTestData.Model()).Should().Be("Rechnung-1256965.pdf");
    }

    // ---- Marken und Fusstext ---------------------------------------------------------------

    [Fact]
    public void Marken_im_Briefkopf_und_in_den_Texten_werden_gefüllt_unbekannte_entfernt_und_gemeldet()
    {
        var letterhead = InvoicePrintTestData.Letterhead() with
        {
            SenderLine = "Rechnung [[RechnungNr]]",
            HeaderRichText = "<p>[[Sachbearbeiter]], [[TelDirekt]]</p>",
        };
        var model = InvoicePrintTestData.Model() with { FooterText = "<p>Zahlbar: [[Zahlungskondition]] [[Unbekannt]]</p>" };

        var composition = Compose(model, letterhead: letterhead, slip: _slip);

        composition.Document.Letterhead!.SenderLine.Should().Be("Rechnung 1256965");
        composition.Document.Letterhead.HeaderRichText.Should().Be("<p>Petra Beispiel, +41 00 000 00 01</p>");
        RichTexts(composition.Document).Should().Contain(text => text.StartsWith("<p>Zahlbar: 30 Tage netto", StringComparison.Ordinal) && !text.Contains("[["));
        composition.Unresolved.Should().Equal("Unbekannt");
    }

    [Fact]
    public void Werte_der_Marken_werden_maskiert()
    {
        var model = InvoicePrintTestData.Model() with
        {
            PaymentTermText = "<b>10 Tage</b> & mehr",
            FooterText = "<p>[[Zahlungskondition]]</p>",
        };

        RichTexts(Compose(model, slip: _slip).Document).Should().Contain("<p>&lt;b&gt;10 Tage&lt;/b&gt; &amp; mehr</p>");
    }

    [Fact]
    public void Fusstext_der_Vorlage_steht_in_der_Fusszeile_wenn_das_Layout_keinen_hat_sonst_am_Ende_der_ersten_Seite()
    {
        var texts = new InvoicePrintTexts("", "<p>Fuss der Vorlage</p>", "");

        var without = Compose(texts: texts, letterhead: InvoicePrintTestData.Letterhead(), slip: _slip).Document;
        without.Letterhead!.FooterRichText.Should().Be("<p>Fuss der Vorlage</p>");
        RichTexts(without).Should().NotContain("<p>Fuss der Vorlage</p>");

        var with = Compose(texts: texts, letterhead: InvoicePrintTestData.Letterhead("<p>Fuss des Layouts</p>"), slip: _slip).Document;
        with.Letterhead!.FooterRichText.Should().Be("<p>Fuss des Layouts</p>");
        var blocks = with.Blocks.ToList();
        var footerIndex = blocks.FindIndex(block => block is PrintRichText { RichText: "<p>Fuss der Vorlage</p>" });
        footerIndex.Should().BeGreaterThan(0).And.BeLessThan(blocks.FindIndex(block => block is PrintPageBreak));
    }

    // ---- Hinweise --------------------------------------------------------------------------

    [Fact]
    public void Ohne_Anschrift_und_ohne_Positionen_gibt_es_Hinweise_aber_ein_Dokument()
    {
        var model = InvoicePrintTestData.Model() with { AddressLines = [" "], Lines = [], PaymentSlip = null };

        var composition = Compose(model);

        composition.Document.Address.Should().BeNull();
        composition.Document.Blocks.OfType<PrintTable>().Should().ContainSingle("nur die Titelzeile");
        composition.Warnings.Should().Equal(InvoicePrintComposer.LinesMissingWarning, InvoicePrintComposer.AddressMissingWarning);
    }

    // ---- Sprachen (R-91) -------------------------------------------------------------------

    [Theory]
    [InlineData("fr", "Facture n° : 1256965", "Page 1/2", "Concerne", "Quantité", "Valeur facturée nette", "TVA 8.1% de 1'000.00", "Conditions de paiement", "Musterwil, le 20 novembre 2026")]
    [InlineData("it", "Fattura n.: 1256965", "Pagina 1/2", "Oggetto", "Quantità", "Valore fatturato netto", "IVA 8.1% di 1'000.00", "Condizioni di pagamento", "Musterwil, 20 novembre 2026")]
    [InlineData("en", "Invoice no.: 1256965", "Page 1/2", "Subject", "Quantity", "Net invoice value", "8.1% VAT on 1'000.00", "Payment terms", "Musterwil, 20 November 2026")]
    public void Beschriftungen_folgen_der_Sprache_der_Rechnung(
        string language,
        string heading,
        string pageOf,
        string subject,
        string quantity,
        string netValue,
        string vatLine,
        string paymentTerms,
        string date)
    {
        var document = Compose(InvoicePrintTestData.Model() with { Language = language }, slip: _slip).Document;

        document.Language.Should().Be(language);
        Title(document).Columns.Select(column => column.Header).Should().Equal(heading, pageOf);
        RichTexts(document).Should().Contain(text => text.StartsWith($"<p>{subject}: ", StringComparison.Ordinal));
        RichTexts(document).Should().Contain(text => text.StartsWith($"<p>{paymentTerms}: ", StringComparison.Ordinal));
        Positions(document).Columns[0].Header.Should().Be(quantity);
        Totals(document).Rows.Select(row => row.Cells[1]).Should().Contain([netValue, vatLine]);
        document.Info.Should().Contain(line => line.Value == date);
    }

    [Fact]
    public void Jede_Sprache_führt_alle_Beschriftungen()
    {
        foreach (var language in new[] { "de", "fr", "it", "en" })
        {
            var labels = InvoicePrintLabels.For(language);
            labels.Language.Should().Be(language);
            foreach (var property in typeof(InvoicePrintLabels).GetProperties().Where(property => property.PropertyType == typeof(string)))
            {
                ((string?)property.GetValue(labels)).Should().NotBeNullOrWhiteSpace($"{property.Name} fehlt in «{language}»");
            }
        }

        InvoicePrintLabels.For("xx").Language.Should().Be("de", "unbekannte Sprachen gelten als Deutsch");
    }

    // ---- Sammeldruck -----------------------------------------------------------------------

    [Fact]
    public void Sammeldruck_beginnt_jede_Rechnung_auf_einer_neuen_Seite_mit_Anschrift_und_Angaben_im_Fluss()
    {
        var first = Compose(slip: _slip);
        var secondSlip = new InvoicePrintTestData.FakePaymentSlip("zweite");
        var second = Compose(
            InvoicePrintTestData.Model() with { Number = 1_256_966, AddressLines = ["Zweite Kundin AG", "Am Platz 1", "8998 Testhausen"] },
            slip: secondSlip);

        var combined = InvoicePrintComposer.Combine([first, second], "Rechnungen (2)");

        combined.Document.Title.Should().Be("Rechnungen (2)");
        combined.Document.Address.Should().Be(first.Document.Address, "das Adressfenster trägt die erste Rechnung");
        combined.Document.Letterhead!.ShowPageNumbers.Should().BeFalse("die Fusszeile zählte über alle Rechnungen; jede nennt ihre Seiten im Titel");
        var blocks = combined.Document.Blocks.ToList();
        var start = first.Document.Blocks.Count;
        blocks.Take(start).Should().Equal(first.Document.Blocks);
        blocks[start].Should().BeOfType<PrintPageBreak>();
        blocks[start - 1].Should().BeSameAs(_slip, "der Zahlteil steht je Rechnung als letzter Baustein vor dem Seitenwechsel");
        blocks[start + 1].Should().Be(new PrintRichText("<p>Zweite Kundin AG<br>Am Platz 1<br>8998 Testhausen</p>"));
        blocks[start + 2].Should().BeOfType<PrintKeyValues>().Which.Lines.Should().Equal(second.Document.Info);
        blocks[start + 3].Should().BeOfType<PrintTable>().Which.Columns[0].Header.Should().Be("Rechnungs-Nr.: 1256966");
        blocks[^1].Should().BeSameAs(secondSlip);
    }

    [Fact]
    public void Jede_Rechnung_des_Sammeldrucks_lässt_sich_so_zählen_wie_sie_darin_steht()
    {
        var first = Compose(letterhead: InvoicePrintTestData.Letterhead("<p>Fuss</p>"), slip: _slip);
        var second = Compose(InvoicePrintTestData.Model() with { Number = 1_256_966 }, letterhead: InvoicePrintTestData.Letterhead("<p>Anderer Fuss</p>"), slip: _slip);
        var parts = new[] { first, second };
        var combined = InvoicePrintComposer.Combine(parts, "Rechnungen (2)").Document;

        var firstAlone = InvoicePrintComposer.BatchPartDocument(parts, 0);
        firstAlone.Blocks.Should().Equal(first.Document.Blocks);
        firstAlone.Address.Should().Be(first.Document.Address);
        firstAlone.Letterhead.Should().Be(combined.Letterhead);

        var secondAlone = InvoicePrintComposer.BatchPartDocument(parts, 1);
        secondAlone.Address.Should().BeNull("im Sammeldruck steht die Anschrift der folgenden Rechnungen im Fluss");
        secondAlone.Info.Should().BeEmpty();
        secondAlone.Letterhead!.FooterRichText.Should().Be("<p>Fuss</p>", "die Fusszeile ist die der ersten Rechnung");
        secondAlone.Letterhead.HeaderRichText.Should().BeEmpty("Kopftext und Logo stehen nur auf der ersten Seite des Sammeldrucks");
        secondAlone.Letterhead.ShowPageNumbers.Should().BeFalse();
        secondAlone.Page.Should().Be(combined.Page);
        Dump(secondAlone.Blocks).Should().Equal(Dump(combined.Blocks.Skip(first.Document.Blocks.Count + 1)));
    }

    [Fact]
    public void Sammeldruck_mit_einer_Rechnung_ist_diese_Rechnung()
    {
        var only = Compose(slip: _slip);

        InvoicePrintComposer.Combine([only], "egal").Should().BeSameAs(only);
    }

    [Fact]
    public void Zusammenstellen_ist_eine_reine_Funktion()
    {
        var first = Compose(slip: _slip);
        var second = Compose(slip: _slip);

        Dump(second.Document.Blocks).Should().Equal(Dump(first.Document.Blocks));
        second.Document.Info.Should().Equal(first.Document.Info);
        second.Document.Address!.Lines.Should().Equal(first.Document.Address!.Lines);
        second.Document.Letterhead.Should().Be(first.Document.Letterhead);
        second.Document.Page.Should().Be(first.Document.Page);
        second.Document.Title.Should().Be(first.Document.Title);
    }
}
