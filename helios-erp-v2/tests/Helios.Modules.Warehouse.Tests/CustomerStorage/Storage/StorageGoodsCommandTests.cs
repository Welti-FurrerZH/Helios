using FluentAssertions;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Application.CustomerStorage.Storage;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.CustomerStorage.Rules;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Modules.Warehouse.Tests.CustomerStorage.Domain;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Warehouse.Tests.CustomerStorage.Storage;

/// <summary>Speichern der Gütertabelle, Buchung am Gut, Teilauslagerung (Paket KS, 5.4 bis 5.6).</summary>
public sealed class StorageGoodsCommandTests
{
    private static readonly DateOnly ValueDate = new(2026, 11, 25);

    [Fact]
    public async Task Store_places_new_goods_on_the_line_with_the_dialog_value_date_and_replaces_occupancy()
    {
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        var good = kit.NewGood(3001, 7, 2m);

        var result = await kit.StoreHandler().Handle(
            new StoreGoods(kit.Order.Id, line.Id.Value, ValueDate, [new GoodPlacement(good.Id.Value, good.Version, StorageSamples.LocationA.Value, 12.5m)]),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new StoreGoodsResult(1, 0, 0));
        good.LocationId.Should().Be(StorageSamples.LocationA);
        good.RentAccountLineId.Should().Be(line.Id);
        good.NetWeight.Should().Be(12.5m);
        good.StoredSince.Should().Be(StorageSamples.Day);
        var entry = kit.JournalAdded.Should().ContainSingle().Subject;
        entry.Movement.Should().Be((int)GoodsMovement.StoreIn);
        entry.ValueDate.Should().Be(ValueDate);
        entry.OrderId.Should().Be(kit.Order.Id);
        entry.Text.Should().Be("Einlagerung: Sofa");
        kit.OccupancyCalls.Should().ContainSingle().Which.Should().Contain(StorageSamples.LocationA);
    }

    [Fact]
    public async Task Store_with_same_location_only_changes_the_weight_without_movement()
    {
        // F-KL-08: nur das Gewicht geändert → keine Einlagerung.
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        var good = kit.StoredGood(line, 3001, 7, 2m, StorageSamples.LocationA);

        var result = await kit.StoreHandler().Handle(
            new StoreGoods(kit.Order.Id, line.Id.Value, ValueDate, [new GoodPlacement(good.Id.Value, good.Version, StorageSamples.LocationA.Value, 40m)]),
            CancellationToken.None);

        result.Value.Should().Be(new StoreGoodsResult(0, 0, 1));
        good.NetWeight.Should().Be(40m);
        kit.JournalAdded.Should().BeEmpty();
    }

    [Fact]
    public async Task Store_relocates_with_the_balance_and_writes_old_and_new_location_into_one_occupancy_call()
    {
        // F-KL-09: Umlagerung bucht den Bestand, nicht die ganze Menge.
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        var good = kit.StoredGood(line, 3001, 7, 5m, StorageSamples.LocationA);
        good.Book(GoodsBookingKind.Remove, 2m, StorageSamples.Day);

        var result = await kit.StoreHandler().Handle(
            new StoreGoods(kit.Order.Id, line.Id.Value, ValueDate, [new GoodPlacement(good.Id.Value, good.Version, StorageSamples.LocationB.Value, 0m)]),
            CancellationToken.None);

        result.Value.Should().Be(new StoreGoodsResult(0, 1, 0));
        var entry = kit.JournalAdded.Should().ContainSingle().Subject;
        entry.Movement.Should().Be((int)GoodsMovement.Relocate);
        entry.Quantity.Should().Be(3m);
        entry.FromLocationId.Should().Be(StorageSamples.LocationA);
        entry.ToLocationId.Should().Be(StorageSamples.LocationB);
        kit.OccupancyCalls.Should().ContainSingle().Which.Should().BeEquivalentTo([StorageSamples.LocationA, StorageSamples.LocationB]);
    }

