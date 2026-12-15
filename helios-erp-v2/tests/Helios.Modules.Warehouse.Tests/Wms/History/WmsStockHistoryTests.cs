using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.History;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Modules.Warehouse.Infrastructure.Wms.History;
using Helios.Modules.Warehouse.Tests.Rental.Integration;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Modules.Warehouse.Tests.Wms.Locations;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.History;

/// <summary>Nachtlauf «Paletten (Seriennummern)» und Abfragen der Historie (WR-80 bis WR-83; Beispiel 4.8).</summary>
public sealed class WmsStockHistoryTests
{
    private static readonly Guid ClientK = Guid.Parse("0d000000-0000-4000-8000-0000000000c1");
    private static readonly Guid ClientL = Guid.Parse("0d000000-0000-4000-8000-0000000000c2");

    private readonly StructureFixture _structure = new();
    private readonly RentTestClock _clock = new();
    private readonly FakeHistorySource _source = new();
    private readonly FakeHistoryRuns _runs = new();
    private readonly (StorageLocation Warehouse, StorageLocation Floor, StorageLocation Rack, StorageLocation Bin) _chain;
    private readonly StorageLocation _bin2;
    private readonly StorageLocation _bin3;

    public WmsStockHistoryTests()
    {
        _chain = WmsChains.Coded(_structure);
        _bin2 = WmsChains.Bin(_structure, _chain.Rack, "02-00");
        _bin3 = WmsChains.Bin(_structure, _chain.Rack, "03-00");
    }

    [Fact]
    public async Task Beispiel_4_8_ergibt_4_Paletten_Menge_9_und_2_Lagerorte()
    {
        var snapshot = Example();

        var (totals, lines) = await WmsHistorySupport.CountAsync(snapshot, new FakeLocationCodes(_structure.Store), CancellationToken.None);

        totals.Should().Be(new PalletTotals(4, 9m, 2));
        lines.Select(line => (line.ItemNumber, line.LocationCode, line.Quantity)).Should().BeEquivalentTo(new[]
        {
            ("X", "H1-00-R01-01-00", 3m),
            ("Y", "H1-00-R01-01-00", 1m),
            ("X", "H1-00-R01-02-00", 4m),
            ("Z", "H1-00-R01-02-00", 1m),
        });
    }

    [Fact]
    public async Task Nachtlauf_schreibt_je_Lagerkunde_einen_Lauf_und_ersetzt_ihn_am_selben_Tag()
    {
        _source.Snapshots[ClientK] = Example();
        _source.Snapshots[ClientL] = new WmsHistorySnapshot([], new Dictionary<Guid, WmsHistoryItem>());
        var today = _clock.Today;

        var first = await Run(today, _structure.Administrator());
        var run = _runs.Runs.Single(entry => entry.ClientId == WmsClientId.From(ClientK));
        _source.Snapshots[ClientK] = new WmsHistorySnapshot(
            [new SerialPalletFact(Item("X"), _bin2.Id.Value, false, true, SerialState.InStock, 0m)],
            Example().Items);
        var second = await Run(today, _structure.Administrator());

        first.Value.Should().Be(2);
        second.Value.Should().Be(2);
        _runs.Runs.Should().HaveCount(2);
        run.Pallets.Should().Be(1m);
        run.TotalQuantity.Should().Be(1m);
        run.LocationCount.Should().Be(1);
        run.Lines.Should().ContainSingle().Which.LocationCode.Should().Be("H1-00-R01-02-00");
        run.Revision.Should().Be(2);
        _runs.Runs.Single(entry => entry.ClientId == WmsClientId.From(ClientL)).Pallets.Should().Be(0m);
    }

