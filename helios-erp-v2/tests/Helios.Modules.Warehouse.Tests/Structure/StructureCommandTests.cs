using FluentAssertions;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Structure;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Shared.Application.Errors;
using static Helios.Modules.Warehouse.Tests.Structure.StructureFixture;

namespace Helios.Modules.Warehouse.Tests.Structure;

/// <summary>Befehle der Lagerstruktur (Paket LS): Regeln R-L01 bis R-L07 und Berichtigungen F-L17, F-L28.</summary>
public sealed class StructureCommandTests
{
    // ---- Anlegen ---------------------------------------------------------------------------------

    [Fact]
    public async Task Create_gives_a_new_warehouse_of_a_non_administrator_his_department_F_L28()
    {
        var fixture = new StructureFixture();

        // Im Original war das Feld gesperrt und nach dem Leeren des Dialogs ohne Wert: ein Lager ohne
        // Bereich. Auch ein mitgeschickter fremder Bereich gilt nicht.
        var created = await fixture.Create(
            fixture.Editor(DepartmentA),
            StorageLocationKind.Warehouse,
            null,
            new StorageLocationData { Name = "Lager Ost", DepartmentId = DepartmentB });

        created.IsSuccess.Should().BeTrue();
        var warehouse = fixture.Store.All.Single(location => location.Id.Value == created.Value);
        warehouse.DepartmentId.Should().Be(DepartmentA);
        warehouse.ParentId.Should().BeNull();
    }

    [Fact]
    public async Task Create_lets_the_administrator_choose_the_department_and_refuses_a_non_administrator_without_one()
    {
        var fixture = new StructureFixture();

        var chosen = await fixture.Create(
            fixture.Administrator(DepartmentA),
            StorageLocationKind.Warehouse,
            null,
            new StorageLocationData { Name = "Lager West", DepartmentId = DepartmentB });
        fixture.Store.All.Single(location => location.Id.Value == chosen.Value).DepartmentId.Should().Be(DepartmentB);

        var without = await fixture.Create(
            fixture.Editor(null),
            StorageLocationKind.Warehouse,
            null,
            new StorageLocationData { Name = "Lager ohne", DepartmentId = DepartmentB });
        without.ShouldFailWithRule(WarehouseRuleNames.LocationDepartmentRequired);
    }

