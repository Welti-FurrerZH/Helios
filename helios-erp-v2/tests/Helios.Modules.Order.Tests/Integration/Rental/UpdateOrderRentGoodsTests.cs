using FluentAssertions;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Tests.Orders;

namespace Helios.Modules.Order.Tests.Integration.Rental;

/// <summary>
/// Debitor-Sperre im Server (Entwurf Mietkonto VM-5, AE R-39, Mietkonto R-44): Hat der Auftrag offene
/// Güter im Mietkonto, lehnt «Speichern» einen neuen Debitor ab.
/// </summary>
public sealed class UpdateOrderRentGoodsTests : OrderHandlerTestBase
{
    private UpdateOrderHandler Handler(IOrderRentGoods? rentGoods) =>
        new(Orders, Positions, Guard(OrderTestUser.Editor()), Customers, Rates, Recalculator, rentGoods);

    [Fact]
    public async Task Offene_Gueter_im_Mietkonto_sperren_den_Wechsel_des_Debitors()
    {
        var customer = Customers.Add();
        var other = Customers.Add(number: 4712);
        var order = await SeedOrderAsync(customer.Id);
        var rentGoods = new TestOrderRentGoods(true);

        var result = await Handler(rentGoods).Handle(new UpdateOrder(order.Id.Value, order.Version, order.ToData() with { CustomerId = other.Id }), default);

        RuleOf(result).Should().Be(OrderRentGoodsRules.CustomerRentGoodsOpen).And.Be("order.customer.rent_goods_open");
        result.Errors.Single().Message.Should().Be("Der Debitor kann nicht geändert werden, solange der Auftrag offene Güter im Mietkonto hat.");
        order.CustomerId.Should().Be(customer.Id);
        rentGoods.Calls.Should().Equal(order.Id.Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public async Task Ohne_offene_Gueter_oder_ohne_Antwort_wechselt_der_Debitor(bool? answer)
    {
        var customer = Customers.Add();
        var other = Customers.Add(number: 4712);
        var order = await SeedOrderAsync(customer.Id);

        var result = await Handler(new TestOrderRentGoods(answer)).Handle(new UpdateOrder(order.Id.Value, order.Version, order.ToData() with { CustomerId = other.Id }), default);

        result.IsSuccess.Should().BeTrue();
        order.CustomerId.Should().Be(other.Id);
    }

    [Fact]
    public async Task Ohne_Wechsel_des_Debitors_wird_das_Mietkonto_nicht_gefragt()
    {
        var customer = Customers.Add();
        var order = await SeedOrderAsync(customer.Id);
        var rentGoods = new TestOrderRentGoods(true);

        var result = await Handler(rentGoods).Handle(new UpdateOrder(order.Id.Value, order.Version, order.ToData() with { Title = "Neu" }), default);

        result.IsSuccess.Should().BeTrue();
        rentGoods.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Die_Ersatz_Umsetzung_und_ein_fehlender_Port_sperren_nicht()
    {
        var customer = Customers.Add();
        var other = Customers.Add(number: 4712);
        var first = await SeedOrderAsync(customer.Id);
        var second = await SeedOrderAsync(customer.Id, number: 300_002);
        var unavailable = new UnavailableOrderRentGoods();

        var withFallback = await Handler(unavailable).Handle(new UpdateOrder(first.Id.Value, first.Version, first.ToData() with { CustomerId = other.Id }), default);
        var withoutPort = await Handler(null).Handle(new UpdateOrder(second.Id.Value, second.Version, second.ToData() with { CustomerId = other.Id }), default);

        unavailable.IsAvailable.Should().BeFalse();
        (await unavailable.HasOpenGoodsAsync(first.Id.Value, default)).Should().BeNull();
        withFallback.IsSuccess.Should().BeTrue();
        withoutPort.IsSuccess.Should().BeTrue();
    }
}
