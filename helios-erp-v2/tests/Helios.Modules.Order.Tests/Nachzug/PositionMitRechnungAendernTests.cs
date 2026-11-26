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
/// Nachprüfung N2, offen 3 und 2 (Befund ablauf/B6): Eine Position, die eine Rechnung trägt
/// (Rechnungsbezug oder Status ab 35, wie <c>OrderRecalculation.IsInvoiced</c>), lässt sich im Auftrag nicht
/// ändern. Die Neuberechnung fasst eine solche Position nicht an: Ohne die Sperre stünden neue Menge und
/// neuer Preis neben dem alten Betrag. Dazu die Sperre für das Löschen von Etappe und Auftrag
/// (<see cref="OrderPositionInvoiceLock.EnsureNoneInvoiced"/>).
/// </summary>
public sealed class PositionMitRechnungAendernTests
{
    private static readonly Guid Invoice = Guid.Parse("0193a5c0-0000-7000-8000-0000000007a2");

    private readonly TaskWorld _world = new();

    private static string? RuleOf(IResultBase result) =>
        result.Errors.Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null).FirstOrDefault(rule => rule is not null);

    private static Guid[]? PositionIdsOf(IResultBase result) =>
        result.Errors.Select(error => error.Metadata.TryGetValue(OrderPositionInvoiceLock.OrderPositionIdsMetadataKey, out var ids) ? ids as Guid[] : null).FirstOrDefault(ids => ids is not null);

    private (OrderEntry Order, OrderTask Task, OrderPosition Position) PositionWith(bool onInvoice, int status)
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        var position = _world.AddPosition(order, task, TaskWorld.Item(2), new OrderPositionData { Quantity = 2m, Factor = 4m, UnitPrice = 95m, UnitPriceForeign = 95m });
        position.SetInvoice(onInvoice ? Invoice : null, status);
        return (order, task, position);
    }

    private Task<Result> UpdateAsync(OrderEntry order, OrderPosition position) =>
        _world.UpdatePositionHandler().Handle(
            new UpdateOrderPosition(order.Id.Value, position.Id.Value, 0, 5m, 8m, 120m, null, 10m),
            CancellationToken.None);

    private OrderPosition Add(OrderEntry order, OrderTask task, string number, Guid? invoiceId, int status)
    {
        var position = _world.AddPosition(order, task, TaskWorld.Item(2, number: number), new OrderPositionData { Quantity = 1m, UnitPrice = 10m, UnitPriceForeign = 10m });
        position.SetInvoice(invoiceId, status);
        return position;
    }

    [Theory]
    [InlineData(true, OrderStatusRules.InvoiceCaptured)]
    [InlineData(true, OrderStatusRules.InvoiceClosed)]
    [InlineData(true, OrderStatusRules.InvoiceTransferred)]
    [InlineData(false, OrderStatusRules.InvoiceTransferred)]
    [InlineData(false, OrderStatusRules.MarkedInvoiced)]
    public async Task Aendern_einer_Position_mit_Rechnung_wird_abgelehnt_und_nichts_aendert_sich(bool onInvoice, int status)
    {
        var (order, _, position) = PositionWith(onInvoice, status);
        var totalBefore = position.TotalAmount;

        var result = await UpdateAsync(order, position);

        result.IsFailed.Should().BeTrue();
        RuleOf(result).Should().Be(OrderPositionInvoiceLock.Rule);
        result.Errors.Should().ContainSingle().Which.Message.Should().Contain("Rechnung").And.Contain("nicht ändern");
        PositionIdsOf(result).Should().Equal(position.Id.Value);
        position.Quantity.Should().Be(2m);
        position.Factor.Should().Be(4m);
        position.UnitPrice.Should().Be(95m);
        position.DiscountPercent.Should().Be(0m);
        position.TotalAmount.Should().Be(totalBefore);
        _world.Sync.ReceivedCalls().Should().BeEmpty("nichts wurde geändert");
    }

    [Theory]
    [InlineData(OrderStatusRules.Captured)]
    [InlineData(OrderStatusRules.Reported)]
    public async Task Ohne_Rechnung_bleibt_eine_Position_aenderbar(int status)
    {
        var (order, _, position) = PositionWith(onInvoice: false, status);

        var result = await UpdateAsync(order, position);

        result.IsSuccess.Should().BeTrue();
        position.Quantity.Should().Be(5m);
        position.UnitPrice.Should().Be(120m);
    }

    [Fact]
    public async Task Die_Ablehnung_beim_Loeschen_nennt_die_Position_als_Metadatum()
    {
        var (order, _, position) = PositionWith(onInvoice: true, OrderStatusRules.InvoiceCaptured);

        var result = await _world.DeletePositionHandler().Handle(new DeleteOrderPosition(order.Id.Value, position.Id.Value, 0), CancellationToken.None);

        RuleOf(result).Should().Be(DeleteOrderPositionHandler.InvoicedRule);
        PositionIdsOf(result).Should().Equal(position.Id.Value);
    }

    [Fact]
    public void Etappe_mit_Positionen_mit_Rechnung_laesst_sich_nicht_loeschen_geloeschte_zaehlen_nicht()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        Add(order, task, "A-1", null, OrderStatusRules.Reported);
        var captured = Add(order, task, "B-1", Invoice, OrderStatusRules.InvoiceCaptured);
        var transferred = Add(order, task, "C-1", null, OrderStatusRules.InvoiceTransferred);
        var deleted = Add(order, task, "D-1", Invoice, OrderStatusRules.InvoiceCaptured);
        deleted.MarkDeleted(TaskTestClock.Now, "anna");
        var marked = Add(order, task, "E-1", null, OrderStatusRules.MarkedInvoiced);
        var closed = Add(order, task, "F-1", Invoice, OrderStatusRules.InvoiceClosed);

        var result = OrderPositionInvoiceLock.EnsureNoneInvoiced(_world.Positions.All, "Die Etappe 1");

        result.IsFailed.Should().BeTrue();
        RuleOf(result).Should().Be(OrderPositionInvoiceLock.Rule);
        var message = result.Errors.Should().ContainSingle().Which.Message;
        message.Should().StartWith("Die Etappe 1 enthält Positionen").And.Contain("nicht löschen");
        message.Should().Contain("«Artikel B-1», «Artikel C-1», «Artikel E-1», …").And.NotContain("A-1").And.NotContain("D-1").And.NotContain("F-1");
        PositionIdsOf(result).Should().Equal(captured.Id.Value, transferred.Id.Value, marked.Id.Value, closed.Id.Value);
    }

    [Fact]
    public void Ohne_Positionen_mit_Rechnung_ist_das_Loeschen_frei()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        Add(order, task, "A-1", null, OrderStatusRules.Reported);
        var deleted = Add(order, task, "D-1", Invoice, OrderStatusRules.InvoiceCaptured);
        deleted.MarkDeleted(TaskTestClock.Now, "anna");

        OrderPositionInvoiceLock.EnsureNoneInvoiced(_world.Positions.All, "Der Auftrag 300001").IsSuccess.Should().BeTrue();
    }
}
