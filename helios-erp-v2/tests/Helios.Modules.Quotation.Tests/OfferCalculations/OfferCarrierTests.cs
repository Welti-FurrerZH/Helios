using FluentAssertions;
using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Modules.Quotation.Domain.OfferCalculations;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Quotation.Tests.OfferCalculations;

/// <summary>Regeln des Verkehrsträgers und seiner Kalkulation (Offerte-Entwurf 3.5, 4.7).</summary>
public sealed class OfferCarrierTests
{
    private static readonly OfferId Offer = OfferId.New();

    private static CalculationTemplate Template()
    {
        var template = CalculationTemplate.Create(CalculationTemplateId.New(), "Übersee FCL", 3);
        template.AddLine(CalculationTemplateLineId.New(), new CalculationTemplateLineData(1, "Seefracht", false, false, true, 1200m, 0m, "m3"));
        template.AddLine(CalculationTemplateLineId.New(), new CalculationTemplateLineData(2, "Packen", true, false, true, 0m, 0m, null));
        template.AddLine(CalculationTemplateLineId.New(), new CalculationTemplateLineData(3, "Versicherung", false, false, false, 50m, 80m, null));
        return template;
    }

    private static OfferCarrier WithTemplate()
    {
        var carrier = Carriers.Active(Offer);
        carrier.AddCalculation(QuotationCalculationPlan.FromTemplate(Template()));
        return carrier;
    }

    private static void Recalculate(OfferCarrier carrier, IReadOnlyDictionary<Guid, decimal?>? vat = null, IReadOnlyDictionary<OfferStageId, StagePositionTotals>? positions = null) =>
        carrier.Recalculate(new OfferCalculationContext(vat ?? new Dictionary<Guid, decimal?>(), positions));

    private static string RuleOf(Action action) =>
        action.Should().Throw<BusinessRuleViolationException>().Which.Rule;

    // ---- Angaben ---------------------------------------------------------------

    [Fact]
    public void Neuer_Verkehrstraeger_ist_wie_im_Original_nicht_aktiv_und_wird_nicht_gedruckt()
    {
        var data = OfferCarrierData.New(2);

        data.IsActive.Should().BeFalse();
        data.IsPrint.Should().BeFalse();
        data.SortOrder.Should().Be(2);
    }

    [Fact]
    public void Masse_duerfen_nicht_negativ_sein_und_Texte_nicht_zu_lang()
    {
        RuleOf(() => OfferCarrier.Create(OfferCarrierId.New(), Offer, Carriers.Data() with { VolumeM3 = -1m }))
            .Should().Be("quotation.offer_carrier.measure_invalid");
        RuleOf(() => OfferCarrier.Create(OfferCarrierId.New(), Offer, Carriers.Data() with { WeightKg = 1.234m }))
            .Should().Be("quotation.offer_carrier.measure_invalid");
        RuleOf(() => OfferCarrier.Create(OfferCarrierId.New(), Offer, Carriers.Data() with { EtsCity = new string('x', 256) }))
            .Should().Be("quotation.offer_carrier.text_too_long");
        RuleOf(() => OfferCarrier.Create(OfferCarrierId.New(), Offer, Carriers.Data() with { CollisCount = -1 }))
            .Should().Be("quotation.offer_carrier.count_invalid");
    }

    [Fact]
    public void Kontaktperson_der_Reederei_faellt_ohne_Reederei_weg()
    {
        var carrier = OfferCarrier.Create(OfferCarrierId.New(), Offer, Carriers.Data() with { ShippingContactId = Guid.NewGuid() });

        carrier.ShippingContactId.Should().BeNull();
    }

    // ---- Sperre ------------------------------------------------------------------

    [Fact]
    public void Nicht_aktiver_Verkehrstraeger_sperrt_die_Kalkulation()
    {
        var carrier = OfferCarrier.Create(OfferCarrierId.New(), Offer, Carriers.Data(isActive: false));

        RuleOf(() => carrier.AddLine(OfferCalculationLineData.Empty)).Should().Be("quotation.offer_calculation.inactive");
        RuleOf(() => carrier.AddCalculation(QuotationCalculationPlan.FromTemplate(Template()))).Should().Be("quotation.offer_calculation.inactive");
        carrier.IsCalculationLocked.Should().BeTrue();
    }

