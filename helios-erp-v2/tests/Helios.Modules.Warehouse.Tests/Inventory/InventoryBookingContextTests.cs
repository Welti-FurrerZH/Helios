#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common.Bookings;
using Helios.Modules.Warehouse.Application.Inventory;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Infrastructure.Bookings;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Tests.Bookings;
using Helios.Modules.Warehouse.Tests.Persistence;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Shared.Application.Behaviors;
using Helios.Shared.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static Helios.Modules.Warehouse.Tests.Inventory.InventoryFixture;

namespace Helios.Modules.Warehouse.Tests.Inventory;

/// <summary>
/// «Speichern» der Inventur mit dem echten Kontext des Lagers und der echten Klammer
/// (<see cref="StockBookingSession"/>), ohne Datenbank (Paket LN): Der Lauf und die Bestände sind verfolgt wie nach
/// dem Laden; geprüft wird, was nach dem Verbuchen über mehrere Teile zum Speichern ansteht und dass nach einem
/// Fehler in einem späteren Teil verworfen und nicht gespeichert wird. Eine Verbindung wird nie geöffnet.
/// </summary>
public sealed class InventoryBookingContextTests
{
    private readonly InventoryFixture _fixture = new();
    private readonly ICurrentUser _user;

    public InventoryBookingContextTests() => _user = _fixture.Editor(StructureFixture.DepartmentA);

    [Fact]
    public async Task Nach_dem_Verbuchen_ueber_mehrere_Teile_steht_alles_zum_Speichern_an()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var session = new StockBookingSession(context);
        var bin = _fixture.Bin();
        var surplus = Items("Abgang", 201);
        var missing = Items("Zugang", 3);
        var blanket = _fixture.Item("Decke");
        var run = await _fixture.NewRun(_user);
        foreach (var item in surplus)
        {
            _fixture.Stock.Put(bin, item, 2m);
            run.AddCount(bin.Id, item, 1m, string.Empty, null, InventoryCountOrigin.Hand, _fixture.Clock.UtcNow);
        }

        foreach (var item in missing)
        {
            run.AddCount(bin.Id, item, 1m, string.Empty, null, InventoryCountOrigin.Hand, _fixture.Clock.UtcNow);
        }

        var uncountedBalance = _fixture.Stock.Put(bin, blanket, 4m);
        (await _fixture.Compress(_user, run)).ShouldSucceed();
        Track(context, run);
        var bookings = Bookings(context, session);
        var corrections = surplus.Concat(missing).Select(item => Correction(bin, item, 1m)).Append(Correction(bin, blanket, 0m)).ToList();

        var saves = new CountingUnitOfWork();
        var booked = (await Send(saves, run, bookings, session, corrections)).ShouldBeBooked();

        // Auslagerungen 202 (200 + 2), Einlagerungen 3: drei Buchungen, je Zeile eine Bewegung, eine Speicherung.
        saves.Saves.Should().Be(1);
        bookings.Calls.Should().Be(3);
        booked.MovementCount.Should().Be(205);
        context.ChangeTracker.DetectChanges();
        var movements = context.ChangeTracker.Entries<StockMovement>().ToList();
        movements.Should().HaveCount(205).And.OnlyContain(entry => entry.State == EntityState.Added);
        movements.Should().OnlyContain(entry =>
            session.StateOf(entry.Entity) == MovementSaveState.Pending
            && entry.Entity.InventoryRunId == run.Id
            && entry.Entity.ValueDate == run.InventoryDate);
        movements.GroupBy(entry => entry.Entity.BookingId).Select(group => group.Count()).Should().BeEquivalentTo([200, 2, 3]);

        context.Entry(run).State.Should().Be(EntityState.Modified);
        context.Entry(run).Property(nameof(InventoryRun.Status)).IsModified.Should().BeTrue();
        run.Status.Should().Be(InventoryStatus.Booked);

