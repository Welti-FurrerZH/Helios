using FluentAssertions;
using Helios.Modules.Order.Application.Papers;
using Helios.Modules.Order.Application.Papers.MaterialSlips;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Papers;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Tests.Papers;

/// <summary>
/// Regeln des Materialscheins (Entwurf Materialschein 4.1, 4.4: MS-01 bis MS-10, V-01; Lager-Welle W1,
/// Paket PS), je Regel ein Test; die Berichtigungen F-Ms-08 und MS-10 (Zeitrahmen ohne Kunden-Zeit) mit
/// dem Fall des Originals.
/// </summary>
public sealed class MaterialSlipRulesTests
{
    [Theory]
    [InlineData(PriceLineKind.Sales, true)]
    [InlineData(PriceLineKind.Rent, true)]
    [InlineData(PriceLineKind.WarehouseRent, false)]
    [InlineData(PriceLineKind.Service, false)]
    [InlineData(PriceLineKind.Fee, false)]
    [InlineData(PriceLineKind.FlatNational, false)]
    [InlineData(PriceLineKind.Other, false)]
    public void MS01_Material_sind_Verkauf_und_Miete_ohne_Lagermiete(PriceLineKind kind, bool expected) =>
        MaterialSlipRules.IsMaterial(kind).Should().Be(expected);

    [Theory]
    [InlineData(1, false, true)]
    [InlineData(3, false, true)]
    [InlineData(3, true, false)]
    [InlineData(1, true, false)]
    [InlineData(2, false, false)]
    [InlineData(4, false, false)]
    public void MS01_Aus_der_Momentaufnahme_schliesst_Lagermiete_jede_Art_aus(int groupType, bool warehouseRent, bool expected) =>
        MaterialSlipRules.IsMaterial(groupType, warehouseRent).Should().Be(expected);

    [Theory]
    [InlineData(MaterialSlipVariant.Picking, false, 20, 0, 20)]
    [InlineData(MaterialSlipVariant.Picking, false, 0, 5, 0)]
    [InlineData(MaterialSlipVariant.Delivery, false, 20, 18, 18)]
    [InlineData(MaterialSlipVariant.Delivery, false, 20, 0, null)]
    [InlineData(MaterialSlipVariant.Delivery, true, 20, 0, 20)]
    [InlineData(MaterialSlipVariant.Delivery, true, 20, 18, 20)]
    [InlineData(MaterialSlipVariant.Blank, false, 20, 18, 0)]
    public void MS02_MS03_Menge_je_Variante(MaterialSlipVariant variant, bool showOrdered, int quantity, int delivered, int? expected) =>
        MaterialSlipRules.PrintedQuantity(variant, showOrdered, quantity, delivered).Should().Be(expected);

    [Fact]
    public void MS03_Bereiche_der_Einstellung_zeigen_die_bestellte_Menge()
    {
        MaterialSlipSettings.Original.ShowsOrderedQuantity(305).Should().BeTrue();
        MaterialSlipSettings.Original.ShowsOrderedQuantity(307).Should().BeTrue();
        MaterialSlipSettings.Original.ShowsOrderedQuantity(3).Should().BeFalse();
        (MaterialSlipSettings.Original with { OrderedQuantityDepartmentNumbers = [] }).ShowsOrderedQuantity(305).Should().BeFalse();
        MaterialSlipSettings.SectionName.Should().Be("Helios:Order:Papers");
    }

