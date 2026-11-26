using FluentAssertions;
using Helios.Modules.Quotation.Application.OfferPrinting;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Pricing;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Quotation.Tests.OfferPrinting;

public sealed class OfferBlocksTests
{
    private static List<string[]> Cells(PrintTable table) => table.Rows.Select(row => row.Cells.ToArray()).ToList();

    [Fact]
    public void Bestellung_je_Etappe_ohne_Option_Ueberschrift_Beschreibung_und_je_Art_eine_Tabelle()
    {
        var blocks = OfferBlocks.Build(OfferBlockNames.Order, OfferPrintTestData.Model());

        blocks.Select(block => block.GetType().Name).Should().Equal(
            nameof(PrintHeading), nameof(PrintRichText), nameof(PrintTable), nameof(PrintTable),
            nameof(PrintHeading), nameof(PrintTable));
        ((PrintHeading)blocks[0]).Should().Be(new PrintHeading("Umzug", 2));
        RichText.ToPlainText(((PrintRichText)blocks[1]).RichText).Should().Be("Laden in Windisch, Abladen in Zürich.");
        var tables = blocks.OfType<PrintTable>().ToList();
        tables.Select(table => table.Rows[0].Cells.Single()).Should().Equal("Dienstleistungen", "Packmaterial (Verkauf)", "Lagergebühren");
        tables.Should().OnlyContain(table => table.Rows[0].Style == PrintRowStyle.GroupHeader);
    }

    [Fact]
    public void Positionszeilen_wie_im_Original()
    {
        var tables = OfferBlocks.Build(OfferBlockNames.Order, OfferPrintTestData.Model()).OfType<PrintTable>().ToList();

        tables[0].Columns.Should().HaveCount(6);
        tables[0].Columns.Should().OnlyContain(column => column.Header.Length == 0, "das Original hat keine Kopfzeile");
        Cells(tables[0])[1].Should().Equal("2", "Umzugsmitarbeiter", "ca. 3.5 Std.", "à", "95.00/Std.", "665.00");
        Cells(tables[0])[2].Should().Equal("", "Total Richtpreis", "", "", "CHF", "665.00");
        tables[0].Rows[2].Style.Should().Be(PrintRowStyle.Total);

        // Verkauf nach Artikelnummer: 1001 vor 1002.
        Cells(tables[1]).Skip(1).Take(2).Select(cells => cells[1]).Should().Equal("Bücherkarton", "Umzugskarton");
        Cells(tables[1])[1].Should().Equal("10", "Bücherkarton", "Stk.", "à", "2.80", "28.00");
        Cells(tables[1])[3].Should().Equal("", "Total Richtpreis", "", "", "CHF", "98.00");

        Cells(tables[2])[1].Should().Equal("1", "Lagerraum", "3 Monat", "à", "150.00", "450.00");
    }

    [Fact]
    public void Pauschalen_ohne_Preis_und_mit_pauschal()
    {
        var model = OfferPrintTestData.Model();

        var tables = OfferBlocks.Build(OfferBlockNames.OrderOption, model).OfType<PrintTable>().ToList();

        tables.Should().ContainSingle();
        Cells(tables[0])[0].Should().Equal("Pauschalen (National)");
        Cells(tables[0])[1].Should().Equal("1", "Pauschale Umzug", "pauschal", "à", "", "480.00");
    }

    [Fact]
    public void Zeilenrabatt_ohne_Gesamtrabatt_mit_Zwischentotal_und_Rabatt()
    {
        var stage = OfferPrintTestData.Stage(Guid.NewGuid(), 1, "Umzug", new DateOnly(2026, 12, 3), false,
            OfferPrintTestData.Service(discountPercent: 10m));
        var model = OfferPrintTestData.Model() with { Stages = [stage] };

        var table = OfferBlocks.Build(OfferBlockNames.Order, model).OfType<PrintTable>().Single();

        // Pflichtfall des Entwurfs 4.10: N = 665.00, D = 66.50, T = 598.50.
        Cells(table)[2].Should().Equal("", "Zwischentotal", "", "", "", "665.00");
        table.Rows[2].Style.Should().Be(PrintRowStyle.Subtotal);
        Cells(table)[3].Should().Equal("", "10 % Rabatt", "", "", "", "66.50");
        Cells(table)[4].Should().Equal("", "Total Richtpreis", "", "", "CHF", "598.50");
    }

