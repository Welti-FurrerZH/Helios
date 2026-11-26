using FluentAssertions;
using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Modules.Quotation.Domain.OfferCalculations;
using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Pricing;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Quotation.Tests.OfferImport;

/// <summary>
/// Die Einstiege der Domäne, über die die Übernahme der Offerte (Paket 6, Entwurf Offerte 7) die
/// Altdaten schreibt: <see cref="Offer.FromLegacy"/>, <see cref="OfferPosition.FromLegacy"/>,
/// <see cref="OfferTotals.FromLegacy"/> und <see cref="OfferCarrier.FromLegacy"/>. Geprüft wird, was
/// die Übernahme von ihnen verlangt: unverändert übernehmen, nicht neu rechnen, nur Längen prüfen.
/// </summary>
/// <remarks>
/// Die reinen Abbildungen des Werkzeugs (<c>OfferLegacyMapping</c>) prüft
/// <c>OfferImportMappingTests</c>; sie laufen erst, wenn das Testprojekt das Werkzeug kennt.
/// </remarks>
public sealed class OfferLegacyEntryPointTests
{
    private static readonly Guid Department = Guid.Parse("0f0e0d0c-0b0a-4909-8807-060504030201");

    private static readonly Guid Currency = Guid.Parse("11111111-2222-4333-8444-555555555555");

    [Fact]
    public void Offerte_behaelt_einen_Status_des_Auftrags_und_laesst_die_Ablehnung_ohne_Status_11_fallen()
    {
        var offer = Offer.FromLegacy(Legacy(status: 21, declineReason: 4, declineText: "zu teuer"));

        offer.StatusNumber.Should().Be(21);
        offer.DeclineReasonNumber.Should().BeNull();
        offer.DeclineText.Should().BeEmpty();
        offer.LegacyId.Should().Be(4711);
        offer.Number.Should().Be("3002015-1878");
    }

    [Fact]
    public void Offerte_mit_Status_11_behaelt_Ablehnungsgrund_und_Text()
    {
        var offer = Offer.FromLegacy(Legacy(status: OfferStatus.Declined, declineReason: 4, declineText: "zu teuer"));

        offer.DeclineReasonNumber.Should().Be(4);
        offer.DeclineText.Should().Be("zu teuer");
    }

    [Fact]
    public void Ohne_Fremdwaehrung_gilt_Kurs_1_mit_Fremdwaehrung_der_uebernommene_Kurs()
    {
        var home = Offer.FromLegacy(Legacy() with { Pricing = new OfferPricingData(null, null, 1.2345m, true, 1500m, 1500m, 5m) });
        var foreign = Offer.FromLegacy(Legacy() with { Pricing = new OfferPricingData(null, Currency, 1.2345m, false, 0m, 0m, 0m) });

        home.ExchangeRate.Should().Be(1m);
        home.IsFlatRate.Should().BeTrue();
        home.FlatTotal.Should().Be(1500m);
        home.DiscountPercent.Should().Be(5m);
        foreign.CurrencyId.Should().Be(Currency);
        foreign.ExchangeRate.Should().Be(1.2345m);
    }

    [Fact]
    public void Gewandelter_RTF_Text_bleibt_formatiert_und_interne_Notizen_bleiben_reiner_Text()
    {
        var converted = LegacyRtf.ToRichText(@"{\rtf1\ansi {\b Umzug} mit Paketen\par}");
        var legacy = Legacy();

        var offer = Offer.FromLegacy(legacy with
        {
            Data = legacy.Data with { IntroText = converted.RichText, InternalNotes = "Kunde <b>zuerst</b> anrufen" },
        });

        converted.WasRtf.Should().BeTrue();
        offer.IntroText.Should().Contain("<strong>Umzug</strong>");
        offer.InternalNotes.Should().Be("Kunde <b>zuerst</b> anrufen");
    }

    [Fact]
    public void Zu_lange_Texte_lehnt_auch_die_Uebernahme_ab_darum_kuerzt_das_Werkzeug_vorher()
    {
        var legacy = Legacy();

        var act = () => Offer.FromLegacy(legacy with { Data = legacy.Data with { Title = new string('T', Offer.TitleMaxLength + 1) } });

        act.Should().Throw<BusinessRuleViolationException>();
    }

