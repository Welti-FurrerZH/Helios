#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Modules.Warehouse.Infrastructure.Wms.History;
using Helios.Modules.Warehouse.Tests.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Tests.Wms.History;

/// <summary>
/// Abbildung der Quelle des Nachtlaufs (WR-80) und der Salden für «Paletten (Lagerjournal)» (WR-81) ohne Datenbank,
/// dazu die Abfragen als SQL-Text.
/// </summary>
public sealed class WmsStockHistorySourceTests
{
    private static readonly Guid ClientK = Guid.Parse("0d000000-0000-4000-8000-0000000000d1");

    private readonly Guid _chair = Guid.NewGuid();
    private readonly Guid _cable = Guid.NewGuid();
    private readonly Guid _box = Guid.NewGuid();
    private readonly StorageLocationId _bin1 = StorageLocationId.New();
    private readonly StorageLocationId _bin2 = StorageLocationId.New();

    private static string Where(string sql) => sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..];

    [Fact]
    public void Quelle_bildet_Seriennummern_je_Stueck_und_Mengenartikel_juengste_Einlagerung_zuerst_ab()
    {
        var older = new DateTimeOffset(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);
        var groups = new List<WmsHistorySerialGroup>
        {
            new(_chair, _bin1, 3),
            new(_chair, null, 1),
            new(_cable, _bin1, 2),
        };
        var balances = new List<WmsHistoryBalance>
        {
            new(_box, _bin1, 4m, older),
            new(_box, _bin2, 1m, older.AddDays(5)),
            new(Guid.NewGuid(), _bin1, 9m, older.AddDays(9)),
        };

        var snapshot = WmsStockHistorySource.ToSnapshot(Items(), groups, balances);

        snapshot.Facts.Where(fact => fact.ItemId == _chair).Should().HaveCount(4)
            .And.OnlyContain(fact => fact.HasSerialNumbers && fact.State == SerialState.InStock && !fact.IsAccessories);
        snapshot.Facts.Where(fact => fact.ItemId == _chair && fact.LocationId == null).Should().ContainSingle();
        snapshot.Facts.Where(fact => fact.ItemId == _cable).Should().HaveCount(2).And.OnlyContain(fact => fact.IsAccessories);
        snapshot.Facts.Where(fact => !fact.HasSerialNumbers).Select(fact => (fact.ItemId, fact.LocationId, fact.StockQuantity)).Should().Equal(
            (_box, (Guid?)_bin2.Value, 1m),
            (_box, (Guid?)_bin1.Value, 4m));
        snapshot.Items.Keys.Should().BeEquivalentTo(new[] { _chair, _cable, _box });
        snapshot.Items[_box].Number.Should().Be("Q");

        // WR-80: Stuhl im Fach 1 (eine Palette), Stuhl ohne Fach (nur Menge), Zubehör nie, Kiste im jüngsten Fach 2.
        PalletCount.OfSerials(snapshot.Facts).Should().Be(new PalletTotals(2, 5m, 2));
    }

    [Fact]
    public void Salden_des_Lagerjournals_tragen_nur_Faecher_und_Zubehoer_des_Kundenartikels()
    {
        var date = new DateOnly(2026, 11, 30);
        var container = StorageLocationId.New();
        var sums = new List<WmsJournalSum>
        {
            new(_chair, StockMovementKind.Inbound, null, _bin1, 5m),
            new(_chair, StockMovementKind.Transfer, _bin1, container, 2m),
            new(_cable, StockMovementKind.Inbound, null, _bin2, 1m),
            new(_box, StockMovementKind.Inbound, null, container, 3m),
        };

        var facts = WmsStockHistoryReader.ToJournalFacts(sums, Items(), new HashSet<StorageLocationId> { _bin1, _bin2 }, date);

        facts.Should().HaveCount(4).And.OnlyContain(fact => fact.ValueDate == date);
        facts[0].TargetBinId.Should().Be(_bin1.Value);
        facts[1].SourceBinId.Should().Be(_bin1.Value);
        facts[1].TargetBinId.Should().BeNull("ein Container ist kein Fach");
        facts[2].IsAccessories.Should().BeTrue();
        facts[3].TargetBinId.Should().BeNull();

        // Stuhl: +5 im Fach 1, Umlagerung ohne Fach als Ziel −2 an der Quelle → 3 > 0; Zubehör und Kiste zählen nicht.
        PalletCount.OfJournal(facts, date).Should().Be(1);
        PalletCount.OfJournal(facts, date, relocationAtBothBins: true).Should().Be(1);
    }

    [Fact]
    public void Abfragen_der_Quelle_und_des_Lagerjournals_sind_begrenzt_und_gruppiert()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);

        var serials = WmsStockHistorySource.SerialGroups(context, ClientK).ToQueryString();
        var balances = WmsStockHistorySource.BinBalances(context, [_box]).ToQueryString();
        var journal = WmsStockHistoryReader.JournalSums(context, [_chair, _box], new DateOnly(2026, 11, 30)).ToQueryString();

        Where(serials).Should().Contain("client_id = @").And.Contain("origin = 2").And.Contain("kind = 1").And.Contain("tenant_id = @");
        serials.Should().Contain("GROUP BY").And.Contain("LIMIT @");
        Where(balances).Should().Contain("item_id = ANY (@").And.Contain("kind = 4");
        Where(journal).Should().Contain("item_id = ANY (@").And.Contain("value_date <= @");
        journal.Should().Contain("GROUP BY").And.Contain("LIMIT @");
    }

    private Dictionary<Guid, WmsHistoryItemRow> Items() => new()
    {
        [_chair] = new WmsHistoryItemRow(_chair, "X", "Stuhl", true, false),
        [_cable] = new WmsHistoryItemRow(_cable, "Z", "Kabel", true, true),
        [_box] = new WmsHistoryItemRow(_box, "Q", "Kiste", false, false),
    };
}
#endif