    [Fact]
    public void Verschiedene_Rabattsaetze_heissen_nur_Rabatt_und_zeigen_die_Summe_der_Zeilen()
    {
        var stage = OfferPrintTestData.Stage(Guid.NewGuid(), 1, "Umzug", null, false,
            OfferPrintTestData.Sale("1001", "A", 10m, 10m, discountPercent: 10m),
            OfferPrintTestData.Sale("1002", "B", 10m, 10m, discountPercent: 20m));
        var model = OfferPrintTestData.Model() with { Stages = [stage] };

        var table = OfferBlocks.Build(OfferBlockNames.Order, model).OfType<PrintTable>().Single();

        Cells(table)[4].Should().Equal("", "Rabatt", "", "", "", "30.00");
        Cells(table)[5].Should().Equal("", "Total Richtpreis", "", "", "CHF", "170.00");
    }

    [Fact]
    public void Mit_Gesamtrabatt_zeigt_die_Art_den_Nettobetrag_ohne_Rabattzeile()
    {
        var stage = OfferPrintTestData.Stage(Guid.NewGuid(), 1, "Umzug", null, false, OfferPrintTestData.Service(discountPercent: 5m));
        var model = OfferPrintTestData.Model() with { Stages = [stage], DiscountPercent = 5m };

        var table = OfferBlocks.Build(OfferBlockNames.Order, model).OfType<PrintTable>().Single();

        table.Rows.Should().HaveCount(3);
        Cells(table)[2].Should().Equal("", "Total Richtpreis", "", "", "CHF", "665.00");
    }

    [Fact]
    public void Etappen_mit_gleichem_Datum_werden_zusammengelegt()
    {
        var day = new DateOnly(2026, 12, 3);
        var model = OfferPrintTestData.Model() with
        {
            Stages =
            [
                OfferPrintTestData.Stage(Guid.NewGuid(), 1, "Packen", day, false, OfferPrintTestData.Service()),
                OfferPrintTestData.Stage(Guid.NewGuid(), 2, "Transport", day, false, OfferPrintTestData.Service(quantity: 1m, hours: 2m)),
                OfferPrintTestData.Stage(Guid.NewGuid(), 3, "Option gleicher Tag", day, true, OfferPrintTestData.Service()),
            ],
        };

        var blocks = OfferBlocks.Build(OfferBlockNames.Order, model);

        blocks.OfType<PrintHeading>().Select(heading => heading.Text).Should().Equal("Packen");
        var table = blocks.OfType<PrintTable>().Single();
        table.Rows.Count(row => row.Style == PrintRowStyle.Normal).Should().Be(2);
        Cells(table)[^1].Should().Equal("", "Total Richtpreis", "", "", "CHF", "855.00");
        OfferBlocks.Build(OfferBlockNames.OrderOption, model).OfType<PrintHeading>().Select(heading => heading.Text)
            .Should().Equal("Option gleicher Tag");
    }

    [Theory]
    [InlineData(OfferBlockNames.OrderFlatNational, new[] { "Pauschalen (National)" })]
    [InlineData(OfferBlockNames.OrderFlatInternational, new[] { "Pauschalen (International)" })]
    [InlineData(OfferBlockNames.OrderWarehouse, new[] { "Lagergebühren" })]
    [InlineData(OfferBlockNames.OrderWithoutWarehouse, new[] { "Dienstleistungen", "Pauschalen (National)", "Pauschalen (International)" })]
    [InlineData(OfferBlockNames.OrderWithoutFlat, new[] { "Dienstleistungen", "Lagergebühren" })]
    public void Varianten_der_Bestellung_waehlen_ihre_Arten(string blockName, string[] titles)
    {
        var stage = OfferPrintTestData.Stage(Guid.NewGuid(), 1, "Alles", null, false,
            OfferPrintTestData.Flat(PriceLineKind.FlatInternational, 900m),
            OfferPrintTestData.WarehouseRent(1m, 100m),
            OfferPrintTestData.Flat(PriceLineKind.FlatNational, 500m),
            OfferPrintTestData.Service());
        var model = OfferPrintTestData.Model() with { Stages = [stage] };

        var tables = OfferBlocks.Build(blockName, model).OfType<PrintTable>();

        tables.Select(table => table.Rows[0].Cells[0]).Should().Equal(titles);
    }

