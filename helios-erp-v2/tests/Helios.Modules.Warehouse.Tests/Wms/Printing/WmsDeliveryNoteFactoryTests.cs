using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Printing;
using Helios.Shared.Application.Printing;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Printing;

/// <summary>Lieferschein WMS (WR-M50 bis WR-M59) aus der erfundenen Musterquelle.</summary>
public sealed class WmsDeliveryNoteFactoryTests
{
    [Fact]
    public void Kopf_und_Bausteine_in_der_Reihenfolge_der_Vorlage()
    {
        var document = WmsDeliveryNoteFactory.Build(WmsPrintSamples.Paper(), WmsDeliveryNoteVariant.DeliveryNote, null, WmsPrintSamples.Today);

        document.Title.Should().Be("Rüstschein 300-00001-M1");
        document.Info.Select(line => (line.Label, line.Value)).Should().Equal(
            ("", "202.61.20.1001"),
            ("", "300-00001-M1"),
            ("Sachbearbeiter/Tel.", "Beispiel Hans, hans@example.invalid"),
            ("Auftraggeber", "Muster Anna"),
            ("Bestellung", "Ausstellung Frühling"));

        document.Blocks[0].Should().Be(new PrintHeading("Rüstschein", 1));
        var keyValues = document.Blocks.OfType<PrintKeyValues>().SelectMany(block => block.Lines).Select(line => (line.Label, line.Value)).ToList();
        keyValues.Should().ContainInOrder(
            ("Ladeadresse", "8000, Zürich, Lagerstrasse 1"),
            ("Lieferadresse", "3000, Bern"),
            ("Wunschdatum", "Freitag, 18. Dezember 2026"),
            ("", WmsDeliveryNoteFactory.DesiredDateNotice),
            ("Zeitrahmen", "06:30 h ab Dispo, 07:00 h vor Ort"),
            ("Instruktionen", "Vorsicht Glas"),
            ("Ausstelldatum", "16.12.2026"),
            ("Kontakt", "Kontakt Eva"),
            ("Telefon", "044 000 00 00"),
            ("Legende", WmsDeliveryNoteFactory.Legend));
        document.Blocks.OfType<PrintHeading>().Select(heading => heading.Text).Should().Contain("Bemerkung");
        document.Blocks.OfType<PrintRichText>().Single().RichText.Should().Contain("Hinterer Eingang");
        document.Page.Should().Be(PrintPageSetup.A4Portrait);
    }

    [Fact]
    public void Positionen_gefiltert_nach_Bezeichnung_mit_LN_leerer_Menge_und_Raum()
    {
        var document = WmsDeliveryNoteFactory.Build(WmsPrintSamples.Paper(), WmsDeliveryNoteVariant.DeliveryNote, null, WmsPrintSamples.Today);

        var table = document.Blocks.OfType<PrintTable>().First();
        table.Columns.Select(column => column.Header).Should().Equal("Typ", "Artikel", "Bezeichnung", "Menge");
        table.Rows.Select(row => string.Join('|', row.Cells)).Should().Equal(
            "R|AA-1|Anhänger|",
            "LN|NM-1|Neues Sofa|1",
            "L|ZZ-1|Zebra Skulptur\nRaum: Foyer|2");
    }

    [Fact]
    public void Titel_Lieferschein_mit_Disposition_und_Bestaetigungen_je_Variante()
    {
        WmsDeliveryNoteFactory.Build(WmsPrintSamples.Paper(shownInScheduling: true), WmsDeliveryNoteVariant.DeliveryNote, null, WmsPrintSamples.Today)
            .Blocks[0].Should().Be(new PrintHeading("Lieferschein", 1));
        WmsDeliveryNoteFactory.Build(WmsPrintSamples.Paper(), WmsDeliveryNoteVariant.ReservationConfirmation, null, WmsPrintSamples.Today)
            .Title.Should().StartWith("Reservationsbestätigung");
    }

    [Fact]
    public void Wunschdatum_heute_schnellstmoeglich()
    {
        var paper = WmsPrintSamples.Paper() with { Task = WmsPrintSamples.Facts(from: WmsPrintSamples.Today) };

        var document = WmsDeliveryNoteFactory.Build(paper, WmsDeliveryNoteVariant.DeliveryNote, null, WmsPrintSamples.Today);

        document.Blocks.OfType<PrintKeyValues>().SelectMany(block => block.Lines)
            .Should().Contain(new PrintInfoLine("Wunschdatum", "schnellstmöglich"));
    }

