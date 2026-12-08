using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Bookings;
using Helios.Modules.Warehouse.Application.Inventory;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Tests.Bookings;
using Helios.Modules.Warehouse.Tests.Rental.Integration;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Tests.Inventory;

/// <summary>
/// Inventurläufe und Zähler im Speicher (Paket LN). Wie bei EF (verfolgt) liefert <see cref="GetAsync"/> dieselbe
/// Instanz; die Suche filtert und sortiert wie <c>InventoryRunRepository</c>.
/// </summary>
internal sealed class FakeInventoryRuns : IInventoryRunRepository, IWarehouseCounter
{
    public List<InventoryRun> All { get; } = [];

    /// <summary>Nächste «Inventar ID» (nach der Übernahme steht der Zähler auf 7).</summary>
    public int NextNumber { get; set; } = 7;

    public int NumbersTaken { get; private set; }

    public int Updates { get; private set; }

    public InventorySearch? LastSearch { get; private set; }

    public Task<InventoryRun?> GetAsync(InventoryRunId id, CancellationToken ct = default) =>
        Task.FromResult(All.FirstOrDefault(run => run.Id == id && !run.IsDeleted));

    public Task<(IReadOnlyList<InventoryRun> Items, int Total)> SearchAsync(InventorySearch criteria, int skip, int take, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(skip);
        ArgumentOutOfRangeException.ThrowIfLessThan(take, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(take, 500);
        LastSearch = criteria;

        var name = (criteria.Name ?? string.Empty).Trim();
        var matches = All
            .Where(run => !run.IsDeleted)
            .Where(run => criteria.DepartmentId is not { } department || run.DepartmentId == department)
            .Where(run => name.Length == 0 || run.Name.Contains(name, StringComparison.OrdinalIgnoreCase))
            .Where(run => criteria.Date is not { } date || run.InventoryDate == date)
            .Where(run => criteria.Status is not { } status || run.Status == status)
            .OrderBy(run => run.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(run => run.Number)
            .ToList();
        IReadOnlyList<InventoryRun> page = matches.Skip(skip).Take(take).ToList();
        return Task.FromResult((page, matches.Count));
    }

    public Task<InventoryRun?> FindByLegacyIdAsync(int legacyId, CancellationToken ct = default) =>
        Task.FromResult(All.FirstOrDefault(run => run.LegacyId == legacyId));

    public void Add(InventoryRun run) => All.Add(run);

    public void Update(InventoryRun run) => Updates++;

    public Task<int> NextInventoryNumberAsync(CancellationToken ct = default)
    {
        NumbersTaken++;
        return Task.FromResult(NextNumber++);
    }
}

/// <summary>Speicher, Ports, Buchungsweg und Handler der Inventur für einen Test.</summary>
internal sealed class InventoryFixture
{
    /// <summary>Orte, Artikel, Namen, Bestände und der echte Buchungsweg (Paket LB).</summary>
    public BookingFixture Booking { get; } = new();

    public FakeInventoryRuns Runs { get; } = new();

    public StructureFixture Structure => Booking.Structure;

    public BookingStock Stock => Booking.Stock;

    public RentTestClock Clock => Booking.Clock;

    public FakeBookingSession Session => Booking.Session;

    // ---- Benutzer --------------------------------------------------------------------------------

    /// <summary>Nicht-Administrator mit <c>view</c> und <c>edit</c> im Bereich.</summary>
    public ICurrentUser Editor(Guid? department) =>
        StructureUsers.User(Structure.Names, department, WarehousePermissions.InventoryView, WarehousePermissions.InventoryEdit);

    /// <summary>Nicht-Administrator nur mit <c>view</c> im Bereich.</summary>
    public ICurrentUser Viewer(Guid? department) =>
        StructureUsers.User(Structure.Names, department, WarehousePermissions.InventoryView);

    /// <summary>Administrator mit <c>view</c> und <c>edit</c>; mit Bereich, wenn gegeben.</summary>
    public ICurrentUser Administrator(Guid? department = null) =>
        StructureUsers.User(
            Structure.Names,
            department,
            WarehousePermissions.InventoryView,
            WarehousePermissions.InventoryEdit,
            WarehousePermissions.Administrator);

    /// <summary>Benutzer des Bereichs A ohne Rechte der Inventur.</summary>
    public ICurrentUser Stranger() => StructureUsers.User(Structure.Names, StructureFixture.DepartmentA, WarehousePermissions.StockView);

    // ---- Orte und Artikel ------------------------------------------------------------------------

    /// <summary>Fach «F1» in einem Lagerhaus des Bereichs.</summary>
    public StorageLocation Bin(string warehouse = "Zürich", Guid? department = null) =>
        Structure.Chain(warehouse, department ?? StructureFixture.DepartmentA).Bin;

    public StorageLocation Container(StorageLocation bin, string number) =>
        Structure.Child(bin, StorageLocationKind.Container, "Container", number);

    public StorageLocation Liftvan(StorageLocation parent, string number) =>
        Structure.Child(parent, StorageLocationKind.Liftvan, string.Empty, number);

    public Guid Item(string name) => Booking.Item(name);

    // ---- Handler ---------------------------------------------------------------------------------

    public Task<Result<Guid>> Create(ICurrentUser user, string name) =>
        new CreateInventoryRunHandler(Runs, Runs, Structure.Names, user, Clock).Handle(new CreateInventoryRun(name), CancellationToken.None);

    /// <summary>Legt einen Lauf an und gibt ihn zurück.</summary>
    public async Task<InventoryRun> NewRun(ICurrentUser user, string name = "Jahresinventur")
    {
        var created = await Create(user, name);
        created.IsSuccess.Should().BeTrue(string.Join("; ", created.Errors.Select(error => error.Message)));
        return Runs.All.Single(run => run.Id.Value == created.Value);
    }

    public Task<Result> Rename(ICurrentUser user, InventoryRun run, string name, uint? version = null) =>
        new RenameInventoryRunHandler(Runs, Structure.Names, user)
            .Handle(new RenameInventoryRun(run.Id.Value, version ?? run.Version, name), CancellationToken.None);

    public Task<Result<Guid>> Count(ICurrentUser user, InventoryRun run, StorageLocation location, Guid itemId, decimal quantity, string? serialNumber = null) =>
        CountAt(user, run, location.Id.Value, itemId, quantity, serialNumber);

    public Task<Result<Guid>> CountAt(ICurrentUser user, InventoryRun run, Guid locationId, Guid itemId, decimal quantity, string? serialNumber = null) =>
        new AddInventoryCountHandler(Runs, Structure.Store, Structure.Items, Structure.Names, user, Clock)
            .Handle(new AddInventoryCount(run.Id.Value, locationId, itemId, quantity, serialNumber), CancellationToken.None);

    public Task<Result> RemoveCount(ICurrentUser user, InventoryRun run, Guid countId) =>
        new RemoveInventoryCountHandler(Runs, Structure.Names, user)
            .Handle(new RemoveInventoryCount(run.Id.Value, countId), CancellationToken.None);

    public Task<Result> Compress(ICurrentUser user, InventoryRun run, uint? version = null) =>
        new CompressInventoryRunHandler(Runs, Structure.Names, user)
            .Handle(new CompressInventoryRun(run.Id.Value, version ?? run.Version), CancellationToken.None);

    public Task<Result<StockBookingResult>> Book(ICurrentUser user, InventoryRun run, params InventoryCorrectionInput[] corrections) =>
        BookWith(user, run, run.Version, corrections);

    public Task<Result<StockBookingResult>> BookWith(ICurrentUser user, InventoryRun run, uint version, IReadOnlyList<InventoryCorrectionInput> corrections) =>
        new BookInventoryCorrectionsHandler(Runs, Structure.Store, Stock, Booking.Service(user), Session, Structure.Items, Structure.Names, user)
            .Handle(new BookInventoryCorrections(run.Id.Value, version, corrections), CancellationToken.None);

    public Task<Result<InventoryRunDto>> Get(ICurrentUser user, InventoryRun run) =>
        new GetInventoryRunHandler(Runs, Structure.Store, Stock, Structure.Items, Structure.Names, user)
            .Handle(new GetInventoryRun(run.Id.Value), CancellationToken.None);

    public Task<Result<PagedResult<InventoryCountDto>>> Counts(ICurrentUser user, InventoryRun run, int page = 1, int pageSize = 50) =>
        new ListInventoryCountsHandler(Runs, Structure.Store, Structure.Items, Structure.Names, user)
            .Handle(new ListInventoryCounts(run.Id.Value, page, pageSize), CancellationToken.None);

    public Task<Result<PagedResult<InventoryRunRowDto>>> Search(
        ICurrentUser user,
        Guid? department = null,
        string? name = null,
        DateOnly? date = null,
        int? status = null,
        int page = 1,
        int pageSize = 50) =>
        new SearchInventoryRunsHandler(Runs, Structure.Names, user)
            .Handle(new SearchInventoryRuns(department, name, date, status, page, pageSize), CancellationToken.None);

    public Task<Result<InventoryOptionsDto>> Options(ICurrentUser user) =>
        new GetInventoryOptionsHandler(Structure.Names, user).Handle(new GetInventoryOptions(), CancellationToken.None);

    public InventoryCountWriter Writer() => new(Runs, Structure.Store, Structure.Items, Clock);

    // ---- Abläufe ---------------------------------------------------------------------------------

    /// <summary>Zählt, komprimiert und gibt den Lauf im Status 2 zurück.</summary>
    public async Task<InventoryRun> Compressed(ICurrentUser user, params (StorageLocation Location, Guid Item, decimal Quantity)[] counts)
    {
        var run = await NewRun(user);
        foreach (var (location, item, quantity) in counts)
        {
            (await Count(user, run, location, item, quantity)).ShouldSucceed();
        }

        (await Compress(user, run)).ShouldSucceed();
        return run;
    }

    /// <summary>
    /// Ein Lauf, wie ihn die Übernahme anlegt (Reg. C-088): mit altem Schlüssel und altem Datum, im Status des
    /// Altsystems – alle sechs übernommenen Läufe (2012 bis 2019) stehen im Status 1 «erfasst».
    /// </summary>
    public InventoryRun Imported(int legacyId, InventoryStatus status = InventoryStatus.Captured, Guid? department = null)
    {
        var run = InventoryRun.Import(
            InventoryRunId.New(),
            legacyId,
            $"Inventur {2011 + legacyId}",
            new DateOnly(2011 + legacyId, 8, 7),
            status,
            department ?? StructureFixture.DepartmentA,
            null,
            legacyId);
        Runs.All.Add(run);
        return run;
    }

    /// <summary>Korrektur einer Zeile des Vergleichs.</summary>
    public static InventoryCorrectionInput Correction(
        StorageLocation location,
        Guid itemId,
        decimal? corrected,
        decimal? expectedSystem = null,
        decimal? expectedCounted = null) =>
        new(location.Id.Value, itemId, corrected, expectedSystem, expectedCounted);

    /// <summary>Korrektur, wie die Maske sie sendet: mit der angezeigten «Menge an Lager» und «Menge Inventar».</summary>
    public static InventoryCorrectionInput Correction(InventoryComparisonRowDto shown, decimal? corrected) =>
        new(shown.LocationId, shown.ItemId, corrected, shown.SystemQuantity, shown.CountedQuantity);
}

/// <summary>Erwartungen an Ergebnisse der Inventur.</summary>
internal static class InventoryExpectations
{
    public static void ShouldSucceed(this ResultBase result) =>
        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));

    /// <summary>Verbucht ohne Fehler je Zeile.</summary>
    public static StockBookingResult ShouldBeBooked(this Result<StockBookingResult> result)
    {
        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        result.Value.Issues.Should().BeEmpty();
        return result.Value;
    }
}
