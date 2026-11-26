using FluentAssertions;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferHandover;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Modules.Quotation.Tests.Offers;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Tests.OfferHandover;

public sealed class GetOfferSnapshotHandlerTests : OfferHandlerTestBase
{
    internal TestPositionReader Positions { get; } = new();

    internal TestCarrierReader Carriers { get; } = new();

    private GetOfferSnapshotHandler Handler(OfferTestUser? user = null, bool legacy = false) =>
        new(Offers, Positions, Carriers, new TestAmountReader(legacy), user ?? OfferTestUser.Reader());

    [Fact]
    public async Task Liefert_Kopf_Texte_Zustaendige_und_Kurs_1_ohne_Fremdwaehrung()
    {
        var consultant = Guid.NewGuid();
        var sales = Guid.NewGuid();
        var offer = await SeedAsync(data: OfferSamples.Data() with
        {
            Title = "Umzug Basel",
            Reference = "R-77",
            ConsultantUserId = consultant,
            SalesUserId = sales,
            Language = "fr",
            ContactFax = "KST 12",
            IntroText = "<p>Guten Tag</p>",
            InternalNotes = "nur intern",
            VolumeText = "40 m³",
        });

        var result = await Handler().Handle(new GetOfferSnapshot(offer.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        var snapshot = result.Value;
        snapshot.OfferId.Should().Be(offer.Id.Value);
        snapshot.Number.Should().Be(offer.Number);
        snapshot.EditionNumber.Should().Be(1);
        snapshot.Language.Should().Be("fr");
        snapshot.Title.Should().Be("Umzug Basel");
        snapshot.Reference.Should().Be("R-77");
        snapshot.ContactFax.Should().Be("KST 12");
        snapshot.IntroText.Should().Be("<p>Guten Tag</p>");
        snapshot.InternalNotes.Should().Be("nur intern");
        snapshot.VolumeText.Should().Be("40 m³");
        snapshot.Responsibles.Should().Be(new BusinessResponsibles(OfferTestUser.AnnaId, consultant, sales));
        snapshot.CurrencyId.Should().BeNull();
        snapshot.ExchangeRate.Should().Be(1m);
        snapshot.IsLegacySnapshot.Should().BeFalse();
        snapshot.Stages.Should().ContainSingle();
        snapshot.Carriers.Should().BeEmpty();
    }

    [Fact]
    public async Task Etappen_nach_Nummer_mit_Optionen_Adressen_und_Positionen_samt_Betraegen()
    {
        var offer = await SeedAsync();
        var option = offer.AddStage(OfferSamples.Stage("Option Reinigung", isOption: true));
        var first = offer.Stages[0];
        offer.AddStageAddress(first.Id, OfferSamples.Address(OfferStageAddress.UnloadingType, "Ziel", "Bern"));
        offer.AddStageAddress(first.Id, OfferSamples.Address(OfferStageAddress.LoadingType, "Start", "Zürich"));
        var position = OfferHandoverSamples.Position(offer, first.Id.Value);
        Positions.Positions.Add(position);
        Positions.Positions.Add(OfferHandoverSamples.Position(offer, option.Id.Value, kind: PriceLineKind.WarehouseRent));

        var result = await Handler().Handle(new GetOfferSnapshot(offer.Id.Value), default);

        var stages = result.Value.Stages;
        stages.Select(stage => stage.Number).Should().Equal(1, 2);
        stages[1].IsOption.Should().BeTrue();
        stages[1].Name.Should().Be("Option Reinigung");
        stages[1].Positions.Should().ContainSingle().Which.Kind.Should().Be(PriceLineKind.WarehouseRent);

        var addresses = stages[0].Addresses;
        addresses.Select(address => address.SortOrder).Should().Equal(1, 2);
        addresses[0].TypeNumber.Should().Be(OfferStageAddress.UnloadingType);
        addresses[0].City.Should().Be("Bern");
        addresses[1].Name.Should().Be("Start");
        addresses[1].Street1.Should().Be("Bahnhofstrasse 1");

        var snapshot = stages[0].Positions.Should().ContainSingle().Subject;
        snapshot.ItemId.Should().Be(position.ItemId);
        snapshot.ItemNumber.Should().Be("D-100");
        snapshot.ItemName.Should().Be("Packer");
        snapshot.UnitNumber.Should().Be(3);
        snapshot.IsDiscountAllowed.Should().BeTrue();
        snapshot.VatCodeId.Should().Be(position.VatCodeId);
        snapshot.Quantity.Should().Be(2m);
        snapshot.Period.Should().Be(4m);
        snapshot.UnitPrice.Should().Be(95m);
        snapshot.UnitPriceForeign.Should().Be(90m);
        snapshot.DiscountPercent.Should().Be(10m);
        snapshot.Home.Should().Be(new PriceAmounts(760m, 76m, 0m, 0m, 0m, 684m));
        snapshot.Foreign.Should().Be(new PriceAmounts(720m, 72m, 0m, 0m, 0m, 648m));
    }

    [Fact]
    public async Task Positionen_einer_nicht_vorhandenen_Etappe_gehen_nicht_mit()
    {
        var offer = await SeedAsync();
        Positions.Positions.Add(OfferHandoverSamples.Position(offer, Guid.NewGuid()));

        var result = await Handler().Handle(new GetOfferSnapshot(offer.Id.Value), default);

        result.Value.Stages.SelectMany(stage => stage.Positions).Should().BeEmpty();
    }

    [Fact]
    public async Task Verkehrstraeger_mit_Zeilen_ohne_Freigabe_Benutzer_und_Arten_als_Zahl()
    {
        var offer = await SeedAsync();
        var cost = OfferHandoverSamples.Line(1, CalculationLineKind.Cost, CalculationCostSource.ServicePositions);
        var total = OfferHandoverSamples.Line(2, CalculationLineKind.Total, CalculationCostSource.Manual);
        var second = OfferHandoverSamples.Carrier(offer, 2);
        var first = OfferHandoverSamples.Carrier(offer, 1, total, cost);
        Carriers.Carriers.AddRange([second, first]);

        var result = await Handler().Handle(new GetOfferSnapshot(offer.Id.Value), default);

        var carriers = result.Value.Carriers;
        carriers.Select(carrier => carrier.CarrierId).Should().Equal(first.Id, second.Id);
        var carrier = carriers[0];
        carrier.CarrierTypeNumber.Should().Be(3);
        carrier.CollisCount.Should().Be(120);
        carrier.ChargeableWeightText.Should().Be("7055");
        carrier.MotorVehicleText.Should().Be("VW Golf");
        carrier.EtsCity.Should().Be("Basel");
        carrier.IsApproved.Should().BeTrue();
        carrier.CostAmountForeign.Should().Be(1200m);
        carrier.CostAmount.Should().Be(1141.44m);
        carrier.MarginPercent.Should().Be(15m);
        carrier.SalesAmount.Should().Be(1312.66m);
        carrier.ExtrasSalesAmount.Should().Be(40m);
        carrier.VatAmount.Should().Be(106.33m);

        carrier.Lines.Select(line => line.SortOrder).Should().Equal(1, 2);
        var line = carrier.Lines[0];
        line.Kind.Should().Be(0);
        line.CostSource.Should().Be(1);
        carrier.Lines[1].Kind.Should().Be(2);
        line.TemplateLineId.Should().Be(cost.TemplateLineId);
        line.ExchangeRate.Should().Be(0.9512m);
        line.CalcCode.Should().Be("SEA");
        line.SalesAmount.Should().Be(1312.66m);
        line.VatRatePercent.Should().Be(8.1m);
        line.ActualAmount.Should().Be(1150m);
        line.IsMarginPercentManual.Should().BeTrue();
        line.IsIncluded.Should().BeTrue();
    }

    [Fact]
    public async Task Fremdwaehrung_Pauschal_und_uebernommene_Betraege_werden_gemeldet()
    {
        var offer = await SeedAsync();
        var currency = Guid.NewGuid();
        offer.ChangePricing(new OfferPricingData(null, currency, 1.0865m, true, 5000m, 4601.93m, 5m));

        var result = await Handler(legacy: true).Handle(new GetOfferSnapshot(offer.Id.Value), default);

        var snapshot = result.Value;
        snapshot.CurrencyId.Should().Be(currency);
        snapshot.ExchangeRate.Should().Be(1.0865m);
        snapshot.IsFlatRate.Should().BeTrue();
        snapshot.FlatTotal.Should().Be(5000m);
        snapshot.FlatTotalForeign.Should().Be(4601.93m);
        snapshot.DiscountPercent.Should().Be(5m);
        snapshot.IsLegacySnapshot.Should().BeTrue();
    }

    [Fact]
    public async Task Auch_eine_umgewandelte_Offerte_laesst_sich_lesen()
    {
        var offer = await SeedAsync();
        offer.MarkOrdered(Clock.UtcNow);

        var result = await Handler().Handle(new GetOfferSnapshot(offer.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.StatusNumber.Should().Be(OfferStatus.Ordered);
    }

    [Fact]
    public async Task Verlangt_das_Leserecht_der_Offerte()
    {
        var offer = await SeedAsync();

        var result = await Handler(OfferTestUser.SignedInOnly()).Handle(new GetOfferSnapshot(offer.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Geloeschte_Offerte_ist_nicht_gefunden()
    {
        var offer = await SeedAsync();
        Offers.Remove(offer);

        var result = await Handler().Handle(new GetOfferSnapshot(offer.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }
}

public sealed class GetOfferSummariesHandlerTests : OfferHandlerTestBase
{
    private GetOfferSummariesHandler Handler(OfferTestUser? user = null) =>
        new(new InMemoryOfferSummaryRepository(Offers), user ?? OfferTestUser.SignedInOnly());

    [Fact]
    public async Task Liefert_auch_geloeschte_in_der_Reihenfolge_der_Anfrage_ohne_Doppel_und_Unbekannte()
    {
        var customer = Guid.NewGuid();
        var kept = await SeedAsync("ZH2026-1001", data: OfferSamples.Data() with { CustomerId = customer });
        var deleted = await SeedAsync("ZH2026-1002");
        Offers.Remove(deleted);
        kept.MarkOrdered(Clock.UtcNow);

        var result = await Handler().Handle(new GetOfferSummaries([deleted.Id.Value, Guid.NewGuid(), kept.Id.Value, deleted.Id.Value, Guid.Empty]), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(summary => summary.Number).Should().Equal("ZH2026-1002", "ZH2026-1001");
        result.Value[0].IsDeleted.Should().BeTrue();
        var summary = result.Value[1];
        summary.Should().Be(new OfferSummaryDto(
            kept.Id.Value,
            "ZH2026-1001",
            1,
            "Umzug Muster",
            OfferSamples.Today,
            OfferStatus.Ordered,
            TestDepartmentDirectory.ZurichId,
            null,
            customer,
            null,
            true,
            false));
    }

    [Fact]
    public async Task Mehr_als_200_Ids_sind_ein_Eingabefehler()
    {
        var ids = Enumerable.Range(0, GetOfferSummaries.MaxIds + 1).Select(_ => Guid.NewGuid()).ToList();

        var result = await Handler().Handle(new GetOfferSummaries(ids), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>();
    }

    [Fact]
    public async Task Ohne_Ids_eine_leere_Liste_und_ohne_Anmeldung_abgelehnt()
    {
        var empty = await Handler().Handle(new GetOfferSummaries([]), default);
        var anonymous = await Handler(new OfferTestUser { IsAuthenticated = false, Id = null }).Handle(new GetOfferSummaries([Guid.NewGuid()]), default);

        empty.Value.Should().BeEmpty();
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }
}

public sealed class SearchOfferOptionsHandlerTests : OfferHandlerTestBase
{
    internal TestAddresseeNames Names { get; } = new();

    private SearchOfferOptionsHandler Handler(IOfferAddresseeNames? names = null) => new(Offers, names ?? Names, OfferTestUser.SignedInOnly());

    [Fact]
    public async Task Ohne_Status_nur_erfasste_Offerten_und_Kriterien_des_Dossiers()
    {
        var customer = Guid.NewGuid();
        await SeedAsync("ZH2026-1001", data: OfferSamples.Data() with { CustomerId = customer });
        var other = await SeedAsync("ZH2026-1002", data: OfferSamples.Data() with { CustomerId = customer });
        other.ChangeStatus(OfferStatus.Negotiating, null, null);

        var result = await Handler().Handle(
            new SearchOfferOptions(null, null, customer, TestDepartmentDirectory.ZurichId, TestDepartmentDirectory.ZurichRemovalsId),
            default);

        result.IsSuccess.Should().BeTrue();
        Offers.LastCriteria!.StatusNumbers.Should().Equal(OfferStatus.Captured);
        Offers.LastCriteria.CustomerId.Should().Be(customer);
        Offers.LastCriteria.DepartmentId.Should().Be(TestDepartmentDirectory.ZurichId);
        Offers.LastCriteria.BranchId.Should().Be(TestDepartmentDirectory.ZurichRemovalsId);
    }

    [Fact]
    public async Task Gewaehlte_Status_und_Namen_der_Empfaenger_mit_einem_Aufruf()
    {
        var address = Guid.NewGuid();
        Names.Names[address] = "Muster Anna";
        await SeedAsync("ZH2026-1001", data: OfferSamples.Data() with { AddressId = address });
        await SeedAsync("ZH2026-1002", data: OfferSamples.Data() with { AddressId = address });
        await SeedAsync("ZH2026-1003");

        var result = await Handler().Handle(new SearchOfferOptions("ZH", [OfferStatus.Captured, OfferStatus.Ordered], null, null, null), default);

        // Nach Datum absteigend, bei gleichem Datum nach Nummer absteigend.
        result.Value.Items.Select(item => item.Number).Should().Equal("ZH2026-1003", "ZH2026-1002", "ZH2026-1001");
        result.Value.Items.Select(item => item.AddresseeName).Should().Equal(string.Empty, "Muster Anna", "Muster Anna");
        Names.Calls.Should().ContainSingle().Which.Should().Equal(address);
        Offers.LastCriteria!.StatusNumbers.Should().Equal(OfferStatus.Captured, OfferStatus.Ordered);
        Offers.LastCriteria.Text.Should().Be("ZH");
    }

    [Fact]
    public async Task Ohne_Adressbuch_bleibt_der_Name_leer_und_die_Seite_ist_begrenzt()
    {
        await SeedAsync(data: OfferSamples.Data() with { AddressId = Guid.NewGuid() });

        var result = await Handler(new UnavailableOfferAddresseeNames()).Handle(new SearchOfferOptions(null, [], null, null, null, Page: 0, PageSize: 1000), default);

        result.Value.Items.Should().ContainSingle().Which.AddresseeName.Should().BeEmpty();
        result.Value.Page.Should().Be(1);
        result.Value.PageSize.Should().Be(200);
    }
}

public sealed class GetOfferDossierProposalHandlerTests : OfferHandlerTestBase
{
    [Fact]
    public async Task Vorschlag_mit_Zustaendigen_Adressen_und_Datum_der_ersten_Etappe()
    {
        var invoice = Guid.NewGuid();
        var address = Guid.NewGuid();
        var customer = Guid.NewGuid();
        var offer = await SeedAsync(data: OfferSamples.Data() with
        {
            BranchId = TestDepartmentDirectory.ZurichRemovalsId,
            CustomerId = customer,
            AddressId = address,
            InvoiceAddressId = invoice,
            Title = "Umzug Basel",
        });
        offer.AddStage(OfferSamples.Stage(from: new DateOnly(2027, 3, 1)));
        offer.ChangeStage(offer.Stages[0].Id, OfferSamples.Stage(from: new DateOnly(2027, 2, 14)));

        var result = await new GetOfferDossierProposalHandler(Offers, OfferTestUser.SignedInOnly()).Handle(new GetOfferDossierProposal(offer.Id.Value), default);

        result.Value.Should().Be(new OfferDossierProposalDto(
            offer.Id.Value,
            offer.Number,
            "Umzug Basel",
            TestDepartmentDirectory.ZurichId,
            TestDepartmentDirectory.ZurichRemovalsId,
            customer,
            invoice,
            address,
            new BusinessResponsibles(OfferTestUser.AnnaId, OfferTestUser.AnnaId, null),
            new DateOnly(2027, 2, 14)));
    }

    [Fact]
    public async Task Geloeschte_Offerte_ist_nicht_gefunden()
    {
        var offer = await SeedAsync();
        Offers.Remove(offer);

        var result = await new GetOfferDossierProposalHandler(Offers, OfferTestUser.SignedInOnly()).Handle(new GetOfferDossierProposal(offer.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }
}

public sealed class GetOfferCapabilitiesHandlerTests
{
    [Fact]
    public async Task Meldet_ob_das_Dossier_angeschlossen_ist()
    {
        var without = await new GetOfferCapabilitiesHandler(new UnavailableOfferDossierDirectory(), OfferTestUser.SignedInOnly()).Handle(new GetOfferCapabilities(), default);
        var with = await new GetOfferCapabilitiesHandler(new TestDossierDirectory(), OfferTestUser.SignedInOnly()).Handle(new GetOfferCapabilities(), default);

        without.Value.Should().Be(new OfferCapabilitiesDto(false));
        with.Value.Should().Be(new OfferCapabilitiesDto(true));
    }

    [Fact]
    public async Task Ohne_Anmeldung_abgelehnt()
    {
        var result = await new GetOfferCapabilitiesHandler(new TestDossierDirectory(), new OfferTestUser { IsAuthenticated = false, Id = null })
            .Handle(new GetOfferCapabilities(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }
}

/// <summary>Kriterien des Verkehrsträgers in der Offertensuche (Rest von Paket 1, gebaut mit Paket 7).</summary>
public sealed class ListOffersCarrierCriteriaTests : OfferHandlerTestBase
{
    [Fact]
    public async Task Volumen_Verkehrstraeger_und_Orte_gehen_an_die_Suche()
    {
        await SeedAsync();
        var handler = new ListOffersHandler(Offers, Users, [], OfferTestUser.Administrator());

        await handler.Handle(new ListOffers { VolumeM3 = 30.5m, CarrierTypeNumber = 3, EtsCity = "Basel", EtaCity = "New York" }, default);

        var criteria = Offers.LastCriteria!;
        criteria.VolumeM3.Should().Be(30.5m);
        criteria.CarrierTypeNumber.Should().Be(3);
        criteria.EtsCity.Should().Be("Basel");
        criteria.EtaCity.Should().Be("New York");
    }

    [Fact]
    public async Task Verkehrstraeger_0_schraenkt_nicht_ein()
    {
        await SeedAsync();
        var handler = new ListOffersHandler(Offers, Users, [], OfferTestUser.Administrator());

        await handler.Handle(new ListOffers { CarrierTypeNumber = 0 }, default);

        Offers.LastCriteria!.CarrierTypeNumber.Should().BeNull();
        Offers.LastCriteria.VolumeM3.Should().BeNull();
    }
}
