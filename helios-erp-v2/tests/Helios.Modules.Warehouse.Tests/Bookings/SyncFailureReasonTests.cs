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
/// Nachbesserung zum Versuchszähler des Abgleichs (Nachzug zu Lager-Welle W3): Der Grund eines Fehlschlags steht
/// an der Bewegung und ist je Grund zählbar; eine Ausnahme oder ein unbekannter Fehler aus dem Befehl des Auftrags
/// zählt als Fehlschlag, statt jeden Lauf an derselben Bewegung abzubrechen.
/// </summary>
public sealed class SyncFailureReasonTests
{
    private const string CatalogUnavailable = "integration.item_catalog.unavailable";
    private const string PriceMissing = "order.warehouse.price_missing";
    private const string Thrown = "unexpected.InvalidOperationException";

    private readonly BookingFixture _fixture = new();
    private readonly Dictionary<Guid, IError> _failing = [];
    private readonly HashSet<Guid> _throwing = [];

    public SyncFailureReasonTests()
    {
        _fixture.Orders.FailOn = delivery => _failing.GetValueOrDefault(delivery.MovementId);
        _fixture.Orders.ThrowOn = delivery => _throwing.Contains(delivery.MovementId)
            ? new InvalidOperationException("Kunde Muster AG: Sequence contains no elements")
            : null;
    }

    private static ICurrentUser Job() => StructureUsers.User(null, null, WarehouseSyncPermissions.Run);

    private Task<Result<SyncResult>> Sync(bool includeWaiting = false) =>
        new SyncWarehouseMovementsHandler(_fixture.Queue, _fixture.Orders, Job(), _fixture.Clock)
            .Handle(new SyncWarehouseMovements(500, includeWaiting), CancellationToken.None);

    private async Task<SyncBacklog> Backlog() =>
        (await new GetWarehouseSyncBacklogHandler(_fixture.Queue, Job()).Handle(new GetWarehouseSyncBacklog(), CancellationToken.None)).Value;

    // ---------------------------------------------------------------------------
    // Grund des Fehlschlags
    // ---------------------------------------------------------------------------

    [Fact]
    public async Task Der_Grund_des_eigenen_Fehlschlags_steht_an_der_Bewegung_und_verschwindet_mit_dem_Erfolg()
    {
        var catalog = Movement(at: 1);
        var rule = Movement(at: 2);
        _failing[catalog.Id.Value] = IntegrationErrors.Unavailable("item_catalog");
        _failing[rule.Id.Value] = WarehouseErrors.Rule(PriceMissing, "Für den Ersatzartikel von Kunde Muster AG gibt es keinen Preis.");

        (await Sync()).Value.Should().Be(new SyncResult(0, 0, 2));

        catalog.SyncNote.Should().Be(CatalogUnavailable);
        rule.SyncNote.Should().Be(PriceMissing, "der Regelname, nie der Text der Meldung");
        rule.OrderSync.Should().Be(SyncState.Pending, "scheitert alles, lehnt der Abgleich nichts ab");
        (await Backlog()).Should().BeEquivalentTo(
            new SyncBacklog(2, 2, 0) { Reasons = [new SyncBacklogReason(CatalogUnavailable, 1, 0), new SyncBacklogReason(PriceMissing, 1, 0)] },
            options => options.WithStrictOrdering());

        _failing.Clear();
        (await Sync(includeWaiting: true)).Value.Should().Be(new SyncResult(2, 0, 0));
        catalog.SyncNote.Should().BeEmpty();
        rule.SyncNote.Should().BeEmpty();
        (await Backlog()).Should().Be(new SyncBacklog(0, 0, 0));
    }

    [Fact]
    public async Task Eine_an_einer_Regel_stehen_gebliebene_Bewegung_nennt_die_Regel()
    {
        // Ohne eine andere beantwortete Meldung im selben Lauf wird nichts abgelehnt: Die Bewegung bleibt nach zehn
        // Versuchen stehen. Der Grund sagt dem Fachbereich, woran.
        var poison = Movement(at: 1);
        _failing[poison.Id.Value] = WarehouseErrors.Rule(PriceMissing, "Für den Ersatzartikel gibt es keinen Preis.");

        for (var attempt = 1; attempt <= StockSyncRules.MaxAttempts; attempt++)
        {
            await Sync();
            _fixture.Clock.UtcNow += StockSyncRules.DelayAfter(attempt);
        }

        poison.OrderSync.Should().Be(SyncState.Pending);
        poison.SyncAttempts.Should().Be(StockSyncRules.MaxAttempts);
        poison.SyncNote.Should().Be(PriceMissing);
        (await Sync()).Value.Should().Be(new SyncResult(0, 0, 0, 1));
        (await Backlog()).Should().BeEquivalentTo(new SyncBacklog(1, 0, 1) { Reasons = [new SyncBacklogReason(PriceMissing, 1, 1)] });
    }

