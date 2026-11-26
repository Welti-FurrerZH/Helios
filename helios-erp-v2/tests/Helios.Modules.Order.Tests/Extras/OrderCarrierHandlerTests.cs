using FluentAssertions;
using Helios.Modules.Order.Application.Carriers;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Orders;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Order.Tests.Extras;

/// <summary>
/// Reiter «International» und «International Kalkulation» (Paket 7): Verkehrsträger anlegen,
/// ändern, löschen, Kalkulation nur lesen, Agenten speichern; Rechte und Sperren (R-33, R-34).
/// </summary>
public sealed class OrderCarrierHandlerTests : OrderHandlerTestBase
{
    private async Task<OrderCarrier> SeedCarrierAsync(OrderEntry order, int sortOrder = 1, bool withLines = false)
    {
        var carrier = OrderCarrier.Create(
            OrderCarrierId.New(),
            order.Id,
            new OrderCarrierData { SortOrder = sortOrder, CarrierTypeNumber = 2, ContainerNo = "MSCU-1" },
            new OrderCarrierQuotationValues { Description = "Seefracht", Amount = 1200m, SellAmount = 1500m, IsActive = true, IsApproved = true });
        if (withLines)
        {
            carrier.AddCalculationLine(OrderCarrierCalculationLineId.New(), new OrderCarrierCalculationLineData { SortOrder = 2, Description = "Zoll", Amount = 100m });
            carrier.AddCalculationLine(OrderCarrierCalculationLineId.New(), new OrderCarrierCalculationLineData { SortOrder = 1, Description = "Fracht", Amount = 1100m });
        }

        await Carriers.AddAsync(carrier);
        return carrier;
    }

    [Fact]
    public async Task Neu_haengt_den_Verkehrstraeger_hinten_an()
    {
        var order = await SeedOrderAsync();
        await SeedCarrierAsync(order, sortOrder: 4);

        var result = await new AddOrderCarrierHandler(Orders, Carriers, Guard(OrderTestUser.Editor()), OrderTestUser.Editor())
            .Handle(new AddOrderCarrier(order.Id.Value, new OrderCarrierData { SortOrder = 99, Airline = "LX" }), default);

        result.IsSuccess.Should().BeTrue();
        var created = Carriers.All.Single(carrier => carrier.Id.Value == result.Value);
        created.SortOrder.Should().Be(5);
        created.Airline.Should().Be("LX");
        created.Description.Should().BeEmpty("Werte aus der Offerte entstehen nur bei der Umwandlung");
    }

    [Fact]
    public async Task Neu_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var order = await SeedOrderAsync();
        var reader = OrderTestUser.Reader();

