#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Infrastructure.Bookings;
using Helios.Modules.Warehouse.Tests.Persistence;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Primitives;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Bookings;

/// <summary>Klammer der Buchung und Hintergrunddienst des Abgleichs (Paket LB); echter Kontext, ohne Datenbank.</summary>
public sealed class BookingInfrastructureTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);

    // ---- Klammer ---------------------------------------------------------------------------------

    [Fact]
    public void Der_Stand_einer_Bewegung_folgt_der_Verfolgung_des_Kontexts()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var session = new StockBookingSession(context);
        var added = Movement();
        var saved = Movement();
        context.Add(added);
        context.Attach(saved);

        session.StateOf(added).Should().Be(MovementSaveState.Pending);
        session.StateOf(saved).Should().Be(MovementSaveState.Saved);
        session.StateOf(Movement()).Should().Be(MovementSaveState.Discarded, "nach einem gescheiterten Speichern ist die Verfolgung leer");
    }

    [Fact]
    public void Verwerfen_loest_Neues_und_setzt_Geaendertes_zurueck()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var session = new StockBookingSession(context);
        var balance = StockBalance.Open(StockBalanceId.New(), StorageLocationId.New(), Guid.NewGuid(), 5m, Now);
        var gone = StockBalance.Open(StockBalanceId.New(), StorageLocationId.New(), Guid.NewGuid(), 1m, Now);
        context.Attach(balance);
        context.Attach(gone);
        var movement = Movement();
        context.Add(movement);
        balance.Remove(2m);
        context.ChangeTracker.DetectChanges();
        context.Remove(gone);

        session.DiscardUnsavedChanges().Should().Be(3);

        context.Entry(movement).State.Should().Be(EntityState.Detached);
        context.Entry(balance).State.Should().Be(EntityState.Unchanged);
        balance.Quantity.Should().Be(5m);
        context.Entry(gone).State.Should().Be(EntityState.Unchanged);
        session.DiscardUnsavedChanges().Should().Be(0);
    }

    /// <summary>
    /// Berichtigt (Nachbesserung zum Nachzug W3): Ein geleerter und danach entfernter Bestand kam nach dem Verwerfen
    /// mit der Menge 0 zurück, und die Speicherung am Ende des Befehls schrieb sie (Bestand weg, ohne Bewegung).
    /// </summary>
    [Fact]
    public void Verwerfen_gibt_einem_geleerten_und_entfernten_Bestand_seine_Menge_zurueck()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var session = new StockBookingSession(context);
        var emptied = StockBalance.Open(StockBalanceId.New(), StorageLocationId.New(), Guid.NewGuid(), 4m, Now);
        var undetected = StockBalance.Open(StockBalanceId.New(), StorageLocationId.New(), Guid.NewGuid(), 7m, Now);
        context.Attach(emptied);
        context.Attach(undetected);

        // Wie StockRepository beim Auslagern der ganzen Menge: erst leeren, dann entfernen.
        emptied.Remove(4m);
        context.ChangeTracker.DetectChanges();
        context.Remove(emptied);
        undetected.Remove(7m);
        context.Remove(undetected);
        context.Entry(emptied).State.Should().Be(EntityState.Deleted);

        session.DiscardUnsavedChanges().Should().Be(2);

        emptied.Quantity.Should().Be(4m);
        undetected.Quantity.Should().Be(7m);
        emptied.IsEmpty.Should().BeFalse();
        context.ChangeTracker.DetectChanges();
        context.Entry(emptied).State.Should().Be(EntityState.Unchanged);
        context.Entry(undetected).State.Should().Be(EntityState.Unchanged);
        context.ChangeTracker.HasChanges().Should().BeFalse("die Speicherung am Ende des Befehls schreibt keine Menge 0");
        session.DiscardUnsavedChanges().Should().Be(0);
    }

    [Fact]
    public void Verwerfen_nimmt_die_neue_Journalzeile_aus_der_Mietposition_und_hinterlaesst_nichts_zum_Speichern()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var session = new StockBookingSession(context);
        var line = RentLine();
        var existing = line.Deliver(RentJournalEntryId.New(), 2m, new DateOnly(2026, 11, 10), "Lieferung", RentEntrySource.Warehouse, null, Guid.NewGuid(), Now);
        context.Attach(line);
        var phantom = line.Deliver(RentJournalEntryId.New(), 3m, new DateOnly(2026, 11, 20), "Lieferung", RentEntrySource.Warehouse, null, Guid.NewGuid(), Now);
        context.ChangeTracker.DetectChanges();
        context.Entry(phantom).State.Should().Be(EntityState.Added);

        session.DiscardUnsavedChanges().Should().Be(2, "die Position (geändert) und die neue Journalzeile");

        line.Entries.Should().ContainSingle().Which.Should().BeSameAs(existing);
        line.Quantity.Should().Be(2m);
        line.EntryCount.Should().Be(1);
        context.Entry(phantom).State.Should().Be(EntityState.Detached);
        context.ChangeTracker.DetectChanges();
        context.ChangeTracker.HasChanges().Should().BeFalse("die nächste Speicherung im selben Scope speichert nichts");
        context.Entry(phantom).State.Should().Be(EntityState.Detached);
        line.Entries.Should().ContainSingle();
    }

    [Fact]
    public void Verwerfen_ohne_vorherige_Erkennung_nimmt_die_Journalzeile_ebenso_heraus()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var session = new StockBookingSession(context);
        var line = RentLine();
        context.Attach(line);
        line.Deliver(RentJournalEntryId.New(), 3m, new DateOnly(2026, 11, 20), "Lieferung", RentEntrySource.Warehouse, null, Guid.NewGuid(), Now);

        session.DiscardUnsavedChanges().Should().Be(2);

        line.Entries.Should().BeEmpty();
        line.Quantity.Should().Be(0m);
        context.ChangeTracker.DetectChanges();
        context.ChangeTracker.HasChanges().Should().BeFalse();
    }

    /// <summary>Ohne die Wiederherstellung wäre <c>bin.Shares</c> danach leer (EF legt die Freigabe nicht zurück).</summary>
    [Fact]
    public void Verwerfen_gibt_eine_entfernte_Freigabe_der_Sammlung_zurueck()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var session = new StockBookingSession(context);
        var bin = new StructureFixture().Chain("Zürich", StructureFixture.DepartmentA).Bin;
        var share = bin.Shares.Should().ContainSingle().Subject;
        context.Attach(bin);
        bin.SetShares([Guid.Parse("5a1c0b7e-1f00-4c1a-9e11-0000000000b2")]);
        context.ChangeTracker.DetectChanges();
        context.Entry(share).State.Should().Be(EntityState.Deleted);

        session.DiscardUnsavedChanges().Should().BeGreaterThanOrEqualTo(2);

        bin.Shares.Should().ContainSingle().Which.Should().BeSameAs(share);
        context.ChangeTracker.DetectChanges();
        context.ChangeTracker.HasChanges().Should().BeFalse();
        context.Entry(share).State.Should().Be(EntityState.Unchanged);
    }

    // ---- Hintergrunddienst -----------------------------------------------------------------------

    [Fact]
    public async Task Ausgeschaltet_tut_der_Abgleich_nichts()
    {
        var runner = Substitute.For<IBackgroundRunner>();

        (await Worker(runner, new WarehouseSettings { SyncEnabled = false }).RunOnceAsync(CancellationToken.None))
            .Should().Be(WarehouseSyncTick.Disabled);

        await runner.DidNotReceiveWithAnyArgs().RunForEachTenantAsync(default!, default!, default!, default);
    }

    [Fact]
    public async Task Ein_Schritt_laeuft_je_Mandant_als_Systembenutzer_mit_genau_dem_Recht_run()
    {
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Any<SyncWarehouseMovements>(), Arg.Any<CancellationToken>()).Returns(Result.Ok(new SyncResult(2, 1, 0)));
        var runner = Runner(sender);

        (await Worker(runner, new WarehouseSettings()).RunOnceAsync(CancellationToken.None)).Should().Be(WarehouseSyncTick.Completed);

        await runner.Received(1).RunForEachTenantAsync(
            "warehouse-sync",
            Arg.Is<IReadOnlyCollection<string>>(permissions => permissions.SequenceEqual(new[] { WarehouseSyncPermissions.Run })),
            Arg.Any<Func<IServiceProvider, CancellationToken, Task>>(),
            Arg.Any<CancellationToken>());
        await sender.Received(1).Send(Arg.Is<SyncWarehouseMovements>(command => command.Take == BookingLimits.MaxSyncTake), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ein_gescheiterter_Lauf_nennt_nur_Codes_und_der_naechste_Schritt_versucht_es_wieder()
    {
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Any<SyncWarehouseMovements>(), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<SyncResult>(new BusinessRuleError("Kunde Muster AG hat ein Problem.")));
        var direct = Runner(sender);

        var thrown = await FluentActions.Awaiting(() => Worker(direct, new WarehouseSettings()).RunOnceAsync(CancellationToken.None))
            .Should().ThrowAsync<InvalidOperationException>();
        thrown.Which.Message.Should().NotContain("Muster");

        var failing = Substitute.For<IBackgroundRunner>();
        failing.RunForEachTenantAsync(default!, default!, default!, default).ReturnsForAnyArgs(Task.FromException(
            new BackgroundJobFailedException(WarehouseSyncPermissions.JobName, 2, [new BackgroundTenantFailure(new TenantId(Guid.NewGuid()), "InvalidOperationException", new InvalidOperationException())])));
        (await Worker(failing, new WarehouseSettings()).RunOnceAsync(CancellationToken.None)).Should().Be(WarehouseSyncTick.CompletedWithFailures);
    }

    private static WarehouseSyncWorker Worker(IBackgroundRunner runner, WarehouseSettings settings) =>
        new(runner, settings, NullLogger<WarehouseSyncWorker>.Instance);

    /// <summary>Ein Lauf für einen Mandanten mit diesem <see cref="ISender"/>.</summary>
    private static IBackgroundRunner Runner(ISender sender)
    {
        var services = new ServiceCollection().AddSingleton(sender).BuildServiceProvider();
        var runner = Substitute.For<IBackgroundRunner>();
        runner.RunForEachTenantAsync(default!, default!, default!, default)
            .ReturnsForAnyArgs(call => call.ArgAt<Func<IServiceProvider, CancellationToken, Task>>(2)(services, call.ArgAt<CancellationToken>(3)));
        return runner;
    }

    private static RentAccountLine RentLine() =>
        RentAccountLine.Create(
            RentAccountId.New(),
            new RentLineReference(
                Guid.NewGuid(),
                Guid.NewGuid(),
                null,
                15_000_123,
                new DateOnly(2026, 11, 1),
                1,
                null,
                null,
                StructureFixture.DepartmentA,
                null,
                null,
                false),
            new RentItemSnapshot(Guid.NewGuid(), 3, false, false),
            Now);

    private static StockMovement Movement() =>
        StockMovement.Record(
            StockMovementId.New(),
            new StockMovementDraft(
                Guid.NewGuid(),
                1,
                StockMovementKind.Inbound,
                Guid.NewGuid(),
                1m,
                null,
                string.Empty,
                StorageLocationId.New(),
                "Zürich / F1",
                new DateOnly(2026, 11, 20),
                null,
                null,
                null,
                null,
                null,
                false,
                StockMovementOrigin.Mask,
                null,
                "Artikel buchen: Test",
                NeedsOrderSync: false),
            Now);
}
#endif
