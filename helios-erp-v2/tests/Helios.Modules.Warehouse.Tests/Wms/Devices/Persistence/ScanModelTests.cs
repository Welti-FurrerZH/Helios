#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Devices;
using Helios.Modules.Warehouse.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Persistence;

/// <summary>
/// Modell der drei Tabellen der Scanner-App ohne Datenbank (Entwurf «Scanner-App» 3.2, 3.3; Migration
/// WarehouseWmsDevicesPortal): Schema, Spalten, Indizes mit Filtern, Löschweitergabe, Versionsmarke.
/// </summary>
public sealed class ScanModelTests
{
    private static IModel DesignModel(WarehouseDbContext context) => context.GetService<IDesignTimeModel>().Model;

    private static IEntityType Entity<T>(IModel model) =>
        model.FindEntityType(typeof(T)) ?? throw new InvalidOperationException(typeof(T).Name + " fehlt im Modell.");

    private static string Column(IEntityType entity, string property)
    {
        var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
        return entity.FindProperty(property)!.GetColumnName(table)!;
    }

    [Fact]
    public void Drei_Tabellen_im_Schema_warehouse()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);

        (Entity<ScanDraft>(model).GetSchema(), Entity<ScanDraft>(model).GetTableName()).Should().Be(("warehouse", "wms_scan_drafts"));
        Entity<ScanDraftLine>(model).GetTableName().Should().Be("wms_scan_draft_lines");
        Entity<BarcodeRule>(model).GetTableName().Should().Be("wms_barcode_rules");
    }

    [Fact]
    public void Spalten_der_Scanliste()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);
        var draft = Entity<ScanDraft>(model);
        var line = Entity<ScanDraftLine>(model);

        draft.GetProperties().Select(property => Column(draft, property.Name)).Should().BeEquivalentTo(
            "id", "tenant_id", "user_id", "function", "order_id", "task_id", "client_id", "item_id", "target_location_id",
            "target_code", "line_count", "revision", "created_at", "created_by", "modified_at", "modified_by", "xmin");
        draft.FindProperty(nameof(ScanDraft.Function))!.GetProviderClrType().Should().Be<short>();
        draft.FindProperty(nameof(ScanDraft.TargetCode))!.GetMaxLength().Should().Be(100);
        draft.FindProperty(nameof(ScanDraft.Version))!.IsConcurrencyToken.Should().BeTrue();

        line.GetProperties().Select(property => Column(line, property.Name)).Should().BeEquivalentTo(
            "id", "tenant_id", "draft_id", "line_number", "scan_id", "code", "serial_id", "item_id", "is_serial", "quantity",
            "is_foreign", "overbooking_confirmed", "target_location_id", "target_code", "source_location_id", "source_code",
            "batch_number", "scanned_at");
        line.FindProperty(nameof(ScanDraftLine.Code))!.GetMaxLength().Should().Be(200);
        line.FindProperty(nameof(ScanDraftLine.SourceCode))!.GetMaxLength().Should().Be(100);
        line.FindProperty(nameof(ScanDraftLine.SourceLocationId))!.IsNullable.Should().BeTrue();
        line.FindProperty(nameof(ScanDraftLine.Quantity))!.GetPrecision().Should().Be(12);
        line.FindProperty(nameof(ScanDraftLine.Quantity))!.GetScale().Should().Be(2);
        line.FindProperty(nameof(ScanDraftLine.Id))!.ValueGenerated.Should().Be(ValueGenerated.Never);
    }

    [Fact]
    public void Zeilen_haengen_an_der_Liste_und_werden_mit_ihr_geloescht()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);
        var foreignKey = Entity<ScanDraftLine>(model).GetForeignKeys().Single();

        foreignKey.PrincipalEntityType.ClrType.Should().Be<ScanDraft>();
        foreignKey.DeleteBehavior.Should().Be(DeleteBehavior.Cascade);
        foreignKey.IsRequired.Should().BeTrue();
        Entity<ScanDraft>(model).FindNavigation(nameof(ScanDraft.Lines))!.GetPropertyAccessMode().Should().Be(PropertyAccessMode.Field);
    }

    [Fact]
    public void Eindeutige_Indizes_mit_Filtern()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);

        static (string Columns, bool Unique, string? Filter) Describe(IIndex index) =>
            (string.Join(",", index.Properties.Select(property => property.Name)), index.IsUnique, index.GetFilter());

        Entity<ScanDraft>(model).GetIndexes().Select(Describe).Should().BeEquivalentTo(new[]
        {
            ("TenantId,UserId,Function", true, (string?)"task_id IS NULL"),
            ("TenantId,TaskId,Function", true, (string?)"task_id IS NOT NULL"),
        });
        Entity<ScanDraftLine>(model).GetIndexes().Select(Describe).Should().BeEquivalentTo(new[]
        {
            ("DraftId,ScanId", true, (string?)null),
            ("DraftId,Code", true, (string?)"is_serial"),
        });
        Entity<BarcodeRule>(model).GetIndexes().Select(Describe).Should().BeEquivalentTo(new[]
        {
            ("TenantId,ClientId,SortOrder", false, (string?)"is_deleted = false"),
        });
    }

    [Fact]
    public void Artikelnummer_Regel_mit_Pruefspalten_und_kurzen_Zahlen()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);
        var rule = Entity<BarcodeRule>(model);

        rule.GetProperties().Select(property => Column(rule, property.Name)).Should().Contain(new[]
        {
            "client_id", "sort_order", "match_kind", "pattern", "transform", "is_active", "note", "is_deleted", "xmin",
        });
        rule.FindProperty(nameof(BarcodeRule.MatchKind))!.GetProviderClrType().Should().Be<short>();
        rule.FindProperty(nameof(BarcodeRule.Pattern))!.GetMaxLength().Should().Be(50);
        rule.FindProperty(nameof(BarcodeRule.Note))!.GetMaxLength().Should().Be(200);
    }

    [Fact]
    public void Namen_passen_in_PostgreSQL()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = DesignModel(context);

        foreach (var entity in new[] { Entity<ScanDraft>(model), Entity<ScanDraftLine>(model), Entity<BarcodeRule>(model) })
        {
            entity.GetIndexes().Select(index => index.GetDatabaseName()!).Should().OnlyContain(name => name.Length <= 63);
            entity.GetForeignKeys().Select(key => key.GetConstraintName()!).Should().OnlyContain(name => name.Length <= 63);
        }
    }

    [Fact]
    public void Registrierung_legt_Repositories_Erkennung_Sicht_und_Einstellungen_an()
    {
        var services = new ServiceCollection();
        services.AddWmsScannerFoundation();
        services.AddWmsScannerFoundation();

        services.Count(descriptor => descriptor.ServiceType == typeof(IScanDraftRepository)).Should().Be(1);
        services.Should().Contain(descriptor => descriptor.ServiceType == typeof(IBarcodeRuleRepository));
        services.Should().Contain(descriptor => descriptor.ServiceType == typeof(IScanClassifier));
        services.Should().Contain(descriptor => descriptor.ServiceType == typeof(IScanDraftViews));
        services.Single(descriptor => descriptor.ServiceType == typeof(WmsScannerSettings)).ImplementationInstance
            .Should().BeOfType<WmsScannerSettings>().Which.LineLimit.Should().Be(2000);
    }
}
#endif