    [Fact]
    public void Genehmigter_Verkehrstraeger_sperrt_die_Kalkulation_aber_nicht_seine_Angaben()
    {
        var carrier = WithTemplate();
        var line = carrier.Lines[0];
        carrier.SetApproval(true, Guid.NewGuid(), DateTimeOffset.UnixEpoch);

        RuleOf(() => carrier.ChangeLine(line.Id, Carriers.Line(quantity: 2m))).Should().Be("quotation.offer_calculation.approved");
        RuleOf(() => carrier.RemoveLine(line.Id, DateTimeOffset.UnixEpoch, "anna")).Should().Be("quotation.offer_calculation.approved");
        RuleOf(() => carrier.SetMarginOverride(MarginOverrideKind.Percent, 10m)).Should().Be("quotation.offer_calculation.approved");

        carrier.Change(carrier.ToData() with { Description = "geändert" });
        carrier.Description.Should().Be("geändert");
    }

    [Fact]
    public void Freigabe_haelt_Benutzer_und_Zeitpunkt_fest_und_Aufheben_loescht_sie()
    {
        var carrier = WithTemplate();
        var user = Guid.NewGuid();
        var at = new DateTimeOffset(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);

        carrier.SetApproval(true, user, at);
        carrier.IsApproved.Should().BeTrue();
        carrier.ApprovedByUserId.Should().Be(user);
        carrier.ApprovedAt.Should().Be(at);

        carrier.SetApproval(false, user, at);
        carrier.IsApproved.Should().BeFalse();
        carrier.ApprovedByUserId.Should().BeNull();
        carrier.ApprovedAt.Should().BeNull();
    }

    // ---- Schema und Zeilen ----------------------------------------------------------

    [Fact]
    public void Schema_legt_inkludierte_Zeilen_Profit_Total_und_Zusaetze_in_dieser_Reihenfolge_an()
    {
        var carrier = WithTemplate();

        carrier.Lines.Select(line => line.Description).Should().Equal("Seefracht", "Packen", "Profit", "Total", "Versicherung");
        carrier.Lines.Select(line => line.SortOrder).Should().Equal(1, 2, 998, 999, 10_003);
        carrier.Lines[0].IsPriceLocked.Should().BeTrue();
        carrier.Lines[0].Price.Should().Be(1200m);
        carrier.Lines[1].CostSource.Should().Be(CalculationCostSource.ServicePositions);
        carrier.Lines[4].IsIncluded.Should().BeFalse();
        carrier.Lines[0].TemplateLineId.Should().NotBeNull();
    }

    [Fact]
    public void Schema_nur_fuer_einen_Verkehrstraeger_ohne_Zeilen()
    {
        var carrier = WithTemplate();

        RuleOf(() => carrier.AddCalculation(QuotationCalculationPlan.FromTemplate(Template())))
            .Should().Be("quotation.offer_calculation.already_present");
    }

    [Fact]
    public void Nach_dem_Loeschen_aller_Zeilen_laesst_sich_wieder_ein_Schema_hinzufuegen()
    {
        var carrier = WithTemplate();
        foreach (var line in carrier.Lines)
        {
            carrier.RemoveLine(line.Id, DateTimeOffset.UnixEpoch, "anna");
        }

        carrier.AddCalculation(QuotationCalculationPlan.FromTemplate(Template()));

        carrier.Lines.Should().HaveCount(5);
        carrier.AllLines.Should().HaveCount(10);
    }

    [Fact]
    public void Neue_Zeile_steht_hinter_allen_und_ist_nicht_inkludiert()
    {
        var carrier = WithTemplate();

        var line = carrier.AddLine(OfferCalculationLineData.Empty);

        line.SortOrder.Should().Be(10_004);
        line.IsIncluded.Should().BeFalse();
        line.Kind.Should().Be(CalculationLineKind.Cost);
        line.CostSource.Should().Be(CalculationCostSource.Manual);
        carrier.Lines[^1].Should().BeSameAs(line);
    }

