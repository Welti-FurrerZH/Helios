using FluentAssertions;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Tasks;
using NSubstitute;

namespace Helios.Modules.Order.Tests.Calculation;

/// <summary>
/// <see cref="OrderRecalculator"/>: liest, was zählt, und speichert Positionen und Summenzeile über
/// die Klammer des Befehls (Entwurf 8.2: Umsetzung von <c>IOrderRecalculator</c>).
/// </summary>
public sealed class OrderRecalculatorTests
{
    private readonly TaskWorld _world = new();

    private OrderPosition Sales(OrderEntry order, OrderTask task, decimal price) =>
        _world.AddPosition(order, task, TaskWorld.Item(1), new OrderPositionData { Quantity = 1m, UnitPrice = price, UnitPriceForeign = price });

    [Fact]
    public async Task Rechnet_alle_Positionen_aller_Etappen_und_legt_die_Summenzeile_einmal_an()
    {
        var order = _world.AddOrder();
        var first = _world.AddTask(order, 1);
        var second = _world.AddTask(order, 2);
        Sales(order, first, 100m);
        Sales(order, second, 23.02m);
        var recalculator = _world.Recalculator();

        await recalculator.RecalculateAsync(order.Id, CancellationToken.None);
        await recalculator.RecalculateAsync(order.Id, CancellationToken.None);

        _world.Totals.Adds.Should().Be(1);
        var totals = _world.Totals.Of(order)!;
        totals.NetAmount.Should().Be(123.02m);
        totals.TotalAmount.Should().Be(123.00m);
        _world.Positions.Alive.Should().OnlyContain(position => position.TotalAmount == position.UnitPrice);
    }

    [Fact]
    public async Task Benutzt_eine_vorhandene_Summenzeile()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        Sales(order, task, 10m);
        var existing = _world.Totals.Seed(OrderTotals.Create(order.Id));

        await _world.Recalculator().RecalculateAsync(order.Id, CancellationToken.None);

        _world.Totals.Adds.Should().Be(0);
        existing.TotalAmount.Should().Be(10m);
    }

    [Fact]
    public async Task Noch_nicht_gespeicherte_Aenderungen_zaehlen_geloeschte_Zeilen_und_Etappen_nicht()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, 1);
        var removedTask = _world.AddTask(order, 2);
        Sales(order, task, 100m);
        var removed = Sales(order, task, 40m);
        Sales(order, removedTask, 1_000m);
        _world.Positions.Remove(removed);
        _world.Tasks.Remove(removedTask);

        // Wie EF vor dem Speichern: Abfragen liefern die Zeilen mit Löschmarke noch, neue noch nicht.
        _world.Positions.ShowDeleted = true;
        _world.Tasks.ShowDeleted = true;
        var added = OrderPosition.Create(OrderPositionId.New(), order.Id, task.Id, 9, TaskWorld.Item(1), new OrderPositionData { UnitPrice = 5m, UnitPriceForeign = 5m });

        await _world.Recalculator().RecalculateAsync(order, OrderRecalculationChanges.WithPositions([added]), CancellationToken.None);

        _world.Totals.Of(order)!.NetAmount.Should().Be(105m);
        added.TotalAmount.Should().Be(5m);
    }

    [Fact]
    public async Task Hauswaehrung_ohne_CHF_rundet_nicht_auf_5_Rappen()
    {
        var rates = Substitute.For<ICurrencyRates>();
        rates.GetBaseCurrencyAsync(Arg.Any<CancellationToken>()).Returns(new BaseCurrency(Guid.NewGuid(), "EUR"));
        _world.Rates = rates;
        var order = _world.AddOrder();
        var task = _world.AddTask(order);
        Sales(order, task, 1_234.57m);

        await _world.Recalculator().RecalculateAsync(order.Id, CancellationToken.None);

        _world.Totals.Of(order)!.TotalAmount.Should().Be(1_234.57m);
    }

    [Fact]
    public async Task Ein_unbekannter_Auftrag_aendert_nichts()
    {
        await _world.Recalculator().RecalculateAsync(OrderEntryId.New(), CancellationToken.None);

        _world.Totals.All.Should().BeEmpty();
    }
}
