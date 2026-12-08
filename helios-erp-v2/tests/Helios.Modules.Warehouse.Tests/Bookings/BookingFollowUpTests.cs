using FluentAssertions;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common.Bookings;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Tests.Structure;
using static Helios.Modules.Warehouse.Tests.Bookings.BookingFixture;

namespace Helios.Modules.Warehouse.Tests.Bookings;

/// <summary>
/// Nachzug zu Lager-Welle W3 im Buchungsweg: Hinweis bei Valuta vor «fakturiert bis» der Mietposition
/// (Vorausfakturierung, C-093) und Prüfung des übergebenen Auftrags gegen einen Arbeitsschritt ohne
/// vorgeschlagene Positionen (P-L1).
/// </summary>
public sealed class BookingFollowUpTests
{
    private readonly BookingFixture _fixture = new();

    // ---- Valuta vor «fakturiert bis» -------------------------------------------------------------

    [Fact]
    public async Task Lieferung_mit_Valuta_vor_fakturiert_bis_wird_gebucht_und_nennt_beide_Daten()
    {
        var bin = _fixture.BinA();
        var rent = _fixture.Item("Rollwagen", group: 3);
        _fixture.Stock.Put(bin, rent, 5m);
        var position = _fixture.Position(rent, group: 3, quantity: 2m);
        _fixture.Rent.BilledThrough = _ => new DateOnly(2026, 11, 30);

        var booked = (await _fixture.Book(BookingMode.Remove, Line(1, rent, 2m, source: bin, position: position))).ShouldBook();

        booked.MovementCount.Should().Be(1, "der Hinweis lehnt nichts ab");
        _fixture.Stock.QuantityAt(bin, rent).Should().Be(3m);
        _fixture.Rent.Recorded.Should().ContainSingle();
        var hint = booked.Warnings.Should().ContainSingle().Subject;
        hint.Should().StartWith("Zeile 1: Die Valuta 18.11.2026 liegt vor «fakturiert bis» 30.11.2026 der Mietposition.");
        hint.Should().Contain("bereits fakturiert").And.EndWith("Die Buchung ist gespeichert.");
        hint.Should().NotContain("\xDF", "Schweizer Schreibweise");
    }

    [Fact]
    public async Task Ruecknahme_mit_Valuta_vor_fakturiert_bis_wird_gebucht_mit_Hinweis()
    {
        var bin = _fixture.BinA();
        var rent = _fixture.Item("Rollwagen", group: 3);
        var position = _fixture.Position(rent, group: 3, status: 21, delivered: 4m);
        _fixture.Rent.BilledThrough = movement => movement.IsReturn ? new DateOnly(2026, 12, 31) : null;

        var booked = (await _fixture.Book(BookingMode.Store, Line(1, rent, 3m, target: bin, position: position))).ShouldBook();

        _fixture.Stock.QuantityAt(bin, rent).Should().Be(3m);
        _fixture.Rent.Recorded.Should().ContainSingle().Which.IsReturn.Should().BeTrue();
        booked.Warnings.Should().ContainSingle().Which.Should().Contain("Valuta 18.11.2026").And.Contain("«fakturiert bis» 31.12.2026");
    }