        // Die Zeile für «nicht gezählt» ist neu; mit einer falschen Schlüsselvorgabe würde EF sie als geändert
        // speichern wollen, und das Speichern scheiterte an einer Zeile, die es nicht gibt.
        var lines = context.ChangeTracker.Entries<InventoryLine>().ToList();
        lines.Should().HaveCount(205);
        var added = lines.Should().ContainSingle(entry => entry.State == EntityState.Added).Subject;
        added.Entity.ItemId.Should().Be(blanket);
        added.Entity.RunId.Should().Be(run.Id);
        lines.Where(entry => entry.State == EntityState.Modified).Should().HaveCount(204);
        var movementIds = movements.Select(entry => entry.Entity.Id).ToHashSet();
        lines.Should().OnlyContain(entry => entry.Entity.IsBooked && entry.Entity.MovementId != null && movementIds.Contains(entry.Entity.MovementId.Value));
        context.ChangeTracker.Entries<InventoryCount>().Should().HaveCount(204).And.OnlyContain(entry =>
            entry.State == EntityState.Modified && entry.Entity.Status == 3);

        var balances = context.ChangeTracker.Entries<StockBalance>().ToList();
        balances.Where(entry => entry.State == EntityState.Modified).Should().HaveCount(201).And.OnlyContain(entry => entry.Entity.Quantity == 1m);
        balances.Where(entry => entry.State == EntityState.Added).Should().HaveCount(3).And.OnlyContain(entry => entry.Entity.Quantity == 1m);
        balances.Should().ContainSingle(entry => entry.State == EntityState.Deleted).Which.Entity.Should().BeSameAs(uncountedBalance);
    }

    [Fact]
    public async Task Scheitert_ein_spaeterer_Teil_wird_verworfen_und_nicht_gespeichert()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var session = new StockBookingSession(context);
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        var blanket = _fixture.Item("Decke");
        var missing = Items("Zugang", 201);
        var tapeBalance = _fixture.Stock.Put(bin, tape, 5m);
        var blanketBalance = _fixture.Stock.Put(bin, blanket, 4m);
        var run = await _fixture.NewRun(_user);
        run.AddCount(bin.Id, tape, 4m, string.Empty, null, InventoryCountOrigin.Hand, _fixture.Clock.UtcNow);
        foreach (var item in missing)
        {
            run.AddCount(bin.Id, item, 1m, string.Empty, null, InventoryCountOrigin.Hand, _fixture.Clock.UtcNow);
        }

        (await _fixture.Compress(_user, run)).ShouldSucceed();
        Track(context, run);
        var bookings = Bookings(context, session);

        // Der letzte Artikel verschwindet aus dem Artikelstamm: Der zweite Teil der Einlagerungen wird abgelehnt,
        // nachdem die Auslagerungen und die ersten 200 Einlagerungen schon angewendet sind.
        _fixture.Structure.Items.Items.RemoveAll(item => item.Id == missing[^1]);
        var corrections = new[] { Correction(bin, tape, 4m), Correction(bin, blanket, 0m) }
            .Concat(missing.Select(item => Correction(bin, item, 1m)))
            .ToList();

        var saves = new CountingUnitOfWork();
        var result = await Send(saves, run, bookings, session, corrections);

        // Der Befehl scheitert: Seine Klammer speichert nicht – und nach dem Verwerfen steht auch nichts mehr an.
        result.ShouldFailWithRule(WarehouseRuleNames.BookingItemUnavailable);
        result.Errors[0].Message.Should().StartWith($"Zeile 203 («{InventoryTexts.UnknownItem}», Zürich/EG/R1/F1): ", "die Stelle in der Anfrage");
        saves.Saves.Should().Be(0);
        bookings.Calls.Should().Be(3, "Auslagerungen, Einlagerungen 1 bis 200, Einlagerung 201");
        bookings.AppliedBeforeLastCall.Should().Be(202, "zwei Auslagerungen und 200 Einlagerungen standen schon im Kontext");

        context.ChangeTracker.DetectChanges();
        context.ChangeTracker.Entries<StockMovement>().Should().BeEmpty("die Bewegungen der früheren Teile sind verworfen");
        context.ChangeTracker.Entries<StockBalance>().Should().HaveCount(2, "die neuen Bestände der Einlagerungen sind gelöst");
        tapeBalance.Quantity.Should().Be(5m);
        blanketBalance.Quantity.Should().Be(4m, "der geleerte Bestand hat seine Menge wieder und wird nicht gelöscht");
        context.ChangeTracker.Entries().Should().OnlyContain(entry => entry.State == EntityState.Unchanged);
        context.ChangeTracker.HasChanges().Should().BeFalse("auch eine Speicherung im selben Scope schriebe nichts");

        run.Status.Should().Be(InventoryStatus.Compressed);
        run.Lines.Should().HaveCount(202).And.OnlyContain(line => !line.IsBooked && line.MovementId == null);
        run.Counts.Should().HaveCount(202).And.OnlyContain(count => count.Status == 2);
        context.ChangeTracker.Entries<InventoryLine>().Should().HaveCount(202);
        context.ChangeTracker.Entries<InventoryCount>().Should().HaveCount(202);
    }

    [Fact]
    public async Task Steht_beim_Ablehnen_des_ersten_Teils_schon_etwas_zum_Speichern_an_scheitert_der_Befehl()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var session = new StockBookingSession(context);
        var bin = _fixture.Bin();
        var tape = _fixture.Item("Klebeband");
        var gone = _fixture.Item("Aus dem Artikelstamm entfernt");
        var tapeBalance = _fixture.Stock.Put(bin, tape, 5m);
        var run = await _fixture.NewRun(_user);
        run.AddCount(bin.Id, gone, 1m, string.Empty, null, InventoryCountOrigin.Hand, _fixture.Clock.UtcNow);
        (await _fixture.Compress(_user, run)).ShouldSucceed();
        Track(context, run);
        var bookings = Bookings(context, session);
        _fixture.Structure.Items.Items.RemoveAll(item => item.Id == gone);

        // Wie wenn der Buchungsweg selbst schon etwas angewendet und beim Verwerfen im Kontext gelassen hätte.
        tapeBalance.Remove(1m);
        var saves = new CountingUnitOfWork();
        var result = await Send(saves, run, bookings, session, [Correction(bin, gone, 1m)]);

        result.ShouldFailWithRule(WarehouseRuleNames.BookingItemUnavailable);
        saves.Saves.Should().Be(0, "ein erfolgreiches Ergebnis hätte den veränderten Bestand gespeichert");
        bookings.Calls.Should().Be(1);
        tapeBalance.Quantity.Should().Be(5m);
        context.ChangeTracker.DetectChanges();
        context.ChangeTracker.HasChanges().Should().BeFalse();
    }

    [Fact]
    public async Task Wird_schon_der_erste_Teil_abgelehnt_und_steht_nichts_an_kommen_die_Fehler_als_Ergebnis()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var session = new StockBookingSession(context);
        var bin = _fixture.Bin();
        var gone = _fixture.Item("Aus dem Artikelstamm entfernt");
        var run = await _fixture.NewRun(_user);
        run.AddCount(bin.Id, gone, 1m, string.Empty, null, InventoryCountOrigin.Hand, _fixture.Clock.UtcNow);
        (await _fixture.Compress(_user, run)).ShouldSucceed();
        Track(context, run);
        var bookings = Bookings(context, session);
        _fixture.Structure.Items.Items.RemoveAll(item => item.Id == gone);

        var saves = new CountingUnitOfWork();
        var result = await Send(saves, run, bookings, session, [Correction(bin, gone, 1m)]);

        result.IsSuccess.Should().BeTrue();
        result.Value.Issues.Should().ContainSingle().Which.Rule.Should().Be(WarehouseRuleNames.BookingItemUnavailable);
        saves.Saves.Should().Be(1, "die Klammer speichert; im Kontext steht nichts an");
        context.ChangeTracker.DetectChanges();
        context.ChangeTracker.HasChanges().Should().BeFalse();
    }

    private List<Guid> Items(string name, int count) =>
        Enumerable.Range(1, count).Select(index => _fixture.Item($"{name} {index:000}")).ToList();

    /// <summary>Verfolgt den Lauf mit Zählungen und Zeilen und die Bestände, wie nach dem Laden aus der Datenbank.</summary>
    private void Track(WarehouseDbContext context, InventoryRun run)
    {
        context.Attach(run);
        foreach (var balance in _fixture.Stock.Balances)
        {
            context.Attach(balance);
        }

        context.ChangeTracker.Entries().Should().OnlyContain(entry => entry.State == EntityState.Unchanged);
    }

    /// <summary>Der echte Buchungsweg (Paket LB); verwirft er selbst, verwirft er über die echte Klammer.</summary>
    private TrackedBookings Bookings(WarehouseDbContext context, StockBookingSession session)
    {
        _fixture.Session.OnDiscard = () => session.DiscardUnsavedChanges();
        return new TrackedBookings(_fixture.Booking.Service(_user), _fixture.Stock, context);
    }

    private Task<Result<StockBookingResult>> Book(
        InventoryRun run,
        IStockBookingService bookings,
        StockBookingSession session,
        IReadOnlyList<InventoryCorrectionInput> corrections) =>
        new BookInventoryCorrectionsHandler(
                _fixture.Runs,
                _fixture.Structure.Store,
                _fixture.Stock,
                bookings,
                session,
                _fixture.Structure.Items,
                _fixture.Structure.Names,
                _user)
            .Handle(new BookInventoryCorrections(run.Id.Value, run.Version, corrections), CancellationToken.None);

    /// <summary>Der Befehl in der Klammer der Befehle (<see cref="UnitOfWorkBehavior{TRequest, TResponse}"/>): gespeichert wird nur nach Erfolg.</summary>
    private Task<Result<StockBookingResult>> Send(
        CountingUnitOfWork unitOfWork,
        InventoryRun run,
        IStockBookingService bookings,
        StockBookingSession session,
        IReadOnlyList<InventoryCorrectionInput> corrections) =>
        new UnitOfWorkBehavior<BookInventoryCorrections, Result<StockBookingResult>>(
                [unitOfWork],
                NullLogger<UnitOfWorkBehavior<BookInventoryCorrections, Result<StockBookingResult>>>.Instance)
            .Handle(
                new BookInventoryCorrections(run.Id.Value, run.Version, corrections),
                () => Book(run, bookings, session, corrections),
                CancellationToken.None);

    /// <summary>Zählt die Speicherungen, ohne zu speichern (der Kontext hat keine Datenbank).</summary>
    private sealed class CountingUnitOfWork : IUnitOfWork
    {
        public int Saves { get; private set; }

        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            Saves++;
            return Task.FromResult(0);
        }
    }

    /// <summary>
    /// Führt nach jeder Buchung im Kontext nach, was <c>StockRepository</c> beim Buchen tut: neue Bestände und
    /// Bewegungen anhängen, geleerte Bestände entfernen. Die Bestände selbst liegen im Speicher
    /// (<see cref="BookingStock"/>) und sind zugleich im Kontext verfolgt.
    /// </summary>
    private sealed class TrackedBookings(IStockBookingService inner, BookingStock stock, WarehouseDbContext context) : IStockBookingService
    {
        public int Calls { get; private set; }

        /// <summary>Neue Bewegungen im Kontext vor dem letzten Aufruf.</summary>
        public int AppliedBeforeLastCall { get; private set; }

        public async Task<Result<StockBookingResult>> BookAsync(StockBookingRequest request, StockMovementOrigin origin, Guid? userId, CancellationToken ct)
        {
            Calls++;
            AppliedBeforeLastCall = context.ChangeTracker.Entries<StockMovement>().Count(entry => entry.State == EntityState.Added);
            var result = await inner.BookAsync(request, origin, userId, ct);
            if (result.IsFailed || result.Value.Issues.Count > 0)
            {
                // Abgelehnt: Der Buchungsweg hat nichts angewendet.
                return result;
            }

            foreach (var movement in stock.Movements.Where(movement => context.Entry(movement).State == EntityState.Detached))
            {
                context.Add(movement);
            }

            foreach (var balance in stock.Balances.Where(balance => context.Entry(balance).State == EntityState.Detached))
            {
                context.Add(balance);
            }

            foreach (var balance in stock.Removed.Where(balance => context.Entry(balance).State is EntityState.Unchanged or EntityState.Modified))
            {
                context.Remove(balance);
            }

            return result;
        }
    }
}
#endif
