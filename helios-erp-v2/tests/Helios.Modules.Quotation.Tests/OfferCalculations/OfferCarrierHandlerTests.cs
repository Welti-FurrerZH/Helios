using FluentAssertions;
using FluentResults;
using Helios.Modules.Quotation.Application.OfferCalculations;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Modules.Quotation.Domain.OfferCalculations;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Quotation.Tests.OfferCalculations;

/// <summary>Befehle und Abfragen von Verkehrsträger und Kalkulation (Offerte-Entwurf 8.3).</summary>
public sealed class OfferCarrierHandlerTests
{
    private readonly FakeCalculationOffers _offers = new();
    private readonly InMemoryOfferCarrierRepository _carriers = new();
    private readonly FakeCalculationSources _sources = new();
    private readonly FakeApprovalLimits _limits = new();
    private readonly CalculationClock _clock = new();
    private readonly Helios.Modules.Quotation.Tests.CalculationTemplates.InMemoryCalculationTemplateRepository _templates = new();

    private static string? RuleOf(IResultBase result) =>
        result.Errors.OfType<BusinessRuleError>().Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null).FirstOrDefault();

    private async Task<(OfferCalculationOffer Offer, OfferCarrier Carrier)> SeedAsync(bool isActive = true, params OfferCalculationStage[] stages)
    {
        var offer = _offers.Add(true, stages);
        var carrier = OfferCarrier.Create(OfferCarrierId.New(), offer.Id, Carriers.Data(isActive: isActive));
        await _carriers.AddAsync(carrier);
        return (offer, carrier);
    }

    private async Task<CalculationTemplate> SeedTemplateAsync(int carrierType = 0)
    {
        var template = CalculationTemplate.Create(CalculationTemplateId.New(), "Möbelwagen", carrierType);
        template.AddLine(CalculationTemplateLineId.New(), new CalculationTemplateLineData(1, "Fahrt", false, false, true, 0m, 0m, null));
        template.AddLine(CalculationTemplateLineId.New(), new CalculationTemplateLineData(2, "Arbeit", true, false, true, 0m, 0m, null));
        await _templates.AddAsync(template);
        return template;
    }

    // ---- Verkehrsträger ---------------------------------------------------------

    [Fact]
    public async Task Anlegen_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var offer = _offers.Add();
        var handler = new AddOfferCarrierHandler(_offers, _carriers, CalculationUser.Reader());

        var result = await handler.Handle(new AddOfferCarrier(offer.Id.Value, OfferCarrierData.New(0)), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _carriers.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Anlegen_in_einer_schreibgeschuetzten_Offerte_wird_abgelehnt()
    {
        var offer = _offers.Add(editable: false);
        var handler = new AddOfferCarrierHandler(_offers, _carriers, CalculationUser.Editor());

        var result = await handler.Handle(new AddOfferCarrier(offer.Id.Value, OfferCarrierData.New(0)), default);

        result.IsFailed.Should().BeTrue();
        _carriers.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Anlegen_einer_unbekannten_Offerte_meldet_nicht_gefunden()
    {
        var handler = new AddOfferCarrierHandler(_offers, _carriers, CalculationUser.Editor());

        var result = await handler.Handle(new AddOfferCarrier(Guid.NewGuid(), OfferCarrierData.New(0)), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Anlegen_setzt_die_Sortierung_auf_Anzahl_plus_eins()
    {
        var (offer, _) = await SeedAsync();
        var handler = new AddOfferCarrierHandler(_offers, _carriers, CalculationUser.Editor());

        var result = await handler.Handle(new AddOfferCarrier(offer.Id.Value, OfferCarrierData.New(0)), default);

        result.IsSuccess.Should().BeTrue();
        var created = _carriers.All.Single(carrier => carrier.Id.Value == result.Value);
        created.SortOrder.Should().Be(2);
        created.OfferId.Should().Be(offer.Id);
        created.IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Aendern_mit_veralteter_Versionsmarke_meldet_einen_Konflikt()
    {
        var (offer, carrier) = await SeedAsync();
        var handler = new UpdateOfferCarrierHandler(_offers, _carriers, _sources, CalculationUser.Editor());

        var result = await handler.Handle(new UpdateOfferCarrier(offer.Id.Value, carrier.Id.Value, 5, carrier.ToData()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
    }

    [Fact]
    public async Task Verkehrstraeger_einer_anderen_Offerte_gilt_als_nicht_vorhanden()
    {
        var (_, carrier) = await SeedAsync();
        var other = _offers.Add();
        var handler = new UpdateOfferCarrierHandler(_offers, _carriers, _sources, CalculationUser.Editor());

        var result = await handler.Handle(new UpdateOfferCarrier(other.Id.Value, carrier.Id.Value, 0, carrier.ToData()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Aendern_uebernimmt_die_Angaben()
    {
        var (offer, carrier) = await SeedAsync();
        var handler = new UpdateOfferCarrierHandler(_offers, _carriers, _sources, CalculationUser.Editor());

        var result = await handler.Handle(
            new UpdateOfferCarrier(offer.Id.Value, carrier.Id.Value, 0, carrier.ToData() with { VolumeM3 = 35.5m, EtaCity = " New York " }),
            default);

        result.IsSuccess.Should().BeTrue();
        carrier.VolumeM3.Should().Be(35.5m);
        carrier.EtaCity.Should().Be("New York");
        _carriers.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Genehmigter_Verkehrstraeger_laesst_sich_nicht_loeschen()
    {
        var (offer, carrier) = await SeedAsync();
        carrier.SetApproval(true, Guid.NewGuid(), _clock.UtcNow);
        var handler = new RemoveOfferCarrierHandler(_offers, _carriers, CalculationUser.Editor());

        var result = await handler.Handle(new RemoveOfferCarrier(offer.Id.Value, carrier.Id.Value, 0), default);

        RuleOf(result).Should().Be("quotation.offer_carrier.approved");
        _carriers.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Loeschen_entfernt_den_Verkehrstraeger()
    {
        var (offer, carrier) = await SeedAsync();
        var handler = new RemoveOfferCarrierHandler(_offers, _carriers, CalculationUser.Editor());

        var result = await handler.Handle(new RemoveOfferCarrier(offer.Id.Value, carrier.Id.Value, 0), default);

        result.IsSuccess.Should().BeTrue();
        _carriers.Removed.Should().ContainSingle().Which.Should().BeSameAs(carrier);
    }

    [Fact]
    public async Task Kopieren_legt_den_Verkehrstraeger_mit_Kalkulation_dahinter_an()
    {
        var (offer, carrier) = await SeedAsync();
        carrier.AddLine(Carriers.Line(quantity: 1m, price: 100m));
        var handler = new CopyOfferCarrierHandler(_offers, _carriers, _sources, CalculationUser.Editor());

        var result = await handler.Handle(new CopyOfferCarrier(offer.Id.Value, carrier.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        var copy = _carriers.All.Single(entry => entry.Id.Value == result.Value);
        copy.SortOrder.Should().Be(2);
        copy.Lines.Should().ContainSingle().Which.Amount.Should().Be(100m);
        copy.CostAmount.Should().Be(100m);
    }

    // ---- Freigabe ------------------------------------------------------------------

    private ApproveOfferCarrierHandler ApproveHandler(ICurrentUser? user = null) =>
        new(_offers, _carriers, _sources, _limits, user ?? CalculationUser.Editor(), _clock);

    [Fact]
    public async Task Freigabe_ohne_Anbieter_meldet_nicht_verfuegbar()
    {
        var (offer, carrier) = await SeedAsync();
        _limits.IsAvailable = false;

        var result = await ApproveHandler().Handle(new ApproveOfferCarrier(offer.Id.Value, carrier.Id.Value, true), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Single().Message.Should().NotBeNullOrEmpty();
        carrier.IsApproved.Should().BeFalse();
    }

    [Fact]
    public async Task Freigabe_ohne_Grenze_wird_abgelehnt()
    {
        var (offer, carrier) = await SeedAsync();
        _limits.Limit = null;

        var result = await ApproveHandler().Handle(new ApproveOfferCarrier(offer.Id.Value, carrier.Id.Value, true), default);

        RuleOf(result).Should().Be("quotation.offer_carrier.approval_limit");
        carrier.IsApproved.Should().BeFalse();
    }

    [Fact]
    public async Task Freigabe_prueft_Verkauf_und_Zusaetze_frisch_gerechnet()
    {
        var (offer, carrier) = await SeedAsync();
        carrier.AddLine(Carriers.Line(quantity: 1m, price: 900m, isIncluded: true));
        carrier.AddLine(Carriers.Line(quantity: 1m, price: 150m, isIncluded: false));
        _limits.Limit = 1000m;

        var refused = await ApproveHandler().Handle(new ApproveOfferCarrier(offer.Id.Value, carrier.Id.Value, true), default);

        RuleOf(refused).Should().Be("quotation.offer_carrier.approval_limit");
        refused.Errors.Single().Message.Should().Contain("1050.00");
        _limits.Calls.Should().ContainSingle().Which.DepartmentId.Should().Be(offer.DepartmentId);

        _limits.Limit = 1050m;
        var approved = await ApproveHandler().Handle(new ApproveOfferCarrier(offer.Id.Value, carrier.Id.Value, true), default);

        approved.IsSuccess.Should().BeTrue();
        carrier.IsApproved.Should().BeTrue();
        carrier.ApprovedAt.Should().Be(_clock.UtcNow);
        carrier.ApprovedByUserId.Should().Be(CalculationUser.Editor().Id!.Value.Value);
    }

    [Fact]
    public async Task Aufheben_der_Freigabe_verlangt_ebenfalls_die_Grenze()
    {
        var (offer, carrier) = await SeedAsync();
        carrier.SetApproval(true, Guid.NewGuid(), _clock.UtcNow);
        _limits.Limit = null;

        var refused = await ApproveHandler().Handle(new ApproveOfferCarrier(offer.Id.Value, carrier.Id.Value, false), default);
        refused.IsFailed.Should().BeTrue();

        _limits.Limit = 0m;
        var revoked = await ApproveHandler().Handle(new ApproveOfferCarrier(offer.Id.Value, carrier.Id.Value, false), default);
        revoked.IsSuccess.Should().BeTrue();
        carrier.IsApproved.Should().BeFalse();
    }

    [Fact]
    public async Task Freigabe_ohne_angemeldete_Benutzer_Id_wird_abgelehnt()
    {
        var (offer, carrier) = await SeedAsync();
        _limits.Limit = 1_000_000m;
        var user = new CalculationUser(OfferPermissions.View, OfferPermissions.Edit) { Id = null };

        var result = await ApproveHandler(user).Handle(new ApproveOfferCarrier(offer.Id.Value, carrier.Id.Value, true), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    // ---- Kalkulation -----------------------------------------------------------------

    [Fact]
    public async Task Schema_hinzufuegen_legt_die_Zeilen_an()
    {
        var (offer, carrier) = await SeedAsync();
        var template = await SeedTemplateAsync();
        var handler = new CreateOfferCalculationHandler(_offers, _carriers, _templates, _sources, CalculationUser.Editor());

        var result = await handler.Handle(new CreateOfferCalculation(offer.Id.Value, carrier.Id.Value, template.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        carrier.Lines.Select(line => line.Description).Should().Equal("Fahrt", "Arbeit", "Profit", "Total");
        _carriers.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Schema_eines_anderen_Verkehrstraegers_wird_abgelehnt()
    {
        var (offer, carrier) = await SeedAsync();
        var template = await SeedTemplateAsync(carrierType: 9);
        var handler = new CreateOfferCalculationHandler(_offers, _carriers, _templates, _sources, CalculationUser.Editor());

        var result = await handler.Handle(new CreateOfferCalculation(offer.Id.Value, carrier.Id.Value, template.Id.Value), default);

        RuleOf(result).Should().Be("quotation.offer_calculation.template_not_applicable");
        carrier.Lines.Should().BeEmpty();
    }

    [Fact]
    public async Task Schema_bei_nicht_aktivem_Verkehrstraeger_wird_abgelehnt()
    {
        var (offer, carrier) = await SeedAsync(isActive: false);
        var template = await SeedTemplateAsync();
        var handler = new CreateOfferCalculationHandler(_offers, _carriers, _templates, _sources, CalculationUser.Editor());

        var result = await handler.Handle(new CreateOfferCalculation(offer.Id.Value, carrier.Id.Value, template.Id.Value), default);

        RuleOf(result).Should().Be("quotation.offer_calculation.inactive");
    }

    [Fact]
    public async Task Neue_Zeile_wird_angelegt_und_gerechnet()
    {
        var (offer, carrier) = await SeedAsync();
        var handler = new AddOfferCalculationLineHandler(_offers, _carriers, _sources, CalculationUser.Editor());

        var result = await handler.Handle(new AddOfferCalculationLine(offer.Id.Value, carrier.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        var line = carrier.Lines.Should().ContainSingle().Subject;
        line.Id.Value.Should().Be(result.Value);
        line.ExchangeRate.Should().Be(1m);
    }

    [Fact]
    public async Task Waehrung_mit_Kurs_null_liest_den_Kurs_am_Offertdatum()
    {
        var (offer, carrier) = await SeedAsync();
        var line = carrier.AddLine(OfferCalculationLineData.Empty);
        var usd = Guid.NewGuid();
        _sources.ExchangeRates[usd] = 0.8812m;
        var handler = new UpdateOfferCalculationLineHandler(_offers, _carriers, _sources, CalculationUser.Editor());

        var result = await handler.Handle(
            new UpdateOfferCalculationLine(offer.Id.Value, carrier.Id.Value, line.Id.Value, 0,
                Carriers.Line(quantity: 2m, priceForeign: 100m, rate: 0m, currencyId: usd)),
            default);

        result.IsSuccess.Should().BeTrue();
        line.ExchangeRate.Should().Be(0.8812m);
        line.Price.Should().Be(88.12m);
        line.Amount.Should().Be(176.24m);
        line.AmountForeign.Should().Be(200m);
    }

    [Fact]
    public async Task Waehrung_ohne_Kurs_am_Offertdatum_meldet_den_Fehler()
    {
        var (offer, carrier) = await SeedAsync();
        var line = carrier.AddLine(OfferCalculationLineData.Empty);
        var handler = new UpdateOfferCalculationLineHandler(_offers, _carriers, _sources, CalculationUser.Editor());

        var result = await handler.Handle(
            new UpdateOfferCalculationLine(offer.Id.Value, carrier.Id.Value, line.Id.Value, 0,
                Carriers.Line(rate: 0m, currencyId: Guid.NewGuid())),
            default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Zeile_mit_veralteter_Versionsmarke_meldet_einen_Konflikt()
    {
        var (offer, carrier) = await SeedAsync();
        var line = carrier.AddLine(OfferCalculationLineData.Empty);
        var handler = new UpdateOfferCalculationLineHandler(_offers, _carriers, _sources, CalculationUser.Editor());

        var result = await handler.Handle(
            new UpdateOfferCalculationLine(offer.Id.Value, carrier.Id.Value, line.Id.Value, 3, Carriers.Line()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
    }

    [Fact]
    public async Task Zeile_loeschen_rechnet_neu()
    {
        var (offer, carrier) = await SeedAsync();
        var line = carrier.AddLine(Carriers.Line(quantity: 1m, price: 100m));
        carrier.Recalculate(OfferCalculationContext.None);
        carrier.CostAmount.Should().Be(100m);
        var handler = new RemoveOfferCalculationLineHandler(_offers, _carriers, _sources, CalculationUser.Editor(), _clock);

        var result = await handler.Handle(new RemoveOfferCalculationLine(offer.Id.Value, carrier.Id.Value, line.Id.Value, 0), default);

        result.IsSuccess.Should().BeTrue();
        carrier.Lines.Should().BeEmpty();
        carrier.CostAmount.Should().Be(0m);
        line.DeletedBy.Should().Be("anna");
    }

    [Fact]
    public async Task Etappen_einer_Zeile_muessen_zur_Offerte_gehoeren()
    {
        var stage = new OfferCalculationStage(OfferStageId.New(), 1, "Packen");
        var (offer, carrier) = await SeedAsync(true, stage);
        var template = await SeedTemplateAsync();
        carrier.AddCalculation(QuotationCalculationPlan.FromTemplate(template));
        var work = carrier.Lines.Single(line => line.Description == "Arbeit");
        var handler = new SetOfferCalculationLineStagesHandler(_offers, _carriers, _sources, CalculationUser.Editor());

        var unknown = await handler.Handle(
            new SetOfferCalculationLineStages(offer.Id.Value, carrier.Id.Value, work.Id.Value, 0, [Guid.NewGuid()]), default);
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();

        _sources.PositionTotals = new() { [stage.Id] = new StagePositionTotals(420m, 0m) };
        var known = await handler.Handle(
            new SetOfferCalculationLineStages(offer.Id.Value, carrier.Id.Value, work.Id.Value, 0, [stage.Id.Value]), default);

        known.IsSuccess.Should().BeTrue();
        work.Stages.Select(entry => entry.StageId).Should().Equal(stage.Id);
        work.Amount.Should().Be(420m);
        carrier.CostAmount.Should().Be(420m);
    }

    [Fact]
    public async Task Handwert_am_Total_wird_gesetzt()
    {
        var (offer, carrier) = await SeedAsync();
        carrier.AddLine(Carriers.Line(quantity: 1m, price: 1000m));
        var handler = new SetOfferCalculationMarginHandler(_offers, _carriers, _sources, CalculationUser.Editor());

        var result = await handler.Handle(new SetOfferCalculationMargin(offer.Id.Value, carrier.Id.Value, MarginOverrideKind.Amount, 250m), default);

        result.IsSuccess.Should().BeTrue();
        carrier.SalesAmount.Should().Be(1250m);
        carrier.MarginPercent.Should().Be(25m);
    }

    // ---- Abfragen und Leser -------------------------------------------------------------

    [Fact]
    public async Task Liste_rechnet_frisch_meldet_fehlende_Saetze_und_nennt_die_Grenze()
    {
        var stage = new OfferCalculationStage(OfferStageId.New(), 1, "Laden");
        var (offer, carrier) = await SeedAsync(true, stage);
        var vat = Guid.NewGuid();
        carrier.AddLine(Carriers.Line(quantity: 1m, price: 100m, vatCodeId: vat, description: "Hafen"));
        _sources.VatRates[vat] = null;
        _limits.Limit = 5000m;
        var handler = new ListOfferCarriersHandler(_offers, _carriers, _sources, _limits, CalculationUser.Reader());

        var result = await handler.Handle(new ListOfferCarriers(offer.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        var list = result.Value;
        list.Carriers.Should().ContainSingle().Which.CostAmount.Should().Be(100m);
        list.Carriers[0].VatAmount.Should().Be(0m);
        list.Stages.Should().ContainSingle().Which.Name.Should().Be("Laden");
        list.ApprovalLimit.Should().Be(5000m);
        list.ApprovalAvailable.Should().BeTrue();
        list.IsOfferEditable.Should().BeTrue();
        list.Warnings.Should().ContainSingle().Which.Should().Contain("«Hafen»");
    }

    [Fact]
    public async Task Liste_ohne_Leserecht_wird_abgelehnt()
    {
        var (offer, _) = await SeedAsync();
        var handler = new ListOfferCarriersHandler(_offers, _carriers, _sources, _limits, new CalculationUser());

        var result = await handler.Handle(new ListOfferCarriers(offer.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Leser_liefert_frisch_gerechnete_Verkehrstraeger()
    {
        var stage = new OfferCalculationStage(OfferStageId.New(), 1, "Packen");
        var (offer, carrier) = await SeedAsync(true, stage);
        carrier.AddCalculation(QuotationCalculationPlan.FromTemplate(await SeedTemplateAsync()));
        carrier.SetLineStages(carrier.Lines.Single(line => line.Description == "Arbeit").Id, [stage.Id]);
        _sources.PositionTotals = new() { [stage.Id] = new StagePositionTotals(777m, 0m) };
        IOfferCarrierReader reader = new OfferCarrierReader(_offers, _carriers, _sources);

        var carriers = await reader.ListAsync(offer.Id, default);

        carriers.Should().ContainSingle().Which.CostAmount.Should().Be(777m);
        carriers[0].Lines.Should().HaveCount(4);
        (await reader.ListAsync(OfferId.New(), default)).Should().BeEmpty();
    }

    // ---- Struktur der Offerte -------------------------------------------------------------

    [Fact]
    public async Task Kopie_der_Offerte_kopiert_die_Verkehrstraeger_ohne_Kalkulation()
    {
        var (offer, carrier) = await SeedAsync();
        carrier.AddLine(Carriers.Line(quantity: 1m, price: 100m));
        carrier.Recalculate(OfferCalculationContext.None);
        var target = _offers.Add();
        var participant = new OfferCarrierStructureParticipant(_offers, _carriers, _sources);

        await participant.OfferCopiedAsync(
            new OfferCopyContext(offer.Id, target.Id, new Dictionary<OfferStageId, OfferStageId>(), OfferCopyMode.Manual), default);

        var copy = _carriers.All.Single(entry => entry.OfferId == target.Id);
        copy.Lines.Should().BeEmpty();
        copy.CostAmount.Should().Be(0m);
        copy.IsPrint.Should().BeFalse();
    }

    [Fact]
    public async Task Geloeschte_Etappe_verschwindet_aus_der_Kalkulation()
    {
        var stage = new OfferCalculationStage(OfferStageId.New(), 1, "Packen");
        var (offer, carrier) = await SeedAsync(true, stage);
        carrier.AddCalculation(QuotationCalculationPlan.FromTemplate(await SeedTemplateAsync()));
        var work = carrier.Lines.Single(line => line.Description == "Arbeit");
        carrier.SetLineStages(work.Id, [stage.Id]);
        _sources.PositionTotals = new() { [stage.Id] = new StagePositionTotals(500m, 0m) };
        carrier.Recalculate(await _sources.GetContextAsync(offer.Id, offer.OfferDate, default));
        work.Amount.Should().Be(500m);
        var participant = new OfferCarrierStructureParticipant(_offers, _carriers, _sources);

        await participant.StageRemovedAsync(offer.Id, stage.Id, default);

        work.Stages.Should().BeEmpty();
        work.Amount.Should().Be(0m);
        _carriers.Updates.Should().Be(1);
    }
}
