using FluentAssertions;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Structure;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Shared.Application.Errors;
using static Helios.Modules.Warehouse.Tests.Structure.StructureFixture;

namespace Helios.Modules.Warehouse.Tests.Structure;

/// <summary>Baum, Inhaltsliste, Eigenschaften und Listen der Maske «Lager» (Paket LS).</summary>
public sealed class StructureQueryTests
{
    // ---- Baum ------------------------------------------------------------------------------------

    [Fact]
    public async Task Tree_shows_a_non_administrator_only_the_warehouses_of_his_department_and_the_unplaced_containers()
    {
        var fixture = new StructureFixture();
        var own = fixture.Chain("Lager Nord", DepartmentA);
        var other = fixture.Chain("Lager Süd", DepartmentB);
        var unplaced = fixture.Child(null, StorageLocationKind.Container, "frei", number: "C-9");

        var result = await fixture.Tree(fixture.Editor(DepartmentA));

        result.IsSuccess.Should().BeTrue();
        var ids = result.Value.Select(node => node.Id).ToList();
        ids.Should().Contain(new[] { own.Warehouse.Id.Value, own.Floor.Id.Value, own.Rack.Id.Value, own.Bin.Id.Value, unplaced.Id.Value });
        ids.Should().NotContain(new[] { other.Warehouse.Id.Value, other.Bin.Id.Value });
    }

    [Fact]
    public async Task Tree_shows_the_administrator_and_a_user_without_department_everything()
    {
        var fixture = new StructureFixture();
        fixture.Chain("Lager Nord", DepartmentA);
        fixture.Chain("Lager Süd", DepartmentB);

        (await fixture.Tree(fixture.Administrator())).Value.Should().HaveCount(8);
        (await fixture.Tree(fixture.Editor(null))).Value.Should().HaveCount(8);
    }

    [Fact]
    public async Task Tree_is_in_tree_order_with_labels_after_R_L09()
    {
        var fixture = new StructureFixture();
        var south = fixture.Warehouse("Lager Süd", DepartmentA);
        var north = fixture.Warehouse("lager Nord", DepartmentA);
        var rack = fixture.Child(fixture.Child(north, StorageLocationKind.Floor, "EG"), StorageLocationKind.Rack, "R1");
        fixture.Child(rack, StorageLocationKind.Bin, "F2", isFreeZone: true);
        var bonded = fixture.Child(rack, StorageLocationKind.Bin, "F1", isBonded: true, isFreeZone: true);
        fixture.Child(bonded, StorageLocationKind.Container, "Kiste", number: "C-1");
        fixture.Child(null, StorageLocationKind.Liftvan, "frei", number: "L-7");

        var labels = (await fixture.Tree(fixture.Administrator())).Value.Select(node => node.Label).ToList();

        labels.Should().Equal("lager Nord", "EG", "R1", "F1 (OZL)", "C-1", "F2 (ZFL)", "Lager Süd", "L-7");
        _ = south;
    }

    [Fact]
    public async Task Tree_marks_locations_with_stock_or_occupancy_and_reads_in_chunks_of_500()
    {
        var fixture = new StructureFixture();
        var chain = fixture.Chain("Lager Nord", DepartmentA);
        var bins = Enumerable.Range(1, 620)
            .Select(index => fixture.Child(chain.Rack, StorageLocationKind.Bin, $"F{index + 1:0000}"))
            .ToList();
        fixture.Stock.Put(bins[600], Guid.NewGuid(), 4m);
        fixture.Occupancies.Put(bins[3], Guid.NewGuid(), 4711, 2m);

        var nodes = (await fixture.Tree(fixture.Editor(DepartmentA))).Value;

        nodes.Where(node => node.HasContent).Select(node => node.Id).Should().BeEquivalentTo(new[] { bins[600].Id.Value, bins[3].Id.Value });
        fixture.Stock.MaxIdsPerCall.Should().BeLessThanOrEqualTo(500);
    }