    [Fact]
    public void Neue_Zeile_in_einem_leeren_Verkehrstraeger_beginnt_bei_eins()
    {
        var carrier = Carriers.Active(Offer);

        carrier.AddLine(OfferCalculationLineData.Empty).SortOrder.Should().Be(1);
    }

    [Fact]
    public void Inkludiert_umschalten_verschiebt_die_Zeile_hinter_das_Total_und_zurueck()
    {
        var carrier = WithTemplate();
        var line = carrier.Lines[0];

        carrier.ChangeLine(line.Id, Carriers.Line(price: 1200m, calcCode: "m3", isIncluded: false));
        line.SortOrder.Should().Be(10_001);

        carrier.ChangeLine(line.Id, Carriers.Line(price: 1200m, calcCode: "m3", isIncluded: true));
        line.SortOrder.Should().Be(1);
    }

    [Fact]
    public void Preise_einer_Zeile_mit_Calc_sind_gesperrt()
    {
        var carrier = WithTemplate();
        var line = carrier.Lines[0];

        RuleOf(() => carrier.ChangeLine(line.Id, Carriers.Line(price: 1300m, calcCode: "m3")))
            .Should().Be("quotation.offer_calculation.price_locked");
        RuleOf(() => carrier.ChangeLine(line.Id, Carriers.Line(price: 1200m, salesPrice: 5m, calcCode: "m3")))
            .Should().Be("quotation.offer_calculation.price_locked");

        carrier.ChangeLine(line.Id, Carriers.Line(quantity: 40m, price: 1200m, calcCode: "m3"));
        line.Quantity.Should().Be(40m);

        // Wer «Calc» leert, gibt die Preise frei.
        carrier.ChangeLine(line.Id, Carriers.Line(quantity: 40m, price: 1300m, calcCode: ""));
        line.Price.Should().Be(1300m);
    }

    [Fact]
    public void An_Profit_und_Total_gilt_nur_die_Beschreibung()
    {
        var carrier = WithTemplate();
        var total = carrier.Lines.Single(line => line.Kind == CalculationLineKind.Total);

        carrier.ChangeLine(total.Id, Carriers.Line(quantity: 5m, price: 100m, description: "Total Seefracht"));

        total.Description.Should().Be("Total Seefracht");
        total.Quantity.Should().Be(0m);
        total.Price.Should().Be(0m);
    }

    [Fact]
    public void Marge_in_Prozent_zaehlt_nur_als_Handwert()
    {
        var carrier = Carriers.Active(Offer);
        var line = carrier.AddLine(Carriers.Line(quantity: 2m, price: 100m, salesPrice: 120m, marginPercent: 20m, isMarginPercentManual: false));

        Recalculate(carrier);
        Recalculate(carrier);

        line.SalesAmount.Should().Be(240m);
        line.MarginPercent.Should().Be(20m);
        line.IsMarginPercentManual.Should().BeFalse();
    }

    [Fact]
    public void Etappen_lassen_sich_nur_Zeilen_aus_Positionen_zuordnen()
    {
        var carrier = WithTemplate();
        var manual = carrier.Lines[0];

        RuleOf(() => carrier.SetLineStages(manual.Id, [OfferStageId.New()]))
            .Should().Be("quotation.offer_calculation.stages_not_applicable");
    }

    // ---- Rechnung --------------------------------------------------------------------