    [Fact]
    public async Task Die_Gruende_sind_nach_Haeufigkeit_geordnet_und_zaehlen_die_stehen_gebliebenen()
    {
        var first = Movement(at: 1);
        var second = Movement(at: 2);
        var third = Movement(at: 3);
        var healthy = Movement(at: 4);
        for (var attempt = 1; attempt <= StockSyncRules.MaxAttempts; attempt++)
        {
            first.RecordSyncFailure(_fixture.Clock.UtcNow, CatalogUnavailable);
        }

        second.RecordSyncFailure(_fixture.Clock.UtcNow, CatalogUnavailable);
        third.RecordSyncFailure(_fixture.Clock.UtcNow);

        var backlog = await Backlog();

        backlog.Should().BeEquivalentTo(
            new SyncBacklog(4, 2, 1) { Reasons = [new SyncBacklogReason(CatalogUnavailable, 2, 1), new SyncBacklogReason(string.Empty, 1, 0)] },
            options => options.WithStrictOrdering());
        healthy.SyncNote.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_Fehlschlag_liest_der_Stand_keine_Gruende()
    {
        Movement(at: 1);

        (await Backlog()).Should().Be(new SyncBacklog(1, 0, 0));
    }

    [Fact]
    public async Task Ein_Fehlschlag_im_gemeinsamen_Aufruf_nennt_keinen_fremden_Grund()
    {
        // 300 scheiternde: Die Aufrufe zum Isolieren reichen nicht für alle. Wer nur zusammen mit anderen gescheitert
        // ist, erhält den Fehlschlag (neu), aber keinen Grund, denn der Fehler kann von einer anderen Meldung stammen.
        var movements = Enumerable.Range(1, 300).Select(at => Movement(at)).ToList();
        foreach (var movement in movements)
        {
            _failing[movement.Id.Value] = IntegrationErrors.Unavailable("item_catalog");
        }

        (await Sync()).Value.Should().Be(new SyncResult(0, 0, 300));

        movements.Should().OnlyContain(movement => movement.SyncAttempts == 1);
        movements.Should().OnlyContain(movement => movement.SyncNote.Length == 0 || movement.SyncNote == CatalogUnavailable);
        movements.Count(movement => movement.SyncNote == CatalogUnavailable).Should().BeInRange(1, BookingLimits.MaxIsolationCalls * 2);
        movements.Should().Contain(movement => movement.SyncNote.Length == 0);
    }

    [Fact]
    public void Der_Code_eines_Fehlers_ist_Regelname_Fehlercode_oder_Typ_und_nie_der_Text()
    {
        BookingOrderReport.FailureCode([WarehouseErrors.Rule(PriceMissing, "Text mit Kunde Muster AG")]).Should().Be(PriceMissing);
        BookingOrderReport.FailureCode([IntegrationErrors.Unavailable("item_catalog")]).Should().Be(CatalogUnavailable);
        BookingOrderReport.FailureCode([new ValidationError("QuantityDelta", "Die Menge 7 von Muster AG ist ungültig.")]).Should().Be(ErrorCodes.Validation.Failed);
        BookingOrderReport.FailureCode([new NotFoundError("Position", Guid.NewGuid())]).Should().Be(ErrorCodes.Resource.NotFound);
        BookingOrderReport.FailureCode([new FluentResults.Error("Frei erfundener Text von Muster AG")]).Should().Be("unexpected.Error");
        BookingOrderReport.FailureCode([new Helios.Shared.Application.Errors.Error(ErrorCodes.Technical.Unexpected, "Text")])
            .Should().Be("unexpected." + ErrorCodes.Technical.Unexpected);
        BookingOrderReport.FailureCode([]).Should().BeEmpty();
    }

    // ---------------------------------------------------------------------------
    // Unerwartete Fehler
    // ---------------------------------------------------------------------------

    [Fact]
    public async Task Eine_Ausnahme_aus_dem_Auftrag_haelt_den_Abgleich_nicht_mehr_auf()
    {
        // Die Bewegung an der Spitze lässt den Befehl des Auftrags mit einer Ausnahme abbrechen. Früher brach damit
        // jeder Lauf ab, ohne zu zählen: Die drei gesunden dahinter kamen nie an die Reihe.
        var poison = Throwing(at: 1);
        var healthy = Enumerable.Range(2, 3).Select(at => Movement(at)).ToList();

        // Lauf 1: ein Aufruf zu viert, Ausnahme. Danach sendet der Lauf nichts mehr; alle neuen erhalten den Fehlschlag.
        var first = (await Sync()).Value;

        first.Should().Be(new SyncResult(0, 0, 4, 0, Thrown));
        _fixture.Orders.Calls.Should().ContainSingle();
        _fixture.Queue.Saves.Should().Be(1, "Zähler und Grund stehen, auch wenn die Klammer danach scheitert");
        healthy.Append(poison).Should().OnlyContain(movement => movement.SyncAttempts == 1 && movement.SyncNote == Thrown);
        poison.SyncNote.Should().NotContain("Muster", "nur der Name des Typs, nie der Text der Ausnahme");

        // Lauf 2 nach dem Abstand: Bewegungen unter Verdacht je allein. Die scheiternde steht vorn, erhält ihren
        // eigenen Fehlschlag und beendet den Lauf.
        _fixture.Clock.UtcNow += StockSyncRules.DelayAfter(1);
        (await Sync()).Value.Should().Be(new SyncResult(0, 0, 4, 0, Thrown));
        _fixture.Orders.Calls.Should().HaveCount(2);
        _fixture.Orders.Calls[^1].Should().ContainSingle().Which.MovementId.Should().Be(poison.Id.Value);
        poison.SyncAttempts.Should().Be(2);
        healthy.Should().OnlyContain(movement => movement.SyncAttempts == 1, "fremde Fehler zählen ihnen nichts");

        // Lauf 3: Die scheiternde wartet (30 Minuten), die gesunden gehen je allein durch.
        (await Sync()).Value.Should().Be(new SyncResult(3, 0, 0));
        healthy.Should().OnlyContain(movement => movement.OrderSync == SyncState.Done && movement.SyncNote.Length == 0);
        _fixture.Orders.Calls.Skip(2).Should().OnlyContain(call => call.Count == 1);

        // Die scheiternde bleibt nach der festen Zahl Versuche stehen und nennt ihren Grund.
        for (var attempt = 2; attempt < StockSyncRules.MaxAttempts; attempt++)
        {
            _fixture.Clock.UtcNow += StockSyncRules.DelayAfter(attempt);
            await Sync();
        }

        poison.SyncAttempts.Should().Be(StockSyncRules.MaxAttempts);
        poison.OrderSync.Should().Be(SyncState.Pending);
        (await Backlog()).Should().BeEquivalentTo(new SyncBacklog(1, 0, 1) { Reasons = [new SyncBacklogReason(Thrown, 1, 1)] });

        // Neue Bewegungen laufen daneben weiter.
        var later = Movement(at: 900);
        _fixture.Clock.UtcNow += TimeSpan.FromDays(3);
        (await Sync()).Value.Should().Be(new SyncResult(1, 0, 0, 1));
        later.OrderSync.Should().Be(SyncState.Done);
    }

    [Fact]
    public async Task Eine_allein_gemeldete_Bewegung_erhaelt_bei_einer_Ausnahme_ihren_Fehlschlag()
    {
        var poison = Throwing(at: 1);

        (await Sync()).Value.Should().Be(new SyncResult(0, 0, 1, 0, Thrown));

        poison.SyncAttempts.Should().Be(1);
        poison.LastSyncAttemptAt.Should().Be(_fixture.Clock.UtcNow);
        poison.SyncNote.Should().Be(Thrown);
        _fixture.Queue.Saves.Should().Be(1);

        // Vor Ablauf des Abstands versucht der Abgleich sie nicht mehr.
        (await Sync()).Value.Should().Be(new SyncResult(0, 0, 0));
        _fixture.Orders.Calls.Should().ContainSingle();
    }

    [Fact]
    public async Task Ein_unbekannter_Fehler_zaehlt_wie_eine_Ausnahme()
    {
        var odd = Movement(at: 1);
        var healthy = Movement(at: 2);
        _failing[odd.Id.Value] = new Helios.Shared.Application.Errors.Error(ErrorCodes.Technical.ExternalServiceUnavailable, "Dienst von Muster AG nicht erreichbar.");
        var reason = "unexpected." + ErrorCodes.Technical.ExternalServiceUnavailable;

        (await Sync()).Value.Should().Be(new SyncResult(0, 0, 2, 0, reason));
        odd.SyncNote.Should().Be(reason);
        _fixture.Orders.Calls.Should().ContainSingle("nach einem unerwarteten Fehler wird im selben Lauf nichts mehr gesendet");

        _fixture.Clock.UtcNow += StockSyncRules.DelayAfter(1);
        await Sync();
        await Sync();

        healthy.OrderSync.Should().Be(SyncState.Done);
        odd.SyncAttempts.Should().Be(2);
        odd.OrderSync.Should().Be(SyncState.Pending);
    }

    [Fact]
    public async Task Wiederholungen_in_einem_unerwartet_gescheiterten_Aufruf_erhalten_nur_den_Verdacht()
    {
        // Zwei Wiederholungen (je ein eigener Fehlschlag am fehlenden Katalog). Danach bricht eine von ihnen den
        // gemeinsamen Aufruf mit einer Ausnahme ab: Wer von beiden, ist offen; keine erhält einen Fehlschlag.
        var poison = Movement(at: 1);
        var healthy = Movement(at: 2);
        _failing[poison.Id.Value] = IntegrationErrors.Unavailable("item_catalog");
        _failing[healthy.Id.Value] = IntegrationErrors.Unavailable("item_catalog");
        await Sync();
        var firstAttempt = _fixture.Clock.UtcNow;
        _failing.Clear();
        _throwing.Add(poison.Id.Value);
        _fixture.Clock.UtcNow += StockSyncRules.DelayAfter(1);

        (await Sync()).Value.Should().Be(new SyncResult(0, 0, 2, 0, Thrown));

        new[] { poison, healthy }.Should().OnlyContain(movement =>
            movement.SyncAttempts == 1 && movement.LastSyncAttemptAt == firstAttempt && movement.SyncNote == Thrown);
        _fixture.Queue.Saves.Should().Be(1);

        // Der nächste Lauf meldet beide je allein: Die scheiternde erhält ihren Fehlschlag und beendet den Lauf.
        var calls = _fixture.Orders.Calls.Count;
        (await Sync()).Value.Should().Be(new SyncResult(0, 0, 2, 0, Thrown));
        _fixture.Orders.Calls.Should().HaveCount(calls + 1);
        poison.SyncAttempts.Should().Be(2);
        healthy.SyncAttempts.Should().Be(1);

        // Und der übernächste die gesunde.
        (await Sync()).Value.Should().Be(new SyncResult(1, 0, 0));
        healthy.OrderSync.Should().Be(SyncState.Done);
        healthy.SyncAttempts.Should().Be(1, "der Verdacht hat ihr keinen Fehlschlag gezählt");
    }

    [Fact]
    public async Task Von_Hand_kommt_nach_einer_weiter_scheiternden_die_naechste_stehen_gebliebene_an_die_Reihe()
    {
        // Zwei Bewegungen sind an Ausnahmen stehen geblieben; die Ursache der jüngeren ist inzwischen behoben. Die
        // ältere scheitert weiter und beendet jeden Lauf. Damit sie die jüngere nicht für immer verdeckt, geht beim
        // nächsten Aufruf von Hand die am längsten nicht versuchte voraus.
        var stuck = Throwing(at: 1);
        var repaired = Throwing(at: 2);
        foreach (var movement in new[] { stuck, repaired })
        {
            for (var attempt = 1; attempt <= StockSyncRules.MaxAttempts; attempt++)
            {
                movement.RecordSyncFailure(_fixture.Clock.UtcNow.AddDays(-2), Thrown);
            }
        }

        _throwing.Remove(repaired.Id.Value);

        (await Sync()).Value.Should().Be(new SyncResult(0, 0, 0, 2), "von selbst nimmt der Abgleich keine von beiden");
        (await Sync(includeWaiting: true)).Value.Should().Be(new SyncResult(0, 0, 2, 2, Thrown));
        _fixture.Orders.Calls.Should().ContainSingle().Which.Should().ContainSingle().Which.MovementId.Should().Be(stuck.Id.Value);
        repaired.OrderSync.Should().Be(SyncState.Pending);

        (await Sync(includeWaiting: true)).Value.Should().Be(new SyncResult(1, 0, 1, 1, Thrown));

        _fixture.Orders.Calls[1].Should().ContainSingle().Which.MovementId.Should().Be(repaired.Id.Value);
        repaired.OrderSync.Should().Be(SyncState.Done);
        stuck.SyncAttempts.Should().Be(StockSyncRules.MaxAttempts);
        stuck.OrderSync.Should().Be(SyncState.Pending);
    }

    [Fact]
    public async Task Eine_Bewegung_unter_Verdacht_die_allein_an_einer_Regel_scheitert_ist_keine_mehr()
    {
        var movement = Throwing(at: 1);
        var other = Movement(at: 2);
        await Sync();
        _throwing.Clear();
        _failing[movement.Id.Value] = IntegrationErrors.Unavailable("item_catalog");
        _fixture.Clock.UtcNow += StockSyncRules.DelayAfter(1);

        (await Sync()).Value.Should().Be(new SyncResult(1, 0, 1));

        other.OrderSync.Should().Be(SyncState.Done);
        movement.SyncAttempts.Should().Be(2);
        movement.SyncNote.Should().Be(CatalogUnavailable, "der Grund des letzten Fehlschlags");
        StockSyncRules.IsUnexpected(movement.SyncNote).Should().BeFalse();
    }

    [Fact]
    public async Task Eine_Ausnahme_beim_Isolieren_beendet_den_Lauf_und_zaehlt_nicht_doppelt()
    {
        // Der erste Aufruf scheitert an einer benannten Meldung und wird geteilt; in einer Hälfte bricht eine andere
        // Meldung mit einer Ausnahme ab.
        var named = Movement(at: 1);
        var second = Movement(at: 2);
        var third = Movement(at: 3);
        var poison = Throwing(at: 4);
        _failing[named.Id.Value] = IntegrationErrors.Unavailable("item_catalog");

        var result = (await Sync()).Value;

        result.Unexpected.Should().Be(Thrown);
        result.Failed.Should().Be(3);
        result.Orders.Should().Be(1);
        new[] { named, third, poison }.Should().OnlyContain(movement => movement.SyncAttempts == 1, "jede neue Bewegung eines gescheiterten Aufrufs zählt einmal");
        named.SyncNote.Should().Be(CatalogUnavailable);
        second.OrderSync.Should().Be(SyncState.Done);
        new[] { third, poison }.Should().OnlyContain(movement => movement.SyncNote == Thrown);
        _fixture.Queue.Saves.Should().Be(1);
    }

    [Fact]
    public async Task Ein_Konflikt_oder_fehlende_Rechte_gelten_nicht_als_unerwartet()
    {
        var movement = Movement(at: 1);

        foreach (var error in new IError[] { new ConflictError("Gleichzeitig geändert."), new ForbiddenError("Recht fehlt"), new UnauthorizedError() })
        {
            _fixture.Orders.Failure = error;

            (await Sync()).Value.Should().Be(new SyncResult(0, 0, 1));
        }

        movement.SyncAttempts.Should().Be(0);
        movement.SyncNote.Should().BeEmpty();
        _fixture.Queue.Saves.Should().Be(0);
    }

    [Fact]
    public async Task Ein_Abbruch_bleibt_ein_Abbruch()
    {
        var movement = Movement(at: 1);
        _fixture.Orders.ThrowOn = _ => new OperationCanceledException();

        await FluentActions.Awaiting(() => Sync()).Should().ThrowAsync<OperationCanceledException>();

        movement.SyncAttempts.Should().Be(0);
        _fixture.Queue.Saves.Should().Be(0);
    }

    [Fact]
    public async Task Bei_der_Buchung_bleibt_eine_Ausnahme_eine_Ausnahme()
    {
        // Die Buchung meldet ohne Isolieren: Eine Ausnahme bricht sie wie bisher ab, nichts wird gespeichert.
        var poison = Throwing(at: 1);
        var item = new OrderReportItem(new WarehouseDelivery(poison.Id.Value, poison.PositionId!.Value, poison.Quantity, null), [poison]);

        await FluentActions.Awaiting(() => BookingOrderReport.ReportAsync(_fixture.Orders, [item], isolateFailures: false, CancellationToken.None))
            .Should().ThrowAsync<InvalidOperationException>();

        var isolated = await BookingOrderReport.ReportAsync(_fixture.Orders, [item], isolateFailures: true, CancellationToken.None);
        isolated.Unexpected.Should().NotBeNull();
        isolated.Unexpected!.Items.Should().Equal(item);
        isolated.Unexpected.Code.Should().Be(Thrown);
        isolated.Failed.Should().Be(1);
        isolated.FailedInCall.Should().BeEmpty("der Aufruf ist nicht an einer benannten Meldung gescheitert");
    }

    private StockMovement Throwing(int at)
    {
        var movement = Movement(at);
        _throwing.Add(movement.Id.Value);
        return movement;
    }

    private StockMovement Movement(int at)
    {
        var draft = new StockMovementDraft(
            Guid.NewGuid(),
            1,
            StockMovementKind.Outbound,
            Guid.NewGuid(),
            1m,
            StorageLocationId.New(),
            "Pfad",
            null,
            string.Empty,
            _fixture.ValueDate,
            null,
            null,
            OrderId,
            TaskId,
            Guid.NewGuid(),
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
