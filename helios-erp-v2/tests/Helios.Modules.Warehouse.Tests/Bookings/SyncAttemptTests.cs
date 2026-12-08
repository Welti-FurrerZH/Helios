using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using static Helios.Modules.Warehouse.Tests.Bookings.BookingFixture;

namespace Helios.Modules.Warehouse.Tests.Bookings;

/// <summary>
/// Versuchszähler des Abgleichs (Nachzug zu Lager-Welle W3, Register A-124): Vorübergehend scheiternde
/// Bewegungen vorne in der Warteschlange blockieren die übrigen nicht; sie warten mit wachsendem Abstand und
/// bleiben nach einer festen Zahl Versuche stehen.
/// </summary>
public sealed class SyncAttemptTests
{
    /// <summary>Grund der Meldungen, die in diesen Tests am fehlenden Katalog scheitern.</summary>
    private const string CatalogUnavailable = "integration.item_catalog.unavailable";

    private readonly BookingFixture _fixture = new();
    private readonly HashSet<Guid> _failing = [];

    public SyncAttemptTests() =>
        _fixture.Orders.FailOn = delivery => _failing.Contains(delivery.MovementId) ? IntegrationErrors.Unavailable("item_catalog") : null;

    private static ICurrentUser Job() => StructureUsers.User(null, null, WarehouseSyncPermissions.Run);

    private Task<Result<SyncResult>> Sync(int take = 500, bool includeWaiting = false, ICurrentUser? user = null) =>
        new SyncWarehouseMovementsHandler(_fixture.Queue, _fixture.Orders, user ?? Job(), _fixture.Clock)
            .Handle(new SyncWarehouseMovements(take, includeWaiting), CancellationToken.None);

    [Fact]
    public async Task Fuenfhundert_scheiternde_Bewegungen_blockieren_die_gesunde_dahinter_nicht()
    {
        // Vor dem Versuchszähler nahm jeder Lauf dieselben 500 ältesten; die gesunde Bewegung kam nie an die Reihe.
        var failing = Enumerable.Range(1, 500).Select(at => Failing(at)).ToList();
        var healthy = Movement(at: 501);

        // Ein voller Block lässt die letzte Buchung für den nächsten Lauf (R-L29): 499 gemeldet, alle gescheitert.
        (await Sync()).Value.Should().Be(new SyncResult(0, 0, 499));

        failing.Take(499).Should().OnlyContain(movement => movement.OrderSync == SyncState.Pending && movement.SyncAttempts == 1);
        failing.Take(499).Should().OnlyContain(movement => movement.LastSyncAttemptAt == _fixture.Clock.UtcNow);
        failing[499].SyncAttempts.Should().Be(0);
        healthy.SyncAttempts.Should().Be(0, "sie stand noch nicht im Block");
        _fixture.Orders.Calls.Count.Should().BeLessThanOrEqualTo(3 + BookingLimits.MaxIsolationCalls);

        // Der nächste Lauf nimmt die Bewegungen ohne Fehlschlag zuerst; die 499 gescheiterten warten.
        var calls = _fixture.Orders.Calls.Count;
        (await Sync()).Value.Should().Be(new SyncResult(1, 0, 1));

        healthy.OrderSync.Should().Be(SyncState.Done);
        _fixture.Queue.Batches[^1].Should().Equal(failing[499], healthy);
        failing[499].SyncAttempts.Should().Be(1);
        (_fixture.Orders.Calls.Count - calls).Should().Be(3, "ein Aufruf zu zweit, dann jede Meldung allein");

        // Und danach ist bis zum Ablauf des Abstands nichts mehr zu tun.
        (await Sync()).Value.Should().Be(new SyncResult(0, 0, 0));
        _fixture.Orders.Calls.Should().HaveCount(calls + 3);
    }