    [Fact]
    public void Etappen_behalten_Nummer_Schluessel_Option_und_leere_Daten_Adressen_ihre_Sortierung()
    {
        var stage = new OfferStageData("Umzug", string.Empty, null, null, new TimeOnly(8, 0), null, "nach Absprache", IsOption: true);
        var addresses = new[]
        {
            new OfferLegacyStageAddress(901, 3, new OfferStageAddressData { TypeNumber = OfferStageAddress.UnloadingType, City = "Bern" }),
            new OfferLegacyStageAddress(900, 1, new OfferStageAddressData { TypeNumber = OfferStageAddress.LoadingType, City = "Zürich" }),
        };

        var offer = Offer.FromLegacy(Legacy() with { Stages = [new OfferLegacyStage(812, 7, stage, addresses)] });

        var imported = offer.Stages.Should().ContainSingle().Which;
        imported.Number.Should().Be(7);
        imported.LegacyId.Should().Be(812);
        imported.IsOption.Should().BeTrue();
        imported.DateFrom.Should().BeNull();
        imported.TimeFrom.Should().Be(new TimeOnly(8, 0));
        imported.Addresses.Select(address => address.LegacyId).Should().Equal(900, 901);
        imported.Addresses.Select(address => address.SortOrder).Should().Equal(1, 3);
    }

