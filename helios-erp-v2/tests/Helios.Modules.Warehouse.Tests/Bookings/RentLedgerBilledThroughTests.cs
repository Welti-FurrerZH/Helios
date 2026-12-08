using FluentAssertions;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Integration;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Modules.Warehouse.Tests.Rental.Integration;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Helios.Modules.Warehouse.Tests.Bookings;

/// <summary>
/// Hinweis «fakturiert bis» des Mietkontos an die Lagerbuchung (Nachzug zu Lager-Welle W3): Das Ergebnis
/// einer gebuchten Bewegung nennt «fakturiert bis» (R-31) der Position, wenn die Valuta davor liegt. Gebucht
/// wird immer (Vorausfakturierung, C-093).
/// </summary>
public sealed class RentLedgerBilledThroughTests
{
    private static readonly DateOnly Billed = new(2026, 11, 30);

    private readonly RentTestDatabase _database = new();
    private readonly RentTestOrders _orders = new();
    private readonly RentTestItems _items = new();
    private readonly IWarehouseNames _names = Substitute.For<IWarehouseNames>();
    private readonly IRentInvoicedPeriods _invoices = Substitute.For<IRentInvoicedPeriods>();
    private readonly RentTestClock _clock = new();
    private readonly Guid _orderId = Guid.NewGuid();
    private readonly Guid _customerId = Guid.NewGuid();
    private readonly Guid _dossierId = Guid.NewGuid();
    private readonly RentTaskReference _task;
    private readonly WarehouseItem _rentItem;

