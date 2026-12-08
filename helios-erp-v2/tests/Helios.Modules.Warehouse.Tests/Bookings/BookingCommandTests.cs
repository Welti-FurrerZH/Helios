using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Bookings;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;
using static Helios.Modules.Warehouse.Tests.Bookings.BookingFixture;

namespace Helios.Modules.Warehouse.Tests.Bookings;

/// <summary>Befehle <see cref="BookStock"/> und <see cref="SyncWarehouseMovements"/> (Paket LB).</summary>
public sealed class BookingCommandTests
{
    private readonly BookingFixture _fixture = new();

    private static ICurrentUser Job() => StructureUsers.User(null, null, WarehouseSyncPermissions.Run);

    private Task<Result<SyncResult>> Sync(ICurrentUser? user = null, int take = 500, bool includeWaiting = false) =>
        new SyncWarehouseMovementsHandler(_fixture.Queue, _fixture.Orders, user ?? Job(), _fixture.Clock)
            .Handle(new SyncWarehouseMovements(take, includeWaiting), CancellationToken.None);

    // ---- BookStock -------------------------------------------------------------------------------

    [Fact]
    public async Task Buchen_verlangt_das_Recht_Aendern()
    {
        var service = Substitute.For<IStockBookingService>();
        var handler = new BookStockHandler(service, _fixture.Structure.With(WarehousePermissions.StockView), _fixture.Clock);

        var result = await handler.Handle(new BookStock(Guid.NewGuid(), BookingMode.Store, null, false, []), CancellationToken.None);

        result.ShouldFailWith<ForbiddenError>();
        await service.DidNotReceiveWithAnyArgs().BookAsync(default!, default, default, default);
    }

