using FluentAssertions;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Tests.Feedback.Domain;

/// <summary>
/// Amortisationszeile (Entwurf Rückmeldung 3.5; RF-08, RF-10) samt den Berichtigungen F-Rm-12 und
/// F-Rm-14.
/// </summary>
public sealed class OrderPositionReportTests
{
    private static readonly OrderEntryId Order = OrderEntryId.New();
    private static readonly OrderTaskId Task = OrderTaskId.New();

    [Fact]
    public void Anlegen_nimmt_die_Momentaufnahme_des_Artikels_und_rechnet_den_Betrag()
    {
        var position = OrderPositionId.New();

        var report = OrderPositionReport.Create(OrderPositionReportId.New(), Order, Task, position, FeedbackTestData.SaleItem(), 1.5m, 2.35m);

        report.OrderId.Should().Be(Order);
        report.TaskId.Should().Be(Task);
        report.PositionId.Should().Be(position);
        report.IsAdditional.Should().BeFalse();
        report.ItemId.Should().Be(FeedbackTestData.SaleItem().ItemId);
        report.ItemNumber.Should().Be("V-100");
        report.ItemName.Should().Be("Karton");
        report.GroupTypeNumber.Should().Be(1);
        report.AmortizedQuantity.Should().Be(1.5m);
        report.UnitPrice.Should().Be(2.35m);
        report.Amount.Should().Be(3.53m, "R2(1.5 × 2.35), kaufmännisch");
        report.LegacyId.Should().BeNull();
    }

    /// <summary>
    /// Berichtigt F-Rm-14: Das Original schreibt beim Ändern Menge und Preis, aber nicht den Betrag,
    /// und rechnet in der Maske nur beim Ändern der Menge. Hier folgt der Betrag jeder Änderung, auch
    /// der des Preises allein.
    /// </summary>
    [Fact]
    public void Aendern_von_Menge_oder_Preis_rechnet_den_Betrag_immer_neu()
    {
        var report = OrderPositionReport.Create(OrderPositionReportId.New(), Order, Task, OrderPositionId.New(), FeedbackTestData.SaleItem(), 10m, 3.33m);
        report.Amount.Should().Be(33.30m);

        report.Change(10m, 4.10m);
        report.Amount.Should().Be(41.00m, "nur der Preis hat geändert");

        report.Change(2.5m, 4.10m);
        report.Amount.Should().Be(10.25m, "nur die Menge hat geändert");

        report.Change(0m, 9.90m);
        report.Amount.Should().Be(0m);
        report.UnitPrice.Should().Be(9.90m);
    }

    [Fact]
    public void Menge_und_Preis_werden_auf_zwei_Stellen_gerundet_bevor_gerechnet_wird()
    {
        var report = OrderPositionReport.Create(OrderPositionReportId.New(), Order, Task, null, FeedbackTestData.RentItem(), 1.005m, 2.345m);

        report.AmortizedQuantity.Should().Be(1.01m);
        report.UnitPrice.Should().Be(2.35m);
        report.Amount.Should().Be(2.37m, "R2(1.01 × 2.35) = R2(2.3735)");
    }

    /// <summary>RF-08: Zusatzposition aus «Hinzufügen», ohne Position des Auftrags, Menge 0.</summary>
    [Fact]
    public void Zusatzposition_hat_keine_Position()
    {
        var report = OrderPositionReport.Create(OrderPositionReportId.New(), Order, Task, null, FeedbackTestData.RentItem(), 0m, 12.50m);

        report.PositionId.Should().BeNull();
        report.IsAdditional.Should().BeTrue();
        report.GroupTypeNumber.Should().Be(3);
        report.Amount.Should().Be(0m);
    }

