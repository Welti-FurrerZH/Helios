using FluentAssertions;
using Helios.Modules.Quotation.Domain.CalculationTemplates;

namespace Helios.Modules.Quotation.Tests.CalculationTemplates;

/// <summary>
/// Wie die Offerte ein Kalkulationsschema liest (Altsystem: <c>usp_QUOT_NewQuotationCalculation</c>
/// und <c>xsCalculationManager</c>).
/// </summary>
public sealed class QuotationCalculationPlanTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 9, 0, 0, TimeSpan.Zero);

    private static CalculationTemplate NewTemplate() =>
        CalculationTemplate.Create(CalculationTemplateId.New(), "Übersee FCL", 3);

    [Fact]
    public void FromTemplate_ergibt_fuer_ein_leeres_Schema_nur_Profit_und_Total()
    {
        var plan = QuotationCalculationPlan.FromTemplate(NewTemplate());

        plan.Select(line => (line.Kind, line.SortOrder, line.Description)).Should().Equal(
            (CalculationLineKind.Profit, 998, "Profit"),
            (CalculationLineKind.Total, 999, "Total"));
        plan.Should().OnlyContain(line => line.TemplateLineId == null && line.Price == 0m && line.SalesPrice == 0m && !line.IsIncluded);
    }

    [Fact]
    public void FromTemplate_stellt_inkludierte_Zeilen_vor_Profit_und_Total_und_die_uebrigen_dahinter()
    {
        var template = NewTemplate();
        template.AddLine(CalculationTemplateLineId.New(), Lines.Data(30, "Versicherung", isIncluded: false));
        template.AddLine(CalculationTemplateLineId.New(), Lines.Data(20, "Hafengebühr"));
        template.AddLine(CalculationTemplateLineId.New(), Lines.Data(10, "Seefracht"));
        template.AddLine(CalculationTemplateLineId.New(), Lines.Data(5, "Lagerung", isIncluded: false));

        var plan = QuotationCalculationPlan.FromTemplate(template);

        plan.Select(line => (line.Description, line.SortOrder)).Should().Equal(
            ("Seefracht", 10),
            ("Hafengebühr", 20),
            ("Profit", 998),
            ("Total", 999),
            ("Lagerung", 10005),
            ("Versicherung", 10030));
        plan.Select(line => line.SortOrder).Should().BeInAscendingOrder();
    }

    [Fact]
    public void FromTemplate_haelt_auch_die_hoechste_Sortierung_vor_Profit()
    {
        var template = NewTemplate();
        template.AddLine(CalculationTemplateLineId.New(), Lines.Data(CalculationTemplateLine.SortOrderMax, "Letzte Zeile"));

        var plan = QuotationCalculationPlan.FromTemplate(template);

        plan.Select(line => line.Kind).Should().Equal(CalculationLineKind.Cost, CalculationLineKind.Profit, CalculationLineKind.Total);
        plan[0].SortOrder.Should().BeLessThan(QuotationCalculationPlan.ProfitSortOrder);
    }

    [Fact]
    public void FromTemplate_uebernimmt_die_Preise_unveraendert_und_verweist_auf_die_Zeile_des_Schemas()
    {
        var template = NewTemplate();
        var source = template.AddLine(
            CalculationTemplateLineId.New(),
            Lines.Data(10, "Seefracht", price: 1250.1234m, salesPrice: 1499.9999m, calcCode: "m3"));

        var line = QuotationCalculationPlan.FromTemplate(template)[0];

        line.Kind.Should().Be(CalculationLineKind.Cost);
        line.TemplateLineId.Should().Be(source.Id);
        line.Price.Should().Be(1250.1234m);
        line.SalesPrice.Should().Be(1499.9999m);
        line.CalcCode.Should().Be("m3");
        line.IsIncluded.Should().BeTrue();
        line.IsPriceLocked.Should().BeTrue();
    }

    [Fact]
    public void FromTemplate_sperrt_die_Preise_nur_bei_gesetztem_Kennzeichen_Calc()
    {
        var template = NewTemplate();
        template.AddLine(CalculationTemplateLineId.New(), Lines.Data(10, "Seefracht"));

        QuotationCalculationPlan.FromTemplate(template)[0].IsPriceLocked.Should().BeFalse();
    }

    [Fact]
    public void FromTemplate_laesst_geloeschte_Zeilen_weg()
    {
        var template = NewTemplate();
        var removed = template.AddLine(CalculationTemplateLineId.New(), Lines.Data(10, "Seefracht"));
        template.AddLine(CalculationTemplateLineId.New(), Lines.Data(20, "Hafengebühr"));
        template.RemoveLine(removed.Id, Now, "anna");

        var plan = QuotationCalculationPlan.FromTemplate(template);

        plan.Select(line => line.Description).Should().Equal("Hafengebühr", "Profit", "Total");
    }

    [Fact]
    public void FromTemplate_ordnet_Zeilen_gleicher_Sortierung_nach_alter_Nummer()
    {
        var template = NewTemplate();
        template.AddLine(CalculationTemplateLineId.New(), Lines.Data(10, "Zweite"), legacyId: 8);
        template.AddLine(CalculationTemplateLineId.New(), Lines.Data(10, "Erste"), legacyId: 4);

        var plan = QuotationCalculationPlan.FromTemplate(template);

        plan.Take(2).Select(line => line.Description).Should().Equal("Erste", "Zweite");
    }

    [Theory]
    [InlineData(false, false, CalculationCostSource.Manual)]
    [InlineData(true, false, CalculationCostSource.ServicePositions)]
    [InlineData(false, true, CalculationCostSource.SalesPositions)]
    [InlineData(true, true, CalculationCostSource.SalesPositions)]
    public void CostSourceOf_laesst_Verkauf_vor_Dienstleistung_gelten(bool isServiceItem, bool isSalesItem, CalculationCostSource expected)
    {
        QuotationCalculationPlan.CostSourceOf(isServiceItem, isSalesItem).Should().Be(expected);

        var template = NewTemplate();
        template.AddLine(
            CalculationTemplateLineId.New(),
            Lines.Data(1, "Zeile", isServiceItem: isServiceItem, isSalesItem: isSalesItem));
        QuotationCalculationPlan.FromTemplate(template)[0].CostSource.Should().Be(expected);
    }

    [Theory]
    [InlineData(0, true, 0)]
    [InlineData(997, true, 997)]
    [InlineData(0, false, 10000)]
    [InlineData(997, false, 10997)]
    public void SortOrderFor_verschiebt_nicht_inkludierte_Zeilen_um_10000(int templateSortOrder, bool isIncluded, int expected)
    {
        QuotationCalculationPlan.SortOrderFor(templateSortOrder, isIncluded).Should().Be(expected);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(998)]
    public void SortOrderFor_lehnt_eine_Sortierung_ausserhalb_des_Schemas_ab(int templateSortOrder)
    {
        var act = () => QuotationCalculationPlan.SortOrderFor(templateSortOrder, true);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(10, false, 10010)] // zählt nicht mehr: hinter das Total
    [InlineData(10010, true, 10)] // zählt wieder: zurück davor
    [InlineData(10, true, 10)] // steht schon richtig
    [InlineData(10010, false, 10010)] // steht schon richtig
    [InlineData(998, false, 998)] // «Profit» bleibt
    [InlineData(999, true, 999)] // «Total» bleibt
    [InlineData(1000, true, -9000)] // von Hand ergänzte Zeile: wie im Altsystem zuoberst
    public void SortOrderAfterToggle_verschiebt_die_Zeile_um_10000(int sortOrder, bool isIncluded, int expected)
    {
        QuotationCalculationPlan.SortOrderAfterToggle(sortOrder, isIncluded).Should().Be(expected);
    }

    [Fact]
    public void SortOrderAfterToggle_hebt_sich_bei_zweimaligem_Umschalten_auf()
    {
        var moved = QuotationCalculationPlan.SortOrderAfterToggle(42, isIncluded: false);

        QuotationCalculationPlan.SortOrderAfterToggle(moved, isIncluded: true).Should().Be(42);
    }
}
