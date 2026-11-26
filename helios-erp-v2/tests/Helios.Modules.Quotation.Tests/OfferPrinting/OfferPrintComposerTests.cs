using FluentAssertions;
using Helios.Modules.Quotation.Application.OfferPrinting;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Quotation.Tests.OfferPrinting;

public sealed class OfferPrintComposerTests
{
    private static OfferPrintTemplate Template(string body, string closing = "", string advertisement = "", string footer = "") =>
        new(Guid.NewGuid(), "de", body, advertisement, footer, closing);

    [Fact]
    public void Kopf_Adresse_und_Infozeilen()
    {
        var composition = OfferPrintComposer.Compose(OfferPrintTestData.Model(), Template("<p>Text</p>"), layout: null);
        var document = composition.Document;

        document.Title.Should().Be("Offerte 3002026-1878");
        document.Language.Should().Be("de");
        document.Address!.Lines.Should().Equal("Herr", "Hans Muster", "Bahnhofstrasse 10", "CH-5210 Windisch");
        document.Info.Should().Equal(
            new PrintInfoLine("Datum", "25.11.2026"),
            new PrintInfoLine("Offerte-Nr.", "3002026-1878"),
            new PrintInfoLine("Referenz", "R-77"),
            new PrintInfoLine("Sachbearbeiter", "Anna Beispiel"),
            new PrintInfoLine("Telefon direkt", "056 460 00 00"),
            new PrintInfoLine("E-Mail", "anna.beispiel@example.ch"));
        document.Letterhead.Should().BeNull("ohne Drucklayout und ohne Fusstext gibt es keinen Briefkopf");
        composition.Unresolved.Should().BeEmpty();
    }

    [Fact]
    public void Leere_Infozeilen_entfallen_und_ohne_Adresse_kein_Adressblock()
    {
        var model = OfferPrintTestData.Model() with { Reference = "", Clerk = null, Recipient = null };

        var document = OfferPrintComposer.Compose(model, Template("<p>Text</p>"), null).Document;

        document.Address.Should().BeNull();
        document.Info.Select(line => line.Label).Should().Equal("Datum", "Offerte-Nr.");
    }

    [Fact]
    public void Beschriftungen_in_der_Sprache_der_Offerte()
    {
        var model = OfferPrintTestData.Model() with { Language = "fr" };

        var document = OfferPrintComposer.Compose(model, Template("<p>[[Bestellung]]</p>"), null).Document;

        document.Title.Should().Be("Offre 3002026-1878");
        document.Language.Should().Be("fr");
        document.Info[0].Label.Should().Be("Date");
        OfferPrintTestData.Rows(document.Blocks).Should().Contain(row => row.Cells[0] == "Prestations");
    }

    [Fact]
    public void Wertmarken_werden_maskiert_eingesetzt()
    {
        var model = OfferPrintTestData.Model() with { Title = "Büro <Nord> & Süd" };

        var document = OfferPrintComposer.Compose(model, Template("<p><strong>[[OffertTitel]]</strong> vom [[OffertDatum]]</p>"), null).Document;

        var block = document.Blocks.Should().ContainSingle().Which.Should().BeOfType<PrintRichText>().Subject;
        block.RichText.Should().Be("<p><strong>Büro &lt;Nord&gt; &amp; Süd</strong> vom 25.11.2026</p>");
    }

    [Fact]
    public void Textmarke_allein_im_Absatz_wird_zum_Text_der_Offerte_mit_gefuellten_Wertmarken()
    {
        var document = OfferPrintComposer.Compose(
            OfferPrintTestData.Model(),
            Template("<p>Offerte [[OffertNummer]]</p><p>[[Einleitung]]</p><p>[[Leistungsdetail1]]</p><p>Ende</p>"),
            null).Document;

        document.Blocks.Should().HaveCount(4);
        document.Blocks.Should().AllBeOfType<PrintRichText>();
        var texts = document.Blocks.Cast<PrintRichText>().Select(block => block.RichText).ToList();
        texts[0].Should().Be("<p>Offerte 3002026-1878</p>");
        texts[1].Should().Be("<p>Vielen Dank für Ihre Anfrage, Sehr geehrter Herr Muster.</p>");
        texts[2].Should().Be("<ul><li>Einpacken</li><li>Transport</li></ul>");
        texts[3].Should().Be("<p>Ende</p>");
    }

