using FluentAssertions;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Counters;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Occupancy;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using NSubstitute;
using static Helios.Modules.Warehouse.Tests.Domain.WarehouseSamples;

namespace Helios.Modules.Warehouse.Tests.Domain;

/// <summary>Sichtbereich (R-L05), Zählerschlüssel (Gesamtplan 3.3), Belegung und Ersatz-Umsetzungen der Ports.</summary>
public sealed class WarehouseCommonTests
{
    private static readonly StorageLocationId WarehouseA = StorageLocationId.New();
    private static readonly StorageLocationId WarehouseB = StorageLocationId.New();
    private static readonly StorageLocationId FloorA = StorageLocationId.New();
    private static readonly StorageLocationId FloorB = StorageLocationId.New();
    private static readonly StorageLocationId LooseContainer = StorageLocationId.New();
    private static readonly StorageLocationId LiftvanInLooseContainer = StorageLocationId.New();
    private static readonly StorageLocationId OrphanFloor = StorageLocationId.New();

    private static LocationTree Tree() => new(
    [
        Node(WarehouseA, null, StorageLocationKind.Warehouse, "Lager A", departmentId: DepartmentA),
        Node(WarehouseB, null, StorageLocationKind.Warehouse, "Lager B", departmentId: DepartmentB),
        Node(FloorA, WarehouseA, StorageLocationKind.Floor, "EG"),
        Node(FloorB, WarehouseB, StorageLocationKind.Floor, "EG"),
        Node(LooseContainer, null, StorageLocationKind.Container, "", "C-1"),
        Node(LiftvanInLooseContainer, LooseContainer, StorageLocationKind.Liftvan, "", "LV-1"),
        Node(OrphanFloor, StorageLocationId.New(), StorageLocationKind.Floor, "?"),
    ]);

    [Fact]
    public void Nicht_Administrator_sieht_nur_Lagerhaeuser_seines_Bereichs_R_L05()
    {
        var tree = Tree();
        var scope = new WarehouseScope(false, DepartmentA);

        scope.SeesAll.Should().BeFalse();
        scope.CanSee(tree, FloorA).Should().BeTrue();
        scope.CanSee(tree, FloorB).Should().BeFalse();
        scope.CanSee(tree, LooseContainer).Should().BeTrue("Container «nicht im Lager» sehen alle");
        scope.CanSee(tree, LiftvanInLooseContainer).Should().BeTrue();
        scope.CanSee(tree, OrphanFloor).Should().BeFalse();
        scope.CanSee(tree, StorageLocationId.New()).Should().BeFalse("ein gelöschter oder unbekannter Ort nie");

        new WarehouseScope(true, DepartmentA).CanSee(tree, FloorB).Should().BeTrue();
        new WarehouseScope(false, null).CanSee(tree, FloorB).Should().BeTrue("ohne Bereich alles (wie Original)");
    }

    [Fact]
    public async Task Sichtbereich_aus_Recht_und_Bereich_des_Benutzers()
    {
        var user = Substitute.For<ICurrentUser>();
        var userId = Guid.NewGuid();
        user.Id.Returns(new UserId(userId));
        var names = Substitute.For<IWarehouseNames>();
        names.IsAvailable.Returns(true);
        names.GetUserDepartmentIdAsync(userId, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Guid?>(DepartmentB));

        (await WarehouseAccess.GetScopeAsync(user, names, CancellationToken.None)).Should().Be(new WarehouseScope(false, DepartmentB));

        user.HasPermission(WarehousePermissions.Administrator).Returns(true);
        (await WarehouseAccess.GetScopeAsync(user, names, CancellationToken.None)).Should().Be(new WarehouseScope(true, null));

        user.HasPermission(WarehousePermissions.Administrator).Returns(false);
        (await WarehouseAccess.GetScopeAsync(user, new UnavailableWarehouseNames(), CancellationToken.None))
            .SeesAll.Should().BeTrue("ohne Port entscheidet nur das Recht");
    }