    public RentLedgerBilledThroughTests()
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
        _invoices.IsAvailable.Returns(true);
        _invoices.GetAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<RentLineBilling>>([]));
    }

    [Fact]
    public async Task Lieferung_mit_Valuta_vor_fakturiert_bis_wird_gebucht_und_nennt_das_Datum()
    {
        var line = await InvoicedLineAsync();

        var outcome = await RecordAsync(Delivery(2m, new DateOnly(2026, 11, 10)));

        outcome.Applied.Should().BeTrue("der Hinweis lehnt nichts ab");
        outcome.Rule.Should().BeNull();
        outcome.RentAccountLineIds.Should().Equal(line.Id.Value);
        outcome.BilledThrough.Should().Be(Billed);
        line.Quantity.Should().Be(5m);
    }

    [Theory]
    [InlineData(29, true)]
    [InlineData(30, false)]
    public async Task Nur_eine_Valuta_vor_fakturiert_bis_ergibt_den_Hinweis(int day, bool hinted)
    {
        await InvoicedLineAsync();

        var outcome = await RecordAsync(Delivery(1m, new DateOnly(2026, 11, day)));

        outcome.Applied.Should().BeTrue();
        outcome.BilledThrough.Should().Be(hinted ? Billed : null);
    }

    [Fact]
    public async Task Valuta_nach_fakturiert_bis_ergibt_keinen_Hinweis()
    {
        await InvoicedLineAsync();

        (await RecordAsync(Delivery(1m, new DateOnly(2026, 12, 1)))).BilledThrough.Should().BeNull();
    }

    [Fact]
    public async Task Ruecknahme_mit_Valuta_vor_fakturiert_bis_wird_gebucht_und_nennt_das_Datum()
    {
        var line = await InvoicedLineAsync();

        var outcome = await RecordAsync(Return(1m, new DateOnly(2026, 11, 20)));

        outcome.Applied.Should().BeTrue();
        outcome.RentAccountLineIds.Should().Equal(line.Id.Value);
        outcome.BilledThrough.Should().Be(Billed);
        line.Balance.Should().Be(2m);
    }

    [Fact]
    public async Task Eine_Position_ohne_Rechnung_ergibt_keinen_Hinweis()
    {
        var outcome = await RecordAsync(Delivery(3m, new DateOnly(2026, 11, 3)));

        outcome.Applied.Should().BeTrue();
        outcome.BilledThrough.Should().BeNull();
    }

    [Fact]
    public async Task Die_Rechnungen_zaehlen_mit_und_das_spaeteste_Datum_gilt()
    {
        var line = await InvoicedLineAsync();
        var draft = new DateOnly(2026, 12, 31);
        _invoices.GetAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<RentLineBilling>>([new RentLineBilling(line.Id.Value, draft, Guid.NewGuid(), false)]));

        // Valuta nach dem gemeldeten «bis» der Position, aber vor dem «bis» eines Rechnungsentwurfs (R-31).
        var outcome = await RecordAsync(Delivery(1m, new DateOnly(2026, 12, 10)));

        outcome.Applied.Should().BeTrue();
        outcome.BilledThrough.Should().Be(draft);
        await _invoices.Received(1).GetAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { line.Id.Value })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Laesst_sich_die_Rechnung_nicht_lesen_gilt_die_Position_und_die_Buchung_bleibt()
    {
        var line = await InvoicedLineAsync();
        _invoices.GetAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Rechnung nicht lesbar"));

        var early = await RecordAsync(Delivery(1m, new DateOnly(2026, 11, 10)));
        var late = await RecordAsync(Delivery(1m, new DateOnly(2026, 12, 10)));

        early.Applied.Should().BeTrue();
        early.BilledThrough.Should().Be(Billed);
        late.Applied.Should().BeTrue();
        late.BilledThrough.Should().BeNull();
        line.Quantity.Should().Be(5m);
    }

    [Fact]
    public async Task Ohne_angeschlossene_Rechnung_wird_der_Port_nicht_gerufen()
    {
        await InvoicedLineAsync();
        _invoices.IsAvailable.Returns(false);

        var outcome = await RecordAsync(Delivery(1m, new DateOnly(2026, 11, 10)));

        outcome.BilledThrough.Should().Be(Billed);
        await _invoices.DidNotReceiveWithAnyArgs().GetAsync(default!, default);
    }

    [Fact]
    public async Task Ohne_Port_zaehlen_die_Angaben_der_Position()
    {
        await InvoicedLineAsync();
        var ledger = new RentLedger(new RentTestReadStore(_database), new RentTestAccounts(_database), new RentTestLines(_database), _orders, _items, _names, _clock);

        var result = await ledger.RecordAsync([Delivery(1m, new DateOnly(2026, 11, 10))], CancellationToken.None);

        result.Value.Single().BilledThrough.Should().Be(Billed);
    }

    [Fact]
    public async Task Eine_wiederholte_Bewegung_traegt_keinen_Hinweis()
    {
        await InvoicedLineAsync();
        var movement = Delivery(1m, new DateOnly(2026, 11, 10));
        (await RecordAsync(movement)).BilledThrough.Should().Be(Billed);
        _database.Save();

        var repeated = await RecordAsync(movement);

        repeated.Applied.Should().BeFalse();
        repeated.BilledThrough.Should().BeNull("die Wiederholung bucht nichts; der Hinweis kam mit der ersten Antwort");
    }

    [Fact]
    public async Task Jede_Bewegung_eines_Aufrufs_erhaelt_ihren_eigenen_Hinweis()
    {
        await InvoicedLineAsync();

        var result = await Ledger().RecordAsync(
            [Delivery(1m, new DateOnly(2026, 11, 10)), Delivery(1m, new DateOnly(2026, 12, 5)), Return(1m, new DateOnly(2026, 11, 29))],
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(outcome => (outcome.Applied, outcome.BilledThrough)).Should().Equal(
            (true, Billed),
            (true, null),
            (true, Billed));
    }

    /// <summary>Position mit 3 Stück, fakturiert bis 30.11.2026 (gemeldet von der Rechnung).</summary>
    private async Task<RentAccountLine> InvoicedLineAsync()
    {
        (await RecordAsync(Delivery(3m, new DateOnly(2026, 11, 3)))).Applied.Should().BeTrue();
        _database.Save();
        var line = _database.Lines.Single();
        line.ConfirmInvoiced(Guid.NewGuid(), Billed, closes: false, _clock.UtcNow);
        _invoices.ClearReceivedCalls();
        return line;
    }

    private RentLedger Ledger() =>
        new(new RentTestReadStore(_database), new RentTestAccounts(_database), new RentTestLines(_database), _orders, _items, _names, _clock, _invoices);

    private async Task<RentLedgerOutcome> RecordAsync(RentLedgerMovement movement)
    {
        var result = await Ledger().RecordAsync([movement], CancellationToken.None);
        result.IsSuccess.Should().BeTrue();
        return result.Value.Single();
    }

    private RentLedgerMovement Delivery(decimal quantity, DateOnly valueDate) =>
        new(Guid.NewGuid(), false, _orderId, _task.TaskId, Guid.NewGuid(), _rentItem.Id, quantity, valueDate, string.Empty);

    private RentLedgerMovement Return(decimal quantity, DateOnly valueDate) =>
        new(Guid.NewGuid(), true, _orderId, null, null, _rentItem.Id, quantity, valueDate, string.Empty);
}