    [Fact]
    public async Task Buchen_aus_der_Maske_mit_Valuta_heute_und_Ruecknahme_nur_beim_Einlagern()
    {
        var service = Substitute.For<IStockBookingService>();
        service.BookAsync(default!, default, default, default).ReturnsForAnyArgs(Result.Ok(new StockBookingResult(Guid.Empty, 0, [], [], true, [])));
        var user = _fixture.User;
        var handler = new BookStockHandler(service, user, _fixture.Clock);
        var lines = new[] { Line(1, Guid.NewGuid(), 1m) };

        await handler.Handle(new BookStock(Guid.NewGuid(), BookingMode.Remove, null, true, lines), CancellationToken.None);

        await service.Received(1).BookAsync(
            Arg.Is<StockBookingRequest>(request =>
                request.ValueDate == _fixture.Clock.Today
                && !request.IsReturn
                && !request.SkipScopeCheck
                && request.InventoryRunId == null
                && request.Lines.Count == 1),
            StockMovementOrigin.Mask,
            user.Id!.Value.Value,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Die_Form_der_Anfrage_wird_geprueft()
    {
        var validator = new BookStockValidator();
        var line = Line(1, Guid.NewGuid(), 1m);

        validator.Validate(new BookStock(Guid.Empty, BookingMode.Store, null, false, [line])).IsValid.Should().BeFalse();
        validator.Validate(new BookStock(Guid.NewGuid(), (BookingMode)9, null, false, [line])).IsValid.Should().BeFalse();
        validator.Validate(new BookStock(Guid.NewGuid(), BookingMode.Store, null, false, [])).IsValid.Should().BeFalse();
        validator.Validate(new BookStock(Guid.NewGuid(), BookingMode.Store, null, false, [line, line])).IsValid.Should().BeFalse();
        validator.Validate(new BookStock(Guid.NewGuid(), BookingMode.Store, null, false, Enumerable.Range(1, 201).Select(n => Line(n, Guid.NewGuid(), 1m)).ToList())).IsValid.Should().BeFalse();
        validator.Validate(new BookStock(Guid.NewGuid(), BookingMode.Store, null, false, [line])).IsValid.Should().BeTrue();
    }

    // ---- Abgleich --------------------------------------------------------------------------------

    [Fact]
    public async Task Abgleich_meldet_offene_Bewegungen_mit_denselben_Ids_wie_die_Buchung()
    {
        var a = _fixture.BinA("Zürich");
        var b = _fixture.BinA("Oerlikon");
        var item = _fixture.Item("Karton");
        _fixture.Stock.Put(a, item, 3m);
        _fixture.Stock.Put(b, item, 3m);
        var position = _fixture.Position(item, quantity: 5m);
        _fixture.Orders.Failure = new BusinessRuleError("Gerade nicht.");
        (await _fixture.Book(
            BookingMode.Remove,
            Line(1, item, 3m, source: a, position: position),
            Line(2, item, 2m, source: b, position: position))).ShouldBook();
        var booked = _fixture.Orders.Calls.Single().Single();
        _fixture.Orders.Failure = null;

        var result = await Sync();

        result.Value.Should().Be(new SyncResult(2, 0, 0));
        var resent = _fixture.Orders.Calls[1].Single();
        resent.MovementId.Should().Be(booked.MovementId);
        resent.QuantityDelta.Should().Be(5m);
        resent.SubstituteItemId.Should().Be(item, "ohne gelesene Position nennt der Abgleich den Artikel; der Auftrag vergleicht selbst");
        _fixture.Stock.Movements.Should().OnlyContain(movement => movement.OrderSync == SyncState.Done);
    }

    [Fact]
    public async Task Abgleich_erkennt_schon_erfasste_Meldungen_und_meldet_Ruecknahmen_negativ()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Karton");
        var position = _fixture.Position(item, status: 21, delivered: 3m);
        (await _fixture.Book(BookingMode.Store, Line(1, item, 2m, target: bin, position: position))).ShouldBook();
        var movement = _fixture.Stock.Movements.Single();
        movement.OrderSync.Should().Be(SyncState.Done);

        // Der Stand 2 ging verloren (z. B. gescheitertes Speichern danach): Der Auftrag kennt die Meldung schon.
        var stale = Recreate(movement);
        _fixture.Stock.Movements.Clear();
        _fixture.Stock.Movements.Add(stale);

        var result = await Sync();

        result.Value.Should().Be(new SyncResult(1, 0, 0));
        _fixture.Orders.Calls[1].Should().Equal(new WarehouseDelivery(movement.Id.Value, position.PositionId, -2m, null));
        stale.OrderSync.Should().Be(SyncState.Done);
    }

    [Fact]
    public async Task Abgleich_lehnt_Bewegungen_ohne_meldbaren_Bezug_ab_und_zaehlt_Ablehnungen_des_Auftrags()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Karton");
        var orphan = Movement(StockMovementKind.Transfer, bin, item, positionId: null);
        var rejected = Movement(StockMovementKind.Outbound, bin, item, positionId: Guid.NewGuid());
        _fixture.Stock.Movements.AddRange([orphan, rejected]);
        _fixture.Orders.Reject = _ => "order.warehouse.position_unknown";

        var result = await Sync();

        result.Value.Should().Be(new SyncResult(0, 2, 0));
        orphan.OrderSync.Should().Be(SyncState.Rejected);
        orphan.SyncNote.Should().Be(BookingRuleNames.NotReportable);
        rejected.SyncNote.Should().Be("order.warehouse.position_unknown");
    }

    [Fact]
    public async Task Ein_voller_Block_laesst_die_letzte_Buchung_fuer_den_naechsten_Lauf()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Karton");
        var position = Guid.NewGuid();
        var first = Movement(StockMovementKind.Outbound, bin, item, position, booking: Guid.NewGuid(), at: 1);
        var cutBooking = Guid.NewGuid();
        var second = Movement(StockMovementKind.Outbound, bin, item, position, booking: cutBooking, at: 2, line: 1);
        var third = Movement(StockMovementKind.Outbound, bin, item, position, booking: cutBooking, at: 2, line: 2);
        _fixture.Stock.Movements.AddRange([first, second, third]);

        var result = await Sync(take: 2);

