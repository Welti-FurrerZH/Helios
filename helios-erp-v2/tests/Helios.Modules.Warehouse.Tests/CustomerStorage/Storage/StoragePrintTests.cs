using FluentAssertions;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Application.CustomerStorage.Storage;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Tests.CustomerStorage.Domain;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Warehouse.Tests.CustomerStorage.Storage;

/// <summary>Listen 1 bis 3 und Liste 12 des Kundenlagers (Paket KS, 5.7).</summary>
public sealed class StoragePrintTests
{
    private static readonly StorageOrderHeaderDto Header = new(
        StorageSamples.OrderId, 30000001, StorageTestKit.DossierId, 4711, StorageSamples.CustomerId, "Muster AG", "Bahnhofstrasse 1",
        StorageTestKit.DepartmentId, "anlage", StorageSamples.Now, null, null);

    private static IReadOnlyDictionary<Guid, WarehouseItem> Items(StorageTestKit kit) => kit.ItemList.ToDictionary(item => item.Id);

    [Fact]
    public void Compose_list_titles_info_and_blocks_depend_on_the_kind()
    {
        var input = new StorageListInput(
            CustomerStorageListKind.InventoryWithoutLocation, Header, null, StorageSamples.Day,
            [new StorageListLine("LM-01", "Lagermiete m3", 3m, 1m, 2m, false)],
            [new StorageListGood(3001, 7, "Sofa", "Herr Muster", "Zürich/EG/F01", 2m)],
            [],
            []);

        var first = StoragePrintComposer.ComposeList(input);
        first.Title.Should().Be("Inventarliste ohne Lagerort");
        first.Info.Should().Contain(new PrintInfoLine("Auftrag", "300-00001"));
        first.Info.Should().Contain(new PrintInfoLine("Stichtag", "30.11.2026"));
        first.Blocks.OfType<PrintTable>().Should().HaveCount(2);
        first.Blocks.OfType<PrintTable>().ElementAt(1).Columns.Select(column => column.Header).Should().NotContain("Lagerort");

        var second = StoragePrintComposer.ComposeList(input with { Kind = CustomerStorageListKind.InventoryWithLocation, CutoffDate = new DateOnly(2026, 10, 31) });
        second.Info.Should().Contain(new PrintInfoLine("Stichtag", "31.10.2026"));
        second.Blocks.OfType<PrintTable>().ElementAt(1).Columns.Select(column => column.Header).Should().Contain("Lagerort");

        var third = StoragePrintComposer.ComposeList(input with { Kind = CustomerStorageListKind.JournalAndInventory });
        third.Title.Should().Be("Kundenlager Lagerjournal und Inventar");
        third.Info.Select(line => line.Label).Should().NotContain("Stichtag");
        third.Blocks.OfType<PrintTable>().Should().HaveCount(4);
        StoragePrintComposer.FileName(CustomerStorageListKind.JournalAndInventory, 30000001).Should().Be("Kundenlager-300-00001-3.pdf");
    }

    [Fact]
    public void Line_at_cutoff_counts_only_bookings_with_value_date_up_to_the_cutoff()
    {
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        var journal = new[]
        {
            StorageTestKit.Deliver(line, 5m, new DateOnly(2026, 11, 1)),
            StorageTestKit.Deliver(line, 3m, new DateOnly(2026, 11, 3)),
            StorageTestKit.Return(line, 2m, new DateOnly(2026, 11, 4)),
        };

        StorageListBuilder.LineAt(line, journal, new DateOnly(2026, 11, 3)).Should().Be((8m, 0m));
        StorageListBuilder.LineAt(line, journal, new DateOnly(2026, 11, 4)).Should().Be((8m, 2m));
    }

    [Fact]
    public void Goods_at_cutoff_do_not_count_a_relocation_as_addition()
    {
        // F-KL-13: Umlagerung (Typ 3) zählt am Stichtag 0.
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        var good = kit.NewGood(3001, 7, 3m);
        var storedIn = good.Place(StorageSamples.LocationA, line.Id, new DateOnly(2026, 11, 1));
        var relocated = good.Place(StorageSamples.LocationB, line.Id, new DateOnly(2026, 11, 2));
        var journal = new[]
        {
            GoodsJournalEntry.Record(good, kit.Order.Id, storedIn, "Einlagerung: Sofa", new DateOnly(2026, 11, 1), StorageSamples.Now, null),
            GoodsJournalEntry.Record(good, kit.Order.Id, relocated, "Umlagerung: Sofa", new DateOnly(2026, 11, 2), StorageSamples.Now.AddMinutes(1), null),
        };
        var view = new StorageLocationView(StorageTestKit.Tree());

        var input = StorageListBuilder.Build(
            CustomerStorageListKind.InventoryWithLocation, Header, new DateOnly(2026, 11, 2), StorageSamples.Day,
            [line], [good], [], journal, Items(kit), view);

        var row = input.Goods.Should().ContainSingle().Subject;
        row.Quantity.Should().Be(3m);
        row.LocationPath.Should().Be("Zürich/EG/F02");

        var before = StorageListBuilder.Build(
            CustomerStorageListKind.InventoryWithLocation, Header, new DateOnly(2026, 10, 31), StorageSamples.Day,
            [line], [good], [], journal, Items(kit), view);
        before.Goods.Should().BeEmpty();
    }