    [Fact]
    public async Task Gescheiterte_warten_mit_wachsendem_Abstand_und_neue_gehen_im_selben_Lauf_voraus()
    {
        var failing = Enumerable.Range(1, 400).Select(at => Failing(at)).ToList();
        (await Sync()).Value.Should().Be(new SyncResult(0, 0, 400));
        var first = _fixture.Clock.UtcNow;

        // Nach 14 Minuten ist noch keine fällig, nach 15 Minuten alle.
        _fixture.Clock.UtcNow = first.AddMinutes(14);
        var newcomer = Movement(at: 600);
        (await Sync()).Value.Should().Be(new SyncResult(1, 0, 0));
        newcomer.OrderSync.Should().Be(SyncState.Done);

        _fixture.Clock.UtcNow = first.AddMinutes(15);
        var second = Movement(at: 700);
        var calls = _fixture.Orders.Calls.Count;
        (await Sync()).Value.Should().Be(new SyncResult(1, 0, 400));

        second.OrderSync.Should().Be(SyncState.Done, "die neue Bewegung steht vorn und hat ihre eigenen Aufrufe zum Isolieren");
        _fixture.Queue.Batches[^1][0].Should().BeSameAs(second);
        (_fixture.Orders.Calls.Count - calls).Should().BeLessThanOrEqualTo(1 + 2 + BookingLimits.MaxIsolationCalls);

        // Einen weiteren Fehlschlag erhält nur, wer allein gesendet wurde und gescheitert ist.
        var twice = failing.Where(movement => movement.SyncAttempts == 2).ToList();
        twice.Should().NotBeEmpty();
        twice.Count.Should().BeLessThanOrEqualTo(BookingLimits.MaxIsolationCalls);
        twice.Should().OnlyContain(movement => movement.LastSyncAttemptAt == first.AddMinutes(15));
        failing.Except(twice).Should().OnlyContain(movement => movement.SyncAttempts == 1 && movement.LastSyncAttemptAt == first);

        // Wer zweimal gescheitert ist, wartet 30 Minuten; die übrigen sind wieder an der Reihe.
        _fixture.Clock.UtcNow = first.AddMinutes(30);
        await Sync();
        _fixture.Queue.Batches[^1].Should().OnlyContain(movement => !twice.Contains(movement));
        _fixture.Queue.Batches[^1].Should().HaveCount(400 - twice.Count);
    }

    [Fact]
    public async Task Eine_gesunde_Bewegung_unter_scheiternden_bleibt_nicht_wegen_fremder_Fehler_stehen()
    {
        // Die gesunde Bewegung steht im zweiten Aufruf zu 200; die Aufrufe zum Isolieren verbraucht der erste.
        var movements = new List<StockMovement>();
        for (var at = 1; at <= 301; at++)
        {
            movements.Add(at == 251 ? Movement(at) : Failing(at));
        }

        var healthy = movements[250];
        (await Sync()).Value.Should().Be(new SyncResult(0, 0, 301));
        healthy.OrderSync.Should().Be(SyncState.Pending);
        healthy.SyncAttempts.Should().Be(1, "ihr Aufruf ist gescheitert, ohne dass sie allein an die Reihe kam");

        var runs = 0;
        while (healthy.OrderSync == SyncState.Pending && runs < 20)
        {
            _fixture.Clock.UtcNow += StockSyncRules.DelayAfter(1);
            await Sync();
            runs++;
        }

        healthy.OrderSync.Should().Be(SyncState.Done, "die allein gescheiterten rücken hinter sie, bis sie an der Reihe ist");
        healthy.SyncAttempts.Should().Be(1, "fremde Fehler zählen ihr keinen weiteren Fehlschlag");
        runs.Should().BeLessThan(20);
        movements.Where(movement => movement != healthy).Should().OnlyContain(movement => movement.OrderSync == SyncState.Pending);
    }