        result.Value.Should().Be(new SyncResult(1, 0, 0));
        _fixture.Orders.Calls.Single().Should().ContainSingle().Which.MovementId.Should().Be(first.Id.Value);
        second.OrderSync.Should().Be(SyncState.Pending);
        third.OrderSync.Should().Be(SyncState.Pending);
    }

    [Fact]
    public async Task Abgleich_ohne_Auftrag_laesst_alles_offen_und_scheitert_nicht()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Karton");
        _fixture.Stock.Movements.Add(Movement(StockMovementKind.Outbound, bin, item, Guid.NewGuid()));
        _fixture.Orders.IsAvailable = false;

        var result = await Sync();

        result.Value.Should().Be(new SyncResult(0, 0, 1));
        _fixture.Orders.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Abgleich_scheitert_ohne_neue_Versuche_im_selben_Scope()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Karton");
        _fixture.Stock.Movements.Add(Movement(StockMovementKind.Outbound, bin, item, Guid.NewGuid()));
        _fixture.Orders.Failure = new ConflictError("Gleichzeitig geändert.");

        var result = await Sync();

        result.Value.Should().Be(new SyncResult(0, 0, 1));
        _fixture.Orders.Calls.Should().ContainSingle();
    }

    [Fact]
    public async Task Eine_dauerhaft_scheiternde_Meldung_blockiert_die_folgenden_nicht()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Karton");
        var before = Movement(StockMovementKind.Outbound, bin, item, Guid.NewGuid(), at: 1);
        var poison = Movement(StockMovementKind.Outbound, bin, item, Guid.NewGuid(), at: 2);
        var after = Movement(StockMovementKind.Outbound, bin, item, Guid.NewGuid(), at: 3);
        _fixture.Stock.Movements.AddRange([before, poison, after]);
        _fixture.Orders.FailOn = delivery => delivery.MovementId == poison.Id.Value
            ? WarehouseErrors.Rule("order.warehouse.price_missing", "Für den Ersatzartikel gibt es keinen Preis.")
            : null;

        var first = await Sync();

        first.Value.Should().Be(new SyncResult(2, 1, 0));
        before.OrderSync.Should().Be(SyncState.Done);
        after.OrderSync.Should().Be(SyncState.Done, "die Meldung nach der scheiternden wird trotzdem gemeldet");
        poison.OrderSync.Should().Be(SyncState.Rejected);
        poison.SyncNote.Should().Be("order.warehouse.price_missing");
        _fixture.Orders.Calls.Count.Should().BeLessThanOrEqualTo(1 + BookingLimits.MaxIsolationCalls);

        var later = Movement(StockMovementKind.Outbound, bin, item, Guid.NewGuid(), at: 4);
        _fixture.Stock.Movements.Add(later);
        (await Sync()).Value.Should().Be(new SyncResult(1, 0, 0));
        later.OrderSync.Should().Be(SyncState.Done);
    }

    [Fact]
    public async Task Fehlt_der_Anschluss_bleibt_die_Meldung_offen_und_die_uebrigen_gehen_durch()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Karton");
        var waiting = Movement(StockMovementKind.Outbound, bin, item, Guid.NewGuid(), at: 1);
        var other = Movement(StockMovementKind.Outbound, bin, item, Guid.NewGuid(), at: 2);
        _fixture.Stock.Movements.AddRange([waiting, other]);
        _fixture.Orders.FailOn = delivery => delivery.MovementId == waiting.Id.Value ? IntegrationErrors.Unavailable("item_catalog") : null;

        (await Sync()).Value.Should().Be(new SyncResult(1, 0, 1));

        waiting.OrderSync.Should().Be(SyncState.Pending, "ein fehlender Anschluss ist vorübergehend");
        waiting.SyncAttempts.Should().Be(1);
        waiting.LastSyncAttemptAt.Should().Be(_fixture.Clock.UtcNow);
        other.OrderSync.Should().Be(SyncState.Done);
        _fixture.Orders.FailOn = _ => null;

        // Nach einem Fehlschlag wartet die Bewegung 15 Minuten.
        (await Sync()).Value.Should().Be(new SyncResult(0, 0, 0));
        _fixture.Clock.UtcNow += StockSyncRules.DelayAfter(1);
        (await Sync()).Value.Should().Be(new SyncResult(1, 0, 0));
        waiting.OrderSync.Should().Be(SyncState.Done);
    }

    [Fact]
    public async Task Scheitert_jede_Meldung_bleibt_alles_offen_und_die_Aufrufe_sind_begrenzt()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Karton");
        var movements = Enumerable.Range(1, 300).Select(at => Movement(StockMovementKind.Outbound, bin, item, Guid.NewGuid(), at: at)).ToList();
        _fixture.Stock.Movements.AddRange(movements);
        _fixture.Orders.FailOn = _ => WarehouseErrors.Rule("order.warehouse.broken", "Der Auftrag scheitert an allem.");

        (await Sync()).Value.Should().Be(new SyncResult(0, 0, 300));

        movements.Should().OnlyContain(movement => movement.OrderSync == SyncState.Pending, "scheitert alles, liegt es am Auftrag, nicht an der Meldung");
        _fixture.Orders.Calls.Count.Should().Be(2 + BookingLimits.MaxIsolationCalls, "zwei Abschnitte und höchstens 64 Aufrufe zum Isolieren");
    }

    [Fact]
    public async Task Ein_Konflikt_wird_nicht_isoliert()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Karton");
        _fixture.Stock.Movements.AddRange(Enumerable.Range(1, 3).Select(at => Movement(StockMovementKind.Outbound, bin, item, Guid.NewGuid(), at: at)));
        _fixture.Orders.FailOn = _ => new ConflictError("Gleichzeitig geändert.");

        (await Sync()).Value.Should().Be(new SyncResult(0, 0, 3));

        _fixture.Orders.Calls.Should().ContainSingle();
    }

    [Fact]
    public void Nur_Pruefung_und_Geschaeftsregel_lehnen_eine_allein_scheiternde_Meldung_ab()
    {
        BookingOrderReport.PermanentRule([WarehouseErrors.Rule("order.warehouse.x", "x")]).Should().Be("order.warehouse.x");
        BookingOrderReport.PermanentRule([new ValidationError("QuantityDelta", "Menge")]).Should().Be(ErrorCodes.Validation.Failed);
        BookingOrderReport.PermanentRule([new BusinessRuleError("ohne Regelname")]).Should().Be(ErrorCodes.BusinessRule.Violated);
        BookingOrderReport.PermanentRule([IntegrationErrors.Unavailable("item_catalog")]).Should().BeNull();
        BookingOrderReport.PermanentRule([new NotFoundError("Position", Guid.NewGuid())]).Should().BeNull();
        BookingOrderReport.PermanentRule([new ConflictError("Konflikt")]).Should().BeNull();
        BookingOrderReport.PermanentRule([]).Should().BeNull();

        BookingOrderReport.IsIsolable([new NotFoundError("Position", Guid.NewGuid())]).Should().BeTrue();
        BookingOrderReport.IsIsolable([new ConflictError("Konflikt")]).Should().BeFalse();
        BookingOrderReport.IsIsolable([new UnauthorizedError()]).Should().BeFalse();
        BookingOrderReport.IsIsolable([new ForbiddenError("Recht fehlt")]).Should().BeFalse();
    }

    [Fact]
    public async Task Abgleich_nur_fuer_Administrator_oder_Systembenutzer()
    {
        (await Sync(_fixture.User)).ShouldFailWith<ForbiddenError>();
        (await Sync(StructureUsers.Anonymous())).ShouldFailWith<UnauthorizedError>();
        (await Sync(_fixture.Structure.Administrator())).IsSuccess.Should().BeTrue();
        (await Sync(Job())).IsSuccess.Should().BeTrue();
    }

    private StockMovement Movement(
        StockMovementKind kind,
        StorageLocation bin,
        Guid item,
        Guid? positionId,
        Guid? booking = null,
        int at = 0,
        int line = 1)
    {
        var draft = new StockMovementDraft(
            booking ?? Guid.NewGuid(),
            line,
            kind,
            item,
            1m,
            kind == StockMovementKind.Inbound ? null : bin.Id,
            "Pfad",
            kind == StockMovementKind.Outbound ? null : kind == StockMovementKind.Transfer ? _fixture.BinA("Ziel").Id : bin.Id,
            "Pfad",
            _fixture.ValueDate,
            null,
            null,
            OrderId,
            TaskId,
            positionId,
            false,
            StockMovementOrigin.Mask,
            null,
            "Test",
            NeedsOrderSync: true);
        return StockMovement.Record(StockMovementId.New(), draft, _fixture.Clock.UtcNow.AddMinutes(at));
    }

    private static StockMovement Recreate(StockMovement movement) =>
        StockMovement.Record(
            movement.Id,
            new StockMovementDraft(
                movement.BookingId,
                movement.LineNumber,
                movement.Kind,
                movement.ItemId,
                movement.Quantity,
                movement.FromLocationId,
                movement.FromPath,
                movement.ToLocationId,
                movement.ToPath,
                movement.ValueDate,
                movement.BookedByUserId,
                movement.CustomerId,
                movement.OrderId,
                movement.TaskId,
                movement.PositionId,
                movement.IsReturn,
                movement.Origin,
                null,
                movement.Text,
                NeedsOrderSync: true),
            movement.BookedAt);
}