    [Fact]
    public void Rechte_werden_im_Server_geprueft()
    {
        var user = Substitute.For<ICurrentUser>();
        WarehousePermissions.EnsurePermission(user, WarehousePermissions.StockEdit).HasError<ForbiddenError>().Should().BeTrue();
        WarehousePermissions.EnsureSignedIn(user).HasError<UnauthorizedError>().Should().BeTrue();

        user.HasPermission(WarehousePermissions.StockEdit).Returns(true);
        user.IsAuthenticated.Returns(true);
        WarehousePermissions.EnsurePermission(user, WarehousePermissions.StockEdit).IsSuccess.Should().BeTrue();
        WarehousePermissions.EnsureSignedIn(user).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Fehler_tragen_den_Regelnamen()
    {
        var error = WarehouseErrors.FromException(new BusinessRuleViolationException(WarehouseRuleNames.StockInsufficient, "zu wenig"));
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(WarehouseRuleNames.StockInsufficient);
        WarehouseErrors.NotVisible().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(WarehouseRuleNames.LocationNotVisible);
        WarehouseErrors.ListTooManyRows(5000).Message.Should().Contain("5000");
    }

    [Fact]
    public void Zaehlerschluessel_nach_Gesamtplan()
    {
        var customer = Guid.Parse("0b7c1d2e-3f40-4a5b-8c6d-7e8f90a1b2c3");
        WarehouseCounterKeys.InventoryNumber.Should().Be("inventory-number");
        WarehouseCounterKeys.RentExportKey.Should().Be("rent-export-key");
        WarehouseCounterKeys.GoodsUnique.Should().Be("goods-unique");
        WarehouseCounterKeys.GoodsLabel(customer, isCrate: false).Should().Be("goods-label:0b7c1d2e-3f40-4a5b-8c6d-7e8f90a1b2c3:object").And.HaveLength(55);
        WarehouseCounterKeys.GoodsLabel(customer, isCrate: true).Should().EndWith(":crate");
        var empty = () => WarehouseCounterKeys.GoodsLabel(Guid.Empty, false);
        empty.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Belegung_mit_Quelle_und_Menge_ab_null()
    {
        var occupancy = LocationOccupancy.Create(Guid.NewGuid(), StorageLocationId.New(), Guid.NewGuid(), Guid.Empty, 0, null, 2m, LocationOccupancy.SourceCustomerStorage, 17);
        occupancy.OrderId.Should().BeNull();
        occupancy.OrderNumber.Should().BeNull();
        occupancy.LegacyGoodsId.Should().Be(17);

        var invalid = () => LocationOccupancy.Create(Guid.NewGuid(), StorageLocationId.New(), null, null, null, null, 1m, 3);
        invalid.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WarehouseRuleNames.OccupancyInvalid);
    }

    [Fact]
    public async Task Ersatz_Umsetzungen_der_Ports()
    {
        var ids = new[] { Guid.NewGuid() };
        var none = CancellationToken.None;

        var names = new UnavailableWarehouseNames();
        names.IsAvailable.Should().BeFalse();
        (await names.GetCustomersAsync(ids, none)).Should().BeEmpty();
        (await names.GetUserDepartmentIdAsync(ids[0], none)).Should().BeNull();
        (await names.GetDepartmentsAsync(none)).Should().BeEmpty();

        (await new UnavailableWarehouseItemCatalog().GetManyAsync(ids, "de", none)).Should().BeEmpty();
        (await new UnavailableWarehousePrintLayoutSource().GetAsync(null, none)).Value.Should().BeNull();

        var gateway = new UnavailableWarehouseOrderGateway();
        (await gateway.ListIssueTasksAsync(null, null, 2, 50, none)).Value.Items.Should().BeEmpty();
        (await gateway.FindTaskAsync(1, 1, none)).Should().BeNull();
        var deliveries = await gateway.RecordDeliveriesAsync([new WarehouseDelivery(Guid.NewGuid(), Guid.NewGuid(), 1m, null)], none);
        deliveries.IsFailed.Should().BeTrue();
        deliveries.Errors.OfType<BusinessRuleError>().Single().Metadata[BusinessRuleError.RuleMetadataKey]
            .Should().Be("integration.warehouse_order_gateway.unavailable");

        var demand = await new UnavailableWarehouseDemandSource().ListDemandAsync(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31), DepartmentA, 3, none);
        demand.Errors.OfType<BusinessRuleError>().Single().Metadata[BusinessRuleError.RuleMetadataKey]
            .Should().Be("integration.warehouse_demand_source.unavailable");
    }

    [Fact]
    public void Vorgaben_der_Einstellungen()
    {
        var settings = WarehouseSettings.Default;
        settings.SyncEnabled.Should().BeTrue();
        settings.SyncIntervalMinutes.Should().Be(15);
        settings.MaxListRangeDays.Should().Be(366);
        settings.MaxListRows.Should().Be(5000);
        settings.ItemStockNumberBelow.Should().Be("4000");
        WarehouseSettings.SectionName.Should().Be("Helios:Warehouse");
    }
}
