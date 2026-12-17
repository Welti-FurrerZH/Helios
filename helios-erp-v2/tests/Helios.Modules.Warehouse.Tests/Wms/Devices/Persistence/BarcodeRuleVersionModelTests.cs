#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Persistence;

/// <summary>
/// Versionsmarke der Barcode-Regeln wie bei der Scanliste (Abgleich T3, S5 P5): Systemspalte <c>xmin</c>, von der
/// Datenbank gepflegt, beim Speichern geprüft. Keine neue Spalte, die Migration bleibt unberührt.
/// </summary>
public sealed class BarcodeRuleVersionModelTests
{
    [Fact]
    public void Regel_traegt_die_Versionsmarke_auf_xmin_wie_die_Scanliste()
    {
        using var context = WarehouseStockModelTests.CreateContext();
        var model = context.GetService<IDesignTimeModel>().Model;

        foreach (var type in new[] { typeof(BarcodeRule), typeof(ScanDraft) })
        {
            var entity = model.FindEntityType(type)!;
            var version = entity.FindProperty(nameof(BarcodeRule.Version))!;
            var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());

            version.IsConcurrencyToken.Should().BeTrue(type.Name);
            version.ValueGenerated.Should().Be(ValueGenerated.OnAddOrUpdate, type.Name);
            version.GetColumnName(table).Should().Be("xmin", type.Name);
        }
    }
}
#endif