    [Fact]
    public async Task Tree_reads_only_the_ids_of_locations_with_stock_and_no_tracked_balances()
    {
        var fixture = new StructureFixture();
        var chain = fixture.Chain("Lager Nord", DepartmentA);
        fixture.Stock.Put(chain.Bin, Guid.NewGuid(), 4m);

        var nodes = (await fixture.Tree(fixture.Editor(DepartmentA))).Value;

        nodes.Where(node => node.HasContent).Select(node => node.Id).Should().Equal(chain.Bin.Id.Value);
        fixture.Stock.TrackedReads.Should().Be(0);
    }

    [Fact]
    public async Task Tree_requires_the_view_permission()
    {
        var fixture = new StructureFixture();

        (await fixture.Tree(StructureUsers.Anonymous())).ShouldFailWith<ForbiddenError>();
    }

    // ---- Inhaltsliste ---------------------------------------------------------------------------

    [Fact]
    public async Task Content_lists_locations_stock_and_occupancies_after_R_L11()
    {
        var fixture = new StructureFixture();
        var chain = fixture.Chain("Lager Nord", DepartmentA);
        var container = fixture.Child(chain.Bin, StorageLocationKind.Container, "Kiste", number: "C-1");
        var meier = Guid.NewGuid();
        var huber = Guid.NewGuid();
        fixture.Names.AddCustomer(meier, "Meier Anna");
        fixture.Names.AddCustomer(huber, "Huber Beat");
        fixture.Occupancies.Put(container, meier, 1001, 1m);
        fixture.Occupancies.Put(container, meier, 1001, 2m);
        fixture.Occupancies.Put(container, huber, 1002, 3m);
        var sale = fixture.Items.Add("Karton", 1);
        var rent = fixture.Items.Add("Decke", 3);
        var since = new DateTimeOffset(2026, 5, 4, 9, 0, 0, TimeSpan.Zero);
        fixture.Stock.Put(chain.Bin, sale, 12m, since);
        fixture.Stock.Put(chain.Bin, rent, 5m, since);
        fixture.Occupancies.Put(chain.Bin, huber, 1003, 7.5m);

        var rows = (await fixture.Content(fixture.Editor(DepartmentA), chain.Bin)).Value;

        rows.Select(row => (row.RowKind, row.Name)).Should().Equal(
            (ContentRowKinds.Location, "C-1"),
            (ContentRowKinds.Stock, "Decke (M)"),
            (ContentRowKinds.Stock, "Karton (V)"),
            (ContentRowKinds.Occupancy, "Huber Beat"));
        rows[0].OrderNumbers.Should().Equal(1001, 1002);
        rows[0].CustomerName.Should().Be("Meier Anna, Huber Beat");
        rows[0].Quantity.Should().BeNull();
        rows[2].Quantity.Should().Be(12m);
        rows[2].StoredSince.Should().Be(since);
        rows[2].ItemId.Should().Be(sale);
        rows[3].Quantity.Should().Be(7.5m);
        rows[3].OrderNumbers.Should().Equal(1003);
        rows[3].StoredSince.Should().BeNull();
    }

    [Fact]
    public async Task Content_of_a_location_of_another_department_is_refused()
    {
        var fixture = new StructureFixture();
        var other = fixture.Chain("Lager Süd", DepartmentB);

        (await fixture.Content(fixture.Editor(DepartmentA), other.Bin)).ShouldFailWithRule(WarehouseRuleNames.LocationNotVisible);
    }

    [Fact]
    public async Task Content_of_an_unknown_location_is_not_found()
    {
        var fixture = new StructureFixture();
        var location = StorageLocation.Create(
            StorageLocationId.New(),
            StorageLocationKind.Warehouse,
            null,
            new StorageLocationData { Name = "nie gespeichert", DepartmentId = DepartmentA },
            null);

        (await fixture.Content(fixture.Administrator(), location)).ShouldFailWith<NotFoundError>();
    }

    [Fact]
    public async Task Content_names_unknown_items_and_customers()
    {
        var fixture = new StructureFixture();
        var chain = fixture.Chain("Lager Nord", DepartmentA);
        fixture.Stock.Put(chain.Bin, Guid.NewGuid(), 1m);
        fixture.Occupancies.Put(chain.Bin, null, null, 1m);

        var rows = (await fixture.Content(fixture.Administrator(), chain.Bin)).Value;

        rows.Select(row => row.Name).Should().Equal(LocationContentBuilder.UnknownItemName, LocationContentBuilder.UnknownCustomerName);
        rows[1].CustomerName.Should().BeEmpty();
    }

