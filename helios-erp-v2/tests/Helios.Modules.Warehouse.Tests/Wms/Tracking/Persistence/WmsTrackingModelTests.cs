#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Wms.Tracking;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Tracking;
using Helios.Modules.Warehouse.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Helios.Modules.Warehouse.Tests.Wms.Tracking.Persistence;

/// <summary>
/// Modell der Tabelle <c>warehouse.wms_tracking_entries</c> ohne Datenbank (Entwurf «WMS-Tracking» 3.3, 3.5): Spalten,
/// Prüfregeln, Indizes mit Filtern, Mandantenfilter. Eine Verbindung wird nie geöffnet.
/// </summary>
public sealed class WmsTrackingModelTests
{
    private const int PostgresNameMaxLength = 63;

    private static IEntityType Entity()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var model = context.GetService<IDesignTimeModel>().Model;
        return model.FindEntityType(typeof(WmsTrackingEntry)) ?? throw new InvalidOperationException("WmsTrackingEntry fehlt im Modell.");
    }

    private static IIndex Index(IEntityType entity, string name) =>
        entity.GetIndexes().Single(index => index.GetDatabaseName() == name);

    [Fact]
    public void Tabelle_und_Spalten()
    {
        var entity = Entity();

        entity.GetSchema().Should().Be("warehouse");
        entity.GetTableName().Should().Be("wms_tracking_entries");
        entity.GetProperties().Select(property => property.GetColumnName()).Should().BeEquivalentTo(
            "id", "order_id", "task_id", "position_id", "client_id", "item_id", "serial_number_id", "direction", "stage", "quantity",
            "source", "operation_id", "recorded_at", "recorded_by_user_id", "recorded_by_name", "is_cancelled", "cancelled_at",
            "cancelled_by_user_id", "legacy_id", "tenant_id", "created_at", "created_by", "modified_at", "modified_by");

        var quantity = entity.FindProperty(nameof(WmsTrackingEntry.Quantity))!;
        quantity.GetPrecision().Should().Be(18);
        quantity.GetScale().Should().Be(2);
        entity.FindProperty(nameof(WmsTrackingEntry.RecordedByName))!.GetMaxLength().Should().Be(200);
        entity.FindProperty(nameof(WmsTrackingEntry.SerialNumberId))!.IsNullable.Should().BeTrue();
        entity.FindProperty(nameof(WmsTrackingEntry.ItemId))!.IsNullable.Should().BeFalse();
        entity.FindPrimaryKey()!.GetName().Should().Be("pk_wms_tracking_entries");
    }

    [Fact]
    public void Pruefregeln_Stufe_Menge_Richtung_Herkunft()
    {
        var checks = Entity().GetCheckConstraints().ToDictionary(check => check.Name!, check => check.Sql);

        checks.Should().Contain("ck_wms_tracking_entries_stage", "stage BETWEEN 20 AND 39");
        checks.Should().Contain("ck_wms_tracking_entries_quantity", "quantity > 0");
        checks.Should().Contain("ck_wms_tracking_entries_direction", "direction IN (1, 2)");
        checks.Should().Contain("ck_wms_tracking_entries_source", "source IN (1, 2, 3)");
        checks["ck_wms_tracking_entries_direction_stage"].Should().Contain("direction = 1 AND stage BETWEEN 20 AND 29");
    }

    [Fact]
    public void Indizes_nach_Abschnitt_3_5()
    {
        var entity = Entity();

        var legacy = Index(entity, WmsTrackingEntryConfiguration.LegacyIndex);
        legacy.IsUnique.Should().BeTrue();
        legacy.GetFilter().Should().Be("legacy_id IS NOT NULL");
        legacy.Properties.Select(p => p.Name).Should().Equal("TenantId", "LegacyId");

        var serial = Index(entity, WmsTrackingEntryConfiguration.SerialStageIndex);
        serial.IsUnique.Should().BeTrue();
        serial.GetFilter().Should().Be("serial_number_id IS NOT NULL AND NOT is_cancelled");
        serial.Properties.Select(p => p.Name).Should().Equal("TenantId", "TaskId", "Stage", "ItemId", "SerialNumberId");

        var quantity = Index(entity, WmsTrackingEntryConfiguration.QuantityStageIndex);
        quantity.IsUnique.Should().BeTrue();
        quantity.GetFilter().Should().Be("serial_number_id IS NULL AND NOT is_cancelled");
        quantity.Properties.Select(p => p.Name).Should().Equal("TenantId", "TaskId", "Stage", "ItemId");

        var task = Index(entity, WmsTrackingEntryConfiguration.TaskIndex);
        task.IsUnique.Should().BeFalse();
        task.Properties.Select(p => p.Name).Should().Equal("TenantId", "TaskId", "Direction", "Stage");
        task.GetIncludeProperties().Should().BeEquivalentTo("Quantity", "IsCancelled");

        Index(entity, WmsTrackingEntryConfiguration.SerialIndex).Properties.Select(p => p.Name)
            .Should().Equal("TenantId", "SerialNumberId", "RecordedAt");
        Index(entity, WmsTrackingEntryConfiguration.ClientIndex).Properties.Select(p => p.Name)
            .Should().Equal("TenantId", "ClientId", "RecordedAt");
        Index(entity, WmsTrackingEntryConfiguration.OrderIndex).Properties.Select(p => p.Name)
            .Should().Equal("TenantId", "OrderId");
        var operation = Index(entity, WmsTrackingEntryConfiguration.OperationIndex);
        operation.GetFilter().Should().Be("operation_id IS NOT NULL");
        operation.Properties.Select(p => p.Name).Should().Equal("TenantId", "OperationId");

        entity.GetIndexes().Should().HaveCount(8);
        entity.GetIndexes().Select(index => index.GetDatabaseName()!.Length).Should().OnlyContain(length => length <= PostgresNameMaxLength);
    }

    [Fact]
    public void Mandantenfilter_ohne_Fremdschluessel_im_Modell()
    {
        var entity = Entity();

        entity.GetQueryFilter().Should().NotBeNull();
        entity.GetForeignKeys().Should().BeEmpty();
    }
}
#endif
