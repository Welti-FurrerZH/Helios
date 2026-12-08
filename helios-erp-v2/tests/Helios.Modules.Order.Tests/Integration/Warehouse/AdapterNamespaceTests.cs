using System.Reflection;
using FluentAssertions;
using Helios.Modules.Order.Application.Integration.CustomerStorage;
using Helios.Modules.Order.Application.Integration.Warehouse;

namespace Helios.Modules.Order.Tests.Integration.Warehouse;

/// <summary>
/// Die Adapter des Lagers im Host (Pakete LB, LD, KV) binden die Namensräume der Angebote des Auftrags und
/// der Ports des Lagers zugleich ein. Ein Typname in beiden brächte sie mit CS0104 (mehrdeutiger Name) zum
/// Abbruch, wie früher <c>StorageRentOrderCriteria</c> (im Auftrag jetzt <see cref="StorageRentOrderFilter"/>).
/// </summary>
public sealed class AdapterNamespaceTests
{
    private static readonly string?[] WarehousePortNamespaces =
    [
        "Helios.Modules.Warehouse.Application.Common.Ports",
        "Helios.Modules.Warehouse.Application.CustomerStorage.Common.Ports",
    ];

    [Fact]
    public void Angebote_an_das_Lager_teilen_keinen_Typnamen_mit_den_Ports_des_Lagers()
    {
        string?[] orderNamespaces = [typeof(RecordWarehouseDeliveries).Namespace, typeof(SearchStorageRentOrders).Namespace];
        var order = typeof(RecordWarehouseDeliveries).Assembly.GetExportedTypes()
            .Where(type => orderNamespaces.Contains(type.Namespace))
            .Select(type => type.Name)
            .ToHashSet(StringComparer.Ordinal);
        var warehouse = Assembly.Load("Helios.Modules.Warehouse.Application").GetExportedTypes()
            .Where(type => WarehousePortNamespaces.Contains(type.Namespace))
            .Select(type => type.Name)
            .ToList();

        order.Should().Contain(new[] { nameof(StorageRentOrderFilter), nameof(RecordWarehouseDeliveries) });
        warehouse.Should().Contain(new[] { "IWarehouseOrderGateway", "IWarehouseDemandSource", "ICustomerStorageOrderDirectory", "StorageRentOrderCriteria" });
        warehouse.Where(order.Contains).Should().BeEmpty();
    }
}
