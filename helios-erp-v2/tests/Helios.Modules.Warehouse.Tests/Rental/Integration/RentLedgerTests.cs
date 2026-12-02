using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Integration;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Shared.Application.Errors;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Rental.Integration;

public sealed class RentLedgerTests
{
    private readonly RentTestDatabase _database = new();
    private readonly RentTestOrders _orders = new();
    private readonly RentTestItems _items = new();
    private readonly IWarehouseNames _names = Substitute.For<IWarehouseNames>();
    private readonly RentTestClock _clock = new();
    private readonly Guid _orderId = Guid.NewGuid();
    private readonly Guid _customerId = Guid.NewGuid();
    private readonly Guid _dossierId = Guid.NewGuid();
    private readonly RentTaskReference _task;
    private readonly WarehouseItem _rentItem;

    public RentLedgerTests()
    {
        _task = RentTestData.TaskRef(_orderId, _customerId, _dossierId);
        _orders.Tasks[_task.TaskId] = _task;
        _rentItem = _items.Add(RentLineRules.RentGroupType);
        _names.IsAvailable.Returns(true);
        _names.GetDossiersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<IReadOnlyCollection<Guid>>()
                .Where(id => id == _dossierId)
                .Select(id => new WarehouseDossier(id, 300_777, "Dossier", RentTestData.DepartmentId, null, _customerId, null, true, true, false, false))
                .ToList());
    }

    [Fact]
    public async Task Lieferung_legt_Konto_und_Position_an_und_bucht_mit_der_Id_der_Bewegung()
    {
        var movement = Delivery(3m);

        var outcome = await RecordSingleAsync(movement);

        outcome.Applied.Should().BeTrue();
        outcome.Rule.Should().BeNull();
        var account = _database.Pending.OfType<RentAccount>().Single();
        account.CustomerId.Should().Be(_customerId);
        account.Kind.Should().Be(RentAccountKind.Rent);
        var line = _database.Pending.OfType<RentAccountLine>().Single();
        outcome.RentAccountLineIds.Should().Equal(line.Id.Value);
        line.AccountId.Should().Be(account.Id);
        line.Quantity.Should().Be(3m);
        line.PositionId.Should().Be(movement.PositionId);
        line.DossierNumber.Should().Be(300_777);
        line.OrderNumber.Should().Be(4711);
        var entry = line.Entries.Single();
        entry.Id.Should().Be(RentDeterministicIds.MovementEntry(movement.MovementId, line.Id));
        entry.MovementId.Should().Be(movement.MovementId);
        entry.Source.Should().Be(RentEntrySource.Warehouse);
        entry.Text.Should().Be("Lieferung");
        entry.ValueDate.Should().Be(movement.ValueDate);
    }

    [Fact]
    public async Task Zweite_Lieferung_derselben_Etappe_erhoeht_dieselbe_Position()
    {
        await RecordSingleAsync(Delivery(3m));
        _database.Save();

        var outcome = await RecordSingleAsync(Delivery(2m, text: "Nachlieferung"));

        _database.Pending.Should().BeEmpty();
        var line = _database.Lines.Single();
        outcome.RentAccountLineIds.Should().Equal(line.Id.Value);
        line.Quantity.Should().Be(5m);
        line.Entries.Should().HaveCount(2);
        line.Entries.Last().Text.Should().Be("Lieferung: Nachlieferung");
    }

    [Fact]
    public async Task Verkaufsartikel_und_Lagermiete_gehoeren_nicht_ins_Mietkonto()
    {
        var saleItem = _items.Add(1);
        var storageRent = _items.Add(RentLineRules.RentGroupType, isWarehouseRent: true);

        var result = await Ledger().RecordAsync([Delivery(1m, itemId: saleItem.Id), Delivery(1m, itemId: storageRent.Id)], CancellationToken.None);

        result.Value.Should().OnlyContain(outcome => !outcome.Applied && outcome.Rule == null && outcome.RentAccountLineIds.Count == 0);
        _database.Pending.Should().BeEmpty();
    }

    [Fact]
    public async Task Hilfsmaterial_gehoert_ins_Mietkonto_aber_nur_mit_Auftragsposition()
    {
        var helper = _items.Add(RentLineRules.HelperGroupType);

        var result = await Ledger().RecordAsync(
            [Delivery(1m, itemId: helper.Id), Delivery(1m, itemId: helper.Id) with { PositionId = null }],
            CancellationToken.None);

        result.Value[0].Applied.Should().BeTrue();
        result.Value[1].Should().Match<RentLedgerOutcome>(outcome => !outcome.Applied && outcome.Rule == null);
        _database.Pending.OfType<RentAccountLine>().Single().Quantity.Should().Be(1m);
    }

    [Fact]
    public async Task Wiederholte_Bewegung_aendert_nichts_und_meldet_die_Position()
    {
        var movement = Delivery(3m);
        await RecordSingleAsync(movement);
        _database.Save();
        var line = _database.Lines.Single();

        var outcome = await RecordSingleAsync(movement);

        outcome.Applied.Should().BeFalse();
        outcome.Rule.Should().BeNull();
        outcome.RentAccountLineIds.Should().Equal(line.Id.Value);
        line.Quantity.Should().Be(3m);
        _database.Pending.Should().BeEmpty();
    }

    [Fact]
    public async Task Dieselbe_Bewegung_zweimal_im_selben_Aufruf_bucht_einmal()
    {
        var movement = Delivery(3m);

        var result = await Ledger().RecordAsync([movement, movement], CancellationToken.None);

        result.Value[0].Applied.Should().BeTrue();
        result.Value[1].Applied.Should().BeFalse();
        result.Value[1].RentAccountLineIds.Should().Equal(result.Value[0].RentAccountLineIds);
        _database.Pending.OfType<RentAccountLine>().Single().Quantity.Should().Be(3m);
    }

    [Fact]
    public async Task Wiederholung_nach_dem_naechtlichen_Schliessen_bucht_nicht_auf_eine_neue_Position()
    {
        var movement = Delivery(3m);
        await RecordSingleAsync(movement);
        _database.Save();
        var line = _database.Lines.Single();
        line.AutoReturn(new DateOnly(2026, 11, 4), _clock.UtcNow);

        var outcome = await RecordSingleAsync(movement);

        outcome.Applied.Should().BeFalse();
        outcome.RentAccountLineIds.Should().Equal(line.Id.Value);
        _database.Pending.Should().BeEmpty();
    }

    [Fact]
    public async Task Berichtigung_R05_Lieferung_auf_geschlossene_Position_legt_eine_neue_Position_an()
    {
        var account = _database.Account(_customerId);
        var closed = RentTestData.Line(_database, account, _task, _rentItem, 2m, new DateOnly(2026, 11, 1));
        closed.AutoReturn(new DateOnly(2026, 11, 2), _clock.UtcNow);

        var outcome = await RecordSingleAsync(Delivery(4m));

        outcome.Applied.Should().BeTrue();
        var added = _database.Pending.OfType<RentAccountLine>().Single();
        outcome.RentAccountLineIds.Should().Equal(added.Id.Value);
        added.AccountId.Should().Be(account.Id);
        added.Quantity.Should().Be(4m);
        closed.Quantity.Should().Be(2m);
        closed.IsClosed.Should().BeTrue();
        _database.Pending.OfType<RentAccount>().Should().BeEmpty();
    }

    [Fact]
    public async Task Ruecknahme_verteilt_auf_die_aeltesten_offenen_Positionen()
    {
        var account = _database.Account(_customerId);
        var otherTask = RentTestData.TaskRef(_orderId, _customerId, _dossierId, taskNumber: 2);
        var older = RentTestData.Line(_database, account, _task, _rentItem, 2m, new DateOnly(2026, 11, 1));
        var newer = RentTestData.Line(_database, account, otherTask, _rentItem, 3m, new DateOnly(2026, 11, 5));

        var outcome = await RecordSingleAsync(Return(4m));

        outcome.Applied.Should().BeTrue();
        outcome.RentAccountLineIds.Should().Equal(older.Id.Value, newer.Id.Value);
        older.Balance.Should().Be(0m);
        newer.Balance.Should().Be(1m);
        older.Entries.Last().Text.Should().Be("Rücknahme");
        older.Entries.Last().Id.Should().Be(RentDeterministicIds.MovementEntry(outcome.MovementId, older.Id));
        older.IsClosed.Should().BeFalse();
    }

    [Fact]
    public async Task Berichtigung_R03_ein_Rest_ohne_offene_Position_wird_uebergangen_statt_abgelehnt()
    {
        var account = _database.Account(_customerId);
        var line = RentTestData.Line(_database, account, _task, _rentItem, 2m, new DateOnly(2026, 11, 1));

        var outcome = await RecordSingleAsync(Return(5m));

        outcome.Applied.Should().BeTrue();
        outcome.Rule.Should().BeNull();
        line.Balance.Should().Be(0m);
        line.ReturnedQuantity.Should().Be(2m);
    }

    [Fact]
    public async Task Ruecknahme_eines_in_der_Nacht_geschlossenen_Artikels_wird_nicht_abgelehnt()
    {
        var account = _database.Account(_customerId);
        var line = RentTestData.Line(_database, account, _task, _rentItem, 2m, new DateOnly(2026, 11, 1));
        line.AutoReturn(new DateOnly(2026, 11, 2), _clock.UtcNow);

        var outcome = await RecordSingleAsync(Return(2m));

        outcome.Should().Match<RentLedgerOutcome>(o => !o.Applied && o.Rule == null && o.RentAccountLineIds.Count == 0);
        line.Entries.Should().HaveCount(2);
    }

    [Fact]
    public async Task Ruecknahme_beachtet_nur_Konten_der_Art_Miete()
    {
        var storage = _database.Account(_customerId, RentAccountKind.CustomerStorage);
        var line = RentTestData.Line(_database, storage, _task, _rentItem, 2m, new DateOnly(2026, 11, 1));

        var outcome = await RecordSingleAsync(Return(1m));

        outcome.Applied.Should().BeFalse();
        line.Balance.Should().Be(2m);
    }

    [Fact]
    public async Task Lieferung_und_Ruecknahme_im_selben_Aufruf_treffen_die_neue_Position()
    {
        var result = await Ledger().RecordAsync([Delivery(3m), Return(1m)], CancellationToken.None);

        result.Value.Should().OnlyContain(outcome => outcome.Applied);
        var line = _database.Pending.OfType<RentAccountLine>().Single();
        line.Balance.Should().Be(2m);
        result.Value[1].RentAccountLineIds.Should().Equal(line.Id.Value);
    }

    [Fact]
    public async Task Ohne_Valuta_gilt_heute()
    {
        await RecordSingleAsync(Delivery(1m) with { ValueDate = default });

        _database.Pending.OfType<RentAccountLine>().Single().Entries.Single().ValueDate.Should().Be(_clock.Today);
    }

    [Fact]
    public async Task Ohne_Auftrag_scheitert_die_Buchung()
    {
        _orders.IsAvailable = false;

        var result = await Ledger().RecordAsync([Return(1m)], CancellationToken.None);

        RuleOf(result).Should().Be("integration.rent_order_directory.unavailable");
    }

    [Fact]
    public async Task Ohne_Artikelstamm_scheitert_nur_eine_Buchung_mit_Lieferung()
    {
        _items.IsAvailable = false;

        var withDelivery = await Ledger().RecordAsync([Delivery(1m)], CancellationToken.None);
        var onlyReturns = await Ledger().RecordAsync([Return(1m)], CancellationToken.None);

        RuleOf(withDelivery).Should().Be("integration.warehouse_item_catalog.unavailable");
        onlyReturns.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Ablehnungen_nennen_die_Regel()
    {
        var foreignTask = RentTestData.TaskRef(Guid.NewGuid(), _customerId);
        _orders.Tasks[foreignTask.TaskId] = foreignTask;
        var noCustomer = RentTestData.TaskRef(_orderId, null);
        _orders.Tasks[noCustomer.TaskId] = noCustomer;

        var result = await Ledger().RecordAsync(
            [
                Delivery(0m),
                Delivery(1.234m),
                Return(-1m),
                Delivery(1m) with { TaskId = null },
                Delivery(1m, taskId: Guid.NewGuid()),
                Delivery(1m, taskId: foreignTask.TaskId),
                Delivery(1m, taskId: noCustomer.TaskId),
                Delivery(1m, itemId: Guid.NewGuid()),
                Delivery(1m) with { MovementId = Guid.Empty },
                Return(1m) with { MovementId = Guid.Empty },
            ],
            CancellationToken.None);

        result.Value.Select(outcome => outcome.Rule).Should().Equal(
            RentalRules.QuantityInvalid,
            RentalRules.QuantityInvalid,
            RentalRules.QuantityInvalid,
            RentLedgerRules.TaskMissing,
            RentLedgerRules.TaskUnknown,
            RentalRules.ReferenceMismatch,
            RentLedgerRules.CustomerMissing,
            RentLedgerRules.ItemUnknown,
            RentLedgerRules.MovementMissing,
            RentLedgerRules.MovementMissing);
        result.Value.Should().OnlyContain(outcome => !outcome.Applied);
        _database.Pending.Should().BeEmpty();
    }

    [Fact]
    public async Task Zwei_Bewegungen_ohne_Id_auf_derselben_Position_werden_beide_abgelehnt()
    {
        var account = _database.Account(_customerId);
        var line = RentTestData.Line(_database, account, _task, _rentItem, 5m, new DateOnly(2026, 11, 1));

        var result = await Ledger().RecordAsync(
            [Return(1m) with { MovementId = Guid.Empty }, Return(1m) with { MovementId = Guid.Empty }],
            CancellationToken.None);

        result.Value.Should().OnlyContain(outcome => !outcome.Applied && outcome.Rule == RentLedgerRules.MovementMissing);
        line.Balance.Should().Be(5m);
    }

    [Fact]
    public async Task Zweiter_Aufruf_nach_verworfener_Speicherung_bucht_erneut()
    {
        var ledger = Ledger();
        var movement = Delivery(3m);
        (await ledger.RecordAsync([movement], CancellationToken.None)).Value.Single().Applied.Should().BeTrue();
        _database.Pending.Clear(); // die Speicherung ist gescheitert und verworfen

        var outcome = (await ledger.RecordAsync([movement], CancellationToken.None)).Value.Single();

        outcome.Applied.Should().BeTrue();
        _database.Pending.OfType<RentAccount>().Should().ContainSingle();
        var line = _database.Pending.OfType<RentAccountLine>().Single();
        outcome.RentAccountLineIds.Should().Equal(line.Id.Value);
        line.Quantity.Should().Be(3m);
    }

    [Fact]
    public async Task Zweiter_Aufruf_nach_dem_Speichern_trifft_dieselbe_Position_und_erkennt_die_Wiederholung()
    {
        var ledger = Ledger();
        var first = Delivery(3m);
        await ledger.RecordAsync([first], CancellationToken.None);
        _database.Save();

        var result = await ledger.RecordAsync([first, Delivery(2m)], CancellationToken.None);

        var line = _database.Lines.Single();
        result.Value[0].Should().Match<RentLedgerOutcome>(outcome => !outcome.Applied && outcome.Rule == null);
        result.Value[0].RentAccountLineIds.Should().Equal(line.Id.Value);
        result.Value[1].Applied.Should().BeTrue();
        result.Value[1].RentAccountLineIds.Should().Equal(line.Id.Value);
        line.Quantity.Should().Be(5m);
        _database.Pending.Should().BeEmpty();
    }

    [Fact]
    public async Task Zwei_Aufrufe_vor_der_Speicherung_treffen_dasselbe_Konto_und_dieselbe_Position()
    {
        var ledger = Ledger();
        var first = Delivery(3m);
        await ledger.RecordAsync([first], CancellationToken.None);

        var result = await ledger.RecordAsync([Delivery(2m), first, Return(1m)], CancellationToken.None);

        _database.Pending.OfType<RentAccount>().Should().ContainSingle();
        var line = _database.Pending.OfType<RentAccountLine>().Single();
        result.Value.Select(outcome => outcome.Applied).Should().Equal(true, false, true);
        result.Value.Should().OnlyContain(outcome => outcome.RentAccountLineIds.SequenceEqual(new[] { line.Id.Value }));
        line.Quantity.Should().Be(5m);
        line.Balance.Should().Be(4m);
    }

    [Fact]
    public async Task Offene_Mietmengen_kommen_aus_der_Lesesicht()
    {
        var account = _database.Account(_customerId);
        var line = RentTestData.Line(_database, account, _task, _rentItem, 2m, new DateOnly(2026, 11, 1));

        var open = await Ledger().ListOpenAsync(_orderId, CancellationToken.None);
        var none = await Ledger().ListOpenAsync(Guid.Empty, CancellationToken.None);

        open.Should().ContainSingle().Which.Should().Be(
            new OpenRentQuantity(_orderId, _task.TaskId, line.PositionId, _rentItem.Id, line.Id.Value, 2m));
        none.Should().BeEmpty();
    }

    private static string? RuleOf<T>(Result<T> result)
    {
        result.IsFailed.Should().BeTrue();
        return result.Errors.OfType<BusinessRuleError>().Single().Metadata[BusinessRuleError.RuleMetadataKey] as string;
    }

    private RentLedger Ledger() =>
        new(new RentTestReadStore(_database), new RentTestAccounts(_database), new RentTestLines(_database), _orders, _items, _names, _clock);

    private async Task<RentLedgerOutcome> RecordSingleAsync(RentLedgerMovement movement)
    {
        var result = await Ledger().RecordAsync([movement], CancellationToken.None);
        result.IsSuccess.Should().BeTrue();
        return result.Value.Single();
    }

    private RentLedgerMovement Delivery(decimal quantity, Guid? itemId = null, Guid? taskId = null, string text = "") =>
        new(Guid.NewGuid(), false, _orderId, taskId ?? _task.TaskId, Guid.NewGuid(), itemId ?? _rentItem.Id, quantity, new DateOnly(2026, 11, 3), text);

    private RentLedgerMovement Return(decimal quantity) =>
        new(Guid.NewGuid(), true, _orderId, null, null, _rentItem.Id, quantity, new DateOnly(2026, 11, 10), string.Empty);
}