    [Fact]
    public void Ohne_passende_Positionen_liefert_der_Block_nichts()
    {
        OfferBlocks.Build(OfferBlockNames.OrderFlatInternational, OfferPrintTestData.Model()).Should().BeEmpty();
        OfferBlocks.Build("Unbekannt", OfferPrintTestData.Model()).Should().BeEmpty();
    }

    [Fact]
    public void Fremdwaehrung_zeigt_Preise_und_Betraege_in_ihr()
    {
        var stage = OfferPrintTestData.Stage(Guid.NewGuid(), 1, "Umzug", null, false,
            OfferPrintTestData.Line(PriceLineKind.Sales, "1001", "Karton", "Stk.", 1m, 0m, 100m, 0m, rate: 0.9345m));
        var model = OfferPrintTestData.Model() with
        {
            Stages = [stage],
            Currency = new OfferPrintCurrency("EUR", "€", "CHF", true),
        };

        var table = OfferBlocks.Build(OfferBlockNames.Order, model).OfType<PrintTable>().Single();

        // Pflichtfall des Entwurfs 4.10: p = 100, Kurs 0.9345 → pf = 107.01.
        Cells(table)[1].Should().Equal("1", "Karton", "Stk.", "à", "107.01", "107.01");
        Cells(table)[2].Should().Equal("", "Total Richtpreis", "", "", "EUR", "107.01");
    }

    [Fact]
    public void Kostenzusammenstellung_je_Art_und_Total()
    {
        var blocks = OfferBlocks.Build(OfferBlockNames.CostSummary, OfferPrintTestData.Model());

        blocks[0].Should().Be(new PrintHeading("Kostenzusammenstellung", 2));
        var table = (PrintTable)blocks[1];
        Cells(table).Should().BeEquivalentTo(
            new[]
            {
                new[] { "Dienstleistungen", "", "665.00" },
                new[] { "Packmaterial (Verkauf)", "", "98.00" },
                new[] { "Lagergebühren", "", "450.00" },
                new[] { "Pauschalen (National)", "", "480.00" },
                new[] { "Total Richtpreis", "CHF", "1'693.00" },
            },
            options => options.WithStrictOrdering());
        table.Rows[^1].Style.Should().Be(PrintRowStyle.Total);
    }

    [Fact]
    public void Kostenzusammenstellung_ohne_zaehlende_Optionen()
    {
        var model = OfferPrintTestData.Model() with
        {
            OptionStagesCountInTotal = false,
            Amounts = new OfferPrintAmounts(1213m, 0m, 1213m, null, null, 1213m, 0m, 1213m),
        };

        var table = (PrintTable)OfferBlocks.Build(OfferBlockNames.CostSummary, model)[1];

        table.Rows.Select(row => row.Cells[0]).Should().NotContain("Pauschalen (National)");
        Cells(table)[^1].Should().Equal("Total Richtpreis", "CHF", "1'213.00");
    }

    [Fact]
    public void Kostenzusammenstellung_mit_Gesamtrabatt()
    {
        var stage = OfferPrintTestData.Stage(Guid.NewGuid(), 1, "Umzug", null, false,
            OfferPrintTestData.Service(discountPercent: 10m),
            OfferPrintTestData.Sale("1001", "Karton", 10m, 10m, discountPercent: 10m));
        var model = OfferPrintTestData.Model() with
        {
            Stages = [stage],
            DiscountPercent = 10m,
            Amounts = new OfferPrintAmounts(765m, 76.5m, 688.50m, null, null, 765m, 76.5m, 688.50m),
        };

        var table = (PrintTable)OfferBlocks.Build(OfferBlockNames.CostSummary, model)[1];

        Cells(table).Should().BeEquivalentTo(
            new[]
            {
                new[] { "Dienstleistungen", "", "665.00" },
                new[] { "Packmaterial (Verkauf)", "", "100.00" },
                new[] { "Zwischentotal", "", "765.00" },
                new[] { "10 % Rabatt", "", "76.50" },
                new[] { "Total Richtpreis", "CHF", "688.50" },
            },
            options => options.WithStrictOrdering());
        table.Rows[2].Style.Should().Be(PrintRowStyle.Subtotal);
    }