    // ---- Eigenschaften --------------------------------------------------------------------------

    [Fact]
    public async Task Detail_of_a_warehouse_has_the_totals_of_R_L08()
    {
        var fixture = new StructureFixture();
        var chain = fixture.Chain("Lager Nord", DepartmentA);
        var rack2 = fixture.Child(chain.Floor, StorageLocationKind.Rack, "R2");
        fixture.Child(rack2, StorageLocationKind.Bin, "F2", volume: 1.25m);
        var deleted = fixture.Child(rack2, StorageLocationKind.Bin, "F3", volume: 100m);
        deleted.MarkDeleted(DateTimeOffset.UnixEpoch, "test");
        fixture.Chain("Lager Süd", DepartmentA);

        var detail = (await fixture.Detail(fixture.Editor(DepartmentA), chain.Warehouse)).Value;

        detail.Totals.Should().Be(new LocationTotalsDto(2, 2, 3.75m));
        detail.DepartmentName.Should().Be("Zürich");
        detail.Path.Should().Be("Lager Nord");
        detail.CanChangeDepartment.Should().BeFalse();
    }

    [Fact]
    public async Task Detail_of_a_bin_tells_what_the_user_may_change_after_R_L05()
    {
        var fixture = new StructureFixture();
        var chain = fixture.Chain("Lager Nord", DepartmentA, isBonded: true);
        var editor = fixture.Editor(DepartmentA);

        var empty = (await fixture.Detail(editor, chain.Bin)).Value;
        empty.Label.Should().Be("F1 (OZL)");
        empty.Path.Should().Be("Lager Nord/EG/R1/F1");
        empty.CanEditFlags.Should().BeTrue();
        empty.CanDelete.Should().BeTrue();
        empty.CanEditShares.Should().BeFalse();
        empty.Shares.Should().Equal(new LocationShareDto(DepartmentA, "Zürich"));
        empty.Totals.Should().BeNull();

        fixture.Stock.Put(chain.Bin, Guid.NewGuid(), 1m);
        var stocked = (await fixture.Detail(editor, chain.Bin)).Value;
        stocked.CanEditFlags.Should().BeFalse();
        stocked.CanDelete.Should().BeFalse();

        var administrator = (await fixture.Detail(fixture.Administrator(), chain.Bin)).Value;
        administrator.CanEditFlags.Should().BeTrue();
        administrator.CanEditShares.Should().BeTrue();
        administrator.CanDelete.Should().BeFalse();
    }

    [Fact]
    public async Task Detail_shows_the_customer_name_and_refuses_other_departments()
    {
        var fixture = new StructureFixture();
        var customer = Guid.NewGuid();
        fixture.Names.AddCustomer(customer, "Muster AG");
        var warehouse = fixture.Store.Put(StorageLocation.Create(
            StorageLocationId.New(),
            StorageLocationKind.Warehouse,
            null,
            new StorageLocationData { Name = "Kundenlager", DepartmentId = DepartmentB, CustomerId = customer, City = "Basel" },
            null));

        (await fixture.Detail(fixture.Administrator(), warehouse)).Value.CustomerName.Should().Be("Muster AG");
        (await fixture.Detail(fixture.Editor(DepartmentA), warehouse)).ShouldFailWithRule(WarehouseRuleNames.LocationNotVisible);
        (await fixture.Detail(fixture.With(WarehousePermissions.StockEdit), warehouse)).ShouldFailWith<ForbiddenError>();
    }

    // ---- Listen Container / Liftvan ---------------------------------------------------------------

