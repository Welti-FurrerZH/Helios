using FluentAssertions;
using FluentResults;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Orders;
using Helios.Modules.Order.Tests.Tasks;
using Helios.Shared.Application.Errors;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helios.Modules.Order.Tests.Nachzug;

/// <summary>
/// Nachprüfung N2, offen 2 (Befund ablauf/B6 auf anderem Weg): Das Löschen einer Etappe oder eines Auftrags
/// nimmt alle Positionen mit. Trägt eine davon eine Rechnung (Rechnungsbezug oder Status ab 35), wird das
/// Löschen abgelehnt und nichts gelöscht; sonst scheiterte das Speichern des Rechnungsentwurfs.
/// </summary>
public sealed class EtappeMitRechnungLoeschenTests
{
    private static readonly Guid Invoice = Guid.Parse("0193a5c0-0000-7000-8000-0000000007b2");

    private readonly TaskWorld _world = new();

    private static string? RuleOf(IResultBase result) =>
        result.Errors.Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null).FirstOrDefault(rule => rule is not null);

    [Fact]
    public async Task Eine_Etappe_mit_einer_Position_im_Rechnungsentwurf_wird_nicht_geloescht()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, 2);
        var free = _world.AddPosition(order, task, TaskWorld.Item(1), new OrderPositionData { UnitPrice = 10m, UnitPriceForeign = 10m });
        var billed = _world.AddPosition(order, task, TaskWorld.Item(2), new OrderPositionData { UnitPrice = 90m, UnitPriceForeign = 90m });
        billed.SetInvoice(Invoice, OrderStatusRules.InvoiceCaptured);

        var result = await _world.DeleteTaskHandler().Handle(new DeleteOrderTask(order.Id.Value, task.Id.Value, 0), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        RuleOf(result).Should().Be(OrderPositionInvoiceLock.Rule);
        result.Errors.Should().ContainSingle().Which.Message.Should().Contain("Die Etappe 2");
        task.IsDeleted.Should().BeFalse();
        free.IsDeleted.Should().BeFalse();
        billed.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Ohne_Rechnung_nimmt_das_Loeschen_der_Etappe_die_Positionen_mit()
    {
        var order = _world.AddOrder();
        var task = _world.AddTask(order, 2);
        var position = _world.AddPosition(order, task, TaskWorld.Item(1), new OrderPositionData { UnitPrice = 10m, UnitPriceForeign = 10m });

        var result = await _world.DeleteTaskHandler().Handle(new DeleteOrderTask(order.Id.Value, task.Id.Value, 0), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        task.IsDeleted.Should().BeTrue();
        position.IsDeleted.Should().BeTrue();
    }
}

/// <summary>Wie <see cref="EtappeMitRechnungLoeschenTests"/>, für das Löschen des ganzen Auftrags.</summary>
public sealed class AuftragMitRechnungLoeschenTests : OrderHandlerTestBase
{
    private static readonly Guid Invoice = Guid.Parse("0193a5c0-0000-7000-8000-0000000007b3");

    private DeleteOrderHandler DeleteHandler(OrderTestUser user) =>
        new(
            Orders,
            Tasks,
            Positions,
            Addresses,
            Requirements,
            Assignments,
            Carriers,
            Claims,
            Totals,
            Dossiers,
            Customers,
            Quotations,
            user,
            NullLogger<DeleteOrderHandler>.Instance);

    [Theory]
    [InlineData(true, OrderStatusRules.InvoiceCaptured)]
    [InlineData(false, OrderStatusRules.MarkedInvoiced)]
    public async Task Ein_Auftrag_mit_einer_Position_mit_Rechnung_wird_nicht_geloescht(bool onInvoice, int status)
    {
        var order = await SeedOrderAsync();
        var task = await SeedTaskAsync(order, status: 15);
        var position = await SeedPositionAsync(order, task);
        position.SetInvoice(onInvoice ? Invoice : null, status);

        var result = await DeleteHandler(OrderTestUser.Editor()).Handle(new DeleteOrder(order.Id.Value, order.Version), default);

        result.IsFailed.Should().BeTrue();
        RuleOf(result).Should().Be(OrderPositionInvoiceLock.Rule);
        result.Errors.Should().ContainSingle().Which.Message.Should().Contain($"Der Auftrag {order.Number}");
        order.IsDeleted.Should().BeFalse();
        task.IsDeleted.Should().BeFalse();
        position.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Ohne_Rechnung_bleibt_der_Auftrag_loeschbar()
    {
        var order = await SeedOrderAsync();
        var task = await SeedTaskAsync(order, status: 15);
        var position = await SeedPositionAsync(order, task);

        var result = await DeleteHandler(OrderTestUser.Editor()).Handle(new DeleteOrder(order.Id.Value, order.Version), default);

        result.IsSuccess.Should().BeTrue();
        order.IsDeleted.Should().BeTrue();
        position.IsDeleted.Should().BeTrue();
    }
}