    [Fact]
    public async Task Nachtlauf_nur_fuer_heute_oder_gestern_mit_Administrator_oder_Systemrecht()
    {
        _source.Snapshots[ClientK] = Example();
        var today = _clock.Today;

        var yesterday = await Run(today.AddDays(-1), _structure.With(WmsHistoryRules.JobsRun));
        var older = await Run(today.AddDays(-2), _structure.Administrator());
        var tomorrow = await Run(today.AddDays(1), _structure.Administrator());
        var editor = await Run(today, _structure.Editor(StructureFixture.DepartmentA));

        yesterday.IsSuccess.Should().BeTrue();
        older.ShouldFailWithRule(WmsHistoryRules.DateNotAllowed);
        tomorrow.ShouldFailWithRule(WmsHistoryRules.DateNotAllowed);
        editor.ShouldFailWith<ForbiddenError>();
        _runs.Runs.Should().ContainSingle();
    }

    [Fact]
    public async Task Abfragen_verlangen_Kundenartikel_ansehen_und_einen_sichtbaren_Lagerkunden()
    {
        var reader = Substitute.For<IWmsStockHistoryReader>();
        reader.ListTotalsAsync(ClientK, Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns([
                new WmsStockHistoryTotal(ClientK, new DateOnly(2026, 11, 30), 4m, 9m, 2),
                new WmsStockHistoryTotal(ClientK, new DateOnly(2026, 11, 29), 3m, 8m, null),
            ]);
        reader.CountSerialPalletsNowAsync(ClientK, Arg.Any<CancellationToken>()).Returns(new WmsSerialPalletCount(4, 9m, 2));
        reader.CountJournalPalletsAsync(ClientK, new DateOnly(2026, 11, 30), Arg.Any<CancellationToken>()).Returns(5);
        var clients = Substitute.For<IWmsClientDirectory>();
        clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns(new HashSet<Guid> { ClientK });
        clients.GetAsync(ClientK, Arg.Any<CancellationToken>())
            .Returns(new WmsClientInfo(ClientK, 301, "K", "Kunde K", string.Empty, Guid.NewGuid(), StructureFixture.DepartmentA, Guid.NewGuid(), string.Empty, true, false, null));
        var viewer = _structure.With(WmsPermissions.ItemsView);

        var list = await new ListWmsStockHistoryHandler(reader, clients, viewer)
            .Handle(new ListWmsStockHistory(ClientK, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)), CancellationToken.None);
        var counts = await new GetWmsPalletCountsHandler(reader, clients, viewer)
            .Handle(new GetWmsPalletCounts(ClientK, new DateOnly(2026, 11, 30)), CancellationToken.None);
        var hidden = await new GetWmsPalletCountsHandler(reader, clients, viewer)
            .Handle(new GetWmsPalletCounts(ClientL, null), CancellationToken.None);
        var forbidden = await new GetWmsPalletCountsHandler(reader, clients, _structure.With(WarehousePermissions.StockView))
            .Handle(new GetWmsPalletCounts(ClientK, null), CancellationToken.None);

        list.Value.Select(row => row.RunDate).Should().Equal(new DateOnly(2026, 11, 29), new DateOnly(2026, 11, 30));
        list.Value[1].Should().Be(new WmsHistoryRunDto(new DateOnly(2026, 11, 30), 4m, 9m, 2));
        counts.Value.Should().Be(new WmsPalletCountsDto(4, 9m, 5));
        hidden.ShouldFailWith<NotFoundError>();
        forbidden.ShouldFailWith<ForbiddenError>();
    }