    [Fact]
    public void Position_uebernimmt_die_Betraege_unveraendert_und_rechnet_nicht()
    {
        var item = new OfferPositionItem(Guid.NewGuid(), "A-100", new string('B', OfferPosition.ItemNameMaxLength + 20), 4, true, false, null);

        var position = OfferPosition.FromLegacy(
            OfferPositionId.New(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            557,
            (PriceLineKind)99,
            2,
            item,
            new OfferPositionValues(2m, 3.5m, 95m, 95m, 10m),
            new PriceAmounts(665m, 66.5m, 0m, 0m, 0m, 598.45m),
            new PriceAmounts(665m, 66.5m, 0m, 0m, 0m, 598.45m));

        position.Kind.Should().Be(PriceLineKind.Other);
        position.LegacyId.Should().Be(557);
        position.NetAmount.Should().Be(665m);
        position.DiscountAmount.Should().Be(66.5m);
        position.TotalAmount.Should().Be(598.45m, "die Übernahme rechnet nicht neu, auch wenn die Zeile im Altsystem anders gerundet war");
        position.ItemName.Should().HaveLength(OfferPosition.ItemNameMaxLength);
    }

    [Fact]
    public void Position_ohne_Artikel_wird_als_Uebrige_ohne_Artikel_uebernommen()
    {
        var position = OfferPosition.FromLegacy(
            OfferPositionId.New(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            558,
            PriceLineKind.Other,
            1,
            new OfferPositionItem(Guid.Empty, string.Empty, string.Empty, 0, false, false, null),
            new OfferPositionValues(1m, 0m, 50m, 50m, 0m),
            new PriceAmounts(50m, 0m, 0m, 0m, 0m, 50m),
            new PriceAmounts(50m, 0m, 0m, 0m, 0m, 50m));

        position.ItemId.Should().Be(Guid.Empty);
        position.Kind.Should().Be(PriceLineKind.Other);
        position.TotalAmount.Should().Be(50m);
    }

    [Fact]
    public void Summen_der_Uebernahme_sind_als_Stand_der_Uebernahme_gekennzeichnet_ohne_MwSt()
    {
        var offerId = Guid.NewGuid();

        var totals = OfferTotals.FromLegacy(
            offerId,
            new PriceAmounts(1000m, 50m, 0m, 0m, 0m, 950m),
            new PriceAmounts(800m, 40m, 0m, 0m, 0m, 760m),
            Currency,
            1.25m,
            5m);

        totals.OfferId.Should().Be(offerId);
        totals.IsLegacySnapshot.Should().BeTrue();
        totals.SubtotalAmount.Should().Be(1000m);
        totals.DiscountAmount.Should().Be(50m);
        totals.TotalExclVat.Should().Be(950m);
        totals.TotalExclVatForeign.Should().Be(760m);
        totals.VatAmount.Should().BeNull();
        totals.TotalInclVat.Should().BeNull();
        totals.CalculatedCurrencyId.Should().Be(Currency);
        totals.CalculatedExchangeRate.Should().Be(1.25m);
        totals.CalculatedDiscountPercent.Should().Be(5m);
    }

    [Fact]
    public void Verkehrstraeger_behaelt_Summen_Handwert_Freigabe_und_Zeilen_mit_Etappen()
    {
        var stage = OfferStageId.New();
        var line = new OfferCalculationLineLegacyData(
            7001,
            CalculationLineKind.Cost,
            10,
            new OfferCalculationLineData("Packen", null, null, 1.5m, null, 2m, 0m, 0m, 50m, 100m, 10m, false, 0m, null, 0m, 0m, IsIncluded: true),
            CalculationCostSource.ServicePositions,
            10m,
            false,
            110m,
            8.47m,
            [stage]);
        var totals = new CostTotals(null, 100m, 12m, 12m, 112m, 8.47m, 25m);

        var carrier = OfferCarrier.FromLegacy(
            OfferCarrierId.New(),
            OfferId.New(),
            3301,
            OfferCarrierData.New(1) with { IsActive = true },
            isApproved: true,
            totals,
            MarginOverrideKind.Percent,
            12m,
            [line]);

        carrier.LegacyId.Should().Be(3301);
        carrier.IsApproved.Should().BeTrue();
        carrier.ApprovedByUserId.Should().BeNull();
        carrier.CostAmount.Should().Be(100m);
        carrier.SalesAmount.Should().Be(112m);
        carrier.ExtrasSalesAmount.Should().Be(25m);
        carrier.Totals.MarginOverrideKind.Should().Be(MarginOverrideKind.Percent);
        carrier.Totals.MarginOverrideValue.Should().Be(12m);
        carrier.Totals.Revision.Should().Be(0, "die Übernahme erkennt eine unberührte Kalkulation an der Revision 0");
        var imported = carrier.Lines.Should().ContainSingle().Which;
        imported.LegacyId.Should().Be(7001);
        imported.ExchangeRate.Should().Be(1.5m);
        imported.SalesAmount.Should().Be(110m);
        imported.TemplateLineId.Should().BeNull();
        imported.Stages.Select(entry => entry.StageId).Should().Equal(stage);
    }

    [Theory]
    [InlineData(1, false, PriceLineKind.Sales)]
    [InlineData(2, false, PriceLineKind.Service)]
    [InlineData(3, false, PriceLineKind.Rent)]
    [InlineData(3, true, PriceLineKind.WarehouseRent)]
    [InlineData(4, true, PriceLineKind.Fee)]
    [InlineData(5, false, PriceLineKind.Other)]
    [InlineData(8, false, PriceLineKind.Other)]
    [InlineData(9, false, PriceLineKind.Other)]
    public void Art_der_Position_kommt_aus_der_Art_der_heutigen_Artikelgruppe(int groupType, bool isWarehouseRent, PriceLineKind expected)
    {
        PriceLineKinds.FromItemGroup(groupType, isWarehouseRent).Should().Be(expected);
    }

    [Theory]
    [InlineData(false, false, CalculationCostSource.Manual)]
    [InlineData(true, false, CalculationCostSource.ServicePositions)]
    [InlineData(false, true, CalculationCostSource.SalesPositions)]
    public void Herkunft_des_Betrags_einer_Kalkulationszeile_aus_IsServiceItem_und_IsSellItem(bool isService, bool isSales, CalculationCostSource expected)
    {
        QuotationCalculationPlan.CostSourceOf(isService, isSales).Should().Be(expected);
    }

    private static OfferLegacyData Legacy(int status = OfferStatus.Captured, int? declineReason = null, string? declineText = null) =>
        new()
        {
            LegacyId = 4711,
            Number = "3002015-1878",
            Data = new OfferData
            {
                StatusNumber = status,
                DeclineReasonNumber = declineReason,
                DeclineText = declineText,
                OfferDate = new DateOnly(2015, 3, 4),
                DepartmentId = Department,
                Language = "de",
            },
            StatusNumber = status,
            DeclineReasonNumber = declineReason,
            DeclineText = declineText,
        };
}
