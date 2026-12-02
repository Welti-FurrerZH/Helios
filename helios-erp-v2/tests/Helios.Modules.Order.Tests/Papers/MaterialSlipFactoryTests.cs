using FluentAssertions;
using Helios.Modules.Order.Application.Papers;
using Helios.Modules.Order.Application.Papers.MaterialSlips;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Domain.Papers;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Tests.Papers;

/// <summary>
/// Das Formular «Materialschein» (Entwurf Materialschein 4.2; Lager-Welle W1, Paket PS) ohne Datenbank:
/// Zeilen und Zweispaltigkeit, Rücknahme, Referenz, Ausführung, Adressen, Einstellungen, Unterschriften
/// (Andockstelle X6) und der leere Schein.
/// </summary>
public sealed class MaterialSlipFactoryTests
{
    private static readonly Guid DepartmentId = Guid.Parse("7e7e0000-0000-4000-8000-0000000000d1");
    private static readonly DateOnly PrintedOn = new(2026, 11, 25);

    // ---------------------------------------------------------------------------------------
    // Zeilen (MS-01 bis MS-05)
    // ---------------------------------------------------------------------------------------

    [Fact]
    public void MS05_Fuenf_Zeilen_stehen_links_drei_und_rechts_zwei()
    {
        var lines = Enumerable.Range(1, 5).Select(index => new MaterialSlipLine(null, $"Zeile {index}", index)).ToList();

        var rows = MaterialSlipLayout.Pair(lines);

        rows.Should().HaveCount(3);
        rows.Select(row => row.Left!.ItemText).Should().Equal("Zeile 1", "Zeile 2", "Zeile 3");
        rows.Select(row => row.Right?.ItemText).Should().Equal("Zeile 4", "Zeile 5", null);
        MaterialSlipLayout.Pair([]).Should().BeEmpty();
    }

    [Fact]
    public void MS04_MS05_Zeilen_nach_Text_ohne_Gross_und_Kleinschreibung_bei_Gleichheit_nach_Erfassung()
    {
        var (order, task) = OrderWithTask();
        IReadOnlyList<OrderPosition> positions =
        [
            Position(order, task, 1, "Zange", 1m, sequence: 1),
            Position(order, task, 3, "Ärmelschoner", 2m, sequence: 2),
            Position(order, task, 1, "abdeckfolie", 3m, sequence: 3),
            Position(order, task, 1, "Bürste", 4m, sequence: 5),
            Position(order, task, 1, "Bürste", 5m, sequence: 4),
            Position(order, task, 2, "Möbelpacker", 6m, sequence: 6),
            Position(order, task, 3, "Lagerplatz", 7m, sequence: 7, warehouseRent: true),
        ];
        positions[0].MarkDeleted(new DateTimeOffset(2026, 11, 25, 8, 0, 0, TimeSpan.Zero), "test");

        var lines = MaterialSlipLayout.Lines(MaterialSlipVariant.Picking, showOrderedQuantity: false, positions);

        lines.Select(line => (line.ItemText, line.Quantity)).Should().Equal(
            ("abdeckfolie (V)", 3m),
            ("Ärmelschoner (M)", 2m),
            ("Bürste (V)", 5m),
            ("Bürste (V)", 4m));
        lines.Select(line => line.PositionId).Should().Equal(positions[2].Id.Value, positions[1].Id.Value, positions[4].Id.Value, positions[3].Id.Value);
    }