    [Theory]
    [InlineData(PriceLineKind.Sales, " (V)")]
    [InlineData(PriceLineKind.Rent, " (M)")]
    [InlineData(PriceLineKind.Service, "")]
    public void MS04_Zusatz_zum_Zeilentext(PriceLineKind kind, string expected) =>
        MaterialSlipRules.KindSuffix(kind).Should().Be(expected);

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(5, 3)]
    [InlineData(6, 3)]
    [InlineData(29, 15)]
    public void MS05_Die_linke_Haelfte_hat_die_erste_Haelfte_aufgerundet(int lines, int expected) =>
        MaterialSlipRules.LeftColumnRows(lines).Should().Be(expected);

    [Theory]
    [InlineData(MaterialSlipVariant.Picking, false, "Rüstschein")]
    [InlineData(MaterialSlipVariant.Delivery, false, "Lieferschein")]
    [InlineData(MaterialSlipVariant.Blank, false, "Material")]
    [InlineData(MaterialSlipVariant.Picking, true, "Rücknahme")]
    [InlineData(MaterialSlipVariant.Delivery, true, "Rücknahme")]
    public void MS06_Titel(MaterialSlipVariant variant, bool isReturn, string expected) =>
        MaterialSlipRules.Title(variant, isReturn).Should().Be(expected);

    [Fact]
    public void MS07_Nummer_und_Referenz()
    {
        MaterialSlipRules.SlipNumber("3-00001", 2).Should().Be("3-00001-M2");
        MaterialSlipRules.SlipNumber(" ", 2).Should().BeEmpty();
        MaterialSlipRules.WithReference("3-00003-M1", "3-00002-M1").Should().Be("3-00002-M1 / 3-00003-M1");
        MaterialSlipRules.WithReference("3-00003-M1", null).Should().Be("3-00003-M1");
        MaterialSlipRules.WithReference("", "300.20.26.1000").Should().Be("300.20.26.1000");
    }

    [Fact]
    public void MS07_Die_Referenz_gilt_nur_fuer_einen_Auftrag_aus_einem_anderen_Dossier()
    {
        var own = Guid.NewGuid();
        var other = Guid.NewGuid();

        MaterialSlipRules.ShowsReference(own, other).Should().BeTrue();
        MaterialSlipRules.ShowsReference(own, own).Should().BeFalse();
        MaterialSlipRules.ShowsReference(own, null).Should().BeFalse();
        MaterialSlipRules.ShowsReference(null, other).Should().BeFalse();
        MaterialSlipRules.ShowsReference(own, Guid.Empty).Should().BeFalse();
    }

    [Fact]
    public void MS08_Ausfuehrungsdatum_lang_wie_im_Original()
    {
        MaterialSlipRules.ExecutionDate(new DateOnly(2026, 12, 1), null).Should().Be("Dienstag, 1. Dezember 2026");
        MaterialSlipRules.ExecutionDate(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 1)).Should().Be("Dienstag, 1. Dezember 2026");
        MaterialSlipRules.ExecutionDate(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 2))
            .Should().Be("Dienstag, 1. Dezember 2026 – Mittwoch, 2. Dezember 2026");
    }

    [Theory]
    [InlineData("06:30", "15:00", 0.5, 8.0)]
    [InlineData("07:00", "16:20", 1.0, 8.33)]
    [InlineData("08:00", "08:15", 0.5, null)]
    [InlineData(null, "15:00", 0.5, null)]
    [InlineData("06:30", null, 0.0, null)]
    [InlineData(null, null, 0.5, null)]
    public void MS09_Dauer_nur_mit_beiden_Depot_Zeiten_und_groesser_als_null(string? from, string? to, double breakHours, double? expected)
    {
        // Berichtigt F-Ms-08: ohne Depot-Zeiten, aber mit Pause druckte das Original «ca. -0.5 Std.».
        var hours = MaterialSlipRules.DurationHours(Time(from), Time(to), (decimal)breakHours);

        hours.Should().Be(expected is { } value ? (decimal)value : null);
    }

    [Theory]
    [InlineData(null, "07:00", "ab 7 Uhr", "ab 7 Uhr")]
    [InlineData(null, null, " ", "")]
    [InlineData("06:30", null, "ab 7 Uhr", "06:30 h ab Dispo")]
    [InlineData("07:00", "07:00", "", "07:00 h vor Ort")]
    [InlineData("06:30", "07:00", "", "06:30 h ab Dispo, 07:00 h vor Ort")]
    public void MS10_Zeitrahmen(string? depot, string? customer, string text, string expected) =>
        MaterialSlipRules.TimeFrame(Time(depot), Time(customer), text).Should().Be(expected);

    [Fact]
    public void V01_Status_nach_dem_Druck()
    {
        MaterialSlipRules.PositionStatusAfterPrint(MaterialSlipVariant.Picking).Should().Be(OrderStatusRules.Ready);
        MaterialSlipRules.PositionStatusAfterPrint(MaterialSlipVariant.Delivery).Should().Be(OrderStatusRules.DeliverySlipPrinted);
        MaterialSlipRules.PositionStatusAfterPrint(MaterialSlipVariant.Blank).Should().BeNull();
        MaterialSlipRules.TaskStatusAfterPrint(MaterialSlipVariant.Picking).Should().BeNull();
        MaterialSlipRules.TaskStatusAfterPrint(MaterialSlipVariant.Delivery).Should().Be(OrderStatusRules.DeliverySlipPrinted);
        MaterialSlipRules.TaskStatusAfterPrint(MaterialSlipVariant.Blank).Should().BeNull();
    }

    [Fact]
    public void V01_Die_Papiere_nehmen_die_Wirkung_des_Materialscheins()
    {
        MaterialSlipVariants.From(OrderPaperKind.PickingSlip).Should().Be(MaterialSlipVariant.Picking);
        MaterialSlipVariants.From(OrderPaperKind.DeliveryNote).Should().Be(MaterialSlipVariant.Delivery);
        MaterialSlipVariants.From(OrderPaperKind.OrderSlip).Should().BeNull();
        MaterialSlipVariants.From(OrderPaperKind.Confirmation).Should().BeNull();
        OrderPaperKinds.PositionStatusAfterPrint(OrderPaperKind.PickingSlip).Should().Be(OrderStatusRules.Ready);
        OrderPaperKinds.PositionStatusAfterPrint(OrderPaperKind.OrderSlip).Should().BeNull();
        OrderPaperKinds.TaskStatusAfterPrint(OrderPaperKind.PickingSlip).Should().BeNull();
        OrderPaperKinds.TaskStatusAfterPrint(OrderPaperKind.DeliveryNote).Should().Be(OrderStatusRules.DeliverySlipPrinted);
        OrderPaperKinds.TaskStatusAfterPrint(OrderPaperKind.OrderSlip).Should().Be(OrderStatusRules.PaperPrinted);
    }

    private static TimeOnly? Time(string? text) =>
        text is null ? null : TimeOnly.ParseExact(text, "HH:mm", System.Globalization.CultureInfo.InvariantCulture);
}
