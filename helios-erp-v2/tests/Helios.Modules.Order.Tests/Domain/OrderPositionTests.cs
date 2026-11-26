using FluentAssertions;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Tests.Domain;

public sealed class OrderPositionTests
{
    private static readonly OrderEntryId Order = OrderEntryId.New();
    private static readonly OrderTaskId Task = OrderTaskId.New();

    private static OrderPosition NewPosition(OrderPositionData data, OrderPositionItem? item = null) =>
        OrderPosition.Create(OrderPositionId.New(), Order, Task, 1, item ?? OrderTestData.ServiceItem(), data);

    [Fact]
    public void Create_haelt_die_Momentaufnahme_des_Artikels_fest()
    {
        var vat = Guid.NewGuid();
        var position = NewPosition(
            new OrderPositionData { Quantity = 2m, Factor = 3.5m, UnitPrice = 95m, UnitPriceForeign = 95m },
            OrderTestData.ServiceItem() with { ItemName = "  Mitarbeiter  ", VatCodeId = vat });

        position.ItemName.Should().Be("Mitarbeiter");
        position.ItemNumber.Should().Be("D-100");
        position.GroupTypeNumber.Should().Be(2);
        position.VatCodeId.Should().Be(vat);
        position.Kind.Should().Be(PriceLineKind.Service);
        position.Status.Should().Be(15);
        position.TotalAmount.Should().Be(0m, "die Beträge setzt erst der Rechenkern");
    }

    [Fact]
    public void Lagermiete_ist_fuer_den_Rechenkern_eine_eigene_Art()
    {
        var position = NewPosition(new OrderPositionData(), OrderTestData.ServiceItem() with { GroupTypeNumber = 3, IsWarehouseRent = true });

        position.Kind.Should().Be(PriceLineKind.WarehouseRent);
    }

    [Fact]
    public void ApplyCalculation_uebernimmt_das_Ergebnis_des_Rechenkerns()
    {
        // Testfall T-05 des Vertrags: Dienstleistung q 2, h 3.5, p 95, r 10.
        var position = NewPosition(new OrderPositionData { Quantity = 2m, Factor = 3.5m, UnitPrice = 95m, UnitPriceForeign = 95m, DiscountPercent = 10m });
        var header = new PriceHeader(0m, 0m, 0m, 0m, 1m, true, false, 0m, 0m);
        var line = new PriceLine(
            position.Id.Value,
            position.Kind,
            false,
            position.Quantity,
            position.Factor,
            position.UnitPrice,
            position.UnitPriceForeign,
            position.DiscountPercent,
            position.IsDiscountAllowed,
            position.IsFlatPrice,
            position.VatCodeId);

        position.ApplyCalculation(PriceLineCalculator.Calculate(header, line, new PricingOptions()));

        position.NetAmount.Should().Be(665.00m);
        position.Discount1Amount.Should().Be(66.50m);
        position.TotalAmount.Should().Be(598.50m);
        position.TotalAmountForeign.Should().Be(598.50m);
        position.DiscountPercent.Should().Be(10m);
        position.HomeAmounts.Should().Be(new PriceAmounts(665.00m, 66.50m, 0m, 0m, 0m, 598.50m));
    }

    [Fact]
    public void ApplyCalculation_lehnt_das_Ergebnis_einer_anderen_Position_ab()
    {
        var position = NewPosition(new OrderPositionData());
        var foreign = new PriceLineResult(Guid.NewGuid(), 0m, PriceAmounts.Zero, PriceAmounts.Zero);

        position.Invoking(p => p.ApplyCalculation(foreign)).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Umwandlung_uebernimmt_die_Betraege_der_Offerte_unveraendert()
    {
        var position = NewPosition(new OrderPositionData { Quantity = 1m, UnitPrice = 100m, UnitPriceForeign = 100m, DiscountPercent = 10m });

        position.ApplyCalculation(new PriceLineResult(
            position.Id.Value,
            10m,
            new PriceAmounts(100.00m, 9.99m, 0m, 0m, 0m, 90.01m),
            new PriceAmounts(100.00m, 9.99m, 0m, 0m, 0m, 90.01m)));

        position.Discount1Amount.Should().Be(9.99m, "die Umwandlung rechnet keine Zeile neu (T-28)");
        position.TotalAmount.Should().Be(90.01m);
    }

    [Fact]
    public void Eingaben_werden_auf_die_Stellen_der_Spalte_gerundet()
    {
        var position = NewPosition(new OrderPositionData { Quantity = 1.005m, Factor = 2.344m, UnitPrice = 12.345m, UnitPriceForeign = -3.335m });

        position.Quantity.Should().Be(1.01m);
        position.Factor.Should().Be(2.34m);
        position.UnitPrice.Should().Be(12.35m);
        position.UnitPriceForeign.Should().Be(-3.34m, "negative Preise sind zulässig (Gutschrift)");
    }

    [Fact]
    public void Ungueltige_Eingaben_werden_abgelehnt()
    {
        var noItem = () => NewPosition(new OrderPositionData(), OrderTestData.ServiceItem() with { ItemId = Guid.Empty });
        var discount = () => NewPosition(new OrderPositionData { DiscountPercent = 101m });
        var quantity = () => NewPosition(new OrderPositionData { Quantity = 100_000_000m });

        noItem.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.position.item_required");
        discount.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.position.discount_invalid");
        quantity.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.position.quantity_invalid");
    }

    [Fact]
    public void Rechnung_Lager_und_Status()
    {
        var position = NewPosition(new OrderPositionData());
        var invoice = Guid.NewGuid();

        position.RaiseStatus(20);
        position.SetDeliveredQuantity(3.333m);
        position.SetInvoice(invoice, 35);
        position.InvoiceId.Should().Be(invoice);
        position.Status.Should().Be(35);
        position.DeliveredQuantity.Should().Be(3.33m);

        position.SetInvoice(null, 30);
        position.InvoiceId.Should().BeNull("eine gelöschte Rechnung setzt die Position auf «rückgemeldet» zurück");
        position.Status.Should().Be(30);
    }

    [Fact]
    public void ToItem_und_ToData_ergeben_eine_Abschrift()
    {
        var position = NewPosition(new OrderPositionData { Quantity = 2m, Factor = 3m, UnitPrice = 10m, UnitPriceForeign = 9m, Room = "Küche" });

        var copy = OrderPosition.Create(OrderPositionId.New(), Order, Task, 2, position.ToItem(), position.ToData(), position.Id);

        copy.ToItem().Should().Be(position.ToItem());
        copy.ToData().Should().Be(position.ToData());
        copy.SourcePositionId.Should().Be(position.Id);
    }
}
