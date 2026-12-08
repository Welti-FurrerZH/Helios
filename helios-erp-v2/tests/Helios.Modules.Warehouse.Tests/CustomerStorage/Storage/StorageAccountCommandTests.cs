using FluentAssertions;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Application.CustomerStorage.Storage;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.CustomerStorage.Rules;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Modules.Warehouse.Tests.CustomerStorage.Domain;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.CustomerStorage.Storage;

/// <summary>Konto eröffnen, Buchung an der Lagermiete-Zeile, schliessen/öffnen (Paket KS, 5.1 bis 5.3).</summary>
public sealed class StorageAccountCommandTests
{
    private static readonly DateOnly ValueDate = new(2026, 11, 20);

    [Fact]
    public async Task Open_creates_one_account_line_and_link_per_missing_position_and_shows_stored_zero()
    {
        // F-KL-01/F-KL-03: eigener Befehl, ein Konto je Kunde und Art; F-KL-02: gespeichert und gezeigt wird 0.
        var kit = new StorageTestKit();

        var result = await kit.OpenHandler().Handle(new OpenStorageAccount(kit.Order.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.CreatedLines.Should().Be(1);
        kit.AddedAccounts.Should().ContainSingle(account => account.CustomerId == StorageSamples.CustomerId && account.Kind == RentAccountKind.CustomerStorage);
        result.Value.AccountId.Should().Be(kit.AddedAccounts[0].Id.Value);
        var line = kit.AddedLines.Should().ContainSingle().Subject;
        line.Quantity.Should().Be(0m);
        line.OrderId.Should().Be(kit.Order.Id);
        line.PositionId.Should().Be(StorageTestKit.PositionId);
        line.DepartmentId.Should().Be(StorageTestKit.DepartmentId);
        line.DossierNumber.Should().Be(4711);
        kit.AddedLinks.Should().ContainSingle(link => link.PositionId == StorageTestKit.PositionId && link.LineId == line.Id);
    }

    [Fact]
    public async Task Open_is_repeatable_and_creates_nothing_the_second_time()
    {
        var kit = new StorageTestKit();
        await kit.OpenHandler().Handle(new OpenStorageAccount(kit.Order.Id), CancellationToken.None);

        var second = await kit.OpenHandler().Handle(new OpenStorageAccount(kit.Order.Id), CancellationToken.None);

        second.IsSuccess.Should().BeTrue();
        second.Value.CreatedLines.Should().Be(0);
        second.Value.AccountId.Should().Be(kit.AddedAccounts[0].Id.Value);
        kit.AddedAccounts.Should().HaveCount(1);
        kit.AddedLines.Should().HaveCount(1);
        await kit.Saver.Received(1).SaveAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Open_after_a_concurrent_open_reads_again_and_returns_the_existing_account()
    {
        // KE 5.1, Nachprüfung KS Punkt 5: Der gleichzeitige Aufruf hat schon gespeichert; die eigene Speicherung verletzt
        // den eindeutigen Index (409), der Kontext verwirft die eigenen Änderungen, der Befehl liest neu und meldet Erfolg.
        var kit = new StorageTestKit();
        var other = RentAccount.Create(StorageSamples.CustomerId, RentAccountKind.CustomerStorage, StorageTestKit.DepartmentId);
        var saves = 0;
        kit.Saver.SaveAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            saves++;
            if (saves > 1)
            {
                return Task.CompletedTask;
            }

            // Eigene Änderungen verworfen (ChangeTracker.Clear), die des gleichzeitigen Aufrufs gespeichert.
            DiscardOwnChanges(kit);
            kit.AccountList.Add(other);
            var otherLine = kit.AddLine();
            kit.LinkList.Add(CustomerStoragePosition.Link(StorageTestKit.PositionId, kit.Order.Id, otherLine.Id));
            throw new ConcurrencyConflictException(nameof(CustomerStoragePosition), StorageTestKit.PositionId);
        });

        var result = await kit.OpenHandler().Handle(new OpenStorageAccount(kit.Order.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.AccountId.Should().Be(other.Id.Value);
        result.Value.CreatedLines.Should().Be(0);
        saves.Should().Be(1);
        kit.LinkList.Should().ContainSingle(link => link.PositionId == StorageTestKit.PositionId);
        kit.LineList.Should().ContainSingle();
    }

    [Fact]
    public async Task Open_after_a_concurrent_open_saves_what_is_still_missing()
    {
        // Der gleichzeitige Aufruf (anderer Auftrag desselben Kunden) hat nur das Konto angelegt: der zweite Versuch
        // hängt die Zeile an dieses Konto und speichert.
        var kit = new StorageTestKit();
        var other = RentAccount.Create(StorageSamples.CustomerId, RentAccountKind.CustomerStorage, StorageTestKit.DepartmentId);
        var saves = 0;
        kit.Saver.SaveAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            saves++;
            if (saves > 1)
            {
                return Task.CompletedTask;
            }

            DiscardOwnChanges(kit);
            kit.AccountList.Add(other);
            throw new ConcurrencyConflictException(nameof(RentAccount), other.Id.Value);
        });

        var result = await kit.OpenHandler().Handle(new OpenStorageAccount(kit.Order.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.AccountId.Should().Be(other.Id.Value);
        result.Value.CreatedLines.Should().Be(1);
        saves.Should().Be(2);
        kit.AddedAccounts.Should().BeEmpty();
        kit.AddedLines.Should().ContainSingle().Which.AccountId.Should().Be(other.Id);
    }

    [Fact]
    public async Task Open_reports_the_conflict_when_the_second_attempt_conflicts_too()
    {
        var kit = new StorageTestKit();
        kit.Saver.SaveAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            DiscardOwnChanges(kit);
            throw new ConcurrencyConflictException(nameof(RentAccount), Guid.Empty);
        });

        var open = () => kit.OpenHandler().Handle(new OpenStorageAccount(kit.Order.Id), CancellationToken.None);

        await open.Should().ThrowAsync<ConcurrencyConflictException>();
        await kit.Saver.Received(OpenStorageAccountHandler.Attempts).SaveAsync(Arg.Any<CancellationToken>());
        kit.LineList.Should().BeEmpty();
    }

    /// <summary>Wie <c>HeliosDbContext</c> nach einem Konflikt: die eigenen, noch nicht gespeicherten Änderungen sind weg.</summary>
    private static void DiscardOwnChanges(StorageTestKit kit)
    {
        kit.AccountList.RemoveAll(account => kit.AddedAccounts.Contains(account));
        kit.LineList.RemoveAll(line => kit.AddedLines.Contains(line));
        kit.LinkList.RemoveAll(link => kit.AddedLinks.Contains(link));
        kit.AddedAccounts.Clear();
        kit.AddedLines.Clear();
        kit.AddedLinks.Clear();
    }

    [Fact]
    public async Task Open_reuses_the_existing_account_and_links_an_unlinked_legacy_line_instead_of_duplicating_it()
    {
        var kit = new StorageTestKit();
        var legacy = kit.AddLine();

        var result = await kit.OpenHandler().Handle(new OpenStorageAccount(kit.Order.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.CreatedLines.Should().Be(0);
        kit.AddedAccounts.Should().BeEmpty();
        kit.AddedLines.Should().BeEmpty();
        kit.AddedLinks.Should().ContainSingle(link => link.LineId == legacy.Id && link.PositionId == StorageTestKit.PositionId);
    }

    [Fact]
    public async Task Open_ignores_deleted_and_non_storage_positions_and_fails_without_any()
    {
        var kit = new StorageTestKit();
        kit.Positions.Clear();
        kit.Positions.Add(StorageTestKit.NewPosition(Guid.NewGuid(), kit.Order.Id, 1, StorageTestKit.ItemId, isDeleted: true));
        kit.Positions.Add(StorageTestKit.NewPosition(Guid.NewGuid(), kit.Order.Id, 1, StorageTestKit.ItemId, isWarehouseRent: false));
        kit.Positions.Add(StorageTestKit.NewPosition(Guid.NewGuid(), kit.Order.Id, 1, StorageTestKit.ItemId, groupType: 1));

        var result = await kit.OpenHandler().Handle(new OpenStorageAccount(kit.Order.Id), CancellationToken.None);

        StorageTestKit.RuleOf(result).Should().Be(CustomerStorageRuleNames.NoWarehouseRentPositions);
        kit.AddedAccounts.Should().BeEmpty();
    }

    [Fact]
    public async Task Open_rejects_an_order_without_customer_and_a_deleted_dossier()
    {
        var kit = new StorageTestKit();
        kit.OrderList[0] = StorageTestKit.NewOrder(kit.Order.Id, kit.Order.Number, StorageTestKit.DepartmentId, customerId: null);

        var withoutCustomer = await kit.OpenHandler().Handle(new OpenStorageAccount(kit.Order.Id), CancellationToken.None);

        StorageTestKit.RuleOf(withoutCustomer).Should().Be(StorageRuleNames.OrderWithoutCustomer);

        kit.OrderList[0] = kit.Order;
        kit.Dossiers[0] = kit.Dossiers[0] with { IsDeleted = true };
        var deletedDossier = await kit.OpenHandler().Handle(new OpenStorageAccount(kit.Order.Id), CancellationToken.None);

        StorageTestKit.RuleOf(deletedDossier).Should().Be(StorageRuleNames.DossierDeleted);
        kit.AddedLines.Should().BeEmpty();
    }

    [Fact]
    public async Task Open_needs_the_edit_right_and_hides_orders_of_other_departments()
    {
        var kit = new StorageTestKit();

        var viewer = await kit.OpenHandler(StorageTestKit.Viewer()).Handle(new OpenStorageAccount(kit.Order.Id), CancellationToken.None);
        viewer.Errors.Should().ContainSingle(error => error is ForbiddenError);

        var foreign = StorageTestKit.NewOrder(Guid.NewGuid(), 300_000_02, StorageTestKit.OtherDepartmentId, StorageSamples.CustomerId);
        kit.OrderList.Add(foreign);
        var hidden = await kit.OpenHandler().Handle(new OpenStorageAccount(foreign.Id), CancellationToken.None);
        hidden.Errors.Should().ContainSingle(error => error is NotFoundError);

        var admin = await kit.OpenHandler(StorageTestKit.Administrator()).Handle(new OpenStorageAccount(kit.Order.Id), CancellationToken.None);
        admin.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Book_delivery_increases_quantity_writes_the_customer_text_and_starts_the_rent_on_the_value_date()
    {
        var kit = new StorageTestKit();
        var line = kit.AddLine();

        var result = await kit.BookLineHandler().Handle(
            new BookRentLine(line.Id.Value, line.Version, RentMoveType.Delivery, 3m, ValueDate, "Möbel"),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        line.Quantity.Should().Be(3m);
        var entry = line.Entries.Should().ContainSingle().Subject;
        entry.Text.Should().Be("Einlagerung für Kunde: Muster AG Möbel");
        entry.Source.Should().Be(RentEntrySource.Manual);
        entry.ValueDate.Should().Be(ValueDate);
        RentalValues.SwissDate(line.EnteredAt).Should().Be(ValueDate);
    }

    [Fact]
    public async Task Book_return_above_the_balance_is_rejected()
    {
        // F-KL-05: «Auslagerung» ohne Saldo schrieb eine Journalzeile mit 0 und lagerte alle Güter aus.
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        StorageTestKit.Deliver(line, 2m, ValueDate);
        var good = kit.StoredGood(line, 3001, 5);

        var result = await kit.BookLineHandler().Handle(
            new BookRentLine(line.Id.Value, line.Version, RentMoveType.Return, 3m, ValueDate, null),
            CancellationToken.None);

        StorageTestKit.RuleOf(result).Should().Be(RentalRules.QuantityExceedsBalance);
        line.ReturnedQuantity.Should().Be(0m);
        good.IsStored.Should().BeTrue();
        kit.JournalAdded.Should().BeEmpty();
    }

    [Fact]
    public async Task Book_on_a_line_of_a_deleted_dossier_rejects_store_in_but_allows_removal()
    {
        // R-KL-10 (Nachprüfung KS Punkt 4): keine Einlagerung mehr; die Auslagerung bleibt möglich.
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        StorageTestKit.Deliver(line, 2m, ValueDate);
        kit.Dossiers[0] = kit.Dossiers[0] with { IsDeleted = true };

        var storeIn = await kit.BookLineHandler().Handle(
            new BookRentLine(line.Id.Value, line.Version, RentMoveType.Delivery, 1m, ValueDate, null),
            CancellationToken.None);
        var removal = await kit.BookLineHandler().Handle(
            new BookRentLine(line.Id.Value, line.Version, RentMoveType.Return, 1m, ValueDate, null),
            CancellationToken.None);

        StorageTestKit.RuleOf(storeIn).Should().Be(StorageRuleNames.DossierDeleted);
        removal.IsSuccess.Should().BeTrue();
        line.Quantity.Should().Be(2m);
        line.ReturnedQuantity.Should().Be(1m);
    }

    [Fact]
    public async Task Book_on_a_closed_line_is_rejected()
    {
        // F-KL-06: geschlossene Zeilen nahmen Buchungen an.
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        line.Close(RentCloseReason.Manual, StorageSamples.Now);

        var result = await kit.BookLineHandler().Handle(
            new BookRentLine(line.Id.Value, line.Version, RentMoveType.Delivery, 1m, ValueDate, null),
            CancellationToken.None);

        StorageTestKit.RuleOf(result).Should().Be(RentalRules.LineClosed);
        line.Quantity.Should().Be(0m);
    }

    [Fact]
    public async Task Full_return_removes_all_stored_goods_of_the_line_with_journal_and_occupancy()
    {
        // R-KL-16, R-KL-19: ganz zurückgebucht → Güter an Lager ganz auslagern, alte Orte im selben Befehl.
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        StorageTestKit.Deliver(line, 2m, ValueDate);
        var first = kit.StoredGood(line, 3001, 5, 2m, StorageSamples.LocationA);
        var second = kit.StoredGood(line, 3002, 6, 1m, StorageSamples.LocationB);

        var result = await kit.BookLineHandler().Handle(
            new BookRentLine(line.Id.Value, line.Version, RentMoveType.Return, 2m, ValueDate, "Abholung"),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        first.IsStored.Should().BeFalse();
        second.IsStored.Should().BeFalse();
        kit.JournalAdded.Should().HaveCount(2);
        kit.JournalAdded.Should().OnlyContain(entry =>
            entry.Movement == (int)GoodsMovement.Remove && entry.OrderId == kit.Order.Id && entry.ValueDate == ValueDate && entry.UserId == StorageSamples.UserId);
        kit.JournalAdded.Select(entry => entry.Text).Should().Contain("Auslagerung für Kunde: Sofa Abholung");
        kit.JournalAdded.Single(entry => entry.GoodId == first.Id).Quantity.Should().Be(2m);
        kit.OccupancyCalls.Should().ContainSingle().Which.Should().BeEquivalentTo([StorageSamples.LocationA, StorageSamples.LocationB]);
    }

    [Fact]
    public async Task Partial_return_leaves_the_goods_in_place()
    {
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        StorageTestKit.Deliver(line, 3m, ValueDate);
        var good = kit.StoredGood(line, 3001, 5);

        var result = await kit.BookLineHandler().Handle(
            new BookRentLine(line.Id.Value, line.Version, RentMoveType.Return, 1m, ValueDate, null),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        line.Balance.Should().Be(2m);
        good.IsStored.Should().BeTrue();
        kit.OccupancyCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task Book_checks_version_account_kind_and_department()
    {
        var kit = new StorageTestKit();
        var line = kit.AddLine();

        var stale = await kit.BookLineHandler().Handle(
            new BookRentLine(line.Id.Value, line.Version + 1, RentMoveType.Delivery, 1m, ValueDate, null),
            CancellationToken.None);
        stale.Errors.Should().ContainSingle(error => error is ConflictError);

        var rentLine = kit.AddLine(kind: RentAccountKind.Rent);
        var wrongKind = await kit.BookLineHandler().Handle(
            new BookRentLine(rentLine.Id.Value, rentLine.Version, RentMoveType.Delivery, 1m, ValueDate, null),
            CancellationToken.None);
        wrongKind.Errors.Should().ContainSingle(error => error is NotFoundError);

        var foreignLine = kit.AddLine(departmentId: StorageTestKit.OtherDepartmentId);
        var foreign = await kit.BookLineHandler().Handle(
            new BookRentLine(foreignLine.Id.Value, foreignLine.Version, RentMoveType.Delivery, 1m, ValueDate, null),
            CancellationToken.None);
        foreign.Errors.Should().ContainSingle(error => error is NotFoundError);
    }

    [Fact]
    public async Task Close_and_reopen_ignore_the_balance_and_reject_the_wrong_state()
    {
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        StorageTestKit.Deliver(line, 2m, ValueDate);

        var close = await kit.CloseHandler().Handle(new SetRentLineClosed(line.Id.Value, line.Version, true), CancellationToken.None);
        close.IsSuccess.Should().BeTrue();
        line.IsClosed.Should().BeTrue();
        line.ClosedReason.Should().Be(RentCloseReason.Manual);
        line.ClosedByInvoiceId.Should().BeNull();

        var closeAgain = await kit.CloseHandler().Handle(new SetRentLineClosed(line.Id.Value, line.Version, true), CancellationToken.None);
        StorageTestKit.RuleOf(closeAgain).Should().Be(RentalRules.LineClosed);

        var reopen = await kit.CloseHandler().Handle(new SetRentLineClosed(line.Id.Value, line.Version, false), CancellationToken.None);
        reopen.IsSuccess.Should().BeTrue();
        line.IsClosed.Should().BeFalse();

        var reopenAgain = await kit.CloseHandler().Handle(new SetRentLineClosed(line.Id.Value, line.Version, false), CancellationToken.None);
        StorageTestKit.RuleOf(reopenAgain).Should().Be(RentalRules.LineNotClosed);
    }

    [Fact]
    public void Validators_reject_wrong_quantities_and_missing_dates()
    {
        var validator = new BookRentLineValidator();
        validator.Validate(new BookRentLine(Guid.NewGuid(), 0, RentMoveType.Delivery, 0m, ValueDate, null)).IsValid.Should().BeFalse();
        validator.Validate(new BookRentLine(Guid.NewGuid(), 0, RentMoveType.Delivery, 1.005m, ValueDate, null)).IsValid.Should().BeFalse();
        validator.Validate(new BookRentLine(Guid.NewGuid(), 0, (RentMoveType)9, 1m, ValueDate, null)).IsValid.Should().BeFalse();
        validator.Validate(new BookRentLine(Guid.NewGuid(), 0, RentMoveType.Return, 1m, default, null)).IsValid.Should().BeFalse();
        validator.Validate(new BookRentLine(Guid.NewGuid(), 0, RentMoveType.Return, 1.25m, ValueDate, "Text")).IsValid.Should().BeTrue();
        new OpenStorageAccountValidator().Validate(new OpenStorageAccount(Guid.Empty)).IsValid.Should().BeFalse();
    }
}
