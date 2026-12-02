#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Rental;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;

namespace Helios.Modules.Warehouse.Tests.Rental.Persistence;

/// <summary>
/// Schlüssel der Projektbuchungen (R-54, Gesamtplan 3.3): Der Zähler des Lagerkerns vergibt höchstens 10'000 Nummern
/// je Anweisung, ein Lauf des Mietverlaufs braucht bis zu 200'000. Ohne Datenbank: Die Blöcke laufen gegen einen
/// Zähler, der wie <see cref="WarehouseCounterStore.Sql"/> rechnet.
/// </summary>
public sealed class RentExportKeyCounterTests
{
    [Fact]
    public void Ein_Block_ist_so_gross_wie_die_Grenze_des_Zaehlers()
    {
        RentExportKeyCounter.BlockSize.Should().Be(WarehouseCounterStore.MaxCount).And.Be(10_000);
    }

    [Fact]
    public async Task Mehr_als_ein_Block_wird_in_Bloecken_fortlaufend_reserviert()
    {
        var counter = new SqlLikeCounter(value: 7, floor: 41);

        var first = await RentExportKeyCounter.ReserveInBlocksAsync(25_001, RentExportKeyCounter.BlockSize, counter.ReserveAsync, CancellationToken.None);

        first.Should().Be(42, "die erste Nummer liegt über dem grössten vergebenen Schlüssel");
        counter.Calls.Should().Equal(10_000, 10_000, 5_001);
        counter.Value.Should().Be(42 + 25_001 - 1, "die Blöcke schliessen lückenlos aneinander an");
    }

    [Fact]
    public async Task Der_groesste_Lauf_mit_zweimal_100000_Eintraegen_scheitert_nicht_am_Zaehler()
    {
        var counter = new SqlLikeCounter(value: 0, floor: 0);

        var first = await RentExportKeyCounter.ReserveInBlocksAsync(200_000, RentExportKeyCounter.BlockSize, counter.ReserveAsync, CancellationToken.None);

        first.Should().Be(1);
        counter.Calls.Should().HaveCount(20).And.OnlyContain(size => size == 10_000);
        counter.Value.Should().Be(200_000);
    }

    [Fact]
    public async Task Bis_zur_Grenze_genuegt_eine_Anweisung()
    {
        var counter = new SqlLikeCounter(value: 100, floor: 50);

        var first = await RentExportKeyCounter.ReserveInBlocksAsync(10_000, RentExportKeyCounter.BlockSize, counter.ReserveAsync, CancellationToken.None);

        first.Should().Be(101, "der Zählerstand liegt über dem grössten Schlüssel");
        counter.Calls.Should().Equal(10_000);
    }

    [Fact]
    public async Task Ein_Block_der_nicht_anschliesst_bricht_ab()
    {
        var starts = new Queue<long>([1L, 10_005L]);

        var reserve = () => RentExportKeyCounter.ReserveInBlocksAsync(
            15_000,
            RentExportKeyCounter.BlockSize,
            (_, _) => Task.FromResult(starts.Dequeue()),
            CancellationToken.None);

        (await reserve.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*nicht fortlaufend*10001*10005*");
    }

    [Fact]
    public async Task Ungueltige_Anzahl_wird_vor_dem_Zaehler_abgelehnt()
    {
        var counter = new SqlLikeCounter(value: 0, floor: 0);

        var none = () => RentExportKeyCounter.ReserveInBlocksAsync(0, RentExportKeyCounter.BlockSize, counter.ReserveAsync, CancellationToken.None);
        var noBlock = () => RentExportKeyCounter.ReserveInBlocksAsync(5, 0, counter.ReserveAsync, CancellationToken.None);

        await none.Should().ThrowAsync<ArgumentOutOfRangeException>();
        await noBlock.Should().ThrowAsync<ArgumentOutOfRangeException>();
        counter.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Der_Zaehler_lehnt_eine_Anzahl_unter_1_ab_bevor_er_liest()
    {
        using var context = RentalModelTests.CreateContext(Guid.NewGuid());
        var counter = new RentExportKeyCounter(context, new WarehouseCounterStore(context));

        var reserve = () => counter.ReserveAsync(0);

        await reserve.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    /// <summary>
    /// Rechnet wie die Anweisung des Lagerkerns: neuer Stand = max(Stand, Untergrenze) + Anzahl, erste Nummer =
    /// neuer Stand − Anzahl + 1; mehr als <see cref="WarehouseCounterStore.MaxCount"/> lehnt er ab wie das Original.
    /// </summary>
    private sealed class SqlLikeCounter(long value, long floor)
    {
        public List<int> Calls { get; } = [];

        public long Value { get; private set; } = value;

        public Task<long> ReserveAsync(int count, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(count, WarehouseCounterStore.MaxCount);
            Calls.Add(count);
            Value = Math.Max(Value, floor) + count;
            return Task.FromResult(Value - count + 1);
        }
    }
}
#endif