    [Fact]
    public void Leere_Textmarke_laesst_den_Absatz_entfallen()
    {
        var composition = OfferPrintComposer.Compose(
            OfferPrintTestData.Model(),
            Template("<p>Vorher</p><p>[[Spezielles]]</p><p>Nachher</p>"),
            null);

        var plain = OfferPrintTestData.PlainText(composition.Document.Blocks);
        plain.Should().Be("Vorher\nNachher");
        composition.Unresolved.Should().BeEmpty();
    }

    [Fact]
    public void Blockmarke_allein_im_Absatz_wird_zu_Ueberschrift_und_Tabellen()
    {
        var document = OfferPrintComposer.Compose(
            OfferPrintTestData.Model(),
            Template("<p>Unsere Preise</p><p><strong>[[Bestellung]]</strong></p><p>[[Kostenzusammenstellung]]</p>"),
            null).Document;

        document.Blocks[0].Should().BeOfType<PrintRichText>();
        document.Blocks.OfType<PrintHeading>().Select(heading => heading.Text)
            .Should().Equal("Umzug", "Einlagerung", "Kostenzusammenstellung");
        document.Blocks.OfType<PrintTable>().Should().HaveCount(4, "Dienstleistung und Verkauf der Etappe 1, Lagermiete der Etappe 2, Zusammenstellung");
    }

    [Fact]
    public void Text_oder_Blockmarke_mitten_im_Absatz_gilt_als_nicht_ersetzt_und_wird_entfernt()
    {
        var composition = OfferPrintComposer.Compose(
            OfferPrintTestData.Model(),
            Template("<p>Preise: [[Bestellung]] und [[Einleitung]] [[Unbekannt]]</p><p>[[Beilage]]</p>"),
            null);

        composition.Unresolved.Should().Equal("Bestellung", "Einleitung", "Unbekannt", "Beilage");
        var plain = OfferPrintTestData.PlainText(composition.Document.Blocks);
        plain.Should().NotContain("[[");
        plain.Should().StartWith("Preise:  und");
        composition.Document.Blocks.OfType<PrintTable>().Should().BeEmpty();
    }

    [Fact]
    public void Eingesetzter_Wert_der_wie_eine_Marke_aussieht_bleibt_stehen()
    {
        var model = OfferPrintTestData.Model() with { Title = "[[Bestellung]]" };

        var composition = OfferPrintComposer.Compose(model, Template("<p>Titel: [[OffertTitel]]</p>"), null);

        OfferPrintTestData.PlainText(composition.Document.Blocks).Should().Be("Titel: [[Bestellung]]");
        composition.Unresolved.Should().BeEmpty();
    }

    [Fact]
    public void Grussformel_mit_Unterschrift_und_Werbetext_auf_neuer_Seite()
    {
        var document = OfferPrintComposer.Compose(
            OfferPrintTestData.Model(),
            Template(
                "<p>Text</p>",
                closing: "<p>Freundliche Grüsse</p><p>[[SachbearbeiterUnterschrift]]</p><p>[[Sachbearbeiter]] [[Aussendienstmitarbeiter]]</p>",
                advertisement: "<p>Lagern Sie bei uns!</p>"),
            null).Document;

        document.Blocks.Select(block => block.GetType().Name).Should().Equal(
            nameof(PrintRichText),
            nameof(PrintSpacer),
            nameof(PrintRichText),
            nameof(PrintSignature),
            nameof(PrintRichText),
            nameof(PrintPageBreak),
            nameof(PrintRichText));
        document.Blocks.OfType<PrintSignature>().Single().Caption.Should().BeEmpty("Gruss und Name stehen in der Grussformel");
        RichText.ToPlainText(((PrintRichText)document.Blocks[4]).RichText).Should().Be("Anna Beispiel Peter Berater");
    }

