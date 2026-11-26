using FluentAssertions;
using FluentResults;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Tasks;
using Helios.Shared.Application.Errors;
using NSubstitute;

namespace Helios.Modules.Order.Tests.Nachzug;

/// <summary>
/// Nachzug N2, Punkt 3 (Befund ablauf/B6; A-ablauf offen 4, Seite des Auftrags): Eine Position, die eine
/// Rechnung trägt (Rechnungsbezug oder Status ab 35, wie <c>OrderRecalculation.IsInvoiced</c>), lässt sich im
/// Auftrag nicht löschen, auch wenn ihre Etappe noch bearbeitbar ist. Sonst fände die Rechnung sie nicht
/// mehr, und die Nachmeldung aller ihrer Positionen scheiterte.
/// </summary>
public sealed class PositionMitRechnungLoeschenTests
{
    private static readonly Guid Invoice = Guid.Parse("0193a5c0-0000-7000-8000-0000000007a1");

    private readonly TaskWorld _world = new();

    private static string? RuleOf(IResultBase result) =>
        result.Errors.Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null).FirstOrDefault(rule => rule is not null);

    private (OrderEntry Order, OrderPosition Position) PositionWith(bool onInvoice, int status)
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        _world.AddPosition(order, task, TaskWorld.Item(1), new OrderPositionData { Quantity = 1m, UnitPrice = 30m, UnitPriceForeign = 30m });
        var position = _world.AddPosition(order, task, TaskWorld.Item(2), new OrderPositionData { Quantity = 2m, Factor = 4m, UnitPrice = 95m, UnitPriceForeign = 95m });
        position.SetInvoice(onInvoice ? Invoice : null, status);
        return (order, position);
    }

    private Task<Result> DeleteAsync(OrderEntry order, OrderPosition position) =>
        _world.DeletePositionHandler().Handle(new DeleteOrderPosition(order.Id.Value, position.Id.Value, 0), CancellationToken.None);

    [Theory]
    [InlineData(true, OrderStatusRules.InvoiceCaptured)]
    [InlineData(true, OrderStatusRules.InvoiceClosed)]
    [InlineData(true, OrderStatusRules.InvoiceTransferred)]
    [InlineData(true, OrderStatusRules.MarkedInvoiced)]
    [InlineData(false, OrderStatusRules.InvoiceTransferred)]
    [InlineData(false, OrderStatusRules.MarkedInvoiced)]
    public async Task Eine_Position_mit_Rechnung_wird_abgelehnt_und_bleibt(bool onInvoice, int status)
    {
        var (order, position) = PositionWith(onInvoice, status);

        var result = await DeleteAsync(order, position);

        result.IsFailed.Should().BeTrue();
        RuleOf(result).Should().Be(DeleteOrderPositionHandler.InvoicedRule);
        result.Errors.Should().ContainSingle().Which.Message.Should().Contain("Rechnung");
        position.IsDeleted.Should().BeFalse();
        _world.Positions.Alive.Should().Contain(position);
        _world.Sync.ReceivedCalls().Should().BeEmpty("nichts wurde geändert");
    }

    [Theory]
    [InlineData(OrderStatusRules.Captured)]
    [InlineData(OrderStatusRules.Reported)]
    public async Task Ohne_Rechnung_bleibt_eine_Position_loeschbar(int status)
    {
        var (order, position) = PositionWith(onInvoice: false, status);

        var result = await DeleteAsync(order, position);

        result.IsSuccess.Should().BeTrue();
        position.IsDeleted.Should().BeTrue();
    }
}