    /// <summary>
    /// Berichtigt F-Rm-12: Das Original speichert eine angehakte Scheinzeile «nicht speichern» mit
    /// Artikel 0. Eine Zeile ohne Artikel gibt es hier nicht; andere Arten als Verkauf und Miete
    /// ebenfalls nicht (RF-08).
    /// </summary>
    [Fact]
    public void Ohne_Artikel_oder_mit_falscher_Art_entsteht_keine_Zeile()
    {
        var noItem = FeedbackTestData.SaleItem() with { ItemId = Guid.Empty };

        Creating(noItem, 1m, 1m).Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.feedback.item_required");
        Creating(FeedbackTestData.ServiceItem(), 1m, 1m).Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(AmortizationRules.ItemTypeInvalidRule);
        Creating(FeedbackTestData.SaleItem() with { ItemNumber = new string('9', 51) }, 1m, 1m).Should().Throw<BusinessRuleViolationException>();
        Creating(FeedbackTestData.SaleItem() with { ItemName = new string('x', 501) }, 1m, 1m).Should().Throw<BusinessRuleViolationException>();
    }

    [Fact]
    public void Menge_und_Preis_liegen_zwischen_0_und_99999999_99()
    {
        Creating(FeedbackTestData.SaleItem(), -0.01m, 1m).Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(AmortizationRules.QuantityInvalidRule);
        Creating(FeedbackTestData.SaleItem(), 100_000_000m, 1m).Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(AmortizationRules.QuantityInvalidRule);
        Creating(FeedbackTestData.SaleItem(), 1m, -0.01m).Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(AmortizationRules.PriceInvalidRule);
        Creating(FeedbackTestData.SaleItem(), 1m, 100_000_000m).Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(AmortizationRules.PriceInvalidRule);

        var report = OrderPositionReport.Create(OrderPositionReportId.New(), Order, Task, null, FeedbackTestData.SaleItem(), 99_999_999.99m, 99_999_999.99m);
        report.Amount.Should().Be(9_999_999_998_000_000.00m);

        report.Invoking(r => r.Change(-1m, 1m)).Should().Throw<BusinessRuleViolationException>();
        report.AmortizedQuantity.Should().Be(99_999_999.99m, "eine abgelehnte Änderung lässt die Zeile unberührt");
    }

    [Fact]
    public void Leere_Ids_werden_abgelehnt()
    {
        var item = FeedbackTestData.SaleItem();

        FluentActions.Invoking(() => OrderPositionReport.Create(OrderPositionReportId.Empty, Order, Task, null, item, 1m, 1m)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => OrderPositionReport.Create(OrderPositionReportId.New(), OrderEntryId.Empty, Task, null, item, 1m, 1m)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => OrderPositionReport.Create(OrderPositionReportId.New(), Order, OrderTaskId.Empty, null, item, 1m, 1m)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => OrderPositionReport.Create(OrderPositionReportId.New(), Order, Task, OrderPositionId.Empty, item, 1m, 1m)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => OrderPositionReport.Create(OrderPositionReportId.New(), Order, Task, null, null!, 1m, 1m)).Should().Throw<ArgumentNullException>();
    }

    /// <summary>
    /// Übernahme (Entwurf 7): Altdaten bleiben, wie sie sind (auch negative Werte und eine heute
    /// andere Art des Artikels); der Betrag wird trotzdem nach RF-10 neu gerechnet (F-Rm-14).
    /// </summary>
    [Fact]
    public void Uebernahme_ist_bei_Altdaten_nachsichtig_und_rechnet_den_Betrag_neu()
    {
        var report = OrderPositionReport.Create(
            OrderPositionReportId.New(), Order, Task, OrderPositionId.New(), FeedbackTestData.ServiceItem(), -2m, 3.50m, legacyId: 55_001);

        report.LegacyId.Should().Be(55_001);
        report.GroupTypeNumber.Should().Be(2);
        report.AmortizedQuantity.Should().Be(-2m);
        report.Amount.Should().Be(-7.00m);

        report.Invoking(r => r.Change(-2m, 3.50m)).Should().Throw<BusinessRuleViolationException>("die Maske speichert keine negative Menge");
    }

    private static Action Creating(OrderPositionItem item, decimal quantity, decimal price) =>
        () => OrderPositionReport.Create(OrderPositionReportId.New(), Order, Task, null, item, quantity, price);
}
