using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common.Ports;
using Helios.Modules.Warehouse.Application.CustomerStorage.Storage;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Tests.CustomerStorage.Domain;
using Helios.Shared.Application.Errors;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.CustomerStorage.Storage;

/// <summary>Suche, Auftrag, Journale, Auswahl und Fähigkeiten der Maske «Kundenlager» (Paket KS).</summary>
public sealed class StorageQueryTests
{
    private static StorageOrderSearch Criteria(
        Guid? departmentId = null,
        long? invoiceFrom = null,
        long? invoiceTo = null,
        Guid? dossierId = null,
        string? owner = null,
        int? goodNumber = null,
        IReadOnlyList<Guid>? customerIds = null,
        string? title = null) =>
        new(departmentId, null, null, null, null, null, title, invoiceFrom, invoiceTo, dossierId, null, null, owner, goodNumber, customerIds);

    [Fact]
    public async Task Search_forces_the_own_department_for_non_administrators_and_maps_names()
    {
        var kit = new StorageTestKit();

        var result = await kit.SearchHandler().Handle(
            new SearchStorageOrders(Criteria(departmentId: StorageTestKit.OtherDepartmentId, title: "  Lager "), 1, 25),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        kit.SearchCriteria.Should().ContainSingle().Which.DepartmentId.Should().Be(StorageTestKit.DepartmentId);
        kit.SearchCriteria[0].Title.Should().Be("Lager");
        var row = result.Value.Items.Should().ContainSingle().Subject;
        row.CustomerName.Should().Be("Muster AG");
        row.DossierNumber.Should().Be(4711);
        row.IsDossierInactive.Should().BeFalse();

        var admin = new StorageTestKit();
        await admin.SearchHandler(StorageTestKit.Administrator()).Handle(
            new SearchStorageOrders(Criteria(departmentId: StorageTestKit.OtherDepartmentId), 1, 25),
            CancellationToken.None);
        admin.SearchCriteria[0].DepartmentId.Should().Be(StorageTestKit.OtherDepartmentId);
    }

    [Fact]
    public async Task Search_marks_inactive_dossiers()
    {
        // A-KL-23
        var kit = new StorageTestKit();
        kit.Dossiers[0] = kit.Dossiers[0] with { IsActive = false };

        var result = await kit.SearchHandler().Handle(new SearchStorageOrders(Criteria(), 1, 25), CancellationToken.None);

        result.Value.Items.Should().ContainSingle().Which.IsDossierInactive.Should().BeTrue();
    }

    [Fact]
    public async Task Search_by_invoice_number_passes_dossiers_and_drops_deleted_ones()
    {
        var kit = new StorageTestKit();
        var deleted = Guid.NewGuid();
        kit.Dossiers.Add(new(deleted, 4712, "alt", StorageTestKit.DepartmentId, null, null, null, false, false, false, true));
        kit.Invoices.FindDossierIdsByInvoiceNumberAsync(Arg.Any<long?>(), Arg.Any<long?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<Guid>>([StorageTestKit.DossierId, deleted])));

        var result = await kit.SearchHandler().Handle(new SearchStorageOrders(Criteria(invoiceFrom: 9000), 1, 25), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await kit.Invoices.Received(1).FindDossierIdsByInvoiceNumberAsync(9000, 9000, StorageLimits.MaxDossierIds + 1, Arg.Any<CancellationToken>());
        kit.SearchCriteria[0].DossierIds.Should().BeEquivalentTo([StorageTestKit.DossierId]);
    }

    [Fact]
    public async Task Search_by_invoice_number_with_too_many_dossiers_fails_and_unknown_numbers_give_an_empty_page()
    {
        var kit = new StorageTestKit();
        kit.Invoices.FindDossierIdsByInvoiceNumberAsync(Arg.Any<long?>(), Arg.Any<long?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<Guid>>([.. Enumerable.Range(0, 201).Select(_ => Guid.NewGuid())])));

        var tooMany = await kit.SearchHandler().Handle(new SearchStorageOrders(Criteria(invoiceFrom: 1, invoiceTo: 99999), 1, 25), CancellationToken.None);
        StorageTestKit.RuleOf(tooMany).Should().Be(CustomerStorageRuleNames.TooManyHits);

        kit.Invoices.FindDossierIdsByInvoiceNumberAsync(Arg.Any<long?>(), Arg.Any<long?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<Guid>>([])));
        var none = await kit.SearchHandler().Handle(new SearchStorageOrders(Criteria(invoiceTo: 5), 1, 25), CancellationToken.None);
        none.Value.Items.Should().BeEmpty();
        none.Value.TotalCount.Should().Be(0);
        kit.SearchCriteria.Should().BeEmpty();
    }

    [Fact]
    public async Task Search_without_invoice_port_fails_only_when_an_invoice_number_is_given()
    {
        var kit = new StorageTestKit();
        kit.Invoices.IsAvailable.Returns(false);

        (await kit.SearchHandler().Handle(new SearchStorageOrders(Criteria(), 1, 25), CancellationToken.None)).IsSuccess.Should().BeTrue();
        var withInvoice = await kit.SearchHandler().Handle(new SearchStorageOrders(Criteria(invoiceFrom: 3), 1, 25), CancellationToken.None);
        withInvoice.IsFailed.Should().BeTrue();
    }

    [Fact]
    public async Task Search_by_owner_and_good_number_restricts_the_orders_and_caps_the_hits()
    {
        var kit = new StorageTestKit();
        kit.Store.OrderIdsByGoods.Add(kit.Order.Id);

        var result = await kit.SearchHandler().Handle(new SearchStorageOrders(Criteria(owner: " Muster ", goodNumber: 3001), 1, 25), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        kit.Store.GoodsSearches.Should().ContainSingle().Which.Should().Be(("Muster", (int?)3001, StorageLimits.MaxGoodsOrderIds + 1));
        kit.SearchCriteria[0].OrderIds.Should().BeEquivalentTo([kit.Order.Id]);

        kit.Store.OrderIdsByGoods.AddRange(Enumerable.Range(0, 600).Select(_ => Guid.NewGuid()));
        var tooMany = await kit.SearchHandler().Handle(new SearchStorageOrders(Criteria(owner: "M"), 1, 25), CancellationToken.None);
        StorageTestKit.RuleOf(tooMany).Should().Be(CustomerStorageRuleNames.TooManyHits);
    }

    [Fact]
    public async Task Search_needs_the_view_right_and_the_order_port()
    {
        var kit = new StorageTestKit();
        (await kit.SearchHandler(StorageTestKit.User()).Handle(new SearchStorageOrders(Criteria(), 1, 25), CancellationToken.None))
            .Errors.Should().ContainSingle(error => error is ForbiddenError);

        kit.Orders.IsAvailable.Returns(false);
        (await kit.SearchHandler().Handle(new SearchStorageOrders(Criteria(), 1, 25), CancellationToken.None)).IsFailed.Should().BeTrue();
        new SearchStorageOrdersValidator().Validate(new SearchStorageOrders(Criteria(owner: new string('x', 201)), 1, 25)).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Get_order_reads_without_writing_and_shows_stored_values()
    {
        // F-KL-01: Öffnen schreibt nie; F-KL-02: gezeigt wird der gespeicherte Wert; fehlende Zeilen werden gezählt.
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        kit.Store.LinkedPositions.Add(StorageTestKit.PositionId);
        kit.Positions.Add(StorageTestKit.NewPosition(Guid.NewGuid(), kit.Order.Id, 2, StorageTestKit.ItemId));
        var late = kit.StoredGood(line, 3002, 9);
        var early = kit.StoredGood(line, 3001, 4);

        var result = await kit.GetHandler().Handle(new GetStorageOrder(kit.Order.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var dto = result.Value;
        dto.Header.CustomerName.Should().Be("Muster AG");
        dto.Header.Address.Should().Be("Muster AG, Bahnhofstrasse 1, 8001 Zürich");
        dto.Header.DossierNumber.Should().Be(4711);
        var lineDto = dto.Lines.Should().ContainSingle().Subject;
        lineDto.Quantity.Should().Be(0m);
        lineDto.EnteredOn.Should().BeNull();
        lineDto.ItemName.Should().Be("Lagermiete m3");
        dto.Goods.Select(good => good.Id).Should().Equal(early.Id.Value, late.Id.Value);
        dto.Goods[0].LocationPath.Should().Be("Zürich/EG/F01");
        dto.MissingLineCount.Should().Be(1);
        dto.CanEdit.Should().BeFalse();
        kit.AddedLines.Should().BeEmpty();
        kit.AddedAccounts.Should().BeEmpty();
        kit.AddedLinks.Should().BeEmpty();
    }

    [Fact]
    public async Task Get_order_hides_deleted_and_foreign_orders()
    {
        var kit = new StorageTestKit();
        var deleted = StorageTestKit.NewOrder(Guid.NewGuid(), 300_000_03, StorageTestKit.DepartmentId, StorageSamples.CustomerId, isDeleted: true);
        var foreign = StorageTestKit.NewOrder(Guid.NewGuid(), 300_000_04, StorageTestKit.OtherDepartmentId, StorageSamples.CustomerId);
        kit.OrderList.Add(deleted);
        kit.OrderList.Add(foreign);

        (await kit.GetHandler().Handle(new GetStorageOrder(deleted.Id), CancellationToken.None)).Errors.Should().ContainSingle(error => error is NotFoundError);
        (await kit.GetHandler().Handle(new GetStorageOrder(foreign.Id), CancellationToken.None)).Errors.Should().ContainSingle(error => error is NotFoundError);
        (await kit.GetHandler(StorageTestKit.Administrator()).Handle(new GetStorageOrder(foreign.Id), CancellationToken.None)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Rent_journal_lists_the_entries_of_the_order_lines_newest_value_date_first()
    {
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        kit.Store.RentEntries.Add(StorageTestKit.Deliver(line, 2m, new DateOnly(2026, 11, 3)));
        kit.Store.RentEntries.Add(StorageTestKit.Deliver(line, 1m, new DateOnly(2026, 11, 10)));

        var result = await kit.RentJournalHandler().Handle(new ListStorageRentJournal(kit.Order.Id, 1, 25), CancellationToken.None);

        result.Value.TotalCount.Should().Be(2);
        result.Value.Items.Select(row => row.ValueDate).Should().Equal(new DateOnly(2026, 11, 10), new DateOnly(2026, 11, 3));
        result.Value.Items[0].ItemNumber.Should().Be("LM-01");
        result.Value.Items[0].MoveType.Should().Be(RentMoveType.Delivery);
    }

    [Fact]
    public async Task Goods_journal_shows_paths_and_the_order_number_of_each_entry()
    {
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        var good = kit.NewGood(3001, 7);
        var placed = good.Place(StorageSamples.LocationA, line.Id, StorageSamples.Day);
        var otherOrder = StorageTestKit.NewOrder(Guid.NewGuid(), 300_000_07, StorageTestKit.DepartmentId, StorageSamples.CustomerId);
        kit.OrderList.Add(otherOrder);
        kit.Store.GoodsEntries.Add(GoodsJournalEntry.Record(good, otherOrder.Id, placed, "Einlagerung: Sofa", StorageSamples.Day, StorageSamples.Now, null));
        var moved = good.Place(StorageSamples.LocationB, line.Id, StorageSamples.Day);
        kit.Store.GoodsEntries.Add(GoodsJournalEntry.Record(good, kit.Order.Id, moved, "Umlagerung: Sofa", StorageSamples.Day, StorageSamples.Now.AddMinutes(5), null));

        var result = await kit.GoodsJournalHandler().Handle(new ListStorageGoodsJournal(kit.Order.Id, 1, 25), CancellationToken.None);

        result.Value.TotalCount.Should().Be(2);
        var newest = result.Value.Items[0];
        newest.Movement.Should().Be((int)GoodsMovement.Relocate);
        newest.FromPath.Should().Be("Zürich/EG/F01");
        newest.ToPath.Should().Be("Zürich/EG/F02");
        newest.OrderNumber.Should().Be(kit.Order.Number);
        result.Value.Items[1].OrderNumber.Should().Be(300_000_07);
        result.Value.Items[1].GoodDescription.Should().Be("Sofa");
    }

    [Fact]
    public async Task Selectable_goods_are_the_customers_goods_without_location()
    {
        var kit = new StorageTestKit();
        var line = kit.AddLine();
        var loose = kit.NewGood(3001, 7, 2m);
        kit.StoredGood(line, 3002, 8);
        kit.NewGood(3003, 9, customerId: StorageSamples.OtherCustomerId);

        var result = await kit.SelectableHandler().Handle(new ListSelectableGoods(kit.Order.Id, "  sofa ", 1, 25), CancellationToken.None);

        result.Value.Items.Should().ContainSingle().Which.Id.Should().Be(loose.Id.Value);
        kit.Store.LastSelection.Should().Be((StorageSamples.CustomerId, "sofa", 1, 25));
    }

    [Fact]
    public async Task Selectable_goods_search_matches_description_owner_and_numbers_and_pages()
    {
        // Nachprüfung KS Punkt 8: die Suche der «Auswahl» auf dem Server (R-KL-20), Treffer nach Etiketten-Nr.
        var kit = new StorageTestKit();
        var sofa = kit.NewGood(3001, 7, description: "Sofa grün");
        var chest = kit.NewGood(3002, 3, description: "Kommode");
        var box = kit.NewGood(3015, 12, description: "Kiste");
        kit.NewGood(3004, 15, 0m, description: "Sofa leer");
        chest.Update(new CustomerGoodData("Kommode", string.Empty, "Frau Beispiel", 3, 1m, 0m, null));

        var byText = await kit.SelectableHandler().Handle(new ListSelectableGoods(kit.Order.Id, "SOFA", 1, 25), CancellationToken.None);
        var byOwner = await kit.SelectableHandler().Handle(new ListSelectableGoods(kit.Order.Id, "beispiel", 1, 25), CancellationToken.None);
        var byNumber = await kit.SelectableHandler().Handle(new ListSelectableGoods(kit.Order.Id, " 12 ", 1, 25), CancellationToken.None);
        var blank = await kit.SelectableHandler().Handle(new ListSelectableGoods(kit.Order.Id, "   ", 2, 2), CancellationToken.None);

        byText.Value.Items.Select(item => item.Id).Should().Equal(sofa.Id.Value);
        byOwner.Value.Items.Select(item => item.Id).Should().Equal(chest.Id.Value);
        byNumber.Value.Items.Select(item => item.Id).Should().Equal(box.Id.Value);
        kit.Store.LastSelection.Should().Be((StorageSamples.CustomerId, (string?)null, 2, 2));
        blank.Value.TotalCount.Should().Be(3);
        blank.Value.Items.Select(item => item.Id).Should().Equal(box.Id.Value);
    }

    [Fact]
    public async Task Capabilities_report_the_ports_and_need_only_a_sign_in()
    {
        var kit = new StorageTestKit();
        kit.Invoices.IsAvailable.Returns(false);

        var result = await kit.CapabilitiesHandler(StorageTestKit.User()).Handle(new GetCustomerStorageCapabilities(), CancellationToken.None);

        result.Value.Should().Be(new CustomerStorageCapabilitiesDto(true, true, false, true));
    }

    [Fact]
    public void Unavailable_ports_fail_with_their_names()
    {
        var unavailable = new UnavailableCustomerStorageOrderDirectory();
        unavailable.IsAvailable.Should().BeFalse();
        StorageErrors.OrdersUnavailable().Message.Should().NotBeNullOrEmpty();
        StorageErrors.InvoicesUnavailable().Message.Should().NotBeNullOrEmpty();
    }
}
