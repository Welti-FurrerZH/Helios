#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Infrastructure.Bookings;
using Helios.Modules.Warehouse.Tests.Persistence;
using Helios.Shared.Application.Abstractions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Bookings;

/// <summary>
/// Warteschlange des Abgleichs über <c>stock_movements</c> und die Meldung des Hintergrunddiensts (Nachzug zu
/// Lager-Welle W3): Bedingung und SQL-Text der Abfragen, ohne Datenbank.
/// </summary>
public sealed class SyncQueueInfrastructureTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Faellig_ist_wer_nie_gescheitert_ist_oder_wessen_Abstand_abgelaufen_ist()
    {
        var due = StockSyncQueue.DueCondition(Now).Compile();

        due(Pending(0, null)).Should().BeTrue();
        due(Pending(1, Now.AddMinutes(-14))).Should().BeFalse("nach dem ersten Fehlschlag 15 Minuten");
        due(Pending(1, Now.AddMinutes(-15))).Should().BeTrue();
        due(Pending(2, Now.AddMinutes(-29))).Should().BeFalse();
        due(Pending(2, Now.AddMinutes(-30))).Should().BeTrue();
        due(Pending(StockSyncRules.MaxAttempts - 1, Now.AddHours(-23))).Should().BeFalse("höchstens ein Tag Abstand");
        due(Pending(StockSyncRules.MaxAttempts - 1, Now.AddHours(-24))).Should().BeTrue();
        due(Pending(StockSyncRules.MaxAttempts, Now.AddDays(-400))).Should().BeFalse("stehen geblieben: nie mehr von selbst");
    }

    [Fact]
    public void Die_Bedingung_im_Speicher_stimmt_fuer_jeden_Stand_mit_der_Regel_ueberein()
    {
        var due = StockSyncQueue.DueCondition(Now).Compile();

        for (var attempts = 0; attempts <= StockSyncRules.MaxAttempts; attempts++)
        {
            foreach (var minutes in new[] { 0, 1, 14, 15, 16, 30, 59, 60, 61, 240, 479, 480, 1439, 1440, 1441, 100_000 })
            {
                var last = attempts == 0 ? (DateTimeOffset?)null : Now.AddMinutes(-minutes);
                due(Pending(attempts, last)).Should().Be(
                    StockSyncRules.IsDue(attempts, last, Now),
                    $"{attempts} Fehlschläge, letzter Versuch vor {minutes} Minuten");
            }
        }
    }

    [Fact]
    public void Die_Abfrage_liest_nur_offene_faellige_mit_den_wenigsten_Versuchen_zuerst_und_begrenzt()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = StockSyncQueue.DueQuery(context.Set<StockMovement>(), 500, Now, includeWaiting: false).ToQueryString();
        var where = sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

        where.Should().Contain("tenant_id = @");
        where.Should().Contain("order_sync = 1");
        where.Should().Contain("sync_attempts <= 0");
        where.Should().Contain("sync_attempts = @");
        where.Should().Contain("last_sync_attempt_at <= @");
        where.Should().Contain("last_sync_attempt_at IS NULL");
        where.Should().Contain("LIMIT @");
        var order = where[where.IndexOf("ORDER BY", StringComparison.Ordinal)..];
        order.IndexOf("sync_attempts", StringComparison.Ordinal).Should().BeLessThan(order.IndexOf("booked_at", StringComparison.Ordinal));
        order.IndexOf("booked_at", StringComparison.Ordinal).Should().BeLessThan(order.IndexOf("booking_id", StringComparison.Ordinal));
        order.IndexOf("booking_id", StringComparison.Ordinal).Should().BeLessThan(order.IndexOf("line_number", StringComparison.Ordinal));
    }

    [Fact]
    public void Von_Hand_liest_die_Abfrage_auch_wartende_und_stehen_gebliebene()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = StockSyncQueue.DueQuery(context.Set<StockMovement>(), 200, Now, includeWaiting: true).ToQueryString();
        var where = sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

        where.Should().Contain("order_sync = 1");
        where.Should().NotContain("last_sync_attempt_at");
        where.Should().Contain("ORDER BY");
        where.Should().Contain("LIMIT @");
    }

    [Fact]
    public void Die_Zaehlung_gruppiert_die_offenen_nach_Versuchen_und_ist_begrenzt()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = StockSyncQueue.CountQuery(context.Set<StockMovement>().AsNoTracking()).ToQueryString();

        sql.Should().Contain("order_sync = 1");
        sql.Should().Contain("tenant_id = @");
        sql.Should().Contain("GROUP BY");
        sql.Should().Contain("sync_attempts");
        sql.Should().Contain("LIMIT @");
    }

    [Fact]
    public async Task Mehr_als_500_je_Aufruf_lehnt_die_Warteschlange_ab()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var queue = new StockSyncQueue(context);

        await FluentActions.Awaiting(() => queue.ListDueAsync(StockSyncQueue.MaxTake + 1, Now, false)).Should().ThrowAsync<ArgumentOutOfRangeException>();
        await FluentActions.Awaiting(() => queue.ListDueAsync(0, Now, false)).Should().ThrowAsync<ArgumentOutOfRangeException>();
        StockSyncQueue.MaxTake.Should().Be(BookingLimits.MaxSyncTake);
    }

    [Fact]
    public void Die_Registrierung_der_Buchungen_bringt_die_Warteschlange_mit()
    {
        var services = new ServiceCollection();

        services.AddWarehouseBookings();

        var queue = services.Should().ContainSingle(descriptor => descriptor.ServiceType == typeof(IStockSyncQueue)).Subject;
        queue.ImplementationType.Should().Be(typeof(StockSyncQueue));
        queue.Lifetime.Should().Be(ServiceLifetime.Scoped);
    }

    [Fact]
    public void Die_Gruende_zaehlt_eine_begrenzte_Abfrage_ueber_die_offenen_mit_Fehlschlag()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var sql = StockSyncQueue.ReasonQuery(context.Set<StockMovement>().AsNoTracking()).ToQueryString();

        sql.Should().Contain("order_sync = 1");
        sql.Should().Contain("sync_attempts > 0");
        sql.Should().Contain("tenant_id = @");
        sql.Should().Contain("GROUP BY");
        sql.Should().Contain("sync_note");
        sql.Should().Contain($"sync_attempts >= {StockSyncRules.MaxAttempts}");
        sql.Should().Contain("LIMIT @");
        BookingLimits.MaxSyncReasons.Should().Be(20);
    }

    [Fact]
    public async Task Der_Hintergrunddienst_warnt_bei_stehen_gebliebenen_Bewegungen_mit_Anzahl_und_Gruenden()
    {
        var log = new SyncLog();
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Any<SyncWarehouseMovements>(), Arg.Any<CancellationToken>()).Returns(Result.Ok(new SyncResult(0, 0, 0, Stalled: 7)));
        sender.Send(Arg.Any<GetWarehouseSyncBacklog>(), Arg.Any<CancellationToken>()).Returns(Result.Ok(new SyncBacklog(9, 2, 7)
        {
            Reasons =
            [
                new SyncBacklogReason("order.warehouse.price_missing", 5, 4),
                new SyncBacklogReason("unexpected.InvalidOperationException", 2, 2),
                new SyncBacklogReason(string.Empty, 1, 1),
                new SyncBacklogReason("integration.item_catalog.unavailable", 1, 0),
            ],
        }));

        (await Worker(sender, log).RunOnceAsync(CancellationToken.None)).Should().Be(WarehouseSyncTick.Completed);

        var warning = log.Warnings.Should().ContainSingle().Subject;
        warning.Should().Contain("7 Bewegungen");
        warning.Should().Contain($"{StockSyncRules.MaxAttempts} gescheiterten Versuchen");
        warning.Should().Contain("Gründe: order.warehouse.price_missing (4), unexpected.InvalidOperationException (2), nicht bekannt (1).");
        warning.Should().NotContain("item_catalog", "nur die Gründe der stehen gebliebenen");
        await sender.Received(1).Send(
            Arg.Is<SyncWarehouseMovements>(command => !command.IncludeWaiting && command.Take == BookingLimits.MaxSyncTake),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ohne_lesbare_Gruende_warnt_der_Hintergrunddienst_trotzdem_mit_der_Anzahl()
    {
        var log = new SyncLog();
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Any<SyncWarehouseMovements>(), Arg.Any<CancellationToken>()).Returns(Result.Ok(new SyncResult(0, 0, 0, Stalled: 2)));
        sender.Send(Arg.Any<GetWarehouseSyncBacklog>(), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<SyncBacklog>(new Helios.Shared.Application.Errors.ForbiddenError("Kunde Muster AG")));

        (await Worker(sender, log).RunOnceAsync(CancellationToken.None)).Should().Be(WarehouseSyncTick.Completed);

        var warning = log.Warnings.Should().ContainSingle().Subject;
        warning.Should().Contain("2 Bewegungen").And.Contain("Gründe: nicht bekannt.").And.NotContain("Muster");
    }

    [Fact]
    public async Task Einen_unerwartet_gescheiterten_Aufruf_meldet_der_Hintergrunddienst_mit_dem_Code()
    {
        var log = new SyncLog();
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Any<SyncWarehouseMovements>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new SyncResult(3, 0, 4, 0, "unexpected.InvalidOperationException")));

        (await Worker(sender, log).RunOnceAsync(CancellationToken.None)).Should().Be(WarehouseSyncTick.Completed);

        var warning = log.Warnings.Should().ContainSingle().Subject;
        warning.Should().Contain("unerwartet gescheitert (unexpected.InvalidOperationException)");
        warning.Should().Contain("einzeln gemeldet");
        await sender.DidNotReceive().Send(Arg.Any<GetWarehouseSyncBacklog>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Die_Warteschlange_speichert_auf_Verlangen_sofort()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var queue = new StockSyncQueue(context);

        // Ohne Änderungen gibt es nichts zu schreiben: Der Aufruf geht an den Kontext des Lagers und kommt ohne Datenbank zurück.
        await queue.SaveAsync(CancellationToken.None);

        context.ChangeTracker.HasChanges().Should().BeFalse();
    }

    [Fact]
    public async Task Ohne_stehen_gebliebene_Bewegungen_warnt_der_Hintergrunddienst_nicht()
    {
        var log = new SyncLog();
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Any<SyncWarehouseMovements>(), Arg.Any<CancellationToken>()).Returns(Result.Ok(new SyncResult(3, 1, 20)));

        await Worker(sender, log).RunOnceAsync(CancellationToken.None);

        log.Warnings.Should().BeEmpty("offene Nachmeldungen, die noch warten, sind kein Befund");
    }

    private static WarehouseSyncWorker Worker(ISender sender, SyncLog log)
    {
        var services = new ServiceCollection().AddSingleton(sender).BuildServiceProvider();
        var runner = Substitute.For<IBackgroundRunner>();
        runner.RunForEachTenantAsync(default!, default!, default!, default)
            .ReturnsForAnyArgs(call => call.ArgAt<Func<IServiceProvider, CancellationToken, Task>>(2)(services, call.ArgAt<CancellationToken>(3)));
        return new WarehouseSyncWorker(runner, new WarehouseSettings(), log);
    }

    /// <summary>Offene Nachmeldung mit so vielen Fehlschlägen; der letzte zum genannten Zeitpunkt.</summary>
    private static StockMovement Pending(int attempts, DateTimeOffset? last)
    {
        var movement = StockMovement.Record(
            StockMovementId.New(),
            new StockMovementDraft(
                Guid.NewGuid(),
                1,
                StockMovementKind.Outbound,
                Guid.NewGuid(),
                1m,
                StorageLocationId.New(),
                "Lager 1/EG/F1",
                null,
                string.Empty,
                new DateOnly(2026, 12, 1),
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                null,
                null,
                false,
                StockMovementOrigin.Mask,
                null,
                "Artikel buchen: Test",
                NeedsOrderSync: true),
            Now.AddDays(-30));
        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            movement.RecordSyncFailure(attempt == attempts && last is { } at ? at : Now.AddDays(-20));
        }

        return movement;
    }

    /// <summary>Hält die Meldungen ab «Warnung» fest.</summary>
    private sealed class SyncLog : ILogger<WarehouseSyncWorker>
    {
        public List<string> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            if (logLevel >= LogLevel.Warning)
            {
                Warnings.Add(formatter(state, exception));
            }
        }
    }
}
#endif