    [Fact]
    public void Zeitraum_der_Liste_ist_begrenzt_und_die_Uhrzeit_des_Nachtlaufs_wird_gelesen()
    {
        var validator = new ListWmsStockHistoryValidator();

        validator.Validate(new ListWmsStockHistory(ClientK, new DateOnly(2022, 1, 1), new DateOnly(2026, 1, 1))).IsValid.Should().BeFalse();
        validator.Validate(new ListWmsStockHistory(ClientK, new DateOnly(2026, 1, 2), new DateOnly(2026, 1, 1))).IsValid.Should().BeFalse();
        validator.Validate(new ListWmsStockHistory(ClientK, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31))).IsValid.Should().BeTrue();
        WmsJobsWorker.ParseTime("23:00").Should().Be(new TimeOnly(23, 0));
        WmsJobsWorker.ParseTime("5:30").Should().Be(new TimeOnly(5, 30));
        WmsJobsWorker.ParseTime("später").Should().Be(new TimeOnly(23, 0));
    }

    // ---- Hilfen ---------------------------------------------------------------------------------

    private readonly Dictionary<string, Guid> _items = [];

    private Guid Item(string number)
    {
        if (!_items.TryGetValue(number, out var id))
        {
            id = Guid.NewGuid();
            _items[number] = id;
        }

        return id;
    }

    /// <summary>Beispiel 4.8: Lagerkunde K am Abend des 30.11. (so, wie die Quelle die Tatsachen liefert).</summary>
    private WmsHistorySnapshot Example()
    {
        var bin1 = _chain.Bin.Id.Value;
        var bin2 = _bin2.Id.Value;
        var bin3 = _bin3.Id.Value;
        var facts = new List<SerialPalletFact>();
        facts.AddRange(Enumerable.Repeat(new SerialPalletFact(Item("X"), bin1, false, true, SerialState.InStock, 0m), 3));
        facts.AddRange(Enumerable.Repeat(new SerialPalletFact(Item("X"), bin1, false, true, SerialState.InStockReturned, 0m), 2));
        facts.Add(new SerialPalletFact(Item("Y"), bin1, false, true, SerialState.InStock, 0m));
        facts.AddRange(Enumerable.Repeat(new SerialPalletFact(Item("X"), bin2, false, true, SerialState.InStock, 0m), 4));
        facts.Add(new SerialPalletFact(Item("Z"), bin2, false, false, null, 250m));
        facts.AddRange(Enumerable.Repeat(new SerialPalletFact(Item("W"), bin3, false, true, SerialState.InStockReturned, 0m), 2));
        facts.AddRange(Enumerable.Repeat(new SerialPalletFact(Item("V"), bin3, true, true, SerialState.InStock, 0m), 6));
        var items = new[] { "X", "Y", "Z", "W", "V" }.ToDictionary(Item, number => new WmsHistoryItem(Item(number), number, "Artikel " + number));
        return new WmsHistorySnapshot(facts, items);
    }

    private Task<Result<int>> Run(DateOnly date, ICurrentUser user) =>
        new RunWmsStockHistoryHandler(_source, _runs, new FakeLocationCodes(_structure.Store), user, _clock)
            .Handle(new RunWmsStockHistory(date), CancellationToken.None);

    private sealed class FakeHistorySource : IWmsStockHistorySource
    {
        public Dictionary<Guid, WmsHistorySnapshot> Snapshots { get; } = [];

        public Task<IReadOnlyList<Guid>> ListClientIdsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>(Snapshots.Keys.ToList());

        public Task<WmsHistorySnapshot> LoadAsync(Guid clientId, CancellationToken cancellationToken) =>
            Task.FromResult(Snapshots[clientId]);
    }

    private sealed class FakeHistoryRuns : IWmsHistoryRepository
    {
        public List<WmsStockHistoryRun> Runs { get; } = [];

        public Task<WmsStockHistoryRun?> FindRunAsync(WmsClientId clientId, DateOnly runDate, CancellationToken cancellationToken) =>
            Task.FromResult(Runs.FirstOrDefault(run => run.ClientId == clientId && run.RunDate == runDate));

        public Task<IReadOnlyList<WmsStockHistoryRun>> ListRunsAsync(WmsClientId clientId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<WmsStockHistoryRun>>(Runs.Where(run => run.ClientId == clientId && run.RunDate >= from && run.RunDate <= to).ToList());

        public void Add(WmsStockHistoryRun run) => Runs.Add(run);
    }
}
