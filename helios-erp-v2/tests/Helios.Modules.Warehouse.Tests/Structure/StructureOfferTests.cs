using FluentAssertions;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Structure;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Errors;
using static Helios.Modules.Warehouse.Tests.Structure.StructureFixture;

namespace Helios.Modules.Warehouse.Tests.Structure;

/// <summary>Angebote des Lagers (Entwurf «Lager» 6.5): Ortsauswahl, Bestand je Artikel, Fähigkeiten.</summary>
public sealed class StructureOfferTests
{
    // ---- Ortsauswahl ----------------------------------------------------------------------------

    [Fact]
    public async Task Options_show_the_path_after_R_L10_and_name_liftvans_by_their_number_F_L25()
    {
        var fixture = new StructureFixture();
        var chain = fixture.Chain("Lager Nord", DepartmentA);
        var container = fixture.Child(chain.Bin, StorageLocationKind.Container, "Kiste", number: "C-1");

        // Im Original hiessen Liftvans in den Quell- und Zähllisten leer (intType = 0 statt 2).
        fixture.Child(container, StorageLocationKind.Liftvan, string.Empty, number: "L-1");

        var page = (await fixture.Options(fixture.Editor(DepartmentA))).Value;

        page.Items.Select(option => option.Path).Should().Equal(
            "Lager Nord/EG/R1/F1",
            "Lager Nord/EG/R1/F1/C-1",
            "Lager Nord/EG/R1/F1/C-1/L-1");
        page.Items.Select(option => option.Kind).Should().Equal(StorageLocationKind.Bin, StorageLocationKind.Container, StorageLocationKind.Liftvan);
        page.Items.Should().OnlyContain(option => option.Quantity == null);
    }

    [Fact]
    public async Task Options_of_a_source_carry_the_quantity_and_the_bonded_suffix()
    {
        var fixture = new StructureFixture();
        var chain = fixture.Chain("Lager Nord", DepartmentA, isBonded: true);
        var bin2 = fixture.Child(chain.Rack, StorageLocationKind.Bin, "F2", isFreeZone: true);
        fixture.Child(chain.Rack, StorageLocationKind.Bin, "F3");
        var item = Guid.NewGuid();
        fixture.Stock.Put(chain.Bin, item, 3m);
        fixture.Stock.Put(bin2, item, 12.5m);
        fixture.Stock.Put(bin2, Guid.NewGuid(), 99m);

        var sources = (await fixture.Options(fixture.Editor(DepartmentA), stockOnly: true, itemId: item)).Value;

        sources.Items.Select(option => (option.Path, option.Quantity, option.IsBonded, option.IsFreeZone)).Should().Equal(
            ("Lager Nord/EG/R1/F1; (OZL) (3)", 3m, true, false),
            ("Lager Nord/EG/R1/F2; (ZFL) (12.5)", 12.5m, false, true));

        var anyStock = (await fixture.Options(fixture.Editor(DepartmentA), stockOnly: true)).Value;
        anyStock.Items.Select(option => option.Path).Should().Equal("Lager Nord/EG/R1/F1; (OZL)", "Lager Nord/EG/R1/F2; (ZFL)");
    }

    [Fact]
    public async Task Options_leave_out_other_departments_and_checked_out_containers_R_L05_R_L07()
    {
        var fixture = new StructureFixture();
        fixture.Chain("Lager Nord", DepartmentA);
        fixture.Chain("Lager Süd", DepartmentB);
        var unplaced = fixture.Child(null, StorageLocationKind.Container, "frei", number: "C-9");
        fixture.Child(unplaced, StorageLocationKind.Liftvan, "LV", number: "L-9");

        var own = (await fixture.Options(fixture.Editor(DepartmentA))).Value;
        own.Items.Select(option => option.Path).Should().Equal("Lager Nord/EG/R1/F1");

        var all = (await fixture.Options(fixture.Administrator())).Value;
        all.Items.Select(option => option.Path).Should().Equal("Lager Nord/EG/R1/F1", "Lager Süd/EG/R1/F1");
    }

    [Fact]
    public async Task Options_filter_by_kind_and_text_and_page()
    {
        var fixture = new StructureFixture();
        var chain = fixture.Chain("Lager Nord", DepartmentA);
        for (var index = 2; index <= 6; index++)
        {
            fixture.Child(chain.Rack, StorageLocationKind.Bin, $"F{index}");
        }

        var floors = (await fixture.Options(fixture.Administrator(), kinds: [StorageLocationKind.Warehouse, StorageLocationKind.Floor])).Value;
        floors.Items.Select(option => option.Path).Should().Equal("Lager Nord", "Lager Nord/EG");

        var second = (await fixture.Options(fixture.Administrator(), search: "r1/f", page: 2, pageSize: 4)).Value;
        second.TotalCount.Should().Be(6);
        second.Items.Select(option => option.Path).Should().Equal("Lager Nord/EG/R1/F5", "Lager Nord/EG/R1/F6");

        (await fixture.Options(StructureUsers.Anonymous())).ShouldFailWith<UnauthorizedError>();
    }

