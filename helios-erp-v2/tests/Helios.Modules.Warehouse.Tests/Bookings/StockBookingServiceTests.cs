using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common.Bookings;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using static Helios.Modules.Warehouse.Tests.Bookings.BookingFixture;

namespace Helios.Modules.Warehouse.Tests.Bookings;

/// <summary>Buchungsweg des Lagers (Paket LB; Entwurf «Lager» R-L20 bis R-L36, Gesamtplan 3.3).</summary>
public sealed class StockBookingServiceTests
{
    private readonly BookingFixture _fixture = new();

    // ---- Einlagern, Auslagern, Umlagern ohne Auftrag ------------------------------------------------

    [Fact]
    public async Task Einlagern_legt_eine_neue_Bestandszeile_an_und_haelt_die_Bewegung_fest()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Karton");

        var booked = (await _fixture.Book(BookingMode.Store, Line(1, item, 12m, target: bin))).ShouldBook();

        booked.MovementCount.Should().Be(1);
        booked.OrderSynced.Should().BeTrue();
        var balance = _fixture.Stock.Balances.Should().ContainSingle().Subject;
        balance.Quantity.Should().Be(12m);
        balance.StoredSince.Should().Be(_fixture.Clock.UtcNow);
        var movement = _fixture.Stock.Movements.Should().ContainSingle().Subject;
        movement.Kind.Should().Be(StockMovementKind.Inbound);
        movement.ToLocationId.Should().Be(bin.Id);
        movement.ToPath.Should().Contain("F1");
        movement.ValueDate.Should().Be(_fixture.ValueDate);
        movement.OrderSync.Should().Be(SyncState.None);
        movement.Origin.Should().Be(StockMovementOrigin.Mask);
        booked.MovementIds.Should().Equal(movement.Id.Value);
        _fixture.Orders.Calls.Should().BeEmpty();
        _fixture.Rent.Recorded.Should().BeEmpty();
    }

    [Fact]
    public async Task Auslagern_entfernt_die_Zeile_erst_bei_0_F_L05()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Klebeband");
        var balance = _fixture.Stock.Put(bin, item, 1.5m);

        (await _fixture.Book(BookingMode.Remove, Line(1, item, 1m, source: bin))).ShouldBook();
        balance.Quantity.Should().Be(0.5m);
        _fixture.Stock.Removed.Should().BeEmpty();

        (await _fixture.Book(BookingMode.Remove, Line(1, item, 0.5m, source: bin))).ShouldBook();
        _fixture.Stock.Removed.Should().ContainSingle().Which.Should().BeSameAs(balance);
    }

    [Fact]
    public async Task Ueberbuchung_wird_abgelehnt_statt_still_gekuerzt_F_L02()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Decke");
        _fixture.Stock.Put(bin, item, 3m);

        var issues = (await _fixture.Book(BookingMode.Remove, Line(1, item, 5m, source: bin))).ShouldRefuse();

        issues.Should().ContainSingle().Which.Rule.Should().Be(WarehouseRuleNames.BookingInsufficientStock);
        issues[0].Message.Should().Contain("3").And.Contain("5");
        _fixture.Stock.QuantityAt(bin, item).Should().Be(3m);
        _fixture.Stock.Movements.Should().BeEmpty();
    }

    [Fact]
    public async Task Umlagern_ohne_Bestand_an_der_Quelle_erzeugt_keinen_Bestand_am_Ziel_F_L01()
    {
        var source = _fixture.BinA("Zürich");
        var target = _fixture.BinA("Oerlikon");
        var item = _fixture.Item("Palette");

        var issues = (await _fixture.Book(BookingMode.Move, Line(1, item, 2m, source: source, target: target))).ShouldRefuse();

        issues.Select(issue => issue.Rule).Should().Contain(WarehouseRuleNames.BookingSourceWithoutStock);
        _fixture.Stock.Balances.Should().BeEmpty();
        _fixture.Stock.Movements.Should().BeEmpty();
    }

    [Fact]
    public async Task Fehler_je_Zeile_statt_stiller_Abbrueche_und_nichts_gebucht_F_L03()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Karton");

        var issues = (await _fixture.Book(
            BookingMode.Store,
            Line(1, item, 2m, target: bin),
            Line(2, item, 0m, target: bin),
            Line(3, item, 1m),
            Line(4, Guid.Empty, 1m, target: bin, description: " "))).ShouldRefuse();

        issues.Select(issue => (issue.LineNumber, issue.Rule)).Should().BeEquivalentTo(new[]
        {
            (2, WarehouseRuleNames.BookingQuantityInvalid),
            (3, WarehouseRuleNames.BookingTargetRequired),
            (4, WarehouseRuleNames.BookingItemRequired),
            (4, WarehouseRuleNames.BookingDescriptionRequired),
        });
        _fixture.Stock.Balances.Should().BeEmpty("auch die gültige Zeile 1 wird nicht gebucht (R-L20)");
    }

    [Fact]
    public async Task Zeilen_derselben_Quelle_sehen_den_Rest_der_vorangehenden()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Decke");
        _fixture.Stock.Put(bin, item, 8m);

        var issues = (await _fixture.Book(
            BookingMode.Remove,
            Line(1, item, 5m, source: bin),
            Line(2, item, 5m, source: bin))).ShouldRefuse();

        issues.Should().ContainSingle().Which.Should().Match<BookingIssue>(issue =>
            issue.LineNumber == 2 && issue.Rule == WarehouseRuleNames.BookingInsufficientStock);
    }

    [Fact]
    public async Task Umlagern_eine_Bewegung_mit_beiden_Orten_Valuta_Buchungstag_ohne_Auftrag_R_L24()
    {
        var source = _fixture.BinA("Zürich");
        var target = _fixture.BinA("Oerlikon");
        var item = _fixture.Item("Palette");
        _fixture.Stock.Put(source, item, 4m);
        var position = _fixture.Position(item);

        var booked = (await _fixture.Book(BookingMode.Move, Line(1, item, 4m, source: source, target: target, position: position))).ShouldBook();

        booked.MovementCount.Should().Be(1);
        var movement = _fixture.Stock.Movements.Single();
        movement.Kind.Should().Be(StockMovementKind.Transfer);
        movement.FromLocationId.Should().Be(source.Id);
        movement.ToLocationId.Should().Be(target.Id);
        movement.ValueDate.Should().Be(_fixture.Clock.Today);
        movement.OrderId.Should().BeNull();
        movement.PositionId.Should().BeNull();
        movement.OrderSync.Should().Be(SyncState.None);
        _fixture.Stock.QuantityAt(source, item).Should().Be(0m);
        _fixture.Stock.QuantityAt(target, item).Should().Be(4m);
        _fixture.Orders.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Eine_Zeile_kann_den_Bestand_wieder_auffuellen_den_eine_fruehere_geleert_hat()
    {
        var a = _fixture.BinA("Zürich");
        var b = _fixture.BinA("Oerlikon");
        var item = _fixture.Item("Palette");
        var balance = _fixture.Stock.Put(a, item, 2m);

        (await _fixture.Book(
            BookingMode.Move,
            Line(1, item, 2m, source: a, target: b),
            Line(2, item, 1m, source: b, target: a))).ShouldBook();

        _fixture.Stock.QuantityAt(a, item).Should().Be(1m);
        _fixture.Stock.QuantityAt(b, item).Should().Be(1m);
        _fixture.Stock.Balances.Should().Contain(balance);
        _fixture.Stock.Movements.Select(movement => movement.LineNumber).Should().Equal(1, 2);
    }

    [Fact]
    public async Task Ort_eines_anderen_Bereichs_ist_ungueltig_ausser_ohne_Pruefung_des_Sichtbereichs()
    {
        var foreign = _fixture.Structure.Chain("Basel", StructureFixture.DepartmentB).Bin;
        var item = _fixture.Item("Karton");

        var issues = (await _fixture.Book(BookingMode.Store, Line(1, item, 1m, target: foreign))).ShouldRefuse();
        issues.Should().ContainSingle().Which.Rule.Should().Be(WarehouseRuleNames.BookingTargetInvalid);

        (await _fixture.BookWith(Guid.NewGuid(), BookingMode.Store, isReturn: false, skipScope: true, Line(1, item, 1m, target: foreign))).ShouldBook();
    }

    [Fact]
    public async Task Lagerhaus_und_unbekannter_Ort_sind_keine_Ziele()
    {
        var chain = _fixture.Structure.Chain("Zürich", StructureFixture.DepartmentA);
        var item = _fixture.Item("Karton");

        var issues = (await _fixture.Book(
            BookingMode.Store,
            Line(1, item, 1m, target: chain.Warehouse),
            new StockBookingLineInputBuilder(2, item, 1m).WithTarget(Guid.NewGuid()).Build())).ShouldRefuse();

        issues.Select(issue => issue.Rule).Should().Equal(WarehouseRuleNames.BookingTargetInvalid, WarehouseRuleNames.BookingTargetInvalid);
    }

    [Fact]
    public async Task Container_traegt_Ort_und_Pfad_im_Journal_F_L16()
    {
        var bin = _fixture.BinA();
        var container = _fixture.Structure.Child(bin, StorageLocationKind.Container, "C", "C-17", shareDepartment: StructureFixture.DepartmentA);
        var item = _fixture.Item("Karton");

        (await _fixture.Book(BookingMode.Store, Line(1, item, 1m, target: container))).ShouldBook();

        var movement = _fixture.Stock.Movements.Single();
        movement.ToLocationId.Should().Be(container.Id);
        movement.ToPath.Should().Contain("C-17");
    }

    [Fact]
    public async Task Dieselbe_Buchung_noch_einmal_aendert_nichts_und_meldet_das_erste_Ergebnis_R_L35()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Karton");
        var bookingId = Guid.NewGuid();

        var first = (await _fixture.BookWith(bookingId, BookingMode.Store, false, false, Line(1, item, 2m, target: bin))).ShouldBook();
        var second = (await _fixture.BookWith(bookingId, BookingMode.Store, false, false, Line(1, item, 2m, target: bin))).ShouldBook();

        second.MovementIds.Should().Equal(first.MovementIds);
        second.MovementCount.Should().Be(1);
        _fixture.Stock.QuantityAt(bin, item).Should().Be(2m);
        _fixture.Stock.Movements.Should().ContainSingle();
    }

    [Fact]
    public async Task Eine_Zeile_mit_Beschreibung_D_wird_gebucht_und_loescht_nichts_F_L33()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Decke");
        _fixture.Stock.Put(bin, item, 2m);
        var position = _fixture.Position(item);

        (await _fixture.Book(BookingMode.Remove, Line(1, item, 1m, source: bin, position: position, description: "D"))).ShouldBook();

        _fixture.Orders.Calls.Should().ContainSingle().Which.Should().ContainSingle().Which.QuantityDelta.Should().Be(1m);
        _fixture.Orders.Positions[position.PositionId].IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Anfrage_ohne_Zeilen_oder_mit_doppelten_Nummern_scheitert()
    {
        var item = _fixture.Item("Karton");
        var bin = _fixture.BinA();

        var empty = await _fixture.Book(BookingMode.Store);
        var duplicate = await _fixture.Book(BookingMode.Store, Line(1, item, 1m, target: bin), Line(1, item, 1m, target: bin));

        empty.ShouldFailWithRule(BookingRuleNames.LinesInvalid);
        duplicate.ShouldFailWithRule(BookingRuleNames.LineNumberInvalid);
    }

    // ---- Auslagern auf Auftrag (R-L27 bis R-L30) ------------------------------------------------

    [Fact]
    public async Task Auslagern_auf_Auftrag_meldet_die_Menge_als_letzten_Schritt()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Karton");
        _fixture.Stock.Put(bin, item, 10m);
        var position = _fixture.Position(item, quantity: 4m);

        var booked = (await _fixture.Book(BookingMode.Remove, Line(1, item, 4m, source: bin, position: position))).ShouldBook();

        var movement = _fixture.Stock.Movements.Single();
        movement.OrderId.Should().Be(OrderId);
        movement.TaskId.Should().Be(TaskId);
        movement.PositionId.Should().Be(position.PositionId);
        movement.CustomerId.Should().Be(CustomerId);
        movement.OrderSync.Should().Be(SyncState.Done);
        booked.OrderSynced.Should().BeTrue();
        _fixture.Orders.Calls.Should().ContainSingle().Which.Should().Equal(new WarehouseDelivery(movement.Id.Value, position.PositionId, 4m, null));
        _fixture.Rent.Recorded.Should().BeEmpty("Verkauf geht nicht ins Mietkonto");
    }

    [Fact]
    public async Task Verrechnete_Position_wird_abgelehnt_statt_auf_21_gesetzt_F_L04()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Karton");
        _fixture.Stock.Put(bin, item, 10m);
        var position = _fixture.Position(item, status: 35);

        var issues = (await _fixture.Book(BookingMode.Remove, Line(1, item, 1m, source: bin, position: position))).ShouldRefuse();

        issues.Should().ContainSingle().Which.Rule.Should().Be(BookingRuleNames.PositionClosed);
        _fixture.Orders.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Zeilen_derselben_Position_aus_zwei_Quellen_werden_summiert_ohne_neue_Position_R_L29()
    {
        var a = _fixture.BinA("Zürich");
        var b = _fixture.BinA("Oerlikon");
        var item = _fixture.Item("Karton");
        _fixture.Stock.Put(a, item, 3m);
        _fixture.Stock.Put(b, item, 3m);
        var position = _fixture.Position(item, quantity: 5m);

        (await _fixture.Book(
            BookingMode.Remove,
            Line(1, item, 3m, source: a, position: position),
            Line(2, item, 2m, source: b, position: position))).ShouldBook();

        var first = _fixture.Stock.Movements.Single(movement => movement.LineNumber == 1);
        _fixture.Orders.Calls.Should().ContainSingle().Which.Should().Equal(new WarehouseDelivery(first.Id.Value, position.PositionId, 5m, null));
        _fixture.Stock.Movements.Should().OnlyContain(movement => movement.OrderSync == SyncState.Done);
    }

    [Fact]
    public async Task Ersatzartikel_derselben_Art_wird_gemeldet_andere_Art_abgelehnt_R_L30()
    {
        var bin = _fixture.BinA();
        var ordered = _fixture.Item("Karton gross");
        var substitute = _fixture.Item("Karton mittel");
        var rentItem = _fixture.Item("Rollwagen", group: 3);
        _fixture.Stock.Put(bin, substitute, 5m);
        _fixture.Stock.Put(bin, rentItem, 5m);
        var position = _fixture.Position(ordered, quantity: 2m);

        var refused = (await _fixture.Book(BookingMode.Remove, Line(1, rentItem, 1m, source: bin, position: position))).ShouldRefuse();
        refused.Should().ContainSingle().Which.Rule.Should().Be(BookingRuleNames.SubstituteKindMismatch);

        (await _fixture.Book(BookingMode.Remove, Line(1, substitute, 2m, source: bin, position: position))).ShouldBook();
        _fixture.Orders.Calls.Should().ContainSingle().Which.Single().SubstituteItemId.Should().Be(substitute);
    }

    [Fact]
    public async Task Auslagern_mit_Auftrag_braucht_die_Position()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Karton");
        _fixture.Stock.Put(bin, item, 5m);

        var issues = (await _fixture.Book(BookingMode.Remove, Line(1, item, 1m, source: bin, orderId: OrderId, taskId: TaskId))).ShouldRefuse();

        issues.Should().ContainSingle().Which.Rule.Should().Be(BookingRuleNames.PositionRequired);
    }

    [Fact]
    public async Task Ohne_Auftrag_nur_freie_Buchungen()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Karton");
        _fixture.Stock.Put(bin, item, 5m);
        var position = _fixture.Position(item);
        _fixture.Orders.IsAvailable = false;

        var issues = (await _fixture.Book(BookingMode.Remove, Line(1, item, 1m, source: bin, position: position))).ShouldRefuse();
        issues.Should().ContainSingle().Which.Rule.Should().Be(BookingRuleNames.OrderUnavailable);

        (await _fixture.Book(BookingMode.Remove, Line(1, item, 1m, source: bin))).ShouldBook();
    }

    [Fact]
    public async Task Ablehnung_des_Auftrags_laesst_die_Buchung_stehen_und_meldet_sie()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Karton");
        _fixture.Stock.Put(bin, item, 5m);
        var position = _fixture.Position(item);
        _fixture.Orders.Reject = _ => "order.warehouse.position_closed";

        var booked = (await _fixture.Book(BookingMode.Remove, Line(1, item, 1m, source: bin, position: position))).ShouldBook();

        var movement = _fixture.Stock.Movements.Single();
        movement.OrderSync.Should().Be(SyncState.Rejected);
        movement.SyncNote.Should().Be("order.warehouse.position_closed");
        booked.Warnings.Should().ContainSingle().Which.Should().Contain("Zeile 1").And.Contain("order.warehouse.position_closed");
        booked.OrderSynced.Should().BeTrue();
        _fixture.Stock.QuantityAt(bin, item).Should().Be(4m);
    }

    [Fact]
    public async Task Scheitert_die_Nachmeldung_gilt_die_Buchung_und_der_Abgleich_holt_nach()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Karton");
        _fixture.Stock.Put(bin, item, 5m);
        var position = _fixture.Position(item);
        _fixture.Orders.Failure = IntegrationErrors.Unavailable("warehouse_order_gateway");

        var booked = (await _fixture.Book(BookingMode.Remove, Line(1, item, 1m, source: bin, position: position))).ShouldBook();

        booked.OrderSynced.Should().BeFalse();
        booked.Warnings.Should().ContainSingle().Which.Should().Contain("Abgleich");
        _fixture.Stock.Movements.Single().OrderSync.Should().Be(SyncState.Pending);
        _fixture.Session.Discards.Should().Be(0);
    }

    [Fact]
    public async Task Konflikt_beim_Speichern_der_Buchung_laesst_sie_scheitern_ohne_Wiederholung()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Karton");
        _fixture.Stock.Put(bin, item, 5m);
        var position = _fixture.Position(item);
        _fixture.Orders.Failure = new ConflictError("Gleichzeitig geändert.");
        _fixture.Session.State = MovementSaveState.Discarded;

        var result = await _fixture.Book(BookingMode.Remove, Line(1, item, 1m, source: bin, position: position));

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Message.Should().Contain("Bestand wurde gleichzeitig geändert");
        _fixture.Orders.Calls.Should().ContainSingle("im selben Scope wird nicht wiederholt");
    }

    [Fact]
    public async Task Konflikt_im_Auftrag_nach_gespeicherter_Buchung_ist_eine_Warnung()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Karton");
        _fixture.Stock.Put(bin, item, 5m);
        var position = _fixture.Position(item);
        _fixture.Orders.Failure = new ConflictError("Gleichzeitig geändert.");
        _fixture.Session.State = MovementSaveState.Saved;

        var booked = (await _fixture.Book(BookingMode.Remove, Line(1, item, 1m, source: bin, position: position))).ShouldBook();

        booked.Warnings.Should().ContainSingle().Which.Should().Contain("gleichzeitigen Änderung");
        booked.OrderSynced.Should().BeFalse();
        _fixture.Orders.Calls.Should().ContainSingle();
    }

    // ---- Mietkonto (Gesamtplan 3.3, G-W02) ------------------------------------------------------

    [Fact]
    public async Task Auslagern_einer_Mietposition_liefert_ins_Mietkonto_in_derselben_Klammer()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Rollwagen", group: 3);
        _fixture.Stock.Put(bin, item, 5m);
        var position = _fixture.Position(item, group: 3, quantity: 2m);

        (await _fixture.Book(BookingMode.Remove, Line(1, item, 2m, source: bin, position: position))).ShouldBook();

        var movement = _fixture.Stock.Movements.Single();
        _fixture.Rent.Recorded.Should().ContainSingle().Which.Should().Be(new RentLedgerMovementExpectation(movement).Value);
        _fixture.Orders.Calls.Should().ContainSingle("die gelieferte Menge der Mietposition steigt auch (R-L28)");
    }

    [Fact]
    public async Task Lagermiete_geht_nicht_ins_Mietkonto()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Lagerplatz", group: 3, warehouseRent: true);
        _fixture.Stock.Put(bin, item, 5m);
        var position = _fixture.Position(item, group: 3, warehouseRent: true);

        (await _fixture.Book(BookingMode.Remove, Line(1, item, 1m, source: bin, position: position))).ShouldBook();

        _fixture.Rent.Recorded.Should().BeEmpty();
    }

    [Fact]
    public async Task Ablehnung_des_Mietkontos_bricht_die_ganze_Buchung_ab_und_verwirft_alles()
    {
        var bin = _fixture.BinA();
        var sales = _fixture.Item("Karton");
        var rent = _fixture.Item("Rollwagen", group: 3);
        _fixture.Stock.Put(bin, sales, 5m);
        _fixture.Stock.Put(bin, rent, 5m);
        var salesPosition = _fixture.Position(sales);
        var rentPosition = _fixture.Position(rent, group: 3);
        _fixture.Rent.Reject = _ => "warehouse.rent.ledger.customer_missing";
        _fixture.Session.OnDiscard = () => _fixture.Stock.Movements.Clear();

        var issues = (await _fixture.Book(
            BookingMode.Remove,
            Line(1, sales, 1m, source: bin, position: salesPosition),
            Line(2, rent, 1m, source: bin, position: rentPosition))).ShouldRefuse();

        issues.Should().ContainSingle().Which.Should().Match<BookingIssue>(issue =>
            issue.LineNumber == 2 && issue.Rule == BookingRuleNames.RentRejected && issue.Message.Contains("customer_missing"));
        _fixture.Session.Discards.Should().Be(1);
        _fixture.Orders.Calls.Should().BeEmpty("vor der Nachmeldung abgebrochen");
    }

    [Fact]
    public async Task Mietkonto_nicht_erreichbar_laesst_die_Buchung_scheitern()
    {
        var bin = _fixture.BinA();
        var rent = _fixture.Item("Rollwagen", group: 3);
        _fixture.Stock.Put(bin, rent, 5m);
        var position = _fixture.Position(rent, group: 3);
        _fixture.Rent.Fails = true;

        var result = await _fixture.Book(BookingMode.Remove, Line(1, rent, 1m, source: bin, position: position));

        result.IsFailed.Should().BeTrue();
        _fixture.Session.Discards.Should().Be(1);
        _fixture.Orders.Calls.Should().BeEmpty();
    }

    // ---- Rücknahme (R-L31 bis R-L34) ------------------------------------------------------------

    [Fact]
    public async Task Einlagern_mit_Auftrag_ist_eine_Ruecknahme_auch_ohne_Schalter_F_L07()
    {
        var bin = _fixture.BinA();
        var rent = _fixture.Item("Rollwagen", group: 3);
        var position = _fixture.Position(rent, group: 3, status: 21, delivered: 4m);

        (await _fixture.Book(BookingMode.Store, Line(1, rent, 3m, target: bin, position: position))).ShouldBook();

        var movement = _fixture.Stock.Movements.Single();
        movement.IsReturn.Should().BeTrue();
        movement.OrderSync.Should().Be(SyncState.None, "die gelieferte Menge einer Mietposition bleibt (R-L33)");
        _fixture.Rent.Recorded.Should().ContainSingle().Which.IsReturn.Should().BeTrue();
        _fixture.Stock.QuantityAt(bin, rent).Should().Be(3m);
        _fixture.Orders.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Ruecknahme_ohne_Auftrag_aendert_nur_Bestand_und_Journal_R_L34()
    {
        var bin = _fixture.BinA();
        var rent = _fixture.Item("Rollwagen", group: 3);

        (await _fixture.BookWith(Guid.NewGuid(), BookingMode.Store, isReturn: true, skipScope: false, Line(1, rent, 2m, target: bin))).ShouldBook();

        _fixture.Stock.Movements.Single().IsReturn.Should().BeTrue();
        _fixture.Rent.Recorded.Should().BeEmpty();
        _fixture.Orders.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Ruecknahme_Verkauf_mindert_einmal_nach_Etappe_ohne_verrechnete_und_meldet_den_Rest_F_L08()
    {
        var bin = _fixture.BinA();
        var sales = _fixture.Item("Karton");
        var invoiced = _fixture.Position(sales, status: 35, delivered: 9m, taskId: TaskId, taskNumber: 1);
        var second = _fixture.Position(sales, status: 21, delivered: 2m, taskId: SecondTaskId, taskNumber: 2);
        var first = _fixture.Position(sales, status: 21, delivered: 3m, taskId: TaskId, taskNumber: 1);

        var booked = (await _fixture.Book(
            BookingMode.Store,
            Line(1, sales, 6m, target: bin, orderId: OrderId, taskId: ReturnTaskId))).ShouldBook();

        booked.MovementCount.Should().Be(3);
        var movements = _fixture.Stock.Movements.OrderBy(movement => movement.LineNumber).ToList();
        movements.Select(movement => (movement.PositionId, movement.Quantity, movement.OrderSync)).Should().Equal(
            (first.PositionId, 3m, SyncState.Done),
            (second.PositionId, 2m, SyncState.Done),
            ((Guid?)null, 1m, SyncState.None));
        movements.Should().OnlyContain(movement => movement.IsReturn && movement.TaskId == ReturnTaskId);
        _fixture.Orders.Calls.Should().ContainSingle().Which.Select(delivery => (delivery.PositionId, delivery.QuantityDelta)).Should().Equal(
            (first.PositionId, -3m),
            (second.PositionId, -2m));
        _fixture.Orders.Calls.Single().Should().NotContain(delivery => delivery.PositionId == invoiced.PositionId);
        booked.Warnings.Should().ContainSingle().Which.Should().Contain("Zeile 1").And.Contain("bereits verrechnet oder nicht geliefert");
        _fixture.Stock.QuantityAt(bin, sales).Should().Be(6m);
    }

    [Fact]
    public async Task Zwei_Ruecknahmezeilen_desselben_Artikels_mindern_nicht_doppelt()
    {
        var bin = _fixture.BinA();
        var sales = _fixture.Item("Karton");
        var position = _fixture.Position(sales, status: 21, delivered: 3m);

        var booked = (await _fixture.Book(
            BookingMode.Store,
            Line(1, sales, 2m, target: bin, orderId: OrderId, taskId: TaskId),
            Line(2, sales, 2m, target: bin, orderId: OrderId, taskId: TaskId))).ShouldBook();

        _fixture.Orders.Calls.Single().Select(delivery => (delivery.PositionId, delivery.QuantityDelta)).Should().Equal(
            (position.PositionId, -2m),
            (position.PositionId, -1m));
        booked.Warnings.Should().ContainSingle().Which.Should().StartWith("Zeile 2: 1 ");
    }

    [Fact]
    public async Task Ruecknahme_auf_unbekannten_Arbeitsschritt_wird_abgelehnt()
    {
        var bin = _fixture.BinA();
        var sales = _fixture.Item("Karton");

        var issues = (await _fixture.Book(BookingMode.Store, Line(1, sales, 1m, target: bin, orderId: OrderId, taskId: Guid.NewGuid()))).ShouldRefuse();

        issues.Should().ContainSingle().Which.Rule.Should().Be(BookingRuleNames.TaskUnknown);
    }

    [Fact]
    public async Task Ruecknahme_mit_fremdem_Auftrag_zum_Arbeitsschritt_wird_abgelehnt()
    {
        var bin = _fixture.BinA();
        var sales = _fixture.Item("Karton");
        _fixture.Position(sales, status: 21, delivered: 3m);

        var issues = (await _fixture.Book(BookingMode.Store, Line(1, sales, 1m, target: bin, orderId: Guid.NewGuid(), taskId: TaskId))).ShouldRefuse();

        issues.Should().ContainSingle().Which.Rule.Should().Be(BookingRuleNames.PositionMismatch);
    }

    [Fact]
    public async Task Ruecknahme_nur_mit_der_Id_des_Auftrags_wird_abgelehnt()
    {
        var bin = _fixture.BinA();
        var rent = _fixture.Item("Rollwagen", group: 3);

        var issues = (await _fixture.Book(BookingMode.Store, Line(1, rent, 1m, target: bin, orderId: Guid.NewGuid()))).ShouldRefuse();

        issues.Should().ContainSingle().Which.Rule.Should().Be(BookingRuleNames.TaskUnknown);
        _fixture.Stock.Movements.Should().BeEmpty();
        _fixture.Rent.Recorded.Should().BeEmpty("eine ungeprüfte Id des Auftrags kommt nie ins Mietkonto");
    }

    [Fact]
    public async Task Ruecknahme_eines_Mietartikels_ohne_offene_Menge_bucht_mit_Hinweis_R_03()
    {
        var bin = _fixture.BinA();
        var rent = _fixture.Item("Rollwagen", group: 3);
        var position = _fixture.Position(rent, group: 3, status: 21, delivered: 4m);
        _fixture.Rent.Skip = movement => movement.IsReturn;

        var booked = (await _fixture.Book(BookingMode.Store, Line(1, rent, 2m, target: bin, position: position))).ShouldBook();

        booked.Warnings.Should().ContainSingle().Which.Should().StartWith("Zeile 1:").And.Contain("keine Menge offen");
        _fixture.Stock.QuantityAt(bin, rent).Should().Be(2m);
    }

    [Fact]
    public async Task Ruecknahme_Verkauf_auf_eine_Etappe_ohne_Ruecknahme_mindert_nur_deren_Positionen()
    {
        // Abweichung (Register): Das Original verteilt über den ganzen Auftrag (usp_WARE_SaveSimpleStorage.sql:544-560);
        // der Nachbau nimmt die Positionen, die «Artikel einlagern» für diese Etappe vorschlägt (R-L31).
        var bin = _fixture.BinA();
        var sales = _fixture.Item("Karton");
        var other = _fixture.Position(sales, status: 21, delivered: 5m, taskId: SecondTaskId, taskNumber: 2);
        var own = _fixture.Position(sales, status: 21, delivered: 1m, taskId: TaskId, taskNumber: 1);

        var booked = (await _fixture.Book(BookingMode.Store, Line(1, sales, 3m, target: bin, orderId: OrderId, taskId: TaskId))).ShouldBook();

        _fixture.Orders.Calls.Single().Select(delivery => (delivery.PositionId, delivery.QuantityDelta)).Should().Equal((own.PositionId, -1m));
        _fixture.Orders.Calls.Single().Should().NotContain(delivery => delivery.PositionId == other.PositionId);
        booked.Warnings.Should().ContainSingle().Which.Should().StartWith("Zeile 1: 2 ");
    }

    // ---- Valuta (Plausibilität) ------------------------------------------------------------------

    [Theory]
    [InlineData(-367, false)]
    [InlineData(-366, true)]
    [InlineData(0, true)]
    [InlineData(31, true)]
    [InlineData(32, false)]
    public async Task Valuta_liegt_hoechstens_ein_Jahr_zurueck_und_einen_Monat_voraus(int days, bool accepted)
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Karton");

        var result = await Book(BookingMode.Store, _fixture.Clock.Today.AddDays(days), StockMovementOrigin.Mask, Line(1, item, 1m, target: bin));

        if (accepted)
        {
            result.ShouldBook();
            _fixture.Stock.Movements.Single().ValueDate.Should().Be(_fixture.Clock.Today.AddDays(days));
        }
        else
        {
            result.ShouldFailWithRule(BookingRuleNames.ValueDateOutOfRange);
            _fixture.Stock.Movements.Should().BeEmpty();
        }
    }

    [Fact]
    public async Task Inventur_und_Umlagern_kennen_keine_Grenze_der_Valuta()
    {
        var a = _fixture.BinA("Zürich");
        var b = _fixture.BinA("Oerlikon");
        var item = _fixture.Item("Karton");
        _fixture.Stock.Put(a, item, 5m);
        var old = _fixture.Clock.Today.AddYears(-3);

        (await Book(BookingMode.Store, old, StockMovementOrigin.Inventory, Line(1, item, 1m, target: a))).ShouldBook();
        (await Book(BookingMode.Move, old, StockMovementOrigin.Mask, Line(1, item, 1m, source: a, target: b))).ShouldBook();

        _fixture.Stock.Movements.Select(movement => movement.ValueDate).Should().Equal(old, _fixture.Clock.Today);
    }

    private Task<Result<StockBookingResult>> Book(BookingMode mode, DateOnly valueDate, StockMovementOrigin origin, params StockBookingLineInput[] lines) =>
        _fixture.Service().BookAsync(
            new StockBookingRequest(Guid.NewGuid(), mode, valueDate, false, lines, null, SkipScopeCheck: false),
            origin,
            _fixture.User.Id?.Value,
            CancellationToken.None);
}

/// <summary>Was das Mietkonto für eine Bewegung erhalten muss.</summary>
internal sealed record RentLedgerMovementExpectation(StockMovement Movement)
{
    public Helios.Modules.Warehouse.Application.Rental.Common.RentLedgerMovement Value => new(
        Movement.Id.Value,
        Movement.IsReturn,
        Movement.OrderId!.Value,
        Movement.TaskId,
        Movement.PositionId,
        Movement.ItemId,
        Movement.Quantity,
        Movement.ValueDate,
        Movement.Text);
}

/// <summary>Zeile mit Ids, die es im Baum nicht gibt.</summary>
internal sealed class StockBookingLineInputBuilder(int number, Guid itemId, decimal quantity)
{
    private Guid? _target;

    public StockBookingLineInputBuilder WithTarget(Guid target)
    {
        _target = target;
        return this;
    }

    public Helios.Modules.Warehouse.Application.Common.Bookings.StockBookingLineInput Build() =>
        new(number, itemId, quantity, null, _target, "Test", null, null, null);
}