    [Fact]
    public async Task List_handler_renders_the_current_state_without_cutoff_and_names_the_file()
    {
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        StorageTestKit.Deliver(line, 2m, new DateOnly(2026, 11, 1));
        kit.StoredGood(line, 3001, 7, 2m);
        kit.NewGood(3002, 8);

        var result = await kit.ListHandler().Handle(new BuildCustomerStorageList(kit.Order.Id, CustomerStorageListKind.InventoryWithLocation, null), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.FileName.Should().Be("Kundenlager-300-00001-2.pdf");
        result.Value.PageCount.Should().Be(2);
        var document = kit.Rendered.Should().ContainSingle().Subject;
        var goods = document.Blocks.OfType<PrintTable>().ElementAt(1).Rows;
        goods.Where(row => row.Style == PrintRowStyle.Normal).Should().ContainSingle();
    }

    [Fact]
    public async Task List_handler_with_cutoff_prints_lines_and_goods_as_of_the_cutoff()
    {
        // Nachprüfung KS Punkte 1 und 8: Listen 1 und 2 mit Stichtag von der Anfrage bis zum Druck. Menge und Rücknahme
        // der Zeile am Stichtag (Original: aktuelle Werte); Güter, die am Stichtag an Lager waren, auch wenn sie seither
        // ausgelagert sind (Original: nur Güter mit aktuellem Saldo); später eingelagerte nicht.
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        kit.Store.RentEntries.Add(StorageTestKit.Deliver(line, 5m, new DateOnly(2026, 11, 1)));
        kit.Store.RentEntries.Add(StorageTestKit.Return(line, 2m, new DateOnly(2026, 11, 10)));
        kit.Store.RentEntries.Add(StorageTestKit.Deliver(line, 3m, new DateOnly(2026, 11, 20)));
        var cutoff = new DateOnly(2026, 11, 12);

        var left = kit.NewGood(3001, 4, 2m, description: "Kommode");
        Record(kit, left, left.Place(StorageSamples.LocationA, line.Id, new DateOnly(2026, 11, 2)), "Einlagerung: Kommode", new DateOnly(2026, 11, 2), 1);
        Record(kit, left, left.RemoveAll(), "Auslagerung: Kommode", new DateOnly(2026, 11, 15), 2);
        var stayed = kit.NewGood(3002, 5, 1m);
        Record(kit, stayed, stayed.Place(StorageSamples.LocationB, line.Id, new DateOnly(2026, 11, 3)), "Einlagerung: Sofa", new DateOnly(2026, 11, 3), 3);
        var later = kit.NewGood(3003, 6, 1m, description: "Truhe");
        Record(kit, later, later.Place(StorageSamples.LocationA, line.Id, new DateOnly(2026, 11, 25)), "Einlagerung: Truhe", new DateOnly(2026, 11, 25), 4);

        var withLocation = await kit.ListHandler().Handle(
            new BuildCustomerStorageList(kit.Order.Id, CustomerStorageListKind.InventoryWithLocation, cutoff), CancellationToken.None);
        var withoutLocation = await kit.ListHandler().Handle(
            new BuildCustomerStorageList(kit.Order.Id, CustomerStorageListKind.InventoryWithoutLocation, cutoff), CancellationToken.None);

        withLocation.IsSuccess.Should().BeTrue();
        withoutLocation.IsSuccess.Should().BeTrue();
        kit.Rendered.Should().HaveCount(2);
        var document = kit.Rendered[0];
        document.Info.Should().Contain(new PrintInfoLine("Stichtag", "12.11.2026"));
        var lineRow = document.Blocks.OfType<PrintTable>().First().Rows.First(row => row.Style == PrintRowStyle.Normal);
        lineRow.Cells.Skip(2).Should().Equal("5", "2", "3");
        var goods = document.Blocks.OfType<PrintTable>().ElementAt(1).Rows.Where(row => row.Style == PrintRowStyle.Normal).ToList();
        goods.Select(row => row.Cells[2]).Should().Equal("Kommode", "Sofa");
        goods[0].Cells[4].Should().Be("Zürich/EG/F01");
        goods[0].Cells[5].Should().Be("2");
        goods[1].Cells[4].Should().Be("Zürich/EG/F02");
        var withoutGoods = kit.Rendered[1].Blocks.OfType<PrintTable>().ElementAt(1).Rows.Where(row => row.Style == PrintRowStyle.Normal).ToList();
        withoutGoods.Select(row => row.Cells[2]).Should().Equal("Kommode", "Sofa");
        withoutGoods[0].Cells.Should().HaveCount(5);
        withLocation.Value.FileName.Should().Be("Kundenlager-300-00001-2.pdf");
    }

    [Fact]
    public async Task List_handler_rejects_too_many_goods_and_unknown_kinds()
    {
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        for (var number = 0; number <= StorageLimits.MaxPrintRows; number++)
        {
            var good = CustomerGood.Create(StorageSamples.CustomerId, 100_000 + number, number + 1, false);
            good.Update(new CustomerGoodData("Kiste", string.Empty, string.Empty, number + 1, 1m, 0m, null));
            good.Place(StorageSamples.LocationA, line.Id, StorageSamples.Day);
            kit.Store.Goods.Add(good);
        }

        var tooMany = await kit.ListHandler().Handle(new BuildCustomerStorageList(kit.Order.Id, CustomerStorageListKind.InventoryWithoutLocation, null), CancellationToken.None);
        StorageTestKit.RuleOf(tooMany).Should().Be(StorageRuleNames.TooManyRows);

        var unknown = await kit.ListHandler().Handle(new BuildCustomerStorageList(kit.Order.Id, (CustomerStorageListKind)7, null), CancellationToken.None);
        unknown.IsFailed.Should().BeTrue();
        kit.Rendered.Should().BeEmpty();
    }

    [Fact]
    public async Task Occupancy_list_filters_the_chosen_department_and_forces_the_own_one_for_non_administrators()
    {
        // F-KL-23: der gewählte Bereich filtert; «alle» ohne Filter (A-KL-24).
        var kit = new StorageTestKit();
        var own = kit.AddLine();
        StorageTestKit.Deliver(own, 2m, new DateOnly(2026, 11, 1));
        var foreign = kit.AddLine(positionId: Guid.NewGuid(), departmentId: StorageTestKit.OtherDepartmentId);
        StorageTestKit.Deliver(foreign, 1m, new DateOnly(2026, 11, 1));

        var user = await kit.OccupancyHandler().Handle(new BuildStorageOccupancyList(StorageTestKit.OtherDepartmentId, null), CancellationToken.None);
        user.IsSuccess.Should().BeTrue();
        kit.Store.LastBalanceDepartment.Should().Be(StorageTestKit.DepartmentId);

        var all = await kit.OccupancyHandler(StorageTestKit.Administrator()).Handle(new BuildStorageOccupancyList(null, null), CancellationToken.None);
        all.IsSuccess.Should().BeTrue();
        kit.Store.LastBalanceDepartment.Should().BeNull();
        var document = kit.Rendered.Last();
        document.Info.Should().Contain(new PrintInfoLine("Bereich", StoragePrintComposer.All));
        document.Blocks.OfType<PrintHeading>().Select(heading => heading.Text).Should().Equal("Basel", "Zürich");

        await kit.OccupancyHandler(StorageTestKit.Administrator()).Handle(new BuildStorageOccupancyList(StorageTestKit.OtherDepartmentId, null), CancellationToken.None);
        kit.Store.LastBalanceDepartment.Should().Be(StorageTestKit.OtherDepartmentId);
        kit.Rendered.Last().Info.Should().Contain(new PrintInfoLine("Bereich", "Basel"));
    }

    [Fact]
    public async Task Occupancy_list_skips_warehouse_boxes_and_shows_the_first_location_in_the_chosen_warehouse()
    {
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        StorageTestKit.Deliver(line, 2m, new DateOnly(2026, 11, 1));
        kit.StoredGood(line, 3002, 9, 1m, StorageSamples.LocationB);
        kit.StoredGood(line, 3001, 4, 1m, StorageSamples.LocationA);
        var box = kit.AddLine(positionId: Guid.NewGuid(), itemId: StorageTestKit.BoxItemId);
        StorageTestKit.Deliver(box, 1m, new DateOnly(2026, 11, 1));

        var result = await kit.OccupancyHandler().Handle(new BuildStorageOccupancyList(null, StorageTestKit.House.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var table = kit.Rendered.Last().Blocks.OfType<PrintTable>().Should().ContainSingle().Subject;
        var rows = table.Rows.Where(row => row.Style == PrintRowStyle.Normal).ToList();
        rows.Should().ContainSingle();
        rows[0].Cells[3].Should().Be("Lagermiete m3");
        rows[0].Cells[4].Should().Be("Zürich/EG/F01");
        kit.Rendered.Last().Info.Should().Contain(new PrintInfoLine("Lager", "Zürich"));
    }

    [Fact]
    public async Task Occupancy_list_reads_beyond_the_print_limit_so_that_the_warehouse_filter_works()
    {
        // Nachprüfung KS Punkt 3: Mehr Zeilen mit Saldo als ein Druck fasst; mit Lager bleibt eine Zeile übrig.
        var kit = new StorageTestKit();
        var inWarehouse = AddBalanceLines(kit, StorageLimits.MaxPrintRows + 1)[0];
        kit.StoredGood(inWarehouse, 3001, 4, 1m, StorageSamples.LocationA);

        var result = await kit.OccupancyHandler().Handle(new BuildStorageOccupancyList(null, StorageTestKit.House.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        kit.Store.LastBalanceLimit.Should().Be(StorageLimits.MaxOccupancyLines + 1);
        var rows = kit.Rendered.Should().ContainSingle().Subject.Blocks.OfType<PrintTable>().Should().ContainSingle().Subject.Rows;
        rows.Where(row => row.Style == PrintRowStyle.Normal).Should().ContainSingle().Which.Cells[4].Should().Be("Zürich/EG/F01");
    }

    [Fact]
    public async Task Occupancy_list_without_filter_rejects_more_rows_than_a_print_holds()
    {
        // Die Druckgrundlage fasst höchstens 5000 Tabellenzeilen je PDF, samt der Zeile «Anzahl» je Bereich.
        var kit = new StorageTestKit();
        AddBalanceLines(kit, StorageLimits.MaxPrintRows);

        var result = await kit.OccupancyHandler().Handle(new BuildStorageOccupancyList(null, null), CancellationToken.None);

        StorageTestKit.RuleOf(result).Should().Be(StorageRuleNames.TooManyRows);
        result.Errors[0].Message.Should().Contain(StorageLimits.MaxPrintRows.ToString(System.Globalization.CultureInfo.InvariantCulture));
        kit.Rendered.Should().BeEmpty();
        BuildStorageOccupancyListHandler.TableRows(StorageLimits.MaxPrintRows - 1, 1).Should().Be(StorageLimits.MaxPrintRows);
    }

    [Fact]
    public async Task Occupancy_list_rejects_a_warehouse_of_another_department_or_a_non_warehouse()
    {
        var kit = new StorageTestKit();

        var foreign = await kit.OccupancyHandler().Handle(new BuildStorageOccupancyList(null, StorageTestKit.ForeignHouse.Value), CancellationToken.None);
        StorageTestKit.RuleOf(foreign).Should().Be(StorageRuleNames.WarehouseNotSelectable);

        var floor = await kit.OccupancyHandler(StorageTestKit.Administrator()).Handle(new BuildStorageOccupancyList(null, StorageTestKit.Floor.Value), CancellationToken.None);
        StorageTestKit.RuleOf(floor).Should().Be(StorageRuleNames.WarehouseNotSelectable);
        kit.Rendered.Should().BeEmpty();
    }

    /// <summary>Lagermiete-Zeilen mit Saldo 1 im eigenen Bereich (Liste 12).</summary>
    private static List<RentAccountLine> AddBalanceLines(StorageTestKit kit, int count)
    {
        var lines = new List<RentAccountLine>(count);
        for (var index = 0; index < count; index++)
        {
            var line = kit.AddLine(positionId: Guid.NewGuid());
            StorageTestKit.Deliver(line, 1m, new DateOnly(2026, 11, 1));
            lines.Add(line);
        }

        return lines;
    }

    /// <summary>Journalzeile des Guts in der Lesesicht.</summary>
    private static void Record(StorageTestKit kit, CustomerGood good, GoodsMovementResult movement, string text, DateOnly valueDate, int minute) =>
        kit.Store.GoodsEntries.Add(GoodsJournalEntry.Record(good, kit.Order.Id, movement, text, valueDate, StorageSamples.Now.AddMinutes(minute), null));

    [Fact]
    public void Quantity_and_order_number_formats()
    {
        StoragePrintComposer.Quantity(1234.5m).Should().StartWith("1").And.EndWith("234.5");
        StoragePrintComposer.Quantity(2m).Should().Be("2");
        StoragePrintComposer.OrderNumber(30000001).Should().Be("300-00001");
        StoragePrintComposer.RentMoveName(RentMoveType.Return).Should().Be("Auslagerung");
        StoragePrintComposer.OccupancyFileName(StorageSamples.Day).Should().Be("Kundenlager-Lagerliste-2026-11-30.pdf");
    }
}