    [Fact]
    public async Task Store_requires_a_location_for_every_row_and_names_the_good()
    {
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        var good = kit.NewGood(3001, 7);

        var result = await kit.StoreHandler().Handle(
            new StoreGoods(kit.Order.Id, line.Id.Value, ValueDate, [new GoodPlacement(good.Id.Value, good.Version, null, 0m)]),
            CancellationToken.None);

        StorageTestKit.RuleOf(result).Should().Be(CustomerStorageRuleNames.LocationRequired);
        result.Errors[0].Message.Should().Contain("Sofa");
        good.IsStored.Should().BeFalse();
        kit.OccupancyCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task Store_rejects_locations_outside_the_users_department_and_non_stock_locations()
    {
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        var good = kit.NewGood(3001, 7);

        var foreign = await kit.StoreHandler().Handle(
            new StoreGoods(kit.Order.Id, line.Id.Value, ValueDate, [new GoodPlacement(good.Id.Value, good.Version, StorageTestKit.ForeignBin.Value, 0m)]),
            CancellationToken.None);
        StorageTestKit.RuleOf(foreign).Should().Be(CustomerStorageRuleNames.LocationNotSelectable);

        var floor = await kit.StoreHandler().Handle(
            new StoreGoods(kit.Order.Id, line.Id.Value, ValueDate, [new GoodPlacement(good.Id.Value, good.Version, StorageTestKit.Floor.Value, 0m)]),
            CancellationToken.None);
        StorageTestKit.RuleOf(floor).Should().Be(CustomerStorageRuleNames.LocationNotSelectable);
        good.IsStored.Should().BeFalse();
    }

    [Fact]
    public async Task Store_accepts_only_goods_of_the_order_customer_and_lines_of_the_order()
    {
        // R-KL-26: nur Güter des Kunden des Auftrags.
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        var foreignGood = kit.NewGood(3001, 7, customerId: StorageSamples.OtherCustomerId);

        var foreign = await kit.StoreHandler().Handle(
            new StoreGoods(kit.Order.Id, line.Id.Value, ValueDate, [new GoodPlacement(foreignGood.Id.Value, foreignGood.Version, StorageSamples.LocationA.Value, 0m)]),
            CancellationToken.None);
        StorageTestKit.RuleOf(foreign).Should().Be(CustomerStorageRuleNames.GoodOfOtherCustomer);

        var otherOrder = StorageTestKit.NewOrder(Guid.NewGuid(), 300_000_09, StorageTestKit.DepartmentId, StorageSamples.CustomerId);
        kit.OrderList.Add(otherOrder);
        var good = kit.NewGood(3002, 8);
        var wrongLine = await kit.StoreHandler().Handle(
            new StoreGoods(otherOrder.Id, line.Id.Value, ValueDate, [new GoodPlacement(good.Id.Value, good.Version, StorageSamples.LocationA.Value, 0m)]),
            CancellationToken.None);
        StorageTestKit.RuleOf(wrongLine).Should().Be(StorageRuleNames.LineOfOtherOrder);
    }

    [Fact]
    public async Task Store_rejects_duplicates_stale_versions_and_store_in_on_a_closed_line_but_allows_relocation()
    {
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        var good = kit.NewGood(3001, 7);
        var stored = kit.StoredGood(line, 3002, 8);

        var twice = await kit.StoreHandler().Handle(
            new StoreGoods(kit.Order.Id, line.Id.Value, ValueDate,
            [
                new GoodPlacement(good.Id.Value, good.Version, StorageSamples.LocationA.Value, 0m),
                new GoodPlacement(good.Id.Value, good.Version, StorageSamples.LocationB.Value, 0m),
            ]),
            CancellationToken.None);
        StorageTestKit.RuleOf(twice).Should().Be(StorageRuleNames.GoodTwice);

        var stale = await kit.StoreHandler().Handle(
            new StoreGoods(kit.Order.Id, line.Id.Value, ValueDate, [new GoodPlacement(good.Id.Value, good.Version + 3, StorageSamples.LocationA.Value, 0m)]),
            CancellationToken.None);
        stale.Errors.Should().ContainSingle(error => error is ConflictError);

        line.Close(RentCloseReason.Manual, StorageSamples.Now);
        var closed = await kit.StoreHandler().Handle(
            new StoreGoods(kit.Order.Id, line.Id.Value, ValueDate, [new GoodPlacement(good.Id.Value, good.Version, StorageSamples.LocationA.Value, 0m)]),
            CancellationToken.None);
        StorageTestKit.RuleOf(closed).Should().Be(RentalRules.LineClosed);
        good.IsStored.Should().BeFalse();

        var relocate = await kit.StoreHandler().Handle(
            new StoreGoods(kit.Order.Id, line.Id.Value, ValueDate, [new GoodPlacement(stored.Id.Value, stored.Version, StorageSamples.LocationB.Value, 0m)]),
            CancellationToken.None);
        relocate.IsSuccess.Should().BeTrue();
        stored.LocationId.Should().Be(StorageSamples.LocationB);
    }

    [Fact]
    public async Task Store_rejects_relocating_a_stored_good_that_hangs_on_a_line_of_another_order()
    {
        // Nachprüfung KS Punkt 2: ein Gut desselben Kunden, an Lager für Auftrag B in einem fremden Bereich, lässt sich
        // über Auftrag A weder umlagern noch (gleicher Ort) ändern.
        var kit = new StorageTestKit();
        var otherOrderId = Guid.NewGuid();
        var foreignLine = kit.AddLine(positionId: Guid.NewGuid(), orderId: otherOrderId, departmentId: StorageTestKit.OtherDepartmentId);
        var line = kit.AddLine();
        var good = kit.StoredGood(foreignLine, 3001, 7, 1m, StorageTestKit.ForeignBin);

        var relocate = await kit.StoreHandler().Handle(
            new StoreGoods(kit.Order.Id, line.Id.Value, ValueDate, [new GoodPlacement(good.Id.Value, good.Version, StorageSamples.LocationB.Value, 0m)]),
            CancellationToken.None);
        var sameLocation = await kit.StoreHandler().Handle(
            new StoreGoods(kit.Order.Id, line.Id.Value, ValueDate, [new GoodPlacement(good.Id.Value, good.Version, StorageTestKit.ForeignBin.Value, 99m)]),
            CancellationToken.None);

        StorageTestKit.RuleOf(relocate).Should().Be(StorageRuleNames.GoodOfOtherOrder);
        relocate.Errors[0].Message.Should().Contain("Sofa");
        StorageTestKit.RuleOf(sameLocation).Should().Be(StorageRuleNames.GoodOfOtherOrder);
        good.LocationId.Should().Be(StorageTestKit.ForeignBin);
        good.RentAccountLineId.Should().Be(foreignLine.Id);
        good.NetWeight.Should().NotBe(99m);
        kit.JournalAdded.Should().BeEmpty();
        kit.OccupancyCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task Store_takes_a_good_that_left_another_order_onto_the_chosen_line()
    {
        // R-KL-23: ein ausgelagertes Gut (Zeile bleibt, R-KL-28) wird auf die gewählte Zeile dieses Auftrags eingelagert.
        var kit = new StorageTestKit();
        var oldLine = kit.AddLine(positionId: Guid.NewGuid(), orderId: Guid.NewGuid());
        var line = kit.AddLine();
        var good = kit.StoredGood(oldLine, 3001, 7, 1m, StorageSamples.LocationA);
        good.RemoveAll();

        var result = await kit.StoreHandler().Handle(
            new StoreGoods(kit.Order.Id, line.Id.Value, ValueDate, [new GoodPlacement(good.Id.Value, good.Version, StorageSamples.LocationB.Value, 0m)]),
            CancellationToken.None);

        result.Value.Should().Be(new StoreGoodsResult(1, 0, 0));
        good.RentAccountLineId.Should().Be(line.Id);
        kit.JournalAdded.Should().ContainSingle().Which.OrderId.Should().Be(kit.Order.Id);
    }

    [Fact]
    public async Task Goods_commands_on_an_order_of_a_deleted_dossier_reject_store_in_but_allow_relocation_and_removal()
    {
        // R-KL-10 (Nachprüfung KS Punkt 4): auf Aufträgen gelöschter Dossiers wird nichts mehr eingelagert; die Güter an
        // Lager bleiben erreichbar.
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        var loose = kit.NewGood(3001, 7);
        var stored = kit.StoredGood(line, 3002, 8, 3m, StorageSamples.LocationA);
        var other = kit.StoredGood(line, 3003, 9, 1m, StorageSamples.LocationB);
        kit.Dossiers[0] = kit.Dossiers[0] with { IsDeleted = true };

        var storeIn = await kit.StoreHandler().Handle(
            new StoreGoods(kit.Order.Id, line.Id.Value, ValueDate, [new GoodPlacement(loose.Id.Value, loose.Version, StorageSamples.LocationA.Value, 0m)]),
            CancellationToken.None);
        var bookIn = await kit.BookGoodHandler().Handle(
            new BookGood(stored.Id.Value, stored.Version, GoodsBookingKind.StoreIn, 1m, ValueDate, null),
            CancellationToken.None);

        StorageTestKit.RuleOf(storeIn).Should().Be(StorageRuleNames.DossierDeleted);
        StorageTestKit.RuleOf(bookIn).Should().Be(StorageRuleNames.DossierDeleted);
        loose.IsStored.Should().BeFalse();
        stored.Quantity.Should().Be(3m);
        kit.JournalAdded.Should().BeEmpty();

        var relocate = await kit.StoreHandler().Handle(
            new StoreGoods(kit.Order.Id, line.Id.Value, ValueDate, [new GoodPlacement(stored.Id.Value, stored.Version, StorageSamples.LocationB.Value, 0m)]),
            CancellationToken.None);
        var bookOut = await kit.BookGoodHandler().Handle(
            new BookGood(stored.Id.Value, stored.Version, GoodsBookingKind.Remove, 1m, ValueDate, null),
            CancellationToken.None);
        var remove = await kit.RemoveHandler().Handle(
            new RemoveGoods(kit.Order.Id, [new GoodVersion(other.Id.Value, other.Version)]),
            CancellationToken.None);

        relocate.IsSuccess.Should().BeTrue();
        bookOut.IsSuccess.Should().BeTrue();
        remove.IsSuccess.Should().BeTrue();
        stored.LocationId.Should().Be(StorageSamples.LocationB);
        stored.Balance.Should().Be(2m);
        other.IsStored.Should().BeFalse();
    }

    [Fact]
    public async Task Book_good_store_in_and_remove_use_today_for_the_stock_and_the_value_date_for_the_journal()
    {
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        var good = kit.StoredGood(line, 3001, 7, 2m, StorageSamples.LocationA);

        var storeIn = await kit.BookGoodHandler().Handle(
            new BookGood(good.Id.Value, good.Version, GoodsBookingKind.StoreIn, 3m, ValueDate, "Nachlieferung"),
            CancellationToken.None);

        storeIn.IsSuccess.Should().BeTrue();
        good.Quantity.Should().Be(5m);
        var entry = kit.JournalAdded.Should().ContainSingle().Subject;
        entry.Text.Should().Be("Einlagerung: Sofa Nachlieferung");
        entry.ValueDate.Should().Be(ValueDate);
        entry.OrderId.Should().Be(kit.Order.Id);

        var remove = await kit.BookGoodHandler().Handle(
            new BookGood(good.Id.Value, good.Version, GoodsBookingKind.Remove, 5m, ValueDate, null),
            CancellationToken.None);

        remove.IsSuccess.Should().BeTrue();
        good.IsStored.Should().BeFalse();
        kit.OccupancyCalls.Last().Should().Contain(StorageSamples.LocationA);
    }

    [Fact]
    public async Task Book_good_store_in_on_a_closed_line_is_rejected_but_remove_is_allowed()
    {
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        var good = kit.StoredGood(line, 3001, 7, 2m, StorageSamples.LocationA);
        line.Close(RentCloseReason.Manual, StorageSamples.Now);

        var storeIn = await kit.BookGoodHandler().Handle(
            new BookGood(good.Id.Value, good.Version, GoodsBookingKind.StoreIn, 1m, ValueDate, null),
            CancellationToken.None);
        StorageTestKit.RuleOf(storeIn).Should().Be(RentalRules.LineClosed);

        var remove = await kit.BookGoodHandler().Handle(
            new BookGood(good.Id.Value, good.Version, GoodsBookingKind.Remove, 1m, ValueDate, null),
            CancellationToken.None);
        remove.IsSuccess.Should().BeTrue();
        good.Balance.Should().Be(1m);
    }

    [Fact]
    public async Task Book_good_of_another_department_is_not_found()
    {
        var kit = new StorageTestKit();
        var foreignLine = kit.AddLine(departmentId: StorageTestKit.OtherDepartmentId);
        var good = kit.StoredGood(foreignLine, 3001, 7, 2m, StorageSamples.LocationA);

        var result = await kit.BookGoodHandler().Handle(
            new BookGood(good.Id.Value, good.Version, GoodsBookingKind.Remove, 1m, ValueDate, null),
            CancellationToken.None);

        result.Errors.Should().ContainSingle(error => error is NotFoundError);
        good.Balance.Should().Be(2m);
    }

    [Fact]
    public async Task Remove_goods_finds_goods_by_id_books_the_balance_today_without_remarks_and_the_signed_in_user()
    {
        // F-KL-11: angemeldeter Benutzer, ohne Bemerkungen, eine Speicherung; F-KL-12: über die Id, nicht die Etiketten-Nr.
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        var marked = kit.StoredGood(line, 3001, 7, 3m, StorageSamples.LocationA);
        var sameLabel = kit.StoredGood(line, 3002, 7, 1m, StorageSamples.LocationB);
        marked.Update(new CustomerGoodData("Sofa", "zerkratzt", "Herr Muster", 7, 3m, 0m, null));

        var result = await kit.RemoveHandler().Handle(
            new RemoveGoods(kit.Order.Id, [new GoodVersion(marked.Id.Value, marked.Version)]),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(1);
        marked.IsStored.Should().BeFalse();
        sameLabel.IsStored.Should().BeTrue();
        var entry = kit.JournalAdded.Should().ContainSingle().Subject;
        entry.Text.Should().Be("Auslagerung: Sofa");
        entry.Quantity.Should().Be(3m);
        entry.ValueDate.Should().Be(StorageSamples.Day);
        entry.UserId.Should().Be(StorageSamples.UserId);
        entry.OrderId.Should().Be(kit.Order.Id);
        kit.OccupancyCalls.Should().ContainSingle().Which.Should().Contain(StorageSamples.LocationA);
    }

    [Fact]
    public async Task Remove_goods_rejects_a_stored_good_of_the_same_customer_that_hangs_on_another_order()
    {
        // Nachprüfung KS Punkt 2: über Auftrag A wird kein Gut ausgelagert, das an Auftrag B (fremder Bereich) hängt.
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        var own = kit.StoredGood(line, 3001, 7, 1m, StorageSamples.LocationA);
        var foreignLine = kit.AddLine(positionId: Guid.NewGuid(), orderId: Guid.NewGuid(), departmentId: StorageTestKit.OtherDepartmentId);
        var foreign = kit.StoredGood(foreignLine, 3002, 8, 2m, StorageTestKit.ForeignBin);

        var result = await kit.RemoveHandler().Handle(
            new RemoveGoods(kit.Order.Id, [new GoodVersion(own.Id.Value, own.Version), new GoodVersion(foreign.Id.Value, foreign.Version)]),
            CancellationToken.None);

        StorageTestKit.RuleOf(result).Should().Be(StorageRuleNames.GoodOfOtherOrder);
        own.IsStored.Should().BeTrue();
        foreign.IsStored.Should().BeTrue();
        foreign.Balance.Should().Be(2m);
        kit.JournalAdded.Should().BeEmpty();
        kit.OccupancyCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task Remove_goods_rejects_the_whole_command_when_a_good_is_not_stored()
    {
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        var stored = kit.StoredGood(line, 3001, 7, 3m, StorageSamples.LocationA);
        var loose = kit.NewGood(3002, 8);

        var result = await kit.RemoveHandler().Handle(
            new RemoveGoods(kit.Order.Id, [new GoodVersion(stored.Id.Value, stored.Version), new GoodVersion(loose.Id.Value, loose.Version)]),
            CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        kit.OccupancyCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task Goods_commands_need_the_edit_right()
    {
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        var good = kit.StoredGood(line, 3001, 7);
        var viewer = StorageTestKit.Viewer();

        (await kit.StoreHandler(viewer).Handle(
            new StoreGoods(kit.Order.Id, line.Id.Value, ValueDate, [new GoodPlacement(good.Id.Value, good.Version, StorageSamples.LocationB.Value, 0m)]),
            CancellationToken.None)).Errors.Should().ContainSingle(error => error is ForbiddenError);
        (await kit.BookGoodHandler(viewer).Handle(
            new BookGood(good.Id.Value, good.Version, GoodsBookingKind.Remove, 1m, ValueDate, null),
            CancellationToken.None)).Errors.Should().ContainSingle(error => error is ForbiddenError);
        (await kit.RemoveHandler(viewer).Handle(
            new RemoveGoods(kit.Order.Id, [new GoodVersion(good.Id.Value, good.Version)]),
            CancellationToken.None)).Errors.Should().ContainSingle(error => error is ForbiddenError);
        good.IsStored.Should().BeTrue();
    }

    [Fact]
    public void Validators_check_rows_and_whole_quantities()
    {
        new StoreGoodsValidator().Validate(new StoreGoods(Guid.NewGuid(), Guid.NewGuid(), ValueDate, [])).IsValid.Should().BeFalse();
        new StoreGoodsValidator().Validate(new StoreGoods(Guid.NewGuid(), Guid.Empty, ValueDate, [new GoodPlacement(Guid.NewGuid(), 0, null, 0m)])).IsValid.Should().BeFalse();
        new BookGoodValidator().Validate(new BookGood(Guid.NewGuid(), 0, GoodsBookingKind.StoreIn, 1.5m, ValueDate, null)).IsValid.Should().BeFalse();
        new BookGoodValidator().Validate(new BookGood(Guid.NewGuid(), 0, GoodsBookingKind.StoreIn, 2m, ValueDate, null)).IsValid.Should().BeTrue();
        new RemoveGoodsValidator().Validate(new RemoveGoods(Guid.NewGuid(), [])).IsValid.Should().BeFalse();
    }
}