        var result = await new AddOrderCarrierHandler(Orders, Carriers, Guard(reader), reader).Handle(new AddOrderCarrier(order.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        Carriers.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Gesperrtes_Dossier_sperrt_auch_die_Verkehrstraeger()
    {
        var dossier = Dossiers.Add(null, Zurich, isActive: false);
        var order = await SeedOrderAsync(dossierId: dossier.Id);

        var result = await new AddOrderCarrierHandler(Orders, Carriers, Guard(OrderTestUser.Editor()), OrderTestUser.Editor())
            .Handle(new AddOrderCarrier(order.Id.Value), default);

        RuleOf(result).Should().Be("order.order.dossier_locked");
    }

    [Fact]
    public async Task Aendern_laesst_die_Werte_aus_der_Offerte_und_die_Kalkulation_stehen()
    {
        var order = await SeedOrderAsync();
        var carrier = await SeedCarrierAsync(order, withLines: true);
        var data = carrier.ToData() with { VolumeM3 = 12.5m, VolumeCuft = 442m, SealNo = "P-7" };

        var result = await new UpdateOrderCarrierHandler(Orders, Carriers, Guard(OrderTestUser.Editor()), OrderTestUser.Editor())
            .Handle(new UpdateOrderCarrier(order.Id.Value, carrier.Id.Value, carrier.Version, data), default);

        result.IsSuccess.Should().BeTrue();
        carrier.VolumeM3.Should().Be(12.5m);
        carrier.SealNo.Should().Be("P-7");
        carrier.Description.Should().Be("Seefracht");
        carrier.SellAmount.Should().Be(1500m);
        carrier.CalculationLines.Should().HaveCount(2);
        Carriers.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Aendern_mit_veralteter_Versionsmarke_meldet_einen_Konflikt()
    {
        var order = await SeedOrderAsync();
        var carrier = await SeedCarrierAsync(order);

        var result = await new UpdateOrderCarrierHandler(Orders, Carriers, Guard(OrderTestUser.Editor()), OrderTestUser.Editor())
            .Handle(new UpdateOrderCarrier(order.Id.Value, carrier.Id.Value, carrier.Version + 1, carrier.ToData() with { SealNo = "X" }), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        carrier.SealNo.Should().BeEmpty();
    }

    [Fact]
    public async Task Ein_Verkehrstraeger_eines_anderen_Auftrags_ist_nicht_auffindbar()
    {
        var order = await SeedOrderAsync();
        var other = await SeedOrderAsync(number: 300_002);
        var carrier = await SeedCarrierAsync(other);

        var result = await new DeleteOrderCarrierHandler(Orders, Carriers, Guard(OrderTestUser.Editor()), OrderTestUser.Editor())
            .Handle(new DeleteOrderCarrier(order.Id.Value, carrier.Id.Value, carrier.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        carrier.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Loeschen_entfernt_den_Verkehrstraeger_aus_der_Liste()
    {
        var order = await SeedOrderAsync();
        var carrier = await SeedCarrierAsync(order);
        await SeedCarrierAsync(order, sortOrder: 2);

        var deleted = await new DeleteOrderCarrierHandler(Orders, Carriers, Guard(OrderTestUser.Editor()), OrderTestUser.Editor())
            .Handle(new DeleteOrderCarrier(order.Id.Value, carrier.Id.Value, carrier.Version), default);
        var list = await new ListOrderCarriersHandler(Orders, Carriers, Guard(OrderTestUser.Editor()), OrderTestUser.Editor())
            .Handle(new ListOrderCarriers(order.Id.Value), default);

        deleted.IsSuccess.Should().BeTrue();
        carrier.IsDeleted.Should().BeTrue();
        list.Value.Carriers.Should().ContainSingle().Which.SortOrder.Should().Be(2);
        list.Value.IsEditable.Should().BeTrue();
    }

    [Fact]
    public async Task Die_Liste_zeigt_Werte_aus_der_Offerte_und_ist_ohne_Recht_nur_lesbar()
    {
        var order = await SeedOrderAsync();
        await SeedCarrierAsync(order, withLines: true);
        var reader = OrderTestUser.Reader();

        var list = await new ListOrderCarriersHandler(Orders, Carriers, Guard(reader), reader).Handle(new ListOrderCarriers(order.Id.Value), default);

        list.IsSuccess.Should().BeTrue();
        list.Value.IsEditable.Should().BeFalse();
        var dto = list.Value.Carriers.Should().ContainSingle().Subject;
        dto.Description.Should().Be("Seefracht");
        dto.IsApproved.Should().BeTrue();
        dto.CalculationLineCount.Should().Be(2);
        dto.ContainerNo.Should().Be("MSCU-1");
    }

    [Fact]
    public async Task Die_Kalkulation_liefert_die_Zeilen_in_der_Reihenfolge_der_Kalkulation()
    {
        var order = await SeedOrderAsync();
        var carrier = await SeedCarrierAsync(order, withLines: true);
        var reader = OrderTestUser.Reader();

        var result = await new GetOrderCarrierCalculationHandler(Orders, Carriers, reader)
            .Handle(new GetOrderCarrierCalculation(order.Id.Value, carrier.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Lines.Select(line => line.Description).Should().Equal("Fracht", "Zoll");
    }

    [Fact]
    public async Task Ohne_Leserecht_bleibt_die_Liste_verschlossen()
    {
        var order = await SeedOrderAsync();
        var nobody = OrderTestUser.SignedInOnly();

        var result = await new ListOrderCarriersHandler(Orders, Carriers, Guard(nobody), nobody).Handle(new ListOrderCarriers(order.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Agenten_werden_gespeichert_und_eine_Kontaktperson_ohne_Adresse_entfaellt()
    {
        var order = await SeedOrderAsync();
        var booking = Guid.NewGuid();
        var bookingContact = Guid.NewGuid();
        var data = new OrderAgentsData
        {
            BookingAgentAddressId = booking,
            BookingAgentContactId = bookingContact,
            OriginAgentAddressId = null,
            OriginAgentContactId = Guid.NewGuid(),
            DestinationAgentAddressId = Guid.Empty,
        };

        var result = await new UpdateOrderAgentsHandler(Orders, Guard(OrderTestUser.Editor()), OrderTestUser.Editor())
            .Handle(new UpdateOrderAgents(order.Id.Value, order.Version, data), default);

        result.IsSuccess.Should().BeTrue();
        order.BookingAgentAddressId.Should().Be(booking);
        order.BookingAgentContactId.Should().Be(bookingContact);
        order.OriginAgentAddressId.Should().BeNull();
        order.OriginAgentContactId.Should().BeNull();
        order.DestinationAgentAddressId.Should().BeNull();
        order.Title.Should().Be("Umzug Muster", "der Befehl ändert nur die Agenten");
        Orders.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Agenten_mit_veralteter_Versionsmarke_des_Kopfs_melden_einen_Konflikt()
    {
        var order = await SeedOrderAsync();

        var result = await new UpdateOrderAgentsHandler(Orders, Guard(OrderTestUser.Editor()), OrderTestUser.Editor())
            .Handle(new UpdateOrderAgents(order.Id.Value, order.Version + 3, new OrderAgentsData { BookingAgentAddressId = Guid.NewGuid() }), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        order.BookingAgentAddressId.Should().BeNull();
    }

    [Fact]
    public void Der_Validator_lehnt_negative_Masse_und_zu_viele_Nachkommastellen_ab()
    {
        var validator = new UpdateOrderCarrierValidator();

        var result = validator.Validate(new UpdateOrderCarrier(
            Guid.NewGuid(),
            Guid.NewGuid(),
            0,
            new OrderCarrierData { VolumeM3 = -1m, WeightKg = 1.234m, LiftvanCount = -2, Awb = new string('A', 256) }));

        result.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo("Data.VolumeM3", "Data.WeightKg", "Data.LiftvanCount", "Data.Awb");
    }
}