    [Fact]
    public async Task Create_tells_a_non_administrator_without_department_why_he_cannot_create_a_warehouse()
    {
        var fixture = new StructureFixture();
        var before = fixture.Store.All.Count;

        // Die Auswahl des Bereichs ist für ihn gesperrt: Die Meldung nennt den fehlenden Bereich des
        // Benutzers statt «Ein Lagerhaus braucht einen Bereich».
        var created = await fixture.Create(
            fixture.Editor(null),
            StorageLocationKind.Warehouse,
            null,
            new StorageLocationData { Name = "Lager ohne" });

        created.ShouldFailWithRule(WarehouseRuleNames.LocationDepartmentRequired);
        created.Errors.Single().Message.Should().Be(CreateLocationHandler.NoDepartmentMessage);
        fixture.Store.All.Should().HaveCount(before);

        // Ohne angeschlossene Namen ist der Bereich ebenso unbekannt; Fächer legt er weiter an.
        fixture.Names.IsAvailable = false;
        var chain = fixture.Chain("Lager Nord", DepartmentA);
        (await fixture.Create(fixture.Editor(DepartmentA), StorageLocationKind.Warehouse, null, new StorageLocationData { Name = "Lager Ost" }))
            .Errors.Single().Message.Should().Be(CreateLocationHandler.NoDepartmentMessage);
        (await fixture.Create(fixture.Editor(null), StorageLocationKind.Bin, chain.Rack, new StorageLocationData { Name = "F2" }))
            .IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Create_shares_a_new_bin_with_the_department_of_the_creator_R_L06()
    {
        var fixture = new StructureFixture();
        var chain = fixture.Chain("Lager Nord", DepartmentA);

        var byEditor = await fixture.Create(fixture.Editor(DepartmentA), StorageLocationKind.Bin, chain.Rack, new StorageLocationData { Name = "F2" });
        var byAdministrator = await fixture.Create(fixture.Administrator(DepartmentB), StorageLocationKind.Bin, chain.Rack, new StorageLocationData { Name = "F3" });

        Shares(fixture, byEditor.Value).Should().Equal(DepartmentA);
        Shares(fixture, byAdministrator.Value).Should().Equal(DepartmentB);
    }

    [Fact]
    public async Task Create_checks_the_allowed_children_R_L01_and_the_parent_R_L02()
    {
        var fixture = new StructureFixture();
        var chain = fixture.Chain("Lager Nord", DepartmentA);
        var editor = fixture.Editor(DepartmentA);

        (await fixture.Create(editor, StorageLocationKind.Bin, chain.Floor, new StorageLocationData { Name = "F9" }))
            .ShouldFailWithRule(WarehouseRuleNames.LocationKindNotAllowed);
        (await fixture.Create(editor, StorageLocationKind.Floor, null, new StorageLocationData { Name = "OG" }))
            .ShouldFailWithRule(WarehouseRuleNames.LocationParentRequired);

        var container = await fixture.Create(editor, StorageLocationKind.Container, null, new StorageLocationData { Number = "C-1" });
        var created = fixture.Store.All.Single(location => location.Id.Value == container.Value);
        created.IsCheckedIn.Should().BeFalse();
        created.ParentId.Should().BeNull();
    }

    [Fact]
    public async Task Create_under_a_location_of_another_department_is_refused_R_L05()
    {
        var fixture = new StructureFixture();
        var other = fixture.Chain("Lager Süd", DepartmentB);

        (await fixture.Create(fixture.Editor(DepartmentA), StorageLocationKind.Bin, other.Rack, new StorageLocationData { Name = "F2" }))
            .ShouldFailWithRule(WarehouseRuleNames.LocationNotVisible);
        (await fixture.Create(fixture.With(WarehousePermissions.StockView), StorageLocationKind.Container, null, new StorageLocationData { Number = "C-1" }))
            .ShouldFailWith<ForbiddenError>();
    }

    // ---- Ändern ----------------------------------------------------------------------------------

    [Fact]
    public async Task Update_lets_only_the_administrator_change_the_department_R_L05()
    {
        var fixture = new StructureFixture();
        var warehouse = fixture.Warehouse("Lager Nord", DepartmentA);

        (await fixture.Update(fixture.Editor(DepartmentA), warehouse, new StorageLocationData { Name = "Lager Nord", DepartmentId = DepartmentB }))
            .ShouldFailWith<ForbiddenError>();

        var renamed = await fixture.Update(fixture.Editor(DepartmentA), warehouse, new StorageLocationData { Name = "Lager Nordost", City = "Zürich" });
        renamed.IsSuccess.Should().BeTrue();
        warehouse.DepartmentId.Should().Be(DepartmentA);
        warehouse.City.Should().Be("Zürich");

        (await fixture.Update(fixture.Administrator(), warehouse, new StorageLocationData { Name = "Lager Nord", DepartmentId = DepartmentB }))
            .IsSuccess.Should().BeTrue();
        warehouse.DepartmentId.Should().Be(DepartmentB);
    }

    [Fact]
    public async Task Update_lets_a_non_administrator_change_OZL_and_ZFL_only_on_an_empty_bin_R_L05()
    {
        var fixture = new StructureFixture();
        var chain = fixture.Chain("Lager Nord", DepartmentA);
        var editor = fixture.Editor(DepartmentA);

        (await fixture.Update(editor, chain.Bin, new StorageLocationData { Name = "F1", IsBonded = true })).IsSuccess.Should().BeTrue();
        chain.Bin.IsBonded.Should().BeTrue();

        fixture.Occupancies.Put(chain.Bin, Guid.NewGuid(), 1001, 1m);
        (await fixture.Update(editor, chain.Bin, new StorageLocationData { Name = "F1", IsFreeZone = true }))
            .ShouldFailWithRule(WarehouseRuleNames.LocationHasOccupancy);

        // Andere Felder bleiben änderbar, solange OZL/ZFL gleich bleiben.
        (await fixture.Update(editor, chain.Bin, new StorageLocationData { Name = "F1a", IsBonded = true, VolumeM3 = 3m })).IsSuccess.Should().BeTrue();
        chain.Bin.Name.Should().Be("F1a");

        (await fixture.Update(fixture.Administrator(), chain.Bin, new StorageLocationData { Name = "F1a", IsFreeZone = true })).IsSuccess.Should().BeTrue();
        chain.Bin.IsBonded.Should().BeFalse();
        chain.Bin.IsFreeZone.Should().BeTrue();
    }

    [Fact]
    public async Task Update_with_an_old_version_is_a_conflict()
    {
        var fixture = new StructureFixture();
        var warehouse = fixture.Warehouse("Lager Nord", DepartmentA);

        (await fixture.Update(fixture.Administrator(), warehouse, new StorageLocationData { Name = "x", DepartmentId = DepartmentA }, version: warehouse.Version + 1))
            .ShouldFailWith<ConflictError>();
        warehouse.Name.Should().Be("Lager Nord");
    }

    [Fact]
    public async Task Update_of_an_unplaced_container_is_allowed_for_everyone_with_the_right_R_L05()
    {
        var fixture = new StructureFixture();
        var container = fixture.Child(null, StorageLocationKind.Container, "frei", number: "C-1");

        (await fixture.Update(fixture.Editor(DepartmentB), container, new StorageLocationData { Number = "C-1", LengthM = 6.06m }))
            .IsSuccess.Should().BeTrue();
        container.LengthM.Should().Be(6.06m);
    }

    // ---- Umbenennen ------------------------------------------------------------------------------

    [Fact]
    public async Task Rename_changes_the_number_of_a_container_and_the_name_of_other_locations()
    {
        var fixture = new StructureFixture();
        var chain = fixture.Chain("Lager Nord", DepartmentA);
        var container = fixture.Child(chain.Bin, StorageLocationKind.Container, "Kiste", number: "C-1");
        var editor = fixture.Editor(DepartmentA);

        (await fixture.Rename(editor, container, "C-2")).IsSuccess.Should().BeTrue();
        (await fixture.Rename(editor, chain.Rack, "R9")).IsSuccess.Should().BeTrue();
        (await fixture.Rename(editor, chain.Floor, " ")).ShouldFailWithRule(WarehouseRuleNames.LocationNameRequired);

        container.Number.Should().Be("C-2");
        container.Name.Should().Be("Kiste");
        chain.Rack.Name.Should().Be("R9");
    }

    // ---- Umhängen, Ein- und Auschecken -------------------------------------------------------------

    [Fact]
    public async Task Move_refuses_a_cycle_R_L03_and_a_wrong_kind_R_L01()
    {
        var fixture = new StructureFixture();
        var chain = fixture.Chain("Lager Nord", DepartmentA);
        var container = fixture.Child(chain.Bin, StorageLocationKind.Container, "Kiste", number: "C-1");
        var liftvan = fixture.Child(container, StorageLocationKind.Liftvan, "LV", number: "L-1");
        var editor = fixture.Editor(DepartmentA);

        (await fixture.Move(editor, container, liftvan)).ShouldFailWithRule(WarehouseRuleNames.LocationCycle);
        (await fixture.Move(editor, container, container)).ShouldFailWithRule(WarehouseRuleNames.LocationCycle);
        (await fixture.Move(editor, chain.Bin, chain.Floor)).ShouldFailWithRule(WarehouseRuleNames.LocationKindNotAllowed);
        (await fixture.Move(editor, chain.Warehouse, chain.Bin)).ShouldFailWithRule(WarehouseRuleNames.LocationParentNotAllowed);
        container.ParentId.Should().Be(chain.Bin.Id);
        chain.Bin.ParentId.Should().Be(chain.Rack.Id);
    }

    [Fact]
    public async Task Move_into_another_department_is_refused_and_inside_the_own_allowed()
    {
        var fixture = new StructureFixture();
        var own = fixture.Chain("Lager Nord", DepartmentA);
        var other = fixture.Chain("Lager Süd", DepartmentB);
        var rack2 = fixture.Child(own.Floor, StorageLocationKind.Rack, "R2");
        var editor = fixture.Editor(DepartmentA);

        (await fixture.Move(editor, own.Bin, other.Rack)).ShouldFailWithRule(WarehouseRuleNames.LocationNotVisible);
        (await fixture.Move(editor, other.Bin, own.Rack)).ShouldFailWithRule(WarehouseRuleNames.LocationNotVisible);
        (await fixture.Move(editor, own.Bin, rack2)).IsSuccess.Should().BeTrue();
        own.Bin.ParentId.Should().Be(rack2.Id);
    }

    [Fact]
    public async Task Move_checks_containers_out_and_in_and_their_stock_stays_R_L07()
    {
        var fixture = new StructureFixture();
        var chain = fixture.Chain("Lager Nord", DepartmentA);
        var container = fixture.Child(chain.Bin, StorageLocationKind.Container, "Kiste", number: "C-1");
        var balance = fixture.Stock.Put(container, Guid.NewGuid(), 3m);
        var editor = fixture.Editor(DepartmentA);

        (await fixture.Move(editor, container, null)).IsSuccess.Should().BeTrue();
        container.IsCheckedIn.Should().BeFalse();
        container.ParentId.Should().BeNull();
        balance.LocationId.Should().Be(container.Id);

        (await fixture.Move(fixture.Editor(DepartmentB), container, fixture.Chain("Lager Süd", DepartmentB).Bin)).IsSuccess.Should().BeTrue();
        container.IsCheckedIn.Should().BeTrue();

        (await fixture.Move(editor, chain.Rack, null)).ShouldFailWithRule(WarehouseRuleNames.LocationCannotCheckOut);
    }

    [Fact]
    public async Task Move_takes_only_locations_stock_is_never_moved_this_way_F_L17()
    {
        var fixture = new StructureFixture();
        var chain = fixture.Chain("Lager Nord", DepartmentA);
        var rack2 = fixture.Child(chain.Floor, StorageLocationKind.Rack, "R2");
        var balance = fixture.Stock.Put(chain.Bin, Guid.NewGuid(), 3m);

        // Im Original hängte «Neuordnen» auch Bestands- und Kundenknoten um, ohne Journal.
        (await fixture.MoveById(fixture.Editor(DepartmentA), balance.Id.Value, 0u, rack2.Id.Value)).ShouldFailWith<NotFoundError>();
        balance.LocationId.Should().Be(chain.Bin.Id);
    }

    // ---- Bereiche zuordnen -------------------------------------------------------------------------

    [Fact]
    public async Task Shares_are_set_only_by_the_administrator_and_only_on_bins_containers_and_liftvans_R_L06()
    {
        var fixture = new StructureFixture();
        var chain = fixture.Chain("Lager Nord", DepartmentA);

        (await fixture.Shares(fixture.Editor(DepartmentA), chain.Bin, DepartmentB)).ShouldFailWith<ForbiddenError>();

        (await fixture.Shares(fixture.Administrator(), chain.Bin, DepartmentB, DepartmentA, DepartmentB)).IsSuccess.Should().BeTrue();
        chain.Bin.Shares.Select(share => share.DepartmentId).Should().BeEquivalentTo(new[] { DepartmentA, DepartmentB });

        (await fixture.Shares(fixture.Administrator(), chain.Rack, DepartmentA)).ShouldFailWithRule(WarehouseRuleNames.LocationSharesNotAllowed);
        (await fixture.Shares(fixture.Administrator(), chain.Bin, Guid.NewGuid())).ShouldFailWithRule(WarehouseRuleNames.LocationValueInvalid);
        (await fixture.Shares(fixture.Administrator(), chain.Bin)).IsSuccess.Should().BeTrue();
        chain.Bin.Shares.Should().BeEmpty();
    }

    [Fact]
    public async Task Shares_write_the_location_so_that_its_version_and_audit_columns_change()
    {
        var fixture = new StructureFixture();
        var chain = fixture.Chain("Lager Nord", DepartmentA);

        (await fixture.Shares(fixture.Administrator(), chain.Bin, DepartmentA, DepartmentB)).IsSuccess.Should().BeTrue();

        // Es ändern sich nur Zeilen der Freigaben. Ohne Touch bliebe die Zeile des Orts unverändert:
        // weder Prüfspalte (wer, wann) noch Prüfung der Versionsmarke beim Speichern.
        fixture.Store.Touched.Should().Equal(chain.Bin.Id);
    }

    // ---- Löschen ---------------------------------------------------------------------------------

    [Fact]
    public async Task Delete_only_without_children_stock_and_occupancy_R_L04()
    {
        var fixture = new StructureFixture();
        var chain = fixture.Chain("Lager Nord", DepartmentA);
        var bin2 = fixture.Child(chain.Rack, StorageLocationKind.Bin, "F2");
        var bin3 = fixture.Child(chain.Rack, StorageLocationKind.Bin, "F3");
        var bin4 = fixture.Child(chain.Rack, StorageLocationKind.Bin, "F4");
        fixture.Stock.Put(bin2, Guid.NewGuid(), 1m);
        fixture.Occupancies.Put(bin3, Guid.NewGuid(), 1001, 1m);
        var editor = fixture.Editor(DepartmentA);

        (await fixture.Delete(editor, chain.Rack)).ShouldFailWithRule(WarehouseRuleNames.LocationHasChildren);
        (await fixture.Delete(editor, bin2)).ShouldFailWithRule(WarehouseRuleNames.LocationHasStock);
        (await fixture.Delete(editor, bin3)).ShouldFailWithRule(WarehouseRuleNames.LocationHasOccupancy);
        (await fixture.Delete(fixture.With(WarehousePermissions.StockView, WarehousePermissions.StockEdit), bin4)).ShouldFailWith<ForbiddenError>();

        (await fixture.Delete(editor, bin4)).IsSuccess.Should().BeTrue();
        bin4.IsDeleted.Should().BeTrue();
        (await fixture.Tree(editor)).Value.Select(node => node.Id).Should().NotContain(bin4.Id.Value);
    }

    [Fact]
    public async Task Delete_of_a_location_of_another_department_is_refused()
    {
        var fixture = new StructureFixture();
        var other = fixture.Chain("Lager Süd", DepartmentB);

        (await fixture.Delete(fixture.Editor(DepartmentA), other.Bin)).ShouldFailWithRule(WarehouseRuleNames.LocationNotVisible);
        other.Bin.IsDeleted.Should().BeFalse();
    }

    // ---- Prüfungen vor dem Handler --------------------------------------------------------------------

    [Fact]
    public void Validators_refuse_empty_ids_and_missing_data()
    {
        new CreateLocationValidator().Validate(new CreateLocation(StorageLocationKind.Bin, Guid.Empty, new StorageLocationData())).IsValid.Should().BeFalse();
        new CreateLocationValidator().Validate(new CreateLocation((StorageLocationKind)9, null, new StorageLocationData())).IsValid.Should().BeFalse();
        new CreateLocationValidator().Validate(new CreateLocation(StorageLocationKind.Container, null, null!)).IsValid.Should().BeFalse();
        new UpdateLocationValidator().Validate(new UpdateLocation(Guid.Empty, 0u, new StorageLocationData())).IsValid.Should().BeFalse();
        new MoveLocationValidator().Validate(new MoveLocation(Guid.NewGuid(), 0u, Guid.Empty)).IsValid.Should().BeFalse();
        new SetLocationSharesValidator().Validate(new SetLocationShares(Guid.NewGuid(), 0u, [Guid.Empty])).IsValid.Should().BeFalse();
        new SetLocationSharesValidator().Validate(new SetLocationShares(Guid.NewGuid(), 0u, null!)).IsValid.Should().BeFalse();
        new SetLocationSharesValidator().Validate(new SetLocationShares(Guid.NewGuid(), 0u, [Guid.NewGuid()])).IsValid.Should().BeTrue();
    }

    private static List<Guid> Shares(StructureFixture fixture, Guid locationId) =>
        fixture.Store.All.Single(location => location.Id.Value == locationId).Shares.Select(share => share.DepartmentId).ToList();
}