    [Fact]
    public void Fusstext_geht_ohne_Drucklayout_in_den_Briefkopf()
    {
        var document = OfferPrintComposer.Compose(
            OfferPrintTestData.Model(),
            Template("<p>Text</p>", footer: "<p>Bereich [[Bereich]]</p>"),
            null).Document;

        document.Letterhead.Should().NotBeNull();
        document.Letterhead!.FooterRichText.Should().Be("<p>Bereich Privatumzug</p>");
        document.Letterhead.Logo.Should().BeNull();
        document.Letterhead.ShowPageNumbers.Should().BeTrue();
    }

    [Fact]
    public void Drucklayout_behaelt_seinen_Fusstext_und_erhaelt_sonst_den_der_Vorlage()
    {
        var withFooter = OfferPrintTestData.Layout(new PrintLetterhead { SenderLine = "Muster Umzüge AG", FooterRichText = "<p>Layout</p>" });
        var withoutFooter = OfferPrintTestData.Layout(new PrintLetterhead { SenderLine = "Muster Umzüge AG" });
        var template = Template("<p>Text</p>", footer: "<p>Vorlage</p>");

        var own = OfferPrintComposer.Compose(OfferPrintTestData.Model(), template, withFooter).Document;
        own.Letterhead!.FooterRichText.Should().Be("<p>Layout</p>");
        own.Blocks.Select(block => block.GetType().Name).Should().Equal(nameof(PrintRichText), nameof(PrintSpacer), nameof(PrintRichText));
        ((PrintRichText)own.Blocks[^1]).RichText.Should().Be("<p>Vorlage</p>", "der Fusstext der Vorlage steht am Ende, wie in der Vorschau der Druckvorlage");

        var merged = OfferPrintComposer.Compose(OfferPrintTestData.Model(), template, withoutFooter).Document;
        merged.Letterhead!.FooterRichText.Should().Be("<p>Vorlage</p>");
        merged.Letterhead.SenderLine.Should().Be("Muster Umzüge AG");
        merged.Blocks.Should().ContainSingle();
    }

    [Fact]
    public void Drucklayout_bringt_Seiteneinrichtung_Logo_und_Briefkopf()
    {
        var logo = new PrintImage([0x89, 0x50, 0x4E, 0x47], "image/png");
        var page = PrintPageSetup.A4Portrait with
        {
            MarginLeftMm = 22,
            FontName = "Calibri",
            FontSizePt = 10.5,
            AddressWindowSide = PrintAddressWindowSide.Right,
        };
        var layout = OfferPrintTestData.Layout(
            new PrintLetterhead
            {
                Logo = logo,
                LogoPosition = PrintLogoPosition.Right,
                LogoWidthMm = 50,
                SenderLine = "Muster Umzüge AG · [[Bereich]] · Werkweg 1",
                HeaderRichText = "<p><strong>Muster Umzüge AG</strong></p><p>[[Sparte]]</p>",
                FooterRichText = "<p>Offerte [[OffertNummer]][[Unbekannt]]</p>",
                ShowPageNumbers = false,
            },
            page);

        var composition = OfferPrintComposer.Compose(OfferPrintTestData.Model(), Template("<p>Text</p>"), layout);
        var document = composition.Document;

        document.Page.Should().Be(page);
        var letterhead = document.Letterhead!;
        letterhead.Logo.Should().BeSameAs(logo);
        letterhead.LogoPosition.Should().Be(PrintLogoPosition.Right);
        letterhead.LogoWidthMm.Should().Be(50);
        letterhead.ShowPageNumbers.Should().BeFalse();
        letterhead.SenderLine.Should().Be("Muster Umzüge AG · Privatumzug · Werkweg 1");
        letterhead.HeaderRichText.Should().Be("<p><strong>Muster Umzüge AG</strong></p><p>Umzug national</p>");
        letterhead.FooterRichText.Should().Be("<p>Offerte 3002026-1878</p>");
        composition.Unresolved.Should().Equal("Unbekannt");
        document.Address.Should().NotBeNull("das Adressfeld bleibt; das Layout bestimmt nur die Seite des Fensters");
        document.Info.Should().NotBeEmpty();
    }

