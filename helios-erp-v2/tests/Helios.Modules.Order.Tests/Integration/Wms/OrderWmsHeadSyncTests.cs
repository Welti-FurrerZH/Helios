using FluentAssertions;
using FluentResults;
using Helios.Modules.Order.Application.Integration.Wms;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Infrastructure.Persistence.Wms;
using Helios.Modules.Order.Tests.Orders;
using Helios.Shared.Application.Errors;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Order.Tests.Integration.Wms;

/// <summary>
/// Paket WAK (Nachzug W6b, «Kopfänderungen»): Speichert die Maske «Auftrag» einen geänderten Kopf, meldet der Auftrag
/// Titel, Datum, Referenz, Kontakt und Kostenstelle über <see cref="IOrderWmsHeadSync"/> an das WMS, das die Portaldaten
/// des Lagerauftrags nachführt. Erfundene Werte.
/// </summary>
public sealed class OrderWmsHeadSyncTests : OrderHandlerTestBase
{
    private UpdateOrderHandler Handler(IOrderWmsHeadSync? heads) =>
        new(Orders, Positions, Guard(OrderTestUser.Editor()), Customers, Rates, Recalculator, null, heads);

    [Fact]
    public async Task Geaenderter_Kopf_wird_mit_den_gespeicherten_Werten_gemeldet()
    {
        var customer = Customers.Add();
        var order = await SeedOrderAsync(customer.Id);
        var before = OrderWmsHeadChange.Of(order);
        var heads = new RecordingHeadSync();

        var result = await Handler(heads).Handle(
            new UpdateOrder(order.Id.Value, order.Version, order.ToData() with
            {
                Title = "  Leihgabe Beispiel  ",
                CustomerReference = "PO-9",
                Contact1 = "Muster Max",
                Phone1 = "044 000 00 00",
                Mobile = "079 000 00 00",
                Email = "max@example.test",
                InternalCostCenter = "KST 4711",
            }),
            default);

        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        heads.Calls.Should().ContainSingle().Which.Should().Be(new OrderWmsHeadChange(
            order.Id.Value, "Leihgabe Beispiel", Today, "PO-9", "Muster Max", "044 000 00 00", "079 000 00 00", "max@example.test", "KST 4711"));
        heads.Previous.Should().ContainSingle().Which.Should().Be(before, "das WMS übernimmt nur, was in der Maske geändert wurde");
    }

    [Fact]
    public async Task Ohne_Aenderung_der_Kopffelder_des_Portals_wird_nichts_gemeldet()
    {
        var customer = Customers.Add();
        var order = await SeedOrderAsync(customer.Id);
        var heads = new RecordingHeadSync();

        var result = await Handler(heads).Handle(
            new UpdateOrder(order.Id.Value, order.Version, order.ToData() with { Contact2 = "Zweite Person", InternalNotes = "nur intern" }),
            default);

        result.IsSuccess.Should().BeTrue();
        heads.Calls.Should().BeEmpty("Kontakt 2 und die interne Notiz führt das Portal nicht");
    }

    [Fact]
    public async Task Ein_Fehler_des_WMS_bricht_das_Speichern_ab()
    {
        var customer = Customers.Add();
        var order = await SeedOrderAsync(customer.Id);
        var heads = new RecordingHeadSync { Answer = Result.Fail(new ConflictError("gleichzeitig geändert")) };

        var result = await Handler(heads).Handle(new UpdateOrder(order.Id.Value, order.Version, order.ToData() with { Title = "Neu" }), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
    }

    [Fact]
    public async Task Ohne_Adapter_oder_ohne_Port_speichert_der_Kopf_wie_bisher()
    {
        var customer = Customers.Add();
        var first = await SeedOrderAsync(customer.Id);
        var second = await SeedOrderAsync(customer.Id, number: 300_002);

        var withFallback = await Handler(new UnavailableOrderWmsHeadSync()).Handle(new UpdateOrder(first.Id.Value, first.Version, first.ToData() with { Title = "Neu" }), default);
        var withoutPort = await Handler(null).Handle(new UpdateOrder(second.Id.Value, second.Version, second.ToData() with { Title = "Neu" }), default);

        withFallback.IsSuccess.Should().BeTrue();
        withoutPort.IsSuccess.Should().BeTrue();
        first.Title.Should().Be("Neu");
        second.Title.Should().Be("Neu");
    }

    [Fact]
    public async Task Abgelehnter_Kopf_wird_nicht_gemeldet()
    {
        var customer = Customers.Add();
        var order = await SeedOrderAsync(customer.Id);
        var heads = new RecordingHeadSync();

        var result = await Handler(heads).Handle(
            new UpdateOrder(order.Id.Value, order.Version, order.ToData() with { Title = "Neu", InternalCostCenter = new string('K', 51) }),
            default);

        RuleOf(result).Should().Be("order.order.cost_center_too_long");
        heads.Calls.Should().BeEmpty();
    }

    [Fact]
    public void Registrierung_traegt_die_Ersatz_Umsetzung_ein_und_laesst_den_Adapter_des_Hosts_stehen()
    {
        var alone = new ServiceCollection().AddOrderWms();
        var hosted = new ServiceCollection();
        hosted.AddScoped<IOrderWmsHeadSync, RecordingHeadSync>();
        hosted.AddOrderWms();

        alone.Should().ContainSingle(service => service.ServiceType == typeof(IOrderWmsHeadSync))
            .Which.ImplementationType.Should().Be(typeof(UnavailableOrderWmsHeadSync));
        hosted.Should().ContainSingle(service => service.ServiceType == typeof(IOrderWmsHeadSync))
            .Which.ImplementationType.Should().Be(typeof(RecordingHeadSync));
    }

    /// <summary>Port, der die Meldungen festhält.</summary>
    internal sealed class RecordingHeadSync : IOrderWmsHeadSync
    {
        public List<OrderWmsHeadChange> Calls { get; } = [];

        public List<OrderWmsHeadChange> Previous { get; } = [];

        public Result Answer { get; init; } = Result.Ok();

        public bool IsAvailable => true;

        public Task<Result> HeadChangedAsync(OrderWmsHeadChange before, OrderWmsHeadChange after, CancellationToken cancellationToken)
        {
            Previous.Add(before);
            Calls.Add(after);
            return Task.FromResult(Answer);
        }
    }
}
