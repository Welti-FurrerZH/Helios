using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Domain.Exceptions;
using static Helios.Modules.Warehouse.Tests.Domain.WarehouseSamples;

namespace Helios.Modules.Warehouse.Tests.Domain;

/// <summary>Rechnungen (Entwurf «Lager» R-L08, R-L43, R-L44, R-L50).</summary>
public sealed class StockRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 9, 0, 0, TimeSpan.FromHours(1));
    private static readonly Guid Item = Guid.Parse("7b2d4f10-0000-4000-8000-000000000002");

    [Fact]
    public void Stichtag_Umlagerung_ist_im_Gesamtbestand_neutral_F_L34()
    {
        var a = StorageLocationId.New();
        var b = StorageLocationId.New();
        var day = new DateOnly(2026, 11, 30);
        MovementDelta[] after =
        [
            new(Item, StockMovementKind.Inbound, 10m, day, null, a),
            new(Item, StockMovementKind.Outbound, 4m, day, a, null),
            new(Item, StockMovementKind.Transfer, 3m, day, a, b),
        ];

        StockAtDate.Total(20m, after).Should().Be(14m, "im Original zählten Umlagerungen mit Stichtag als Abgang");
        StockAtDate.AtLocation(9m, a, after).Should().Be(6m, "a: heute 9 − Einlagerung 10 + Auslagerung 4 + Umlagerung weg 3");
        StockAtDate.AtLocation(3m, b, after).Should().Be(0m);
    }

    [Fact]
    public void Stichtag_mit_korrigierter_Ruecknahme_aus_der_Uebernahme()
    {
        var a = StorageLocationId.New();
        StockAtDate.Total(5m, [new MovementDelta(Item, StockMovementKind.Inbound, -2m, new DateOnly(2026, 1, 1), null, a)]).Should().Be(7m);
    }

    [Fact]
    public void Vergleich_mit_Bestand_ohne_Zaehlung_und_Zaehlung_ohne_Bestand_F_L18()
    {
        var bin = StorageLocationId.New();
        var container = StorageLocationId.New();
        var elsewhere = StorageLocationId.New();
        var other = Guid.NewGuid();
        var run = InventoryRun.Create(InventoryRunId.New(), 1, "Inventur Dezember", new DateOnly(2026, 12, 2), DepartmentA, null);
        run.AddCount(bin, Item, 4m, "", null, InventoryCountOrigin.Hand, Now);
        run.AddCount(container, Item, 1m, "", null, InventoryCountOrigin.Hand, Now);
        run.Compress();

        var rows = InventoryComparison.Build(
            run.Lines,
            [
                StockBalance.Open(StockBalanceId.New(), bin, Item, 6m, Now),
                StockBalance.Open(StockBalanceId.New(), bin, other, 2m, Now),
                StockBalance.Open(StockBalanceId.New(), elsewhere, other, 9m, Now),
            ]);

        rows.Should().HaveCount(3);
        rows.Should().ContainSingle(row => row.LocationId == bin && row.ItemId == Item && row.Counted == 4m && row.System == 6m && !row.IsUncounted);
        rows.Should().ContainSingle(row => row.LocationId == container && row.Counted == 1m && row.System == 0m, "Zählung ohne Bestand, auch im Container");
        rows.Should().ContainSingle(row => row.LocationId == bin && row.ItemId == other && row.IsUncounted && row.LineId == null && row.System == 2m);
    }

    [Fact]
    public void Korrektur_auf_null_ist_zulaessig_leer_ist_keine_F_L19()
    {
        var bin = StorageLocationId.New();
        var line = Guid.NewGuid();
        var plans = InventoryCorrection.Plan(
        [
            (new ComparisonRow(bin, Item, line, 4m, 6m, false), 0m),
            (new ComparisonRow(bin, Guid.NewGuid(), Guid.NewGuid(), 1m, 1m, false), null),
            (new ComparisonRow(bin, Guid.NewGuid(), Guid.NewGuid(), 3m, 3m, false), 3m),
            (new ComparisonRow(bin, Guid.NewGuid(), null, 0m, 2m, true), 5m),
        ]);

        plans.Should().HaveCount(2);
        plans[0].Should().Be(new CorrectionPlan(line, bin, Item, StockMovementKind.Outbound, 6m), "im Original war eine Korrektur auf 0 nicht möglich");
        plans[1].Kind.Should().Be(StockMovementKind.Inbound);
        plans[1].Quantity.Should().Be(3m);

        var negative = () => InventoryCorrection.Plan([(new ComparisonRow(bin, Item, line, 4m, 6m, false), -1m)]);
        negative.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WarehouseRuleNames.InventoryCorrectionNegative);
    }

    [Fact]
    public void Lagerhaus_Summen_R_L08()
    {
        var (warehouse, floor, rack, bin) = Chain();
        var secondBin = Child(rack, StorageLocationKind.Bin, "F2", volume: 1.5m);
        var secondRack = Child(floor, StorageLocationKind.Rack, "R2");
        var container = Child(bin, StorageLocationKind.Container, "", "C-1", volume: 9m);
        var foreignWarehouse = NewWarehouse("Lager West");
        var foreignFloor = Child(foreignWarehouse, StorageLocationKind.Floor, "EG");
        var foreignRack = Child(foreignFloor, StorageLocationKind.Rack, "R9");

        var totals = LocationTotals.Of(warehouse, [warehouse, floor, rack, bin, secondBin, secondRack, container, foreignWarehouse, foreignFloor, foreignRack]);

        totals.Should().Be((2, 2, 4m), "Volumen nur der Fächer");
    }

    [Fact]
    public void Zeitraum_einer_Liste_zaehlt_beide_Tage_und_endet_nicht_vor_dem_Beginn()
    {
        var first = new DateOnly(2024, 1, 1);

        ListRange.Days(first, first).Should().Be(1);
        ListRange.Days(first, new DateOnly(2024, 12, 31)).Should().Be(366, "2024 ist ein Schaltjahr");
        ListRange.Days(first, first.AddDays(-1)).Should().Be(0);

        ListRange.IsValid(first, new DateOnly(2024, 12, 31), 366).Should().BeTrue();
        ListRange.IsValid(first, new DateOnly(2025, 1, 1), 366).Should().BeFalse("367 Tage");
        ListRange.IsValid(first, first.AddDays(-1), 366).Should().BeFalse("das Ende liegt vor dem Beginn");
    }
}