    [Fact]
    public void Nur_ein_Materialschein_druckt_Positionen_fuer_den_Vermerk()
    {
        var source = Source(OrderPaperKind.OrderSlip);

        MaterialSlipFactory.PrintedPositions(source).Should().BeEmpty();
        MaterialSlipFactory.PrintedPositions(source with { Kind = OrderPaperKind.PickingSlip }).Should().HaveCount(2);
        FluentActions.Invoking(() => MaterialSlipFactory.Build(source)).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Der_Ruestschein_ohne_Material_meldet_das_in_einer_Zeile()
    {
        var source = Source(OrderPaperKind.PickingSlip, withPositions: false);

        var document = MaterialSlipFactory.Build(source).Document;

        Material(document).Rows.Should().BeEmpty();
        KeyValues(document).Should().Contain(new PrintInfoLine("", "Keine Positionen der Arten Verkauf und Miete."));
    }

    // ---------------------------------------------------------------------------------------
    // Kopf und Titel (MS-06, MS-07, MS-12)
    // ---------------------------------------------------------------------------------------

    [Fact]
    public void MS06_Eine_Etappe_Ruecknahme_heisst_immer_Ruecknahme()
    {
        foreach (var kind in new[] { OrderPaperKind.PickingSlip, OrderPaperKind.DeliveryNote })
        {
            var source = Source(kind, isReturn: true);

            var paper = MaterialSlipFactory.Build(source);

            paper.Document.Title.Should().Be("Rücknahme 300-00017-M1");
            paper.Document.Blocks.OfType<PrintHeading>().First().Text.Should().Be("Rücknahme");
            paper.FileName.Should().Be($"{OrderPaperKinds.Title(kind)}-300-00017-M1.pdf");
        }
    }

    [Fact]
    public void MS07_Die_Referenz_steht_vor_Dossier_und_Nummer()
    {
        var source = Source(OrderPaperKind.PickingSlip) with
        {
            SourceOrderNumber = OrderNumbering.Compose(300, 12),
            SourceDossierNumber = "300.20.26.1000",
        };

        var withReference = MaterialSlipFactory.Build(source).Document.Info.Take(2);
        var withoutReference = MaterialSlipFactory.Build(source with { SourceDossierNumber = null }).Document.Info.Take(2);

        withReference.Should().Equal(new PrintInfoLine("", "300.20.26.1000 / 300.20.26.1878"), new PrintInfoLine("", "300-00012-M1 / 300-00017-M1"));
        withoutReference.Should().Equal(new PrintInfoLine("", "300.20.26.1878"), new PrintInfoLine("", "300-00017-M1"));
    }

    [Fact]
    public void MS12_Formular_und_Firmenname_kommen_aus_der_Einstellung()
    {
        var source = Source(OrderPaperKind.DeliveryNote) with
        {
            MaterialSlipSettings = new MaterialSlipSettings([305], "FM-099", "", "Welti-Furrer"),
        };

        var document = MaterialSlipFactory.Build(source).Document;

        document.Info.Should().Contain(new PrintInfoLine("", "FM-099"));
        document.Info.Should().NotContain(line => line.Value == "00/17.01.2012" || line.Value == "FM-062");
        Closing(document).Columns.Select(column => column.Header).Should().Equal("Absender", "Welti-Furrer", "Empfänger");
        Closing(document).Rows.Should().ContainSingle().Which.Cells.Should().Equal("\n", "\n", "\n");
        Closing(document).RepeatHeaderOnEachPage.Should().BeFalse();
    }

    [Fact]
    public void Das_Formular_hat_kein_Adressfenster_und_Auftraggeber_ist_Name_Vorname()
    {
        var document = MaterialSlipFactory.Build(Source(OrderPaperKind.PickingSlip)).Document;

        document.Address.Should().BeNull();
        document.Info.Should().Contain(new PrintInfoLine("Auftraggeber", "Muster, Erika"))
            .And.Contain(new PrintInfoLine("Sachbearbeiter/Tel.", "Anna Beispiel, 044 555 66 77"))
            .And.Contain(new PrintInfoLine("Ausstelldatum", "25.11.2026"))
            .And.Contain(new PrintInfoLine("Kontakt", "Erika Muster"))
            .And.Contain(new PrintInfoLine("Telefon", "044 111 22 33"));
    }

    // ---------------------------------------------------------------------------------------
    // Inhalt (Transportgut, Adressen, Ausführung)
    // ---------------------------------------------------------------------------------------

    [Fact]
    public void Transportgut_Adressen_und_Ausfuehrung_stehen_in_der_Ordnung_des_Originals()
    {
        var document = MaterialSlipFactory.Build(Source(OrderPaperKind.PickingSlip)).Document;

        document.Blocks.OfType<PrintHeading>().Select(heading => heading.Text).Should().Equal("Rüstschein", "Transportgut");
        document.Blocks.OfType<PrintRichText>().Should().ContainSingle().Which.RichText.Should().Be("<p>Hausrat</p>");
        KeyValues(document).Should().ContainInOrder(
            new PrintInfoLine("Volumen", "45 m3"),
            new PrintInfoLine("Ladeadresse", "8001 Zürich, Seestrasse 5, Hinterhaus, Muster Erika, 3. OG, 20 m, ja\nSchlüssel beim Hauswart, 079 000 00 00"),
            new PrintInfoLine("Abladeadresse", "4058 Basel, Rheinweg 10, EG"),
            new PrintInfoLine("Abladeadresse", "4058 Basel, Lagerstrasse 1"),
            new PrintInfoLine("Ausführungsdatum", "Dienstag, 1. Dezember 2026"),
            new PrintInfoLine("Zeitrahmen", "06:30 h ab Dispo, 08:00 h vor Ort"),
            new PrintInfoLine("Dauer", "ca. 11.00 Std."),
            new PrintInfoLine("Bemerkung", new string('.', 110)));
    }

    [Fact]
    public void F_Ms_08_Ohne_Depot_Zeiten_entfaellt_die_Dauer_und_der_Zeitrahmen_ist_der_Text()
    {
        var source = Source(OrderPaperKind.PickingSlip, depotTimes: false);

        var lines = KeyValues(MaterialSlipFactory.Build(source).Document).ToList();

        lines.Should().Contain(new PrintInfoLine("Zeitrahmen", "nach Absprache"));
        lines.Should().NotContain(line => line.Label == "Dauer");
    }

    // ---------------------------------------------------------------------------------------
    // Unterschriften (X6) und leerer Schein (MS-11)
    // ---------------------------------------------------------------------------------------

    [Fact]
    public void X6_Mit_Unterschriften_stehen_Bild_und_Name_statt_der_leeren_Felder()
    {
        var image = new PrintImage([1, 2, 3], "image/png");
        var source = Source(OrderPaperKind.DeliveryNote);

        var withCompany = MaterialSlipFactory.Build(
            source with { MaterialSlipSettings = MaterialSlipSettings.Original with { CompanyName = "Welti-Furrer" } },
            new MaterialSlipSignatures(image, "Hans Fahrer", null, "Erika Muster")).Document;
        var withoutCompany = MaterialSlipFactory.Build(source, new MaterialSlipSignatures(null, "", image, "Erika Muster")).Document;

        withCompany.Blocks.OfType<PrintSignature>().Should().Equal(
            new PrintSignature("Absender\nHans Fahrer", image),
            new PrintSignature("Welti-Furrer"),
            new PrintSignature("Empfänger\nErika Muster"));
        withoutCompany.Blocks.OfType<PrintSignature>().Should().Equal(
            new PrintSignature("Absender"),
            new PrintSignature("Empfänger\nErika Muster", image));
        withCompany.Blocks.OfType<PrintTable>().Should().ContainSingle("nur die Materialtabelle, keine leeren Felder");
    }

    [Fact]
    public void MS11_Der_leere_Schein_zeigt_den_Katalog_ohne_Mengen_unter_dem_Titel_Material()
    {
        var items = Enumerable.Range(1, 29)
            .Select(index => new MaterialSlipCatalogItem(Guid.NewGuid(), $"A-{index:00}", $"Artikel {index:00}", index % 3 == 0 ? PriceLineKind.Rent : PriceLineKind.Sales))
            .Append(new MaterialSlipCatalogItem(Guid.NewGuid(), "D-1", "Möbelpacker", PriceLineKind.Service))
            .Append(new MaterialSlipCatalogItem(Guid.NewGuid(), "L-1", "Lagerplatz", PriceLineKind.WarehouseRent))
            .Reverse()
            .ToList();

        var paper = MaterialSlipFactory.BuildBlank(items, MaterialSlipSettings.Original, PrintedOn);

        paper.FileName.Should().Be("Materialschein-leer.pdf");
        paper.Document.Title.Should().Be("Material");
        paper.Document.Language.Should().Be("de");
        paper.Document.Address.Should().BeNull();
        paper.Document.Info.Should().Equal(
            new PrintInfoLine("Sachbearbeiter/Tel.", ""),
            new PrintInfoLine("Auftraggeber", ""),
            new PrintInfoLine("Referenz", ""),
            new PrintInfoLine("Ausstelldatum", "25.11.2026"),
            new PrintInfoLine("Kontakt", ""),
            new PrintInfoLine("Telefon", ""),
            new PrintInfoLine("", "FM-062"),
            new PrintInfoLine("", "00/17.01.2012"));
        var rows = Material(paper.Document).Rows;
        rows.Should().HaveCount(15);
        rows[0].Cells.Should().Equal("", "", "Artikel 01", "", "", "Artikel 16");
        rows[14].Cells.Should().Equal("", "", "Artikel 15", "", "", "");
        rows.SelectMany(row => row.Cells).Should().NotContain(cell => cell.Contains("Möbelpacker") || cell.Contains("Lagerplatz") || cell.Contains("(V)"));
        KeyValues(paper.Document).Should().Contain(new PrintInfoLine("Ladeadresse", "\n")).And.Contain(new PrintInfoLine("Abladeadresse", "\n"));
    }

    [Fact]
    public void MS11_Der_leere_Schein_ohne_Katalog_meldet_das()
    {
        var document = MaterialSlipFactory.BuildBlank([], MaterialSlipSettings.Original, PrintedOn).Document;

        Material(document).Rows.Should().BeEmpty();
        KeyValues(document).Should().Contain(new PrintInfoLine("", "Keine Artikel mit «drucken auf Materialschein (leer)»."));
    }

    // ---------------------------------------------------------------------------------------

    private static PrintTable Material(PrintDocument document) =>
        document.Blocks.OfType<PrintTable>().Single(table => table.Columns[0].Header == "Liefern");

    private static PrintTable Closing(PrintDocument document) =>
        document.Blocks.OfType<PrintTable>().Single(table => table.Columns[0].Header == "Absender");

    private static IEnumerable<PrintInfoLine> KeyValues(PrintDocument document) =>
        document.Blocks.OfType<PrintKeyValues>().SelectMany(block => block.Lines);

    private static (OrderEntry Order, OrderTask Task) OrderWithTask(bool isReturn = false, bool depotTimes = true)
    {
        var order = OrderEntry.Create(
            OrderEntryId.New(),
            OrderNumbering.Compose(300, 17),
            new OrderOrigin { DepartmentId = DepartmentId },
            new OrderHeaderData
            {
                OrderDate = PrintedOn,
                Title = "Umzug Familie Muster",
                CustomerAddressId = Ids.Address,
                ResponsibleUserId = Ids.Clerk,
                CustomerReference = "PO-77",
                Contact1 = "Erika Muster",
                Phone1 = "044 111 22 33",
            });
        var task = OrderTask.Create(
            OrderTaskId.New(),
            order.Id,
            1,
            new OrderTaskData
            {
                Name = "Umzug",
                DateFrom = new DateOnly(2026, 12, 1),
                DateTimeText = "nach Absprache",
                DepotTimeFrom = depotTimes ? new TimeOnly(6, 30) : null,
                DepotTimeTo = depotTimes ? new TimeOnly(18, 0) : null,
                CustomerTimeFrom = new TimeOnly(8, 0),
                BreakHours = 0.5m,
                IsReturn = isReturn,
                Freight = "<p>Hausrat</p>",
                Volume = "45 m3",
            },
            new OrderTaskState(OrderStatusRules.Dispatched));
        return (order, task);
    }

    private static OrderPaperSource Source(OrderPaperKind kind, bool isReturn = false, bool depotTimes = true, bool withPositions = true)
    {
        var (order, task) = OrderWithTask(isReturn, depotTimes);
        List<OrderPosition> positions = withPositions
            ?
            [
                Position(order, task, 2, "Möbelpacker", 3m, sequence: 1),
                Position(order, task, 1, "Umzugskarton", 40m, sequence: 2),
                Position(order, task, 3, "Kleiderbox", 6m, sequence: 3),
            ]
            : [];
        List<OrderTaskAddress> addresses =
        [
            Address(task, 1, OrderTaskAddressKinds.Loading, new OrderTaskAddressData
            {
                Kind = OrderTaskAddressKinds.Loading, Name = "Muster", FirstName = "Erika", Street = "Seestrasse 5", AddressLine2 = "Hinterhaus", Zip = "8001", City = "Zürich",
                Floor = "3. OG", Distance = "20 m", Elevator = "ja", Mobile = "079 000 00 00", Remarks = "Schlüssel beim Hauswart", PrintOnMaterialSlip = false,
            }),
            Address(task, 2, OrderTaskAddressKinds.Unloading, new OrderTaskAddressData
            {
                Kind = OrderTaskAddressKinds.Unloading, Street = "Rheinweg 10", Zip = "4058", City = "Basel", Floor = "EG", PrintOnMaterialSlip = true,
            }),
            Address(task, 3, OrderTaskAddressKinds.Open, new OrderTaskAddressData
            {
                Kind = OrderTaskAddressKinds.Open, Street = "Lagerstrasse 1", Zip = "4058", City = "Basel",
            }),
        ];

        return new OrderPaperSource
        {
            Kind = kind,
            Order = order,
            Tasks = [new OrderPaperTaskSource(task, positions, addresses, [])],
            Names = new OrderPaperNames
            {
                Addresses = new Dictionary<Guid, OrderPaperAddress>
                {
                    [Ids.Address] = new(Ids.Address, "", "Muster", "Erika", "", "", "Seestrasse 5", "", "8001", "Zürich", null, "", "", "", []),
                },
                Users = new Dictionary<Guid, OrderPaperPerson> { [Ids.Clerk] = new(Ids.Clerk, "Anna Beispiel", "044 555 66 77", "anna@example.ch") },
            },
            RecipientAddressId = Ids.Address,
            DossierNumber = "300.20.26.1878",
            PrintedOn = PrintedOn,
        };
    }

    private static OrderTaskAddress Address(OrderTask task, int sortOrder, int kind, OrderTaskAddressData data) =>
        OrderTaskAddress.Create(OrderTaskAddressId.New(), task.Id, sortOrder, data with { Kind = kind });

    private static OrderPosition Position(OrderEntry order, OrderTask task, int groupType, string name, decimal quantity, int sequence, bool warehouseRent = false) =>
        OrderPosition.Create(
            OrderPositionId.New(),
            order.Id,
            task.Id,
            sequence,
            new OrderPositionItem(Guid.NewGuid(), "A-" + sequence, name, 1, groupType, warehouseRent, true, false, null),
            new OrderPositionData { Quantity = quantity, Factor = groupType is 2 or 3 ? 1m : 0m, UnitPrice = 1m, UnitPriceForeign = 1m });

    private static class Ids
    {
        public static readonly Guid Address = Guid.Parse("7e7e0000-0000-4000-8000-0000000000a1");
        public static readonly Guid Clerk = Guid.Parse("7e7e0000-0000-4000-8000-0000000000b1");
    }
}
