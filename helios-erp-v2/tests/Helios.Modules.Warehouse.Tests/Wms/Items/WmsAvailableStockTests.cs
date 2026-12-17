#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure;
using Helios.Modules.Warehouse.Infrastructure.Wms.Items;
using Helios.Modules.Warehouse.Tests.Domain;
using Helios.Modules.Warehouse.Tests.Persistence;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Items;

/// <summary>
/// «Verfügbar» der Kundenartikel-Zeilen wie das Original (<c>udf_ITEM_GetItemStockQty.sql:37-52</c>; Abgleich N, WAZ
/// Punkt 3): Mengenartikel zählen nur Bestand unter einem Lagerhaus ohne «Reparatur» (<c>INNER JOIN tblWarehouse W</c>,
/// <c>W.IsRepair = 0</c>), in jeder Tiefe darunter (Berichtigung der festen Kette <c>:40-46</c>); Artikel mit
/// Seriennummern zählen alle Orte. Die Abfrage läuft hier über Listen im Speicher (Wirkung) und über das Modell (Form des
/// SQL). Alle Werte sind erfunden.
/// </summary>
public sealed class WmsAvailableStockTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.FromHours(1));
    private static readonly Guid ItemA = Guid.Parse("0b000000-0000-4000-8000-0000000000a1");
    private static readonly Guid ItemB = Guid.Parse("0b000000-0000-4000-8000-0000000000b2");
    private static readonly Guid ItemC = Guid.Parse("0b000000-0000-4000-8000-0000000000c3");
    private static readonly Guid ItemD = Guid.Parse("0b000000-0000-4000-8000-0000000000d4");
    private static readonly Guid ItemE = Guid.Parse("0b000000-0000-4000-8000-0000000000e5");

    [Fact]
    public void Nur_Bestand_unter_einem_Lagerhaus_ohne_Reparatur_zaehlt_in_jeder_Tiefe()
    {
        var repair = Chain(isRepair: true);
        var normal = Chain(isRepair: false);
        var container = WarehouseSamples.Child(normal[^1], StorageLocationKind.Container, string.Empty, number: "C-1");
        var liftvan = WarehouseSamples.Child(container, StorageLocationKind.Liftvan, string.Empty, number: "L-1");
        var repairContainer = WarehouseSamples.Child(repair[^1], StorageLocationKind.Container, string.Empty, number: "C-3");
        var repairLiftvan = WarehouseSamples.Child(repairContainer, StorageLocationKind.Liftvan, string.Empty, number: "L-3");
        var locations = repair.Concat(normal).Append(container).Append(liftvan).Append(repairContainer).Append(repairLiftvan).ToList();
        var balances = new[]
        {
            Balance(repair[^1], ItemA, 5m),
            Balance(normal[^1], ItemA, 7m),
            Balance(liftvan, ItemB, 2m),
            Balance(container, ItemB, 1.5m),
            Balance(repair[^1], ItemC, 3m),
            Balance(repairLiftvan, ItemC, 4m),
            Balance(normal[^1], ItemD, 9m),
        };

        var rows = WmsStockFigures.WarehouseStockQuery(balances.AsQueryable(), locations.AsQueryable(), [ItemA, ItemB, ItemC]).ToList();

        rows.Should().BeEquivalentTo(new[]
        {
            new WmsStockFigures.ItemQuantity(ItemA, 7m),
            new WmsStockFigures.ItemQuantity(ItemB, 3.5m),
        }, "Fach, Container im Fach und Liftvan im Container zählen; alles unter dem Reparaturlager nicht; D ist nicht gefragt");
        repair[0].IsRepair.Should().BeTrue();
        repair[^1].IsRepair.Should().BeFalse("«Reparatur» trägt nur das Lagerhaus");
        liftvan.ParentId.Should().Be(container.Id);
    }

    [Fact]
    public void Container_und_Liftvan_nicht_im_Lager_zaehlen_nicht()
    {
        var normal = Chain(isRepair: false);
        var outside = WarehouseSamples.Child(null, StorageLocationKind.Container, string.Empty, number: "C-2");
        var outsideLiftvan = WarehouseSamples.Child(outside, StorageLocationKind.Liftvan, string.Empty, number: "L-2");
        var looseLiftvan = WarehouseSamples.Child(null, StorageLocationKind.Liftvan, string.Empty, number: "L-4");
        var locations = normal.Append(outside).Append(outsideLiftvan).Append(looseLiftvan).ToList();
        var balances = new[]
        {
            Balance(normal[^1], ItemA, 1m),
            Balance(outside, ItemA, 4m),
            Balance(outsideLiftvan, ItemA, 2m),
            Balance(looseLiftvan, ItemA, 8m),
            Balance(outside, ItemE, 6m),
        };

        var rows = WmsStockFigures.WarehouseStockQuery(balances.AsQueryable(), locations.AsQueryable(), [ItemA, ItemE]).ToList();

        outside.IsCheckedIn.Should().BeFalse();
        rows.Should().BeEquivalentTo(new[] { new WmsStockFigures.ItemQuantity(ItemA, 1m) }, "A-118: Container «nicht im Lager» tragen Bestand, das Original zählt ihn nicht");
    }

    [Fact]
    public void Mengenartikel_nehmen_den_Bestand_im_Lager_Artikel_mit_Seriennummern_den_Bestand_aller_Orte()
    {
        var figures = new Dictionary<Guid, WmsStockFigure>
        {
            [ItemA] = new(InStock: 12m, Reserved: 2m),
            [ItemB] = new(InStock: 3m, Reserved: 0m),
            [ItemC] = new(InStock: 6m, Reserved: 1m),
            [ItemD] = new(InStock: 0m, Reserved: 4m),
        };
        // A: Mengenartikel mit 7 im Lager; C: Mengenartikel ganz unter Reparatur oder «nicht im Lager»; B: Seriennummern.
        var quantityItemStock = new Dictionary<Guid, decimal> { [ItemA] = 7m, [ItemC] = 0m };

        var stock = WmsAvailableStock.Combine(figures, quantityItemStock);

        stock.Should().BeEquivalentTo(new Dictionary<Guid, WmsItemStock>
        {
            [ItemA] = new(7m, 2m),
            [ItemB] = new(3m, 0m),
            [ItemC] = new(0m, 1m),
            [ItemD] = new(0m, 4m),
        });
        stock[ItemA].Available.Should().Be(5m);
        stock[ItemC].Available.Should().Be(-1m);
    }

    [Fact]
    public void Nur_Artikel_mit_Bestand_gehen_in_die_Abfrage_ueber_die_Orte()
    {
        var figures = new Dictionary<Guid, WmsStockFigure>
        {
            [ItemA] = new(InStock: 12m, Reserved: 2m),
            [ItemB] = new(InStock: 0m, Reserved: 3m),
            [ItemC] = new(InStock: -1m, Reserved: 0m),
        };

        WmsAvailableStock.WithStock(figures).Should().BeEquivalentTo(new[] { ItemA, ItemC });
        WmsAvailableStock.WithStock(new Dictionary<Guid, WmsStockFigure>()).Should().BeEmpty();
    }

    [Fact]
    public void Mengenartikel_ueber_den_Index_Bestand_im_Lager_mit_fuenf_Vorfahren_ueber_den_Schluessel_je_Artikel()
    {
        using var context = WarehouseStockModelTests.CreateContext(WarehouseStockModelTests.Tenant);
        var tenant = WarehouseStockModelTests.Tenant;
        var locations = context.Set<StorageLocation>().IgnoreQueryFilters().Where(location => location.TenantId == tenant);

        var items = Sql(WmsStockFigures.QuantityItemsQuery(context.Set<WmsItem>(), [WmsItemId.New()]));
        var sql = Sql(WmsStockFigures.WarehouseStockQuery(context.Set<StockBalance>(), locations, [Guid.NewGuid()]));

        items.Should().Contain("wms_items").And.Contain("has_serial_numbers").And.Contain("tenant_id");
        sql.Should().Contain("stock_balances").And.Contain("storage_locations").And.Contain("is_repair").And.Contain("kind")
            .And.Contain("group by").And.Contain("sum(").And.Contain("tenant_id").And.Contain("parent_id");
        CountOf(sql, "left join").Should().Be(5, "Ort und fünf Vorfahren: Liftvan → Container → Fach → Gestell → Stockwerk → Lagerhaus");
        sql.Should().NotContain("case", "die Schlüssel der Vorfahren stehen ohne Ausdruck im Join");
    }

    [Fact]
    public async Task Der_Handler_der_Etappe_laesst_sich_aus_dem_Container_des_Lagermoduls_bauen()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Substitute.For<ICurrentUser>());
        services.AddSharedInfrastructure();
        services.AddWarehouseInfrastructure("Host=localhost;Database=helios_model_only");
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        await using var scope = provider.CreateAsyncScope();

        var available = scope.ServiceProvider.GetService<IWmsAvailableStock>();
        var build = () => ActivatorUtilities.CreateInstance<GetWmsTaskHandler>(scope.ServiceProvider);

        available.Should().BeOfType<WmsAvailableStock>(
            "GET tasks/{id} braucht «Verfügbar» der Zeilen: AddWmsOrders() trägt IWmsAvailableStock ein (Zeile des Koordinators in WmsOrdersRegistration.cs)");
        build.Should().NotThrow();
    }

    /// <summary>Lagerhaus → Stockwerk → Gestell → Fach; das Fach steht zuletzt.</summary>
    private static List<StorageLocation> Chain(bool isRepair)
    {
        var warehouse = StorageLocation.Create(
            StorageLocationId.New(),
            StorageLocationKind.Warehouse,
            null,
            new StorageLocationData { Name = isRepair ? "Reparatur" : "Lager Nord", DepartmentId = WarehouseSamples.DepartmentA, IsRepair = isRepair },
            null);
        var floor = WarehouseSamples.Child(warehouse, StorageLocationKind.Floor, "EG");
        var rack = WarehouseSamples.Child(floor, StorageLocationKind.Rack, "R1");
        var bin = WarehouseSamples.Child(rack, StorageLocationKind.Bin, "F1");
        return [warehouse, floor, rack, bin];
    }

    private static StockBalance Balance(StorageLocation location, Guid itemId, decimal quantity) =>
        StockBalance.Open(StockBalanceId.New(), location.Id, itemId, quantity, Now);

    private static string Sql(IQueryable query) => query.ToQueryString().ToLowerInvariant();

    private static int CountOf(string text, string part)
    {
        var count = 0;
        for (var index = text.IndexOf(part, StringComparison.Ordinal); index >= 0; index = text.IndexOf(part, index + part.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }
}
#endif