    [Fact]
    public async Task Containers_shows_all_but_the_path_only_inside_the_scope_after_R_L05()
    {
        var fixture = new StructureFixture();
        var own = fixture.Chain("Lager Nord", DepartmentA);
        var other = fixture.Chain("Lager Süd", DepartmentB);
        fixture.Child(own.Bin, StorageLocationKind.Container, "eigen", number: "C-1");
        fixture.Child(other.Bin, StorageLocationKind.Container, "fremd", number: "C-2");
        fixture.Child(null, StorageLocationKind.Container, "frei", number: "C-3");
        fixture.Child(null, StorageLocationKind.Liftvan, "Liftvan", number: "L-1");

        var page = (await fixture.Containers(fixture.Editor(DepartmentA), StorageLocationKind.Container)).Value;

        page.TotalCount.Should().Be(3);
        page.Items.Select(row => (row.Number, row.Path, row.CanEdit, row.IsCheckedIn)).Should().Equal(
            ("C-1", "Lager Nord/EG/R1/F1/C-1", true, true),
            ("C-2", string.Empty, false, true),
            ("C-3", "C-3", true, false));
    }

    [Fact]
    public async Task Containers_mark_the_rows_outside_the_scope_so_that_they_cannot_be_opened_R_L05()
    {
        var fixture = new StructureFixture();
        var own = fixture.Chain("Lager Nord", DepartmentA);
        var other = fixture.Chain("Lager Süd", DepartmentB);
        var mine = fixture.Child(own.Bin, StorageLocationKind.Container, "eigen", number: "C-1");
        var foreign = fixture.Child(other.Bin, StorageLocationKind.Container, "fremd", number: "C-2");
        var free = fixture.Child(null, StorageLocationKind.Container, "frei", number: "C-3");

        // Ein Benutzer nur mit dem Leserecht: «ändern» ist überall aus, sichtbar trotzdem unterschieden.
        var reader = fixture.With(WarehousePermissions.StockView);
        var page = (await fixture.Containers(reader, StorageLocationKind.Container)).Value;

        page.Items.Select(row => (row.Number, row.IsVisible, row.CanEdit)).Should().Equal(
            ("C-1", true, false),
            ("C-2", false, false),
            ("C-3", true, false));

        // Was die Liste als nicht sichtbar meldet, verweigern Inhalt und Eigenschaften; das übrige nicht.
        (await fixture.Content(reader, foreign)).Errors.Should().ContainSingle()
            .Which.Message.Should().Be(WarehouseErrors.NotVisible().Message);
        (await fixture.Detail(reader, foreign)).IsFailed.Should().BeTrue();
        (await fixture.Content(reader, mine)).IsSuccess.Should().BeTrue();
        (await fixture.Detail(reader, free)).IsSuccess.Should().BeTrue();

        // Der Administrator sieht alles.
        (await fixture.Containers(fixture.Administrator(), StorageLocationKind.Container)).Value.Items
            .Should().OnlyContain(row => row.IsVisible && row.CanEdit);
    }

    [Fact]
    public async Task Containers_pages_and_searches_in_number_and_name()
    {
        var fixture = new StructureFixture();
        for (var index = 1; index <= 7; index++)
        {
            fixture.Child(null, StorageLocationKind.Liftvan, index == 7 ? "Spezial" : "Liftvan", number: $"L-{index}");
        }

        var second = (await fixture.Containers(fixture.Administrator(), StorageLocationKind.Liftvan, page: 2, pageSize: 3)).Value;
        second.Items.Select(row => row.Number).Should().Equal("L-4", "L-5", "L-6");
        second.TotalCount.Should().Be(7);

        var found = (await fixture.Containers(fixture.Administrator(), StorageLocationKind.Liftvan, search: "spez")).Value;
        found.Items.Select(row => row.Number).Should().Equal("L-7");
    }

    [Fact]
    public void Containers_validator_accepts_only_containers_and_liftvans_and_bounded_pages()
    {
        var validator = new ListContainersValidator();

        validator.Validate(new ListContainers(StorageLocationKind.Container, null, 1, 50)).IsValid.Should().BeTrue();
        validator.Validate(new ListContainers(StorageLocationKind.Bin, null, 1, 50)).IsValid.Should().BeFalse();
        validator.Validate(new ListContainers(StorageLocationKind.Liftvan, null, 0, 50)).IsValid.Should().BeFalse();
        validator.Validate(new ListContainers(StorageLocationKind.Liftvan, null, 1, 201)).IsValid.Should().BeFalse();
    }
}