    [Fact]
    public async Task Nach_zehn_Fehlschlaegen_bleibt_die_Bewegung_stehen_wird_gezaehlt_und_von_Hand_gemeldet()
    {
        var stuck = Failing(at: 1);

        for (var attempt = 1; attempt <= StockSyncRules.MaxAttempts; attempt++)
        {
            var result = (await Sync()).Value;
            stuck.SyncAttempts.Should().Be(attempt);
            result.Should().Be(new SyncResult(0, 0, 1, attempt == StockSyncRules.MaxAttempts ? 1 : 0));

            // Vor Ablauf des Abstands versucht der Abgleich sie nicht.
            var calls = _fixture.Orders.Calls.Count;
            _fixture.Clock.UtcNow += StockSyncRules.DelayAfter(attempt) - TimeSpan.FromSeconds(1);
            (await Sync()).Value.Failed.Should().Be(0);
            _fixture.Orders.Calls.Should().HaveCount(calls);
            _fixture.Clock.UtcNow += TimeSpan.FromSeconds(1);
        }

        // Stehen geblieben: Auch Tage später nimmt der Abgleich sie nicht mehr von selbst, meldet sie aber.
        _fixture.Clock.UtcNow += TimeSpan.FromDays(30);
        var before = _fixture.Orders.Calls.Count;
        (await Sync()).Value.Should().Be(new SyncResult(0, 0, 0, 1));
        _fixture.Orders.Calls.Should().HaveCount(before);
        stuck.OrderSync.Should().Be(SyncState.Pending);

        var healthy = Movement(at: 2);
        (await Sync()).Value.Should().Be(new SyncResult(1, 0, 0, 1));
        healthy.OrderSync.Should().Be(SyncState.Done);

        var backlog = await new GetWarehouseSyncBacklogHandler(_fixture.Queue, Job()).Handle(new GetWarehouseSyncBacklog(), CancellationToken.None);
        backlog.Value.Should().BeEquivalentTo(new SyncBacklog(1, 0, 1) { Reasons = [new SyncBacklogReason(CatalogUnavailable, 1, 1)] });

        // Von Hand, solange der Fehler besteht: Der Zähler bleibt, der Zeitpunkt folgt.
        (await Sync(includeWaiting: true)).Value.Should().Be(new SyncResult(0, 0, 1, 1));
        stuck.SyncAttempts.Should().Be(StockSyncRules.MaxAttempts);
        stuck.LastSyncAttemptAt.Should().Be(_fixture.Clock.UtcNow);

        // Von Hand nach der Behebung.
        _failing.Clear();
        (await Sync(includeWaiting: true)).Value.Should().Be(new SyncResult(1, 0, 0, 0));
        stuck.OrderSync.Should().Be(SyncState.Done);
        (await new GetWarehouseSyncBacklogHandler(_fixture.Queue, Job()).Handle(new GetWarehouseSyncBacklog(), CancellationToken.None))
            .Value.Should().Be(new SyncBacklog(0, 0, 0));
    }

    [Fact]
    public async Task Von_Hand_kommen_auch_wartende_Bewegungen_sofort_an_die_Reihe()
    {
        var waiting = Failing(at: 1);
        await Sync();
        waiting.SyncAttempts.Should().Be(1);
        _failing.Clear();

        (await Sync()).Value.Should().Be(new SyncResult(0, 0, 0));
        (await Sync(includeWaiting: true)).Value.Should().Be(new SyncResult(1, 0, 0));

        waiting.OrderSync.Should().Be(SyncState.Done);
    }

    [Fact]
    public async Task Der_Aufruf_der_Route_ohne_weitere_Angabe_ist_der_Aufruf_von_Hand()
    {
        // Die Route «sync» sendet den Befehl nur mit der Anzahl; so nimmt der Administrator auch stehen gebliebene.
        new SyncWarehouseMovements(200).IncludeWaiting.Should().BeTrue();
        new SyncWarehouseMovements().Take.Should().Be(BookingLimits.MaxSyncTake);
        var waiting = Failing(at: 1);
        await Sync();
        _failing.Clear();

        var byHand = await new SyncWarehouseMovementsHandler(_fixture.Queue, _fixture.Orders, Job(), _fixture.Clock)
            .Handle(new SyncWarehouseMovements(200), CancellationToken.None);

        byHand.Value.Should().Be(new SyncResult(1, 0, 0));
        waiting.OrderSync.Should().Be(SyncState.Done);
    }