    [Fact]
    public void Absenderzeile_mit_unbekannter_Marke_und_mehrzeiligem_Wert()
    {
        var layout = OfferPrintTestData.Layout(new PrintLetterhead { SenderLine = "[[Fremd]]Muster AG, [[Adresse]]" });

        var composition = OfferPrintComposer.Compose(OfferPrintTestData.Model(), Template("<p>Text</p>"), layout);

        composition.Document.Letterhead!.SenderLine.Should().Be("Muster AG, Herr, Hans Muster, Bahnhofstrasse 10, CH-5210 Windisch");
        composition.Unresolved.Should().Equal("Fremd");
    }

    [Fact]
    public void Vertrag_mit_Briefkopf_ohne_Adressfeld_und_Infozeilen()
    {
        var layout = OfferPrintTestData.Layout(new PrintLetterhead { SenderLine = "Muster Umzüge AG", FooterRichText = "<p>Layout</p>" });
        var template = Template("<p>[[Bestellung]]</p>", closing: "<p>Freundliche Grüsse</p>", advertisement: "<p>Werbung</p>");
        var model = OfferPrintTestData.Model() with
        {
            Texts = OfferPrintTestData.Model().Texts with { Freight = "<p>Möbel und 40 Kartons</p>" },
            Clerk = OfferPrintTestData.Model().Clerk! with { Initials = "AB" },
        };

        var composition = OfferPrintComposer.ComposeContract(
            model,
            template,
            "<p>Vertrag ([[OffertNummer]]/[[SachbearbeiterInitialen]])</p><p>Umziehende(r): [[Vorname]] [[Nachname]]</p><p>[[Transportgut]]</p>",
            layout);
        var document = composition.Document;

        document.Title.Should().Be("Vertrag zur Offerte 3002026-1878");
        document.Address.Should().BeNull();
        document.Info.Should().BeEmpty();
        document.Letterhead!.SenderLine.Should().Be("Muster Umzüge AG");
        document.Letterhead.FooterRichText.Should().Be("<p>Layout</p>");
        OfferPrintTestData.PlainText(document.Blocks).Should().Be("Vertrag (3002026-1878/AB)\nUmziehende(r): Hans Muster\nMöbel und 40 Kartons");
        document.Blocks.OfType<PrintTable>().Should().BeEmpty("Haupttext, Grussformel und Werbetext gehören nicht zum Vertrag");
        composition.Unresolved.Should().BeEmpty("das Kürzel des Sachbearbeiters ist eine bekannte Marke");
    }

    [Fact]
    public void Vertrag_ohne_Kuerzel_des_Sachbearbeiters_laesst_die_Marke_leer()
    {
        var composition = OfferPrintComposer.ComposeContract(
            OfferPrintTestData.Model(),
            Template(""),
            "<p>Zeichen [[OffertNummer]]/[[SachbearbeiterInitialen]]</p>",
            layout: null);

        OfferPrintTestData.PlainText(composition.Document.Blocks).Should().Be("Zeichen 3002026-1878/");
        composition.Unresolved.Should().BeEmpty();
    }