    [Fact]
    public void Rechnung_fuellt_Zeilen_aus_Positionen_Total_Profit_und_den_Verkehrstraeger()
    {
        var vat = Guid.NewGuid();
        var stageA = OfferStageId.New();
        var stageB = OfferStageId.New();
        var carrier = WithTemplate();
        var freight = carrier.Lines[0];
        var packing = carrier.Lines[1];
        var insurance = carrier.Lines[4];

        carrier.ChangeLine(freight.Id, Carriers.Line(quantity: 2m, price: 1200m, calcCode: "m3", marginPercent: 10m, isMarginPercentManual: true, vatCodeId: vat));
        carrier.SetLineStages(packing.Id, [stageA, stageB]);
        carrier.ChangeLine(insurance.Id, Carriers.Line(quantity: 1m, price: 50m, salesPrice: 80m, isIncluded: false));

        Recalculate(
            carrier,
            new Dictionary<Guid, decimal?> { [vat] = 8.1m },
            new Dictionary<OfferStageId, StagePositionTotals>
            {
                [stageA] = new(598.50m, 999m),
                [stageB] = new(101.50m, 1m),
                [OfferStageId.New()] = new(5000m, 5000m),
            });

        freight.Amount.Should().Be(2400m);
        freight.MarginAmount.Should().Be(240m);
        freight.SalesAmount.Should().Be(2640m);
        freight.VatAmount.Should().Be(213.84m);
        freight.VatRatePercent.Should().Be(8.1m);
        packing.Amount.Should().Be(700m);   // nur Dienstleistung der beiden Etappen
        insurance.SalesAmount.Should().Be(80m);

        var total = carrier.Lines.Single(line => line.Kind == CalculationLineKind.Total);
        total.Amount.Should().Be(3100m);
        total.MarginAmount.Should().Be(240m);
        total.SalesAmount.Should().Be(3340m);
        total.VatAmount.Should().Be(213.84m);
        carrier.Lines.Single(line => line.Kind == CalculationLineKind.Profit).MarginAmount.Should().Be(0m);

        carrier.CostAmount.Should().Be(3100m);
        carrier.SalesAmount.Should().Be(3340m);
        carrier.ExtrasSalesAmount.Should().Be(80m);
        carrier.VatAmount.Should().Be(213.84m);
        carrier.ApprovalAmount.Should().Be(3420m);
    }

    [Fact]
    public void Zeile_aus_Positionen_ohne_Etappe_hat_Betrag_null_und_ohne_bekannte_Summen_den_gespeicherten()
    {
        var carrier = WithTemplate();
        var packing = carrier.Lines[1];

        Recalculate(carrier, positions: new Dictionary<OfferStageId, StagePositionTotals>());
        packing.Amount.Should().Be(0m);

        var stage = OfferStageId.New();
        carrier.SetLineStages(packing.Id, [stage]);
        Recalculate(carrier, positions: new Dictionary<OfferStageId, StagePositionTotals> { [stage] = new(300m, 0m) });
        packing.Amount.Should().Be(300m);

        Recalculate(carrier, positions: null);
        packing.Amount.Should().Be(300m);
    }

    [Fact]
    public void Etappe_loeschen_entfernt_die_Zuordnung()
    {
        var carrier = WithTemplate();
        var packing = carrier.Lines[1];
        var stage = OfferStageId.New();
        carrier.SetLineStages(packing.Id, [stage]);
        var revision = carrier.Totals.Revision;

        carrier.RemoveStage(stage).Should().BeTrue();
        carrier.RemoveStage(stage).Should().BeFalse();

        packing.Stages.Should().BeEmpty();
        carrier.Totals.Revision.Should().Be(revision + 1);
    }

    [Fact]
    public void Handwert_am_Total_steht_in_Profit_und_Total_und_null_hebt_ihn_auf()
    {
        var carrier = Carriers.Active(Offer);
        carrier.AddCalculation(QuotationCalculationPlan.FromTemplate(CalculationTemplate.Create(CalculationTemplateId.New(), "leer", 0)));
        carrier.AddLine(Carriers.Line(quantity: 1m, price: 1000m, isIncluded: true));

        carrier.SetMarginOverride(MarginOverrideKind.Percent, 12.5m);
        Recalculate(carrier);

        var total = carrier.Lines.Single(line => line.Kind == CalculationLineKind.Total);
        var profit = carrier.Lines.Single(line => line.Kind == CalculationLineKind.Profit);
        carrier.SalesAmount.Should().Be(1125m);
        total.MarginAmount.Should().Be(125m);
        total.IsMarginPercentManual.Should().BeTrue();
        profit.MarginAmount.Should().Be(125m);

        carrier.SetMarginOverride(MarginOverrideKind.SalesAmount, 0m);
        Recalculate(carrier);

        carrier.Totals.MarginOverrideKind.Should().Be(MarginOverrideKind.None);
        carrier.SalesAmount.Should().Be(1000m);
        profit.MarginAmount.Should().Be(0m);
        total.IsMarginPercentManual.Should().BeFalse();
    }