    [Fact]
    public async Task Die_Warteschlange_nimmt_die_wenigsten_Versuche_zuerst_und_darin_die_aeltesten()
    {
        var old = Failing(at: 1);
        await Sync();
        Advance(1);
        await Sync();
        old.SyncAttempts.Should().Be(2);
        var once = Failing(at: 2);
        Advance(2);
        await Sync();
        once.SyncAttempts.Should().Be(1);
        old.SyncAttempts.Should().Be(3);
        var newer = Movement(at: 4);
        var newest = Movement(at: 5);
        _fixture.Clock.UtcNow += TimeSpan.FromDays(2);
        _failing.Clear();

        await Sync();

        _fixture.Queue.Batches[^1].Should().Equal(newer, newest, once, old);
        _fixture.Stock.Movements.Should().OnlyContain(movement => movement.OrderSync == SyncState.Done);
    }

    [Fact]
    public async Task Ein_Konflikt_und_ein_fehlender_Auftrag_zaehlen_keinen_Fehlschlag()
    {
        var movement = Movement(at: 1);
        _fixture.Orders.Failure = new ConflictError("Gleichzeitig geändert.");

        (await Sync()).Value.Should().Be(new SyncResult(0, 0, 1));
        movement.SyncAttempts.Should().Be(0, "ein Konflikt liegt nicht an der Bewegung");

        _fixture.Orders.Failure = new ForbiddenError("Recht fehlt");
        (await Sync()).Value.Should().Be(new SyncResult(0, 0, 1));
        movement.SyncAttempts.Should().Be(0);

        _fixture.Orders.Failure = null;
        _fixture.Orders.IsAvailable = false;
        (await Sync()).Value.Should().Be(new SyncResult(0, 0, 1));
        movement.SyncAttempts.Should().Be(0);
        movement.LastSyncAttemptAt.Should().BeNull();

        _fixture.Orders.IsAvailable = true;
        (await Sync()).Value.Should().Be(new SyncResult(1, 0, 0));
    }

    [Fact]
    public async Task Scheitert_alles_an_einer_Regel_zaehlt_ein_Fehlschlag_und_spaeter_lehnt_der_Auftrag_die_Meldung_ab()
    {
        // Scheitert alles, liegt es am Auftrag: offen mit Fehlschlag. Beantwortet der Auftrag später etwas anderes,
        // geht die allein an der Regel scheiternde Meldung auf «abgelehnt».
        var poison = Movement(at: 1);
        _fixture.Orders.FailOn = delivery => delivery.MovementId == poison.Id.Value
            ? WarehouseErrors.Rule("order.warehouse.price_missing", "Für den Ersatzartikel gibt es keinen Preis.")
            : null;

        (await Sync()).Value.Should().Be(new SyncResult(0, 0, 1));
        poison.OrderSync.Should().Be(SyncState.Pending);
        poison.SyncAttempts.Should().Be(1);

        Advance(1);
        var healthy = Movement(at: 2);
        (await Sync()).Value.Should().Be(new SyncResult(1, 1, 0));
        healthy.OrderSync.Should().Be(SyncState.Done);
        poison.OrderSync.Should().Be(SyncState.Rejected);
        poison.SyncNote.Should().Be("order.warehouse.price_missing");
        poison.SyncAttempts.Should().Be(1, "abgelehnt ist kein Fehlschlag mehr");
    }

    [Fact]
    public async Task Zusammengefasste_Zeilen_einer_Position_tragen_denselben_Zaehler()
    {
        var bin = _fixture.BinA();
        var item = _fixture.Item("Karton");
        var booking = Guid.NewGuid();
        var position = Guid.NewGuid();
        var first = Movement(at: 1, booking: booking, line: 1, positionId: position, bin: bin, item: item);
        var second = Movement(at: 1, booking: booking, line: 2, positionId: position, bin: bin, item: item);
        _failing.Add(first.Id.Value);

        (await Sync()).Value.Should().Be(new SyncResult(0, 0, 2));

        first.SyncAttempts.Should().Be(1);
        second.SyncAttempts.Should().Be(1, "eine Meldung, ein Zähler (R-L29)");
        _fixture.Orders.Calls.Should().ContainSingle().Which.Should().ContainSingle().Which.QuantityDelta.Should().Be(2m);
    }