    [Fact]
    public void Options_validator_bounds_the_request()
    {
        var validator = new SearchLocationOptionsValidator();

        validator.Validate(new SearchLocationOptions([], null, false, null, 1, 50)).IsValid.Should().BeTrue();
        validator.Validate(new SearchLocationOptions([(StorageLocationKind)8], null, false, null, 1, 50)).IsValid.Should().BeFalse();
        validator.Validate(new SearchLocationOptions([], null, false, Guid.Empty, 1, 50)).IsValid.Should().BeFalse();
        validator.Validate(new SearchLocationOptions([], null, false, null, 1, 500)).IsValid.Should().BeFalse();
        validator.Validate(new SearchLocationOptions([], new string('x', 201), false, null, 1, 50)).IsValid.Should().BeFalse();
    }

    // ---- Bestand je Artikel ---------------------------------------------------------------------------

    [Fact]
    public async Task ItemStock_counts_the_total_and_the_stock_at_locations_shared_with_the_department_R_L51()
    {
        var fixture = new StructureFixture();
        var north = fixture.Chain("Lager Nord", DepartmentA);
        var south = fixture.Chain("Lager Süd", DepartmentB);
        var unplaced = fixture.Child(null, StorageLocationKind.Container, "frei", number: "C-9", shareDepartment: DepartmentA);
        var item = Guid.NewGuid();
        var unknown = Guid.NewGuid();
        fixture.Stock.Put(north.Bin, item, 5m);
        fixture.Stock.Put(south.Bin, item, 3m);
        fixture.Stock.Put(unplaced, item, 2m);

        var forA = (await fixture.ItemStock(fixture.Editor(DepartmentB), DepartmentA, item, unknown, item)).Value;
        forA.Should().Equal(new ItemStockDto(item, 10m, 7m), new ItemStockDto(unknown, 0m, 0m));

        var ownDepartment = (await fixture.ItemStock(fixture.Editor(DepartmentB), null, item)).Value;
        ownDepartment.Should().Equal(new ItemStockDto(item, 10m, 3m));

        var withoutDepartment = (await fixture.ItemStock(fixture.Administrator(), null, item)).Value;
        withoutDepartment.Should().Equal(new ItemStockDto(item, 10m, 0m));
    }

    [Fact]
    public async Task ItemStock_reads_in_chunks_and_is_bounded()
    {
        var fixture = new StructureFixture();
        var items = Enumerable.Range(0, 500).Select(_ => Guid.NewGuid()).ToArray();

        (await fixture.ItemStock(fixture.Administrator(), null, items)).Value.Should().HaveCount(500);
        fixture.Stock.MaxIdsPerCall.Should().Be(500);

        var validator = new GetItemStockValidator();
        validator.Validate(new GetItemStock(items, null)).IsValid.Should().BeTrue();
        validator.Validate(new GetItemStock([.. items, Guid.NewGuid()], null)).IsValid.Should().BeFalse();
        validator.Validate(new GetItemStock([Guid.Empty], null)).IsValid.Should().BeFalse();
        validator.Validate(new GetItemStock([], Guid.Empty)).IsValid.Should().BeFalse();
        (await fixture.ItemStock(StructureUsers.Anonymous(), null, items[0])).ShouldFailWith<UnauthorizedError>();
    }

    // ---- Fähigkeiten ------------------------------------------------------------------------------

    [Fact]
    public async Task Capabilities_tell_which_ports_are_connected()
    {
        var fixture = new StructureFixture();

        (await fixture.Capabilities(fixture.With())).Value.Should().Be(new WarehouseCapabilitiesDto(false, true));

        fixture.Names.IsAvailable = false;
        (await fixture.Capabilities(fixture.With())).Value.Should().Be(new WarehouseCapabilitiesDto(false, false));
        (await fixture.Capabilities(StructureUsers.Anonymous())).ShouldFailWith<UnauthorizedError>();
    }

    // ---- Reine Teile ----------------------------------------------------------------------------------

    [Fact]
    public void ItemStockCalculator_ignores_stock_at_locations_missing_in_the_tree()
    {
        var bin = StorageLocationId.New();
        var tree = new LocationTree([new LocationNode(bin, StorageLocationId.New(), StorageLocationKind.Bin, "F1", string.Empty, false, false, true, null, [DepartmentA], 1u)]);
        var item = Guid.NewGuid();
        var now = DateTimeOffset.UnixEpoch;
        var balances = new[]
        {
            StockBalance.Open(StockBalanceId.New(), bin, item, 4m, now),
            StockBalance.Open(StockBalanceId.New(), StorageLocationId.New(), item, 100m, now),
        };

        ItemStockCalculator.Compute([item], balances, tree, DepartmentA).Should().Equal(new ItemStockDto(item, 4m, 4m));
    }

    [Fact]
    public void StructureTree_keeps_locations_of_broken_data_at_the_end()
    {
        var warehouse = StorageLocationId.New();
        var orphan = StorageLocationId.New();
        var tree = new LocationTree(
        [
            new LocationNode(orphan, StorageLocationId.New(), StorageLocationKind.Rack, "verwaist", string.Empty, false, false, true, null, [], 1u),
            new LocationNode(warehouse, null, StorageLocationKind.Warehouse, "Lager", string.Empty, false, false, true, DepartmentA, [], 1u),
        ]);

        StructureTree.Ordered(tree).Select(node => node.Id).Should().Equal(warehouse, orphan);
        new WarehouseScope(false, DepartmentA).CanSee(tree, orphan).Should().BeFalse();
    }
}
