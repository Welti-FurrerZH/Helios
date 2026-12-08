#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common.Bookings;
using Helios.Modules.Warehouse.Application.Inventory;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Infrastructure.Bookings;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Helios.Modules.Warehouse.Tests.Bookings;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NSubstitute;
using static Helios.Modules.Warehouse.Tests.Inventory.InventoryFixture;

namespace Helios.Modules.Warehouse.Tests.Inventory;

/// <summary>
/// Läuft nur mit einer lokalen PostgreSQL, deren Schema «warehouse» auf dem Stand der Migrationen ist
/// (Umgebungsvariable <see cref="Variable"/> mit der Verbindungszeichenfolge); sonst wird der Test übersprungen.
/// Aufruf: <c>scripts/test-postgres.ps1 -Project tests\Helios.Modules.Warehouse.Tests\Helios.Modules.Warehouse.Tests.csproj</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class PostgresFactAttribute : FactAttribute
{
    public const string Variable = "HELIOS_TEST_POSTGRES";

    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
        {
            Skip = $"Braucht eine lokale PostgreSQL (Umgebungsvariable {Variable}); Aufruf: scripts/test-postgres.ps1.";
        }
    }
}

/// <summary>
/// Die Inventur gegen eine echte PostgreSQL (Paket LN, Nachprüfung): die Suche mit Sonderzeichen (ILIKE mit
/// Fluchtzeichen), das Verbuchen über mehrere Teile mit den echten Repositories, dem echten Buchungsweg und der
/// echten Klammer, das Scheitern nach einem Fehler in einem späteren Teil und der Schutz vor einer Zählung zwischen
/// Anzeige und Speichern. Alle Daten sind erfunden, liegen in eigens erzeugten Mandanten und werden in einer
/// Transaktion geschrieben, die am Ende zurückgerollt wird; die Datenbank bleibt unverändert.
/// </summary>
public sealed class InventoryDatabaseTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private static readonly DateOnly InventoryDate = new(2026, 11, 20);

    private readonly InventoryFixture _fixture = new();
    private readonly ICurrentUser _user;

    public InventoryDatabaseTests() => _user = _fixture.Editor(StructureFixture.DepartmentA);

    // ---- Suchen (R-L46) --------------------------------------------------------------------------

    [PostgresFact]
    public async Task Die_Suche_nimmt_Sonderzeichen_woertlich_und_bleibt_im_Mandanten()
    {
        await using var database = await Database.OpenAsync(_user, _fixture.Clock);
        var context = database.Context;
        string[] names =
        [
            "Inventur 50% Rabatt", "Inventur 50 Stueck", "Lager_Nord", "LagerXNord", @"Pfad C:\Lager", "O'Brien Halle",
            "JAHRESINVENTUR 2026", "Aussenlager West",
        ];
        var number = 1;
        foreach (var name in names)
        {
            context.Add(InventoryRun.Create(InventoryRunId.New(), number++, name, InventoryDate, StructureFixture.DepartmentA, null));
        }

        context.Add(InventoryRun.Create(InventoryRunId.New(), number++, "Basel Herbst", InventoryDate, StructureFixture.DepartmentB, null));
        context.Add(InventoryRun.Import(InventoryRunId.New(), number, "Altinventur 2015", new DateOnly(2015, 12, 31), InventoryStatus.Booked, StructureFixture.DepartmentA, null, 3));
        await database.SaveAndForgetAsync();
        database.Use(database.OtherTenant);
        context.Add(InventoryRun.Create(InventoryRunId.New(), 1, "Lager_Nord fremd", InventoryDate, StructureFixture.DepartmentA, null));
        await database.SaveAndForgetAsync();
        database.Use(database.Tenant);
        var runs = new InventoryRunRepository(context);

        async Task<List<string>> Found(InventorySearch criteria, int skip = 0, int take = 500) =>
            (await runs.SearchAsync(criteria, skip, take, None)).Items.Select(run => run.Name).ToList();

        Task<List<string>> Named(string? name) => Found(new InventorySearch(null, name, null, null));

        // «%» und «_» sind Zeichen der Bezeichnung, keine Platzhalter; «\» ist kein Fluchtzeichen der Eingabe.
        (await Named("50%")).Should().Equal("Inventur 50% Rabatt");
        (await Named("%")).Should().Equal("Inventur 50% Rabatt");
        (await Named("r_N")).Should().Equal("Lager_Nord");
        (await Named("_")).Should().Equal("Lager_Nord");
        (await Named(@"C:\")).Should().Equal(@"Pfad C:\Lager");
        (await Named(@"\")).Should().Equal(@"Pfad C:\Lager");

        // Im Original brach ein Hochkomma die Suche (F-L21); gesucht wird ohne Gross-/Kleinschreibung.
        (await Named("o'brien")).Should().Equal("O'Brien Halle");
        (await Named("';--")).Should().BeEmpty();
        (await Named("jahresINVENTUR")).Should().Equal("JAHRESINVENTUR 2026");
        (await Named("  lager  ")).Should().BeEquivalentTo("Lager_Nord", "LagerXNord", @"Pfad C:\Lager", "Aussenlager West");

        (await Named(null)).Should().HaveCount(10);
        (await Found(new InventorySearch(StructureFixture.DepartmentB, null, null, null))).Should().Equal("Basel Herbst");
        (await Found(new InventorySearch(null, null, new DateOnly(2015, 12, 31), null))).Should().Equal("Altinventur 2015");
        (await Found(new InventorySearch(null, null, null, InventoryStatus.Booked))).Should().Equal("Altinventur 2015");
        (await Found(new InventorySearch(StructureFixture.DepartmentA, "inventur", InventoryDate, InventoryStatus.Captured)))
            .Should().BeEquivalentTo("Inventur 50% Rabatt", "Inventur 50 Stueck", "JAHRESINVENTUR 2026");

        // Blättern: nach Bezeichnung, jede Zeile genau einmal.
        var first = await runs.SearchAsync(new InventorySearch(null, null, null, null), 0, 4, None);
        var pages = new List<string>();
        for (var skip = 0; skip < 12; skip += 4)
        {
            pages.AddRange(await Found(new InventorySearch(null, null, null, null), skip, 4));
        }

        first.Total.Should().Be(10);
        first.Items.Should().HaveCount(4);
        pages.Should().HaveCount(10).And.OnlyHaveUniqueItems();

        // Der andere Mandant sieht nur seinen Lauf.
        database.Use(database.OtherTenant);
        (await Named("Lager_Nord")).Should().Equal("Lager_Nord fremd");
    }

    // ---- Verbuchen (R-L44) -----------------------------------------------------------------------

    [PostgresFact]
    public async Task Verbuchen_ueber_mehrere_Teile_wird_in_einer_Speicherung_geschrieben()
    {
        await using var database = await Database.OpenAsync(_user, _fixture.Clock);
        var context = database.Context;
        var bin = await database.AddBinAsync();
        var surplus = Items("Abgang", 201);
        var missing = Items("Zugang", 3);
        var blanket = _fixture.Item("Decke");
        var run = NewRun();
        foreach (var item in surplus)
        {
            context.Add(StockBalance.Open(StockBalanceId.New(), bin.Id, item, 2m, _fixture.Clock.UtcNow));
            run.AddCount(bin.Id, item, 1m, string.Empty, null, InventoryCountOrigin.Hand, _fixture.Clock.UtcNow);
        }

        foreach (var item in missing)
        {
            run.AddCount(bin.Id, item, 1m, string.Empty, null, InventoryCountOrigin.Hand, _fixture.Clock.UtcNow);
        }

        context.Add(StockBalance.Open(StockBalanceId.New(), bin.Id, blanket, 4m, _fixture.Clock.UtcNow));
        run.Compress();
        context.Add(run);
        await database.SaveAndForgetAsync();
        var version = (await new InventoryRunRepository(context).GetAsync(run.Id, None))!.Version;
        var corrections = surplus.Concat(missing).Select(item => Correction(bin, item, 1m)).Append(Correction(bin, blanket, 0m)).ToList();

        var booked = (await database.Book(_fixture, _user, run.Id, version, corrections)).ShouldBeBooked();
        await database.SaveAndForgetAsync();

        booked.MovementCount.Should().Be(205);
        var saved = (await new InventoryRunRepository(context).GetAsync(run.Id, None))!;
        saved.Status.Should().Be(InventoryStatus.Booked);
        saved.Version.Should().NotBe(version, "der Lauf selbst ist geändert (Status 3)");
        saved.Counts.Should().HaveCount(204).And.OnlyContain(count => count.Status == 3);
        var movements = await context.Set<StockMovement>().AsNoTracking().ToListAsync(None);
        movements.Should().HaveCount(205).And.OnlyContain(movement =>
            movement.Origin == StockMovementOrigin.Inventory && movement.ValueDate == InventoryDate && movement.InventoryRunId == run.Id);
        movements.GroupBy(movement => movement.BookingId).Select(group => group.Count()).Should().BeEquivalentTo([200, 2, 3]);
        var movementIds = movements.Select(movement => movement.Id).ToHashSet();
        saved.Lines.Should().HaveCount(205).And.OnlyContain(line =>
            line.IsBooked && line.MovementId != null && movementIds.Contains(line.MovementId.Value));
        saved.Lines.Single(line => line.ItemId == blanket).CountedQuantity.Should().Be(0m);
        var balances = await new StockRepository(context).ListAtAsync([bin.Id], None);
        balances.Should().HaveCount(204).And.OnlyContain(balance => balance.Quantity == 1m && balance.ItemId != blanket);
    }

    [PostgresFact]
    public async Task Nach_einem_Fehler_in_einem_spaeteren_Teil_ist_nichts_geschrieben()
    {
        await using var database = await Database.OpenAsync(_user, _fixture.Clock);
        var context = database.Context;
        var bin = await database.AddBinAsync();
        var tape = _fixture.Item("Klebeband");
        var blanket = _fixture.Item("Decke");
        var missing = Items("Zugang", 201);
        var run = NewRun();
        context.Add(StockBalance.Open(StockBalanceId.New(), bin.Id, tape, 5m, _fixture.Clock.UtcNow));
        context.Add(StockBalance.Open(StockBalanceId.New(), bin.Id, blanket, 4m, _fixture.Clock.UtcNow));
        run.AddCount(bin.Id, tape, 4m, string.Empty, null, InventoryCountOrigin.Hand, _fixture.Clock.UtcNow);
        foreach (var item in missing)
        {
            run.AddCount(bin.Id, item, 1m, string.Empty, null, InventoryCountOrigin.Hand, _fixture.Clock.UtcNow);
        }

        run.Compress();
        context.Add(run);
        await database.SaveAndForgetAsync();
        var version = (await new InventoryRunRepository(context).GetAsync(run.Id, None))!.Version;
        context.ChangeTracker.Clear();

        // Der letzte Artikel verschwindet aus dem Artikelstamm: Der zweite Teil der Einlagerungen wird abgelehnt,
        // nachdem die Auslagerungen (eine leert den Bestand der Decken) und 200 Einlagerungen angewendet sind.
        _fixture.Structure.Items.Items.RemoveAll(item => item.Id == missing[^1]);
        var corrections = new[] { Correction(bin, tape, 4m), Correction(bin, blanket, 0m) }
            .Concat(missing.Select(item => Correction(bin, item, 1m)))
            .ToList();

        var result = await database.Book(_fixture, _user, run.Id, version, corrections);

        // Der Befehl scheitert; seine Klammer (UnitOfWorkBehavior) speichert dann nicht. Hier wird trotzdem
        // gespeichert: Nach dem Verwerfen darf auch das nichts schreiben.
        result.ShouldFailWithRule(WarehouseRuleNames.BookingItemUnavailable);
        result.Errors[0].Message.Should().StartWith($"Zeile 203 («{InventoryTexts.UnknownItem}», ");
        context.ChangeTracker.DetectChanges();
        context.ChangeTracker.HasChanges().Should().BeFalse("nach dem Verwerfen steht nichts zum Speichern an");
        await database.SaveAndForgetAsync();

        var saved = (await new InventoryRunRepository(context).GetAsync(run.Id, None))!;
        saved.Status.Should().Be(InventoryStatus.Compressed);
        saved.Version.Should().Be(version);
        saved.Lines.Should().HaveCount(202).And.OnlyContain(line => !line.IsBooked && line.MovementId == null);
        (await context.Set<StockMovement>().AsNoTracking().CountAsync(None)).Should().Be(0);
        var balances = await new StockRepository(context).ListAtAsync([bin.Id], None);
        balances.Should().HaveCount(2);
        balances.Single(balance => balance.ItemId == tape).Quantity.Should().Be(5m);
        balances.Single(balance => balance.ItemId == blanket).Quantity.Should().Be(4m);
    }

    [PostgresFact]
    public async Task Eine_Zaehlung_zwischen_Anzeige_und_Speichern_fuehrt_zum_Konflikt()
    {
        await using var database = await Database.OpenAsync(_user, _fixture.Clock);
        var context = database.Context;
        var bin = await database.AddBinAsync();
        var tape = _fixture.Item("Klebeband");
        var run = NewRun();
        context.Add(StockBalance.Open(StockBalanceId.New(), bin.Id, tape, 10m, _fixture.Clock.UtcNow));
        run.AddCount(bin.Id, tape, 8m, string.Empty, null, InventoryCountOrigin.Hand, _fixture.Clock.UtcNow);
        run.Compress();
        context.Add(run);
        await database.SaveAndForgetAsync();
        var runs = new InventoryRunRepository(context);
        var trees = new WarehouseTreeReader(context);

        // Die Maske des ersten Benutzers liest den Lauf.
        var shown = (await new GetInventoryRunHandler(runs, trees, new StockRepository(context), _fixture.Structure.Items, _fixture.Structure.Names, _user)
            .Handle(new GetInventoryRun(run.Id.Value), None)).Value;
        var row = shown.Comparison.Should().ContainSingle().Subject;
        context.ChangeTracker.Clear();

        // Jemand zählt nach und komprimiert erneut; gespeichert werden nur eine Zählung und die Zeile.
        (await new AddInventoryCountHandler(runs, trees, _fixture.Structure.Items, _fixture.Structure.Names, _user, _fixture.Clock)
            .Handle(new AddInventoryCount(run.Id.Value, bin.Id.Value, tape, 1m, null), None)).ShouldSucceed();
        await database.SaveAndForgetAsync();
        var afterCount = (await runs.GetAsync(run.Id, None))!.Version;
        (await new CompressInventoryRunHandler(runs, _fixture.Structure.Names, _user)
            .Handle(new CompressInventoryRun(run.Id.Value, afterCount), None)).ShouldSucceed();
        await database.SaveAndForgetAsync();

        // Mit der Marke und den Mengen von vorher wird nichts verbucht: Konflikt über die Versionsmarke (sobald das
        // Repository den Lauf bei jeder Änderung anfasst) oder über die mitgesendete «Menge Inventar».
        var conflict = await database.Book(_fixture, _user, run.Id, shown.Version, [Correction(row, 8m)]);
        await database.SaveAndForgetAsync();

        conflict.ShouldFailWith<ConflictError>();
        (await context.Set<StockMovement>().AsNoTracking().CountAsync(None)).Should().Be(0);
        var saved = (await runs.GetAsync(run.Id, None))!;
        saved.Status.Should().Be(InventoryStatus.Compressed);
        saved.Lines.Should().ContainSingle().Which.CountedQuantity.Should().Be(9m);
    }

    private List<Guid> Items(string name, int count) =>
        Enumerable.Range(1, count).Select(index => _fixture.Item($"{name} {index:000}")).ToList();

    private static InventoryRun NewRun() =>
        InventoryRun.Create(InventoryRunId.New(), 1, "Jahresinventur", InventoryDate, StructureFixture.DepartmentA, null);

    /// <summary>Kontext auf der Testdatenbank in einer Transaktion, die beim Schliessen zurückgerollt wird.</summary>
    private sealed class Database : IAsyncDisposable
    {
        private IDbContextTransaction? _transaction;
        private Guid _current;

        private Database() => _current = Tenant;

        public WarehouseDbContext Context { get; private set; } = null!;

        public Guid Tenant { get; } = Guid.NewGuid();

        public Guid OtherTenant { get; } = Guid.NewGuid();

        public static async Task<Database> OpenAsync(ICurrentUser user, IDateTimeProvider clock)
        {
            var database = new Database();
            var tenantContext = Substitute.For<ITenantContext>();
            tenantContext.HasTenant.Returns(true);
            tenantContext.CurrentTenant.Returns(_ => new TenantId(database._current));
            var options = new DbContextOptionsBuilder<WarehouseDbContext>()
                .UseNpgsql(Environment.GetEnvironmentVariable(PostgresFactAttribute.Variable))
                .AddInterceptors(new AuditingInterceptor(user, clock, tenantContext))
                .Options;
            database.Context = new WarehouseDbContext(options, tenantContext);
            database._transaction = await database.Context.Database.BeginTransactionAsync(None);
            return database;
        }

        /// <summary>Wechselt den Mandanten der folgenden Abfragen und Speicherungen.</summary>
        public void Use(Guid tenant) => _current = tenant;

        /// <summary>Speichert wie am Ende eines Befehls und leert die Verfolgung wie am Ende der Anfrage.</summary>
        public async Task SaveAndForgetAsync()
        {
            await Context.SaveChangesAsync(None);
            Context.ChangeTracker.Clear();
        }

        /// <summary>Lagerhaus, Etage, Regal und Fach «F1» des Bereichs A.</summary>
        public async Task<StorageLocation> AddBinAsync()
        {
            var chain = new StructureFixture().Chain("Zürich", StructureFixture.DepartmentA);
            Context.AddRange(chain.Warehouse, chain.Floor, chain.Rack, chain.Bin);
            await SaveAndForgetAsync();
            return chain.Bin;
        }

        /// <summary>«Speichern» der Maske mit den echten Repositories, dem echten Buchungsweg und der echten Klammer.</summary>
        public Task<Result<StockBookingResult>> Book(
            InventoryFixture fixture,
            ICurrentUser user,
            InventoryRunId runId,
            uint version,
            IReadOnlyList<InventoryCorrectionInput> corrections)
        {
            var trees = new WarehouseTreeReader(Context);
            var stock = new StockRepository(Context);
            var session = new StockBookingSession(Context);
            var bookings = new StockBookingService(
                stock,
                trees,
                fixture.Structure.Items,
                fixture.Structure.Names,
                new FakeOrderGateway(),
                new FakeRentLedger(),
                session,
                user,
                fixture.Clock);
            return new BookInventoryCorrectionsHandler(
                    new InventoryRunRepository(Context),
                    trees,
                    stock,
                    bookings,
                    session,
                    fixture.Structure.Items,
                    fixture.Structure.Names,
                    user)
                .Handle(new BookInventoryCorrections(runId.Value, version, corrections), None);
        }

        public async ValueTask DisposeAsync()
        {
            if (_transaction is not null)
            {
                await _transaction.RollbackAsync(None);
                await _transaction.DisposeAsync();
            }

            await Context.DisposeAsync();
        }
    }
}
#endif
