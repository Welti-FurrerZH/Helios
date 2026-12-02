#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using static Helios.Modules.Warehouse.Tests.Import.WarehouseImportTestFiles;

namespace Helios.Modules.Warehouse.Tests.Import;

/// <summary>Die festen Regeln der Übernahme des Lagers (Paket LU; Entwurf Lager 7) ohne Exportdateien.</summary>
public sealed class WarehouseLegacyValuesTests
{
    [Theory]
    [InlineData(StorageLocationKind.Warehouse, -1, WarehouseParentPlacement.Root, false)]
    [InlineData(StorageLocationKind.Warehouse, 5, WarehouseParentPlacement.Root, true)]
    [InlineData(StorageLocationKind.Warehouse, -9, WarehouseParentPlacement.Rejected, true)]
    [InlineData(StorageLocationKind.Floor, 5, WarehouseParentPlacement.UnderParent, false)]
    [InlineData(StorageLocationKind.Rack, -1, WarehouseParentPlacement.Rejected, true)]
    [InlineData(StorageLocationKind.Bin, 0, WarehouseParentPlacement.Rejected, true)]
    [InlineData(StorageLocationKind.Bin, -9, WarehouseParentPlacement.Rejected, true)]
    [InlineData(StorageLocationKind.Container, 5, WarehouseParentPlacement.UnderParent, false)]
    [InlineData(StorageLocationKind.Container, -9, WarehouseParentPlacement.NotInWarehouse, false)]
    [InlineData(StorageLocationKind.Liftvan, -1, WarehouseParentPlacement.NotInWarehouse, true)]
    public void Uebergeordneter_Ort_je_Art(StorageLocationKind kind, int parentId, WarehouseParentPlacement placement, bool withReason)
    {
        var rule = WarehouseLegacyValues.Parent(kind, parentId);

        rule.Placement.Should().Be(placement);
        rule.ParentMappingId.Should().Be(placement == WarehouseParentPlacement.UnderParent ? parentId : 0);
        (rule.Reason.Length > 0).Should().Be(withReason);
    }

    [Theory]
    [InlineData(-3, 0)]
    [InlineData(0, 0)]
    [InlineData(1.005, 1.01)]
    [InlineData(123456789, 99999999.99)]
    public void Masse_werden_begrenzt(double value, double expected) =>
        WarehouseLegacyValues.Measure((decimal)value).Should().Be(Math.Min((decimal)expected, WarehouseValues.MaxMeasure));

    [Fact]
    public void Ruecknahme_nur_beim_Einlagern_mit_Position_oder_Text()
    {
        WarehouseLegacyValues.IsReturn(StockMovementKind.Inbound, 7000, null).Should().BeTrue();
        WarehouseLegacyValues.IsReturn(StockMovementKind.Inbound, 0, "xx RÜCKNAHME AUF AUFTRAG 12").Should().BeTrue();
        WarehouseLegacyValues.IsReturn(StockMovementKind.Inbound, 0, "Eingang").Should().BeFalse();
        WarehouseLegacyValues.IsReturn(StockMovementKind.Outbound, 7000, "Rücknahme auf Auftrag").Should().BeFalse();
    }

    [Fact]
    public void Buchungsnummer_ist_wiederholbar_und_je_Warteschlange_gemeinsam()
    {
        var queue = WarehouseLegacyValues.BookingId(Tenant, 7, 1);

        WarehouseLegacyValues.BookingId(Tenant, 7, 2).Should().Be(queue, "gleiche intQueueID");
        WarehouseLegacyValues.BookingId(Tenant, 7, 1).Should().Be(queue, "wiederholbar");
        WarehouseLegacyValues.BookingId(Tenant, 0, 1).Should().NotBe(WarehouseLegacyValues.BookingId(Tenant, 0, 2), "ohne Warteschlange je Zeile");
        WarehouseLegacyValues.BookingId(Id(2), 7, 1).Should().NotBe(queue, "je Mandant");
    }

    [Fact]
    public void Status_der_Inventur_und_der_Zaehlung()
    {
        WarehouseLegacyValues.RunStatus(0).Should().Be(InventoryStatus.Captured);
        WarehouseLegacyValues.RunStatus(4).Should().Be(InventoryStatus.ClosedWithoutBooking);
        WarehouseLegacyValues.RunStatus(5).Should().BeNull();
        WarehouseLegacyValues.CountStatus(0).Should().BeNull();
        WarehouseLegacyValues.CountStatus(3).Should().Be(3);
    }

    [Fact]
    public void Datum_der_Inventur_und_Zaehler()
    {
        var fallback = new DateOnly(2026, 12, 2);

        WarehouseLegacyValues.InventoryDate(new DateTime(1900, 1, 1), new DateTime(2023, 5, 4, 9, 0, 0), fallback).Should().Be(new DateOnly(2023, 5, 4));
        WarehouseLegacyValues.InventoryDate(null, null, fallback).Should().Be(fallback);
        WarehouseLegacyValues.InventoryDate(new DateTime(2023, 6, 1), null, fallback).Should().Be(new DateOnly(2023, 6, 1));
        WarehouseLegacyValues.CounterValue(6, 0).Should().Be(6);
        WarehouseLegacyValues.CounterValue(6, 9).Should().Be(9, "nie gesenkt");
    }
}
#endif
