using FluentAssertions;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Domain.Warehouse;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Tests.Integration.Warehouse;

/// <summary>
/// <see cref="OrderPosition.ReplaceItem"/> (Entwurf Lager 6.4, R-L30) und die Zeile
/// <see cref="OrderWarehouseDelivery"/>. Berichtigt das Original, das den Artikel einer Position beim
/// Auslagern still überschreibt (<c>usp_WARE_SaveSimpleRemoval.sql:134</c>).
/// </summary>
public sealed class OrderPositionReplaceItemTests
{
    private static OrderPosition Position(int groupType = 1, bool isWarehouseRent = false) =>
        OrderPosition.Create(
            OrderPositionId.New(),
            OrderEntryId.New(),
            OrderTaskId.New(),
            1,
            new OrderPositionItem(Guid.NewGuid(), "V-100", "Karton", 1, groupType, isWarehouseRent, true, false, null),
            new OrderPositionData { Quantity = 3m, Factor = 2m, UnitPrice = 9.5m, UnitPriceForeign = 9.5m, DiscountPercent = 5m, Room = "Küche" });

    private static OrderPositionItem Item(int groupType = 1, bool isWarehouseRent = false) =>
        new(Guid.NewGuid(), "V-900", "Karton gross", 2, groupType, isWarehouseRent, false, true, Guid.NewGuid());

    [Fact]
    public void Ersetzt_die_Momentaufnahme_und_laesst_die_Eingaben()
    {
        var position = Position();
        var before = position.ToData();
        var item = Item();

        position.ReplaceItem(item);

        position.ToItem().Should().Be(item);
        position.ToData().Should().Be(before);
    }

    [Fact]
    public void Nach_einer_Lieferung_wird_abgelehnt()
    {
        var position = Position();
        position.SetDeliveredQuantity(1m);
        var original = position.ToItem();

        var act = () => position.ReplaceItem(Item());

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(OrderPosition.ReplaceItemNotAllowedRule);
        position.ToItem().Should().Be(original);
    }

    [Theory]
    [InlineData(1, false, 3, false)]
    [InlineData(3, false, 3, true)]
    [InlineData(3, true, 1, false)]
    [InlineData(2, false, 1, false)]
    public void Eine_andere_Art_wird_abgelehnt(int groupType, bool isWarehouseRent, int newGroupType, bool newIsWarehouseRent)
    {
        var position = Position(groupType, isWarehouseRent);

        var act = () => position.ReplaceItem(Item(newGroupType, newIsWarehouseRent));

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.position.replace_item_not_allowed");
    }

    [Fact]
    public void Miete_darf_Miete_ersetzen()
    {
        var position = Position(3);

        position.ReplaceItem(Item(3));

        position.GroupTypeNumber.Should().Be(3);
        position.IsWarehouseRent.Should().BeFalse();
    }

    [Fact]
    public void Zeile_der_Lieferung_prueft_ihre_Angaben()
    {
        var positionId = OrderPositionId.New();
        var at = new DateTimeOffset(2026, 12, 2, 8, 0, 0, TimeSpan.Zero);

        var row = OrderWarehouseDelivery.Record(OrderWarehouseDeliveryId.New(), Guid.NewGuid(), positionId, -2.555m, at);

        row.Quantity.Should().Be(-2.56m, "kaufmännisch auf zwei Stellen");
        row.PositionId.Should().Be(positionId);
        row.RecordedAt.Should().Be(at);
        FluentActions.Invoking(() => OrderWarehouseDelivery.Record(OrderWarehouseDeliveryId.New(), Guid.Empty, positionId, 1m, at))
            .Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => OrderWarehouseDelivery.Record(OrderWarehouseDeliveryId.New(), Guid.NewGuid(), positionId, 10_000_000_000m, at))
            .Should().Throw<BusinessRuleViolationException>();
    }
}
