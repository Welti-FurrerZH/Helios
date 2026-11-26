using FluentAssertions;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Tests.Domain;

public sealed class OrderEntryTests
{
    [Fact]
    public void Create_setzt_Vorgaben_und_normalisiert_Eingaben()
    {
        var dossier = Guid.NewGuid();
        var order = OrderEntry.Create(
            OrderEntryId.New(),
            300_001,
            new OrderOrigin { DepartmentId = OrderTestData.Department, BranchId = Guid.Empty, DossierId = dossier, Language = " FR " },
            OrderTestData.Header() with
            {
                Title = "  Umzug Muster  ",
                CustomerAddressId = Guid.Empty,
                InternalNotes = "Zeile 1\r\nZeile 2\r\n",
                TextIntroduction = "<b>Guten Tag</b>",
            },
            legacyId: 4711);

        order.Number.Should().Be(300_001);
        order.Status.Should().Be(15, "ein neuer Auftrag ist «erfasst»");
        order.DepartmentId.Should().Be(OrderTestData.Department);
        order.BranchId.Should().BeNull("eine leere Id heisst «keine Sparte»");
        order.DossierId.Should().Be(dossier);
        order.QuotationVersion.Should().Be(1);
        order.Language.Should().Be("fr");
        order.ExchangeRate.Should().Be(1m);
        order.Title.Should().Be("Umzug Muster");
        order.CustomerAddressId.Should().BeNull();
        order.InternalNotes.Should().Be("Zeile 1\nZeile 2");
        order.TextIntroduction.Should().Be("<p><strong>Guten Tag</strong></p>", "formatierte Texte werden beim Speichern geprüft");
        order.TextRemarks.Should().BeEmpty();
        order.LegacyId.Should().Be(4711);
        order.IsDeleted.Should().BeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Create_verlangt_eine_positive_Nummer(int number)
    {
        var act = () => OrderEntry.Create(OrderEntryId.New(), number, OrderTestData.Origin(), OrderTestData.Header());

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.order.number_invalid");
    }

    [Fact]
    public void Create_verlangt_Bereich_und_Auftragsdatum()
    {
        var noDepartment = () => OrderEntry.Create(OrderEntryId.New(), 1, new OrderOrigin { DepartmentId = Guid.Empty }, OrderTestData.Header());
        var noDate = () => OrderTestData.Order(OrderTestData.Header() with { OrderDate = default });

        noDepartment.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.order.department_required");
        noDate.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.order.order_date_required");
    }

    [Fact]
    public void Create_lehnt_den_Auftrag_als_eigenen_Hauptauftrag_ab()
    {
        var id = OrderEntryId.New();
        var act = () => OrderEntry.Create(id, 1, OrderTestData.Origin() with { ParentOrderId = id }, OrderTestData.Header());

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.order.parent_invalid");
    }

    [Theory]
    [InlineData("es")]
    [InlineData("deutsch")]
    public void Create_lehnt_eine_unbekannte_Sprache_ab(string language)
    {
        var act = () => OrderTestData.Order(origin: OrderTestData.Origin() with { Language = language });

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.order.language_invalid");
    }

    [Fact]
    public void Ohne_Fremdwaehrung_ist_der_Kurs_immer_1()
    {
        var withoutCurrency = () => OrderTestData.Order(origin: OrderTestData.Origin() with { ExchangeRate = 0.9345m });
        var order = OrderTestData.Order();

        withoutCurrency.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.order.exchange_rate_without_currency");
        order.Invoking(o => o.SetExchangeRate(1.1m))
            .Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.order.exchange_rate_without_currency");
    }

    [Fact]
    public void Kurs_mit_Fremdwaehrung_wird_auf_sechs_Stellen_gerundet_und_faellt_ohne_Waehrung_auf_1()
    {
        var order = OrderTestData.Order(OrderTestData.Header() with { CurrencyId = OrderTestData.Currency });

        order.SetExchangeRate(0.93454449m);
        order.ExchangeRate.Should().Be(0.934544m);
        order.HasForeignCurrency.Should().BeTrue();

        order.Update(order.ToData() with { CurrencyId = null });
        order.ExchangeRate.Should().Be(1m, "ohne Fremdwährung gilt Kurs 1 (RK-11)");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Kurs_muss_positiv_sein(double rate)
    {
        var order = OrderTestData.Order(OrderTestData.Header() with { CurrencyId = OrderTestData.Currency });

        order.Invoking(o => o.SetExchangeRate((decimal)rate))
            .Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.order.exchange_rate_invalid");
    }

    [Fact]
    public void Ohne_Besichtigung_wird_das_Besichtigungsdatum_geleert()
    {
        var survey = new DateOnly(2026, 11, 30);
        var order = OrderTestData.Order(OrderTestData.Header() with { IsVisitRequired = true, SurveyDate = survey });
        order.SurveyDate.Should().Be(survey);

        order.Update(order.ToData() with { IsVisitRequired = false });

        order.SurveyDate.Should().BeNull();
    }

    [Fact]
    public void Ohne_Pauschal_Modus_gibt_es_keinen_Pauschalbetrag()
    {
        var flat = OrderTestData.Order(OrderTestData.Header() with { IsFlatRate = true, FlatTotal = 5000.005m, FlatTotalForeign = 5350.45m });
        var notFlat = OrderTestData.Order(OrderTestData.Header() with { IsFlatRate = false, FlatTotal = 5000m });

        flat.FlatTotal.Should().Be(5000.01m, "Geld wird kaufmännisch auf zwei Stellen gerundet");
        flat.FlatTotalForeign.Should().Be(5350.45m);
        notFlat.FlatTotal.Should().Be(0m);
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(100.01)]
    public void Rabatt_liegt_zwischen_0_und_100(double percent)
    {
        var act = () => OrderTestData.Order(OrderTestData.Header() with { Discount3Percent = (decimal)percent });

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.order.discount_invalid");
    }

    [Fact]
    public void Eine_abgelehnte_Aenderung_laesst_den_Kopf_unberuehrt()
    {
        var order = OrderTestData.Order();
        var before = order.ToData();

        order.Invoking(o => o.Update(before with { Title = "Neu", CustomerReference = new string('x', 101) }))
            .Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.order.customer_reference_too_long");

        order.ToData().Should().Be(before);
    }

    [Fact]
    public void ToData_ergibt_beim_Anlegen_dieselben_Angaben()
    {
        var order = OrderTestData.Order(OrderTestData.Header() with
        {
            CurrencyId = OrderTestData.Currency,
            DiscountPercent = 10m,
            Discount2Percent = 5m,
            TextFreight = "<p>Klavier</p>",
            ReachableFrom = new TimeOnly(8, 0),
        });

        var copy = OrderEntry.Create(OrderEntryId.New(), 300_002, OrderTestData.Origin(), order.ToData());

        copy.ToData().Should().Be(order.ToData());
    }

    [Fact]
    public void Status_steigt_beim_Anheben_nie_ab()
    {
        var order = OrderTestData.Order();

        order.RaiseStatus(30);
        order.RaiseStatus(25);

        order.Status.Should().Be(30);
    }

    [Fact]
    public void Ruecksetzen_nur_auf_15_oder_30_und_nie_nach_oben()
    {
        var order = OrderTestData.Order();
        order.RaiseStatus(35);

        order.ResetStatus(30);
        order.Status.Should().Be(30);

        order.ResetStatus(15);
        order.Status.Should().Be(15);

        order.ResetStatus(30);
        order.Status.Should().Be(15, "eine Rücksetzung hebt nie an");

        order.Invoking(o => o.ResetStatus(25))
            .Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.order.status_reset_invalid");
    }

    [Fact]
    public void MoveToDossier_ist_wiederholbar_und_verlangt_ein_Ziel()
    {
        var order = OrderTestData.Order();
        var dossier = Guid.NewGuid();

        order.MoveToDossier(dossier);
        order.MoveToDossier(dossier);

        order.DossierId.Should().Be(dossier);
        order.Invoking(o => o.MoveToDossier(Guid.Empty))
            .Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.order.dossier_required");
    }

    [Fact]
    public void Die_Datenuebernahme_gibt_den_Status_des_Altsystems_mit()
    {
        var order = OrderTestData.Order(origin: OrderTestData.Origin() with { Status = 45, QuotationId = Guid.NewGuid(), QuotationVersion = 3 });

        order.Status.Should().Be(45);
        order.QuotationVersion.Should().Be(3);
    }
}