    [Fact]
    public async Task Der_Stand_der_Warteschlange_ist_nur_fuer_Administrator_oder_Systembenutzer()
    {
        Failing(at: 1);
        Movement(at: 2);
        await Sync(take: 1);
        var query = new GetWarehouseSyncBacklog();

        (await new GetWarehouseSyncBacklogHandler(_fixture.Queue, _fixture.User).Handle(query, CancellationToken.None)).ShouldFailWith<ForbiddenError>();
        (await new GetWarehouseSyncBacklogHandler(_fixture.Queue, StructureUsers.Anonymous()).Handle(query, CancellationToken.None)).ShouldFailWith<UnauthorizedError>();
        var result = await new GetWarehouseSyncBacklogHandler(_fixture.Queue, _fixture.Structure.Administrator()).Handle(query, CancellationToken.None);
        result.Value.Should().BeEquivalentTo(new SyncBacklog(2, 1, 0) { Reasons = [new SyncBacklogReason(CatalogUnavailable, 1, 0)] });
    }

    [Fact]
    public async Task Ein_Lauf_mit_Abschnitten_hat_je_Abschnitt_eigene_Aufrufe_zum_Isolieren()
    {
        var fresh = Enumerable.Range(1, 2).Select(at => Item(Failing(at))).ToList();
        var retries = Enumerable.Range(3, 2).Select(at => Item(Failing(at))).ToList();
        var single = Item(Failing(9));

        var outcome = await BookingOrderReport.ReportPhasesAsync(_fixture.Orders, [fresh, retries, [single]], isolateFailures: true, CancellationToken.None);

        var all = fresh.Concat(retries).Append(single).ToList();
        outcome.Failed.Should().Be(5);
        outcome.FailedInCall.Should().Equal(all);
        outcome.FailedAlone.Should().Equal(all, "zwei Meldungen teilt ein Aufruf in zwei einzelne");
        _fixture.Orders.Calls.Select(call => call.Count).Should().Equal(2, 1, 1, 2, 1, 1, 1);

        // Ohne Isolieren (Buchung) endet der Lauf am ersten Fehler und nennt keine einzelnen Meldungen.
        var booking = await BookingOrderReport.ReportAsync(_fixture.Orders, fresh, isolateFailures: false, CancellationToken.None);
        booking.FailedAtFirstCall.Should().BeTrue();
        booking.FailedInCall.Should().BeEmpty();
        booking.FailedAlone.Should().BeEmpty();
    }

    private static OrderReportItem Item(StockMovement movement) =>
        new(new WarehouseDelivery(movement.Id.Value, movement.PositionId!.Value, movement.Quantity, null), [movement]);

    private void Advance(int attempts) => _fixture.Clock.UtcNow += StockSyncRules.DelayAfter(attempts);

    private StockMovement Failing(int at)
    {
        var movement = Movement(at);
        _failing.Add(movement.Id.Value);
        return movement;
    }

    private StockMovement Movement(int at, Guid? booking = null, int line = 1, Guid? positionId = null, StorageLocation? bin = null, Guid? item = null)
    {
        var draft = new StockMovementDraft(
            booking ?? Guid.NewGuid(),
            line,
            StockMovementKind.Outbound,
            item ?? Guid.NewGuid(),
            1m,
            bin?.Id ?? StorageLocationId.New(),
            "Pfad",
            null,
            string.Empty,
            _fixture.ValueDate,
            null,
            null,
            OrderId,
            TaskId,
            positionId ?? Guid.NewGuid(),
            false,
            StockMovementOrigin.Mask,
            null,
            "Test",
            NeedsOrderSync: true);
        var movement = StockMovement.Record(StockMovementId.New(), draft, new DateTimeOffset(2026, 11, 1, 8, 0, 0, TimeSpan.Zero).AddMinutes(at));
        _fixture.Stock.Movements.Add(movement);
        return movement;
    }
}