    [Fact]
    public void Zu_grosse_Betraege_werden_abgelehnt_statt_beim_Speichern_zu_scheitern()
    {
        var carrier = Carriers.Active(Offer);
        carrier.AddLine(Carriers.Line(quantity: OfferCalculationLimits.QuantityMax, price: OfferCalculationLimits.PriceMax));

        RuleOf(() => Recalculate(carrier)).Should().Be("quotation.offer_calculation.amount_out_of_range");
    }

    // ---- Kopien -----------------------------------------------------------------------

    [Fact]
    public void Kopie_fuer_eine_kopierte_Offerte_hat_keine_Zeilen_Summen_null_und_druckt_nicht()
    {
        var carrier = WithTemplate();
        carrier.Change(carrier.ToData() with { IsPrint = true, VolumeM3 = 42.5m });
        Recalculate(carrier);
        carrier.SetApproval(true, Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        var target = OfferId.New();

        var copy = carrier.CopyForOffer(OfferCarrierId.New(), target);

        copy.OfferId.Should().Be(target);
        copy.Lines.Should().BeEmpty();
        copy.IsPrint.Should().BeFalse();
        copy.IsApproved.Should().BeFalse();
        copy.VolumeM3.Should().Be(42.5m);
        copy.IsActive.Should().BeTrue();
        copy.SalesAmount.Should().Be(0m);
    }

    [Fact]
    public void Kopie_mit_Kalkulation_uebernimmt_Zeilen_Etappen_und_Handwert_aber_nicht_die_Freigabe()
    {
        var carrier = WithTemplate();
        var stage = OfferStageId.New();
        carrier.SetLineStages(carrier.Lines[1].Id, [stage]);
        carrier.SetMarginOverride(MarginOverrideKind.Amount, 300m);
        carrier.SetApproval(true, Guid.NewGuid(), DateTimeOffset.UnixEpoch);

        var copy = carrier.CopyWithCalculation(OfferCarrierId.New(), 7);

        copy.OfferId.Should().Be(carrier.OfferId);
        copy.SortOrder.Should().Be(7);
        copy.IsApproved.Should().BeFalse();
        copy.Lines.Select(line => line.Description).Should().Equal(carrier.Lines.Select(line => line.Description));
        copy.Lines.Select(line => line.Id).Should().NotIntersectWith(carrier.Lines.Select(line => line.Id));
        copy.Lines[1].Stages.Select(entry => entry.StageId).Should().Equal(stage);
        copy.Totals.MarginOverrideKind.Should().Be(MarginOverrideKind.Amount);
        copy.Totals.MarginOverrideValue.Should().Be(300m);
    }

    [Fact]
    public void Altdaten_werden_unveraendert_uebernommen()
    {
        var stage = OfferStageId.New();
        var line = new OfferCalculationLineLegacyData(
            4711,
            CalculationLineKind.Cost,
            5,
            Carriers.Line(quantity: 3m, price: 10m) with { Amount = 31m },
            CalculationCostSource.SalesPositions,
            2m,
            false,
            33m,
            0m,
            [stage, stage]);

        var carrier = OfferCarrier.FromLegacy(
            OfferCarrierId.New(), Offer, 99, Carriers.Data(), true, new CostTotals(null, 31m, 6.45m, 2m, 33m, 0m, 0m),
            MarginOverrideKind.None, 0m, [line]);

        carrier.LegacyId.Should().Be(99);
        carrier.IsApproved.Should().BeTrue();
        carrier.SalesAmount.Should().Be(33m);
        carrier.Lines.Single().Amount.Should().Be(31m);   // nicht neu gerechnet
        carrier.Lines.Single().LegacyId.Should().Be(4711);
        carrier.Lines.Single().Stages.Should().ContainSingle();
    }
}
