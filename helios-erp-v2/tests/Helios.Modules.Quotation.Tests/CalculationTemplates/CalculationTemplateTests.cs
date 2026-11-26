using FluentAssertions;
using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Quotation.Tests.CalculationTemplates;

public sealed class CalculationTemplateTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 9, 0, 0, TimeSpan.Zero);

    private static CalculationTemplate NewTemplate(string name = "Übersee FCL", int carrierTypeNumber = 3) =>
        CalculationTemplate.Create(CalculationTemplateId.New(), name, carrierTypeNumber);

    // ---- Schema ----------------------------------------------------------

    [Fact]
    public void Create_uebernimmt_die_Angaben_und_schneidet_Leerraum_ab()
    {
        var template = CalculationTemplate.Create(CalculationTemplateId.New(), "  Übersee FCL  ", 3, legacyId: 7);

        template.Name.Should().Be("Übersee FCL");
        template.CarrierTypeNumber.Should().Be(3);
        template.LegacyId.Should().Be(7);
        template.Revision.Should().Be(0);
        template.Lines.Should().BeEmpty();
    }

    [Fact]
    public void Create_lehnt_eine_leere_Id_ab()
    {
        var act = () => CalculationTemplate.Create(CalculationTemplateId.Empty, "Schema", 0);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_erlaubt_eine_leere_Bezeichnung_fuer_Altdaten()
    {
        var template = CalculationTemplate.Create(CalculationTemplateId.New(), null, 0);

        template.Name.Should().BeEmpty();
    }

    [Fact]
    public void Create_lehnt_eine_zu_lange_Bezeichnung_ab()
    {
        var act = () => NewTemplate(new string('a', CalculationTemplate.NameMaxLength + 1));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("quotation.calculation_template.name_too_long");
    }

    [Fact]
    public void Create_lehnt_einen_negativen_Verkehrstraeger_ab()
    {
        var act = () => NewTemplate(carrierTypeNumber: -1);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("quotation.calculation_template.carrier_type_invalid");
    }

    [Fact]
    public void Change_aendert_die_Angaben_und_zaehlt_die_Revision()
    {
        var template = NewTemplate();

        template.Change("Luftfracht", 6);

        template.Name.Should().Be("Luftfracht");
        template.CarrierTypeNumber.Should().Be(6);
        template.Revision.Should().Be(1);
    }

    [Fact]
    public void Change_laesst_das_Schema_bei_einer_abgelehnten_Angabe_unberuehrt()
    {
        var template = NewTemplate();

        var act = () => template.Change("Luftfracht", -5);

        act.Should().Throw<BusinessRuleViolationException>();
        template.Name.Should().Be("Übersee FCL");
        template.CarrierTypeNumber.Should().Be(3);
        template.Revision.Should().Be(0);
    }

    [Theory]
    [InlineData(0, 3, true)]
    [InlineData(3, 3, true)]
    [InlineData(2, 3, false)]
    public void AppliesTo_gilt_fuer_den_eigenen_Verkehrstraeger_und_fuer_alle(int own, int asked, bool expected)
    {
        NewTemplate(carrierTypeNumber: own).AppliesTo(asked).Should().Be(expected);
    }

    // ---- Zeilen ----------------------------------------------------------

    [Fact]
    public void AddLine_uebernimmt_die_Angaben()
    {
        var template = NewTemplate();

        var line = template.AddLine(
            CalculationTemplateLineId.New(),
            new CalculationTemplateLineData(10, "  Seefracht  ", true, false, true, 1250.5m, 1500.1234m, " X "),
            legacyId: 41);

        line.SortOrder.Should().Be(10);
        line.Description.Should().Be("Seefracht");
        line.IsServiceItem.Should().BeTrue();
        line.IsSalesItem.Should().BeFalse();
        line.IsIncluded.Should().BeTrue();
        line.Price.Should().Be(1250.5m);
        line.SalesPrice.Should().Be(1500.1234m);
        line.CalcCode.Should().Be("X");
        line.LegacyId.Should().Be(41);
        template.Revision.Should().Be(1);
    }

    [Fact]
    public void AddLine_lehnt_dieselbe_Id_zweimal_ab()
    {
        var template = NewTemplate();
        var id = CalculationTemplateLineId.New();
        template.AddLine(id, Lines.Data(1, "Seefracht"));

        var act = () => template.AddLine(id, Lines.Data(2, "Hafengebühr"));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("quotation.calculation_template.line_duplicate");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(998)]
    [InlineData(999)]
    public void AddLine_lehnt_eine_Sortierung_ausserhalb_von_0_bis_997_ab(int sortOrder)
    {
        var template = NewTemplate();

        var act = () => template.AddLine(CalculationTemplateLineId.New(), Lines.Data(sortOrder, "Seefracht"));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("quotation.calculation_template.line_sort_order_out_of_range");
        template.Lines.Should().BeEmpty();
    }

    [Fact]
    public void AddLine_erlaubt_die_Sortierung_997()
    {
        var template = NewTemplate();

        var line = template.AddLine(CalculationTemplateLineId.New(), Lines.Data(CalculationTemplateLine.SortOrderMax, "Seefracht"));

        line.SortOrder.Should().Be(997);
    }

    [Fact]
    public void AddLine_lehnt_einen_Preis_mit_mehr_als_vier_Nachkommastellen_ab()
    {
        var template = NewTemplate();

        var act = () => template.AddLine(CalculationTemplateLineId.New(), Lines.Data(1, "Seefracht", price: 1.23456m));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("quotation.calculation_template.line_price_invalid");
    }

    [Fact]
    public void AddLine_lehnt_einen_zu_grossen_Preis_VK_ab()
    {
        var template = NewTemplate();

        var act = () => template.AddLine(
            CalculationTemplateLineId.New(),
            Lines.Data(1, "Seefracht", salesPrice: CalculationTemplateLine.PriceMax + 1m));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("quotation.calculation_template.line_sales_price_invalid");
    }

    [Fact]
    public void AddLine_erlaubt_einen_negativen_Preis()
    {
        var template = NewTemplate();

        var line = template.AddLine(CalculationTemplateLineId.New(), Lines.Data(1, "Rückvergütung", price: -50m));

        line.Price.Should().Be(-50m);
    }

    [Fact]
    public void AddLine_lehnt_eine_zu_lange_Bezeichnung_und_ein_zu_langes_Kennzeichen_ab()
    {
        var template = NewTemplate();

        var description = () => template.AddLine(
            CalculationTemplateLineId.New(),
            Lines.Data(1, new string('a', CalculationTemplateLine.DescriptionMaxLength + 1)));
        var calcCode = () => template.AddLine(
            CalculationTemplateLineId.New(),
            Lines.Data(1, "Seefracht", calcCode: new string('c', CalculationTemplateLine.CalcCodeMaxLength + 1)));

        description.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("quotation.calculation_template.line_description_too_long");
        calcCode.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("quotation.calculation_template.line_calc_code_too_long");
    }

    [Fact]
    public void ChangeLine_aendert_die_Zeile_und_laesst_sie_bei_einer_abgelehnten_Angabe_unberuehrt()
    {
        var template = NewTemplate();
        var line = template.AddLine(CalculationTemplateLineId.New(), Lines.Data(1, "Seefracht", price: 10m));

        template.ChangeLine(line.Id, Lines.Data(2, "Seefracht neu", isIncluded: false, price: 12m));
        var act = () => template.ChangeLine(line.Id, Lines.Data(5000, "Abgelehnt"));

        act.Should().Throw<BusinessRuleViolationException>();
        line.SortOrder.Should().Be(2);
        line.Description.Should().Be("Seefracht neu");
        line.IsIncluded.Should().BeFalse();
        line.Price.Should().Be(12m);
    }

    [Fact]
    public void ChangeLine_meldet_eine_unbekannte_Zeile()
    {
        var template = NewTemplate();

        var act = () => template.ChangeLine(CalculationTemplateLineId.New(), Lines.Data(1, "Seefracht"));

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("quotation.calculation_template.line_not_found");
    }

    [Fact]
    public void RemoveLine_behaelt_die_Zeile_als_Historie_und_zeigt_sie_nicht_mehr()
    {
        var template = NewTemplate();
        var first = template.AddLine(CalculationTemplateLineId.New(), Lines.Data(1, "Seefracht"));
        var second = template.AddLine(CalculationTemplateLineId.New(), Lines.Data(2, "Hafengebühr"));

        template.RemoveLine(first.Id, Now, "anna");

        first.IsDeleted.Should().BeTrue();
        first.DeletedAt.Should().Be(Now);
        first.DeletedBy.Should().Be("anna");
        template.Lines.Should().HaveCount(2);
        template.ActiveLines.Should().ContainSingle().Which.Should().BeSameAs(second);

        var again = () => template.RemoveLine(first.Id, Now, "anna");
        again.Should().Throw<BusinessRuleViolationException>();
    }

    [Fact]
    public void RemoveAllLines_loescht_jede_Zeile()
    {
        var template = NewTemplate();
        template.AddLine(CalculationTemplateLineId.New(), Lines.Data(1, "Seefracht"));
        template.AddLine(CalculationTemplateLineId.New(), Lines.Data(2, "Hafengebühr"));

        template.RemoveAllLines(Now, "anna");

        template.ActiveLines.Should().BeEmpty();
        template.Lines.Should().OnlyContain(line => line.IsDeleted);
    }

    [Fact]
    public void ActiveLines_ordnet_nach_Sortierung_und_bei_Gleichstand_nach_alter_Nummer()
    {
        var template = NewTemplate();
        template.AddLine(CalculationTemplateLineId.New(), Lines.Data(5, "C"), legacyId: 30);
        template.AddLine(CalculationTemplateLineId.New(), Lines.Data(5, "B"), legacyId: 20);
        template.AddLine(CalculationTemplateLineId.New(), Lines.Data(5, "D"));
        template.AddLine(CalculationTemplateLineId.New(), Lines.Data(1, "A"), legacyId: 99);

        template.ActiveLines.Select(line => line.Description).Should().Equal("A", "B", "C", "D");
    }

    [Fact]
    public void ToData_gibt_die_Angaben_der_Zeile_zurueck()
    {
        var template = NewTemplate();
        var data = new CalculationTemplateLineData(3, "Seefracht", false, true, true, 10m, 12.5m, "X");

        var line = template.AddLine(CalculationTemplateLineId.New(), data);

        line.ToData().Should().Be(data);
    }
}