    [Fact]
    public void Kopf_und_Fuss_des_Lagerkunden_ersetzen_die_des_Layouts_Seite_und_Firma_aus_dem_Layout()
    {
        var withTexts = WmsPrintSamples.Paper(client: WmsPrintSamples.Client("Kopf Kunde", "Fuss Kunde"));
        var withoutTexts = WmsPrintSamples.Paper(client: WmsPrintSamples.Client());
        var layout = WmsPrintSamples.Layout();

        var replaced = WmsDeliveryNoteFactory.Build(withTexts, WmsDeliveryNoteVariant.DeliveryNote, layout, WmsPrintSamples.Today);
        var kept = WmsDeliveryNoteFactory.Build(withoutTexts, WmsDeliveryNoteVariant.DeliveryNote, layout, WmsPrintSamples.Today);
        var bare = WmsDeliveryNoteFactory.Build(withTexts, WmsDeliveryNoteVariant.DeliveryNote, null, WmsPrintSamples.Today);

        replaced.Page.Should().Be(layout.Page);
        replaced.Letterhead!.HeaderRichText.Should().Be("Kopf Kunde");
        replaced.Letterhead.FooterRichText.Should().Be("Fuss Kunde");
        replaced.Letterhead.SenderLine.Should().Be(layout.Letterhead.SenderLine);
        kept.Letterhead!.HeaderRichText.Should().Be("Kopf Layout");
        bare.Letterhead!.HeaderRichText.Should().Be("Kopf Kunde");

        var signatures = replaced.Blocks.OfType<PrintTable>().Last();
        signatures.Columns.Select(column => column.Header).Should().Equal("Absender", "Muster Transporte AG", "Empfänger");
        signatures.Rows.Single().Cells.Should().AllSatisfy(cell => cell.Should().Contain("Datum - Unterschrift"));
        WmsDeliveryNoteFactory.Build(withoutTexts, WmsDeliveryNoteVariant.DeliveryNote, null, WmsPrintSamples.Today)
            .Letterhead.Should().BeNull();
    }

    [Fact]
    public void Ohne_gedruckte_Zeile_ein_Hinweis_statt_der_Tabelle()
    {
        var paper = WmsPrintSamples.Paper() with { Lines = [new("MIET", "Lagermiete", 1m, 1, "L", "", 3, true)] };

        var document = WmsDeliveryNoteFactory.Build(paper, WmsDeliveryNoteVariant.DeliveryNote, null, WmsPrintSamples.Today);

        document.Blocks.OfType<PrintTable>().Should().ContainSingle("nur die Unterschriften");
        document.Blocks.OfType<PrintKeyValues>().SelectMany(block => block.Lines).Should().Contain(new PrintInfoLine("Positionen", "keine"));
    }

    [Fact]
    public void Dateinamen_der_Ablage_und_der_Bestaetigung()
    {
        WmsDeliveryNoteFactory.FileName(30000001, 1).Should().Be("Lieferschein-300-00001-M1.pdf");
        WmsDeliveryNoteFactory.ConfirmationFileName(WmsDeliveryNoteVariant.OrderConfirmation, "Muster AG", WmsPrintSamples.Today, 30000001, 2)
            .Should().Be("Muster AG Auftragsbestaetigung_16.12.2026_300-00001-A2.pdf");
        WmsDeliveryNoteFactory.ConfirmationFileName(WmsDeliveryNoteVariant.ChangeConfirmation, "", WmsPrintSamples.Today, 30000001, 1)
            .Should().Be("Aenderungsbestaetigung_16.12.2026_300-00001-A1.pdf");
        WmsDeliveryNoteFactory.ConfirmationFileName(WmsDeliveryNoteVariant.ReservationConfirmation, "A/B: C", WmsPrintSamples.Today, 30000001, 1)
            .Should().Be("A B C Reservationsbestaetigung_16.12.2026_300-00001-A1.pdf");
        WmsDeliveryNoteFactory.CompanyOf(null).Should().BeEmpty();
    }
}