    [Fact]
    public void Vertrag_in_der_Sprache_der_Offerte()
    {
        var model = OfferPrintTestData.Model() with { Language = "fr" };

        var composition = OfferPrintComposer.ComposeContract(model, Template(""), "<p>Contrat</p>", layout: null);

        composition.Document.Title.Should().Be("Contrat relatif à l'offre 3002026-1878");
        composition.Document.Language.Should().Be("fr");
        composition.Document.Letterhead.Should().BeNull();
        OfferPrintComposer.ContractFileName(model).Should().Be("Muster Hans 3002026-1878-Contrat.pdf");
        OfferPrintComposer.ContractFileName(OfferPrintTestData.Model()).Should().Be("Muster Hans 3002026-1878-Vertrag.pdf");
    }

    [Fact]
    public void Infozeilen_im_Kopf_des_Haupttexts_werden_als_Hinweis_gemeldet()
    {
        var body =
            "<p>Bereich: [[Sparte]]<br>Sachbearbeiter: [[Sachbearbeiter]]<br>Tel. direkt: [[TelDirekt]]<br>E-Mail: [[EMail]]<br>"
            + "Ort und Datum: Windisch, [[OffertDatum]]<br>Offerte-Nummer: [[OffertNummer]]</p><p>[[Adresse]]</p>"
            + "<p>Offerte</p><p>[[BriefAnrede]]</p><p>[[Einleitung]]</p><p>Ihre Offerte [[OffertNummer]] vom [[OffertDatum]]</p>";

        var composition = OfferPrintComposer.Compose(OfferPrintTestData.Model(), Template(body), null);

        composition.Warnings.Should().HaveCount(2);
        composition.Warnings[0].Should().Contain("[[Adresse]]");
        composition.Warnings[1].Should().Contain("[[OffertDatum]], [[OffertNummer]], [[Sachbearbeiter]], [[TelDirekt]] und [[EMail]]")
            .And.Contain("Maske «Druckvorlage»");
    }

    [Fact]
    public void Adresse_im_Haupttext_wird_als_Hinweis_gemeldet()
    {
        var composition = OfferPrintComposer.Compose(OfferPrintTestData.Model(), Template("<p>[[Adresse]]</p>"), null);

        composition.Warnings.Should().ContainSingle().Which.Should().Contain("[[Adresse]]");
        RichText.ToPlainText(((PrintRichText)composition.Document.Blocks[0]).RichText)
            .Should().Be("Herr\nHans Muster\nBahnhofstrasse 10\nCH-5210 Windisch");
    }

    [Fact]
    public void Leere_Vorlage_ergibt_ein_Dokument_ohne_Bausteine()
    {
        var composition = OfferPrintComposer.Compose(OfferPrintTestData.Model(), Template(""), null);

        composition.Document.Blocks.Should().BeEmpty();
        composition.Document.Address.Should().NotBeNull();
    }

    [Theory]
    [InlineData("Muster", "Hans", "3002026-1878", "Muster Hans 3002026-1878.pdf")]
    [InlineData("O'Brien & Co.", "", "3002026-1878", "OBrien & Co 3002026-1878.pdf")]
    [InlineData("A/B: C", "", "N-1", "A-B- C N-1.pdf")]
    [InlineData("", "", "3002026-1878", "Offerte 3002026-1878.pdf")]
    public void Dateiname(string name, string firstName, string number, string expected)
    {
        var model = OfferPrintTestData.Model() with
        {
            Number = number,
            Recipient = new OfferPrintRecipient([], name, firstName, "", "", "", ""),
        };

        OfferPrintComposer.FileName(model).Should().Be(expected);
    }

    [Fact]
    public void Teile_oberster_Ebene()
    {
        OfferPrintComposer.TopLevelParts("<p>a</p><ul><li>b</li><li>c</li></ul><p></p><ol><li>d</li></ol>")
            .Should().Equal("<p>a</p>", "<ul><li>b</li><li>c</li></ul>", "<p></p>", "<ol><li>d</li></ol>");
        OfferPrintComposer.TopLevelParts("").Should().BeEmpty();
    }
}