    [Fact]
    public void Kostenzusammenstellung_im_Modus_Pauschal_nur_mit_dem_Pauschalbetrag()
    {
        var model = OfferPrintTestData.Model() with
        {
            IsFlatRate = true,
            Amounts = new OfferPrintAmounts(0m, 0m, 1500m, 121.5m, 1621.50m, 0m, 0m, 1500m),
        };

        var table = (PrintTable)OfferBlocks.Build(OfferBlockNames.CostSummary, model)[1];

        Cells(table).Should().ContainSingle().Which.Should().Equal("Total Richtpreis", "CHF", "1'500.00");
    }

    [Fact]
    public void Kostenzusammenstellung_ohne_Positionen_entfaellt()
    {
        var model = OfferPrintTestData.Model() with { Stages = [] };

        OfferBlocks.Build(OfferBlockNames.CostSummary, model).Should().BeEmpty();
        OfferBlocks.Build(OfferBlockNames.CostSummaryComplex, model).Should().BeEmpty();
    }

    [Fact]
    public void Kostenzusammenstellung_komplex_mit_Mehrwertsteuer()
    {
        var table = (PrintTable)OfferBlocks.Build(OfferBlockNames.CostSummaryComplex, OfferPrintTestData.Model())[1];

        Cells(table).Skip(4).Should().BeEquivalentTo(
            new[]
            {
                new[] { "Total exkl. MwSt.", "", "CHF", "1'693.00" },
                new[] { "Mehrwertsteuer (N81) 8.1 %", "1'693.00", "", "137.13" },
                new[] { "Total inkl. MwSt.", "", "CHF", "1'830.15" },
            },
            options => options.WithStrictOrdering());
        table.Rows[^1].Style.Should().Be(PrintRowStyle.Total);
    }

    [Fact]
    public void Kostenzusammenstellung_komplex_ohne_MwSt_zeigt_den_Betrag_ohne_MwSt_als_Total()
    {
        var model = OfferPrintTestData.Model() with
        {
            IsFlatRate = true,
            Stages = [],
            VatLines = [],
            Amounts = new OfferPrintAmounts(0m, 0m, 2000m, null, null, 0m, 0m, 2000m),
        };

        var table = (PrintTable)OfferBlocks.Build(OfferBlockNames.CostSummaryComplex, model)[1];

        Cells(table).Should().ContainSingle().Which.Should().Equal("Total Richtpreis", "", "CHF", "2'000.00");
    }

    [Fact]
    public void Kostenzusammenstellung_komplex_in_Fremdwaehrung_steht_in_Hauswaehrung_mit_Hinweis()
    {
        var model = OfferPrintTestData.Model() with { Currency = new OfferPrintCurrency("EUR", "€", "CHF", true) };

        var composition = OfferPrintComposer.Compose(
            model,
            new OfferPrintTemplate(Guid.NewGuid(), "de", "<p>[[KostenzusammenstellungKomplex]]</p>", "", "", ""),
            null);

        OfferPrintTestData.Rows(composition.Document.Blocks).Last().Cells.Should().Equal("Total inkl. MwSt.", "", "CHF", "1'830.15");
        composition.Warnings.Should().ContainSingle().Which.Should().Contain("CHF");
    }

    [Fact]
    public void Unterschrift_nur_mit_Person()
    {
        var model = OfferPrintTestData.Model() with { Sales = null };

        OfferBlocks.Build(OfferBlockNames.ClerkSignature, model).Should().ContainSingle().Which.Should().Be(new PrintSignature(""));
        OfferBlocks.Build(OfferBlockNames.SalesSignature, model).Should().BeEmpty();
    }
}