    [Fact]
    public async Task Ohne_fakturiert_bis_nach_der_Valuta_gibt_es_keinen_Hinweis()
    {
        var bin = _fixture.BinA();
        var rent = _fixture.Item("Rollwagen", group: 3);
        _fixture.Stock.Put(bin, rent, 5m);
        var position = _fixture.Position(rent, group: 3, quantity: 2m);

        var booked = (await _fixture.Book(BookingMode.Remove, Line(1, rent, 2m, source: bin, position: position))).ShouldBook();

        booked.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task Jede_betroffene_Zeile_erhaelt_ihren_Hinweis_in_der_Reihenfolge_der_Zeilen()
    {
        var bin = _fixture.BinA();
        var cart = _fixture.Item("Rollwagen", group: 3);
        var blanket = _fixture.Item("Decke", group: 3);
        var box = _fixture.Item("Karton");
        _fixture.Stock.Put(bin, cart, 5m);
        _fixture.Stock.Put(bin, blanket, 5m);
        _fixture.Stock.Put(bin, box, 5m);
        var cartPosition = _fixture.Position(cart, group: 3);
        var blanketPosition = _fixture.Position(blanket, group: 3);
        var boxPosition = _fixture.Position(box);
        _fixture.Rent.BilledThrough = movement => movement.ItemId == cart ? new DateOnly(2026, 11, 30) : movement.ItemId == blanket ? new DateOnly(2026, 12, 15) : null;

        var booked = (await _fixture.Book(
            BookingMode.Remove,
            Line(1, box, 1m, source: bin, position: boxPosition),
            Line(2, blanket, 1m, source: bin, position: blanketPosition),
            Line(3, cart, 1m, source: bin, position: cartPosition))).ShouldBook();

        booked.Warnings.Should().HaveCount(2);
        booked.Warnings[0].Should().StartWith("Zeile 2:").And.Contain("15.12.2026");
        booked.Warnings[1].Should().StartWith("Zeile 3:").And.Contain("30.11.2026");
    }

    [Fact]
    public void Der_Hinweis_schreibt_die_Daten_mit_Tag_Monat_Jahr_unabhaengig_von_der_Sprache_des_Servers()
    {
        StockBookingService.BilledThroughWarning(7, new DateOnly(2026, 1, 5), new DateOnly(2026, 3, 31)).Should().Be(
            "Zeile 7: Die Valuta 05.01.2026 liegt vor «fakturiert bis» 31.03.2026 der Mietposition. Die Miete bis zu diesem Datum ist bereits fakturiert; bitte die Rechnung prüfen und wenn nötig berichtigen. Die Buchung ist gespeichert.");
    }

    [Fact]
    public async Task Eine_vom_Mietkonto_abgelehnte_Zeile_traegt_keinen_Hinweis_sondern_den_Fehler()
    {
        var bin = _fixture.BinA();
        var rent = _fixture.Item("Rollwagen", group: 3);
        _fixture.Stock.Put(bin, rent, 5m);
        var position = _fixture.Position(rent, group: 3);
        _fixture.Rent.BilledThrough = _ => new DateOnly(2026, 11, 30);
        _fixture.Rent.Reject = _ => "warehouse.rent.line_closed";

        var issues = (await _fixture.Book(BookingMode.Remove, Line(1, rent, 1m, source: bin, position: position))).ShouldRefuse();

        issues.Should().ContainSingle().Which.Rule.Should().Be(BookingRuleNames.RentRejected);
    }

    // ---- Arbeitsschritt ohne vorgeschlagene Positionen -------------------------------------------

    [Fact]
    public async Task Fremder_Auftrag_zu_einem_Arbeitsschritt_ohne_Positionen_wird_abgelehnt()
    {
        // Vorher: Ohne vorgeschlagene Positionen blieb die übergebene Id des Auftrags ungeprüft und kam in
        // Bewegung, Journal und Mietkonto.
        var bin = _fixture.BinA();
        var rent = _fixture.Item("Rollwagen", group: 3);

        var issues = (await _fixture.Book(BookingMode.Store, Line(1, rent, 1m, target: bin, orderId: Guid.NewGuid(), taskId: TaskId))).ShouldRefuse();

        var issue = issues.Should().ContainSingle().Subject;
        issue.Rule.Should().Be(BookingRuleNames.PositionMismatch);
        issue.Message.Should().Be("Auftrag und Arbeitsschritt passen nicht zusammen.");
        _fixture.Orders.TaskReads.Should().Equal(TaskId);
        _fixture.Stock.Movements.Should().BeEmpty();
        _fixture.Rent.Recorded.Should().BeEmpty("eine ungeprüfte Id des Auftrags kommt nie ins Mietkonto");
    }

    [Fact]
    public async Task Der_richtige_Auftrag_zu_einem_Arbeitsschritt_ohne_Positionen_wird_gebucht()
    {
        var bin = _fixture.BinA();
        var rent = _fixture.Item("Rollwagen", group: 3);

        (await _fixture.Book(BookingMode.Store, Line(1, rent, 2m, target: bin, orderId: OrderId, taskId: TaskId))).ShouldBook();

        var movement = _fixture.Stock.Movements.Should().ContainSingle().Subject;
        movement.IsReturn.Should().BeTrue();
        movement.OrderId.Should().Be(OrderId);
        movement.TaskId.Should().Be(TaskId);
        movement.CustomerId.Should().Be(CustomerId, "der Kunde kommt vom Arbeitsschritt, wenn keine Position ihn nennt");
        _fixture.Rent.Recorded.Should().ContainSingle().Which.OrderId.Should().Be(OrderId);
    }

    [Fact]
    public async Task Der_Arbeitsschritt_allein_bestimmt_den_Auftrag()
    {
        var bin = _fixture.BinA();
        var rent = _fixture.Item("Rollwagen", group: 3);

        (await _fixture.Book(BookingMode.Store, Line(1, rent, 2m, target: bin, taskId: SecondTaskId))).ShouldBook();

        var movement = _fixture.Stock.Movements.Should().ContainSingle().Subject;
        movement.OrderId.Should().Be(OrderId);
        movement.TaskId.Should().Be(SecondTaskId);
        _fixture.Rent.Recorded.Should().ContainSingle().Which.OrderId.Should().Be(OrderId);
    }

    [Fact]
    public async Task Ein_Arbeitsschritt_eines_geloeschten_Auftrags_wird_abgelehnt()
    {
        var bin = _fixture.BinA();
        var rent = _fixture.Item("Rollwagen", group: 3);
        var deletedOrder = Guid.NewGuid();
        var task = Guid.NewGuid();
        _fixture.Orders.Tasks.Add(new WarehouseTaskRef(task, deletedOrder, 15_000_777, 1, false, CustomerId, StructureFixture.DepartmentA, true));

        var issues = (await _fixture.Book(BookingMode.Store, Line(1, rent, 1m, target: bin, orderId: deletedOrder, taskId: task))).ShouldRefuse();

        var issue = issues.Should().ContainSingle().Subject;
        issue.Rule.Should().Be(BookingRuleNames.OrderDeleted);
        issue.Rule.Should().Be("warehouse.booking.order_deleted");
        issue.Message.Should().Be("Der Auftrag ist gelöscht.");
        _fixture.Stock.Movements.Should().BeEmpty();
    }

    [Fact]
    public async Task Verschwindet_der_Arbeitsschritt_zwischen_den_Aufrufen_wird_die_Zeile_abgelehnt()
    {
        var bin = _fixture.BinA();
        var rent = _fixture.Item("Rollwagen", group: 3);
        _fixture.Orders.GoneTasks.Add(TaskId);

        var issues = (await _fixture.Book(BookingMode.Store, Line(1, rent, 1m, target: bin, orderId: OrderId, taskId: TaskId))).ShouldRefuse();

        issues.Should().ContainSingle().Which.Rule.Should().Be(BookingRuleNames.TaskUnknown);
        _fixture.Stock.Movements.Should().BeEmpty();
    }

    [Fact]
    public async Task Der_Arbeitsschritt_wird_je_Buchung_einmal_gelesen_und_nur_ohne_vorgeschlagene_Positionen()
    {
        var bin = _fixture.BinA();
        var rent = _fixture.Item("Rollwagen", group: 3);
        var sales = _fixture.Item("Karton");
        _fixture.Position(sales, status: 21, delivered: 3m, taskId: SecondTaskId, taskNumber: 2);

        (await _fixture.Book(
            BookingMode.Store,
            Line(1, rent, 1m, target: bin, orderId: OrderId, taskId: TaskId),
            Line(2, rent, 1m, target: bin, taskId: TaskId),
            Line(3, sales, 1m, target: bin, orderId: OrderId, taskId: SecondTaskId))).ShouldBook();

        _fixture.Orders.TaskReads.Should().Equal([TaskId], "Etappe 2 hat vorgeschlagene Positionen; sie nennen den Auftrag");
        _fixture.Stock.Movements.Should().HaveCount(3).And.OnlyContain(movement => movement.OrderId == OrderId);
    }

    [Fact]
    public async Task Mit_vorgeschlagenen_Positionen_bleibt_die_Pruefung_gegen_deren_Auftrag()
    {
        var bin = _fixture.BinA();
        var sales = _fixture.Item("Karton");
        _fixture.Position(sales, status: 21, delivered: 3m);

        var issues = (await _fixture.Book(BookingMode.Store, Line(1, sales, 1m, target: bin, orderId: Guid.NewGuid(), taskId: TaskId))).ShouldRefuse();

        issues.Should().ContainSingle().Which.Rule.Should().Be(BookingRuleNames.PositionMismatch);
        _fixture.Orders.TaskReads.Should().BeEmpty();
    }

    [Fact]
    public async Task Auslagern_und_Umlagern_lesen_keinen_Arbeitsschritt()
    {
        var bin = _fixture.BinA();
        var other = _fixture.BinA("Bern");
        var sales = _fixture.Item("Karton");
        _fixture.Stock.Put(bin, sales, 5m);
        var position = _fixture.Position(sales);

        (await _fixture.Book(BookingMode.Remove, Line(1, sales, 1m, source: bin, position: position))).ShouldBook();
        (await _fixture.Book(BookingMode.Move, Line(1, sales, 1m, source: bin, target: other))).ShouldBook();

        _fixture.Orders.TaskReads.Should().BeEmpty();
    }

    [Fact]
    public async Task Der_Ersatz_ohne_Auftrag_kennt_weder_Auftrag_noch_Arbeitsschritt()
    {
        var unavailable = new UnavailableWarehouseOrderGateway();

        unavailable.IsAvailable.Should().BeFalse();
        (await unavailable.FindOrderAsync(OrderNumber, CancellationToken.None)).Should().BeNull();
        (await unavailable.GetTaskAsync(TaskId, CancellationToken.None)).Should().BeNull();
    }
}
