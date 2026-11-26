using FluentAssertions;
using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Tests.OfferPositions;

/// <summary>Regeln der Position, ihrer Vorgaben und der Summen (Entwurf Offerte 3.4, 4.1).</summary>
public sealed class OfferPositionTests
{
    [Fact]
    public void Eine_neue_Position_traegt_die_Abschrift_des_Artikels_und_noch_keine_Betraege()
    {
        var item = new OfferPositionItem(Guid.NewGuid(), " A-100 ", " Umzugsmitarbeiter ", 4, true, false, PositionData.VatA);

        var position = OfferPosition.Create(
            OfferPositionId.New(),
            PositionData.OfferId,
            PositionData.FixedStage,
            PriceLineKind.Service,
            3,
            item,
            new OfferPositionValues(1m, 3.5m, 95m, 95m, 0m));

        position.ItemNumber.Should().Be("A-100");
        position.ItemName.Should().Be("Umzugsmitarbeiter");
        position.UnitNumber.Should().Be(4);
        position.VatCodeId.Should().Be(PositionData.VatA);
        position.SortOrder.Should().Be(3);
        position.UsesFactor.Should().BeTrue();
        position.TotalAmount.Should().Be(0m);
        position.LegacyId.Should().BeNull();
    }

    [Theory]
    [InlineData(1.005, 0, 10, 0)]
    [InlineData(1, 0.001, 10, 0)]
    [InlineData(1, 0, 10.001, 0)]
    [InlineData(1, 0, 10, 100.01)]
    [InlineData(1, 0, 10, -1)]
    [InlineData(1, 0, 10, 0.125)]
    [InlineData(100000000, 0, 10, 0)]
    [InlineData(1, 0, 100000000, 0)]
    public void Ungueltige_Eingaben_werden_abgelehnt(double quantity, double period, double price, double discount)
    {
        var position = PositionData.Position(PriceLineKind.Sales, 1m, 0m, 10m);

        var act = () => position.Change(new OfferPositionValues((decimal)quantity, (decimal)period, (decimal)price, (decimal)price, (decimal)discount));

        act.Should().Throw<BusinessRuleViolationException>();
        position.Quantity.Should().Be(1m, "eine abgelehnte Eingabe ändert nichts");
    }

    [Fact]
    public void Negative_Mengen_und_Preise_sind_zulaessig()
    {
        var position = PositionData.Position(PriceLineKind.Sales, -0.5m, 0m, -20.01m);

        position.Quantity.Should().Be(-0.5m);
        position.UnitPrice.Should().Be(-20.01m);
    }

    [Fact]
    public void Eine_unbekannte_Art_wird_abgelehnt()
    {
        var act = () => PositionData.Position((PriceLineKind)5, 1m, 0m, 10m);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.offer_position.kind_invalid");
    }

    [Fact]
    public void Eine_zu_lange_Bezeichnung_wird_abgelehnt_bei_der_Uebernahme_gekuerzt()
    {
        var item = PositionData.Item(name: new string('x', OfferPosition.ItemNameMaxLength + 1));
        var values = new OfferPositionValues(1m, 0m, 10m, 10m, 0m);

        var create = () => OfferPosition.Create(OfferPositionId.New(), PositionData.OfferId, PositionData.FixedStage, PriceLineKind.Sales, 1, item, values);
        create.Should().Throw<BusinessRuleViolationException>();

        var legacy = OfferPosition.FromLegacy(
            OfferPositionId.New(),
            PositionData.OfferId,
            PositionData.FixedStage,
            4711,
            PriceLineKind.Sales,
            1,
            item,
            values,
            new PriceAmounts(10m, 1m, 0m, 0m, 0m, 9m),
            new PriceAmounts(10.70m, 1.07m, 0m, 0m, 0m, 9.63m));
        legacy.ItemName.Should().HaveLength(OfferPosition.ItemNameMaxLength);
        legacy.LegacyId.Should().Be(4711);
        legacy.NetAmount.Should().Be(10m);
        legacy.DiscountAmount.Should().Be(1m);
        legacy.TotalAmount.Should().Be(9m, "Altdaten werden nicht neu gerechnet");
        legacy.TotalAmountForeign.Should().Be(9.63m);
    }

    [Fact]
    public void Das_Ergebnis_einer_anderen_Position_wird_abgelehnt()
    {
        var position = PositionData.Position(PriceLineKind.Sales, 1m, 0m, 10m);
        var foreignResult = new PriceLineResult(Guid.NewGuid(), 0m, PriceAmounts.Zero, PriceAmounts.Zero);

        var act = () => position.ApplyCalculation(foreignResult);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Die_Kopie_behaelt_Eingaben_und_Betraege_und_erhaelt_Offerte_und_Etappe_des_Ziels()
    {
        var original = PositionData.ServiceT05(PositionData.VatA);
        PositionData.Recalculate(PositionData.Terms(), OfferTotals.Create(PositionData.OfferId), [original]);
        var targetOffer = Guid.NewGuid();
        var targetStage = Guid.NewGuid();

        var copy = original.CopyTo(OfferPositionId.New(), targetOffer, targetStage);

        copy.Id.Should().NotBe(original.Id);
        copy.OfferId.Should().Be(targetOffer);
        copy.StageId.Should().Be(targetStage);
        copy.Should().BeEquivalentTo(original, options => options
            .ComparingByMembers<OfferPosition>()
            .Excluding(position => position.Id)
            .Excluding(position => position.OfferId)
            .Excluding(position => position.StageId));
    }

    [Theory]
    [InlineData("08:00", "11:30", 3.5)]
    [InlineData("08:00", "08:20", 0.33)]
    [InlineData("07:45", "17:00", 9.25)]
    [InlineData("11:30", "08:00", 0)]
    [InlineData("08:00", "08:00", 0)]
    public void Stunden_einer_neuen_Dienstleistung_aus_den_Zeiten_der_Etappe(string from, string to, double expected)
    {
        OfferPositionDefaults.ServiceHours(TimeOnly.Parse(from), TimeOnly.Parse(to)).Should().Be((decimal)expected);
    }

    [Fact]
    public void Ohne_beide_Zeiten_hat_eine_neue_Dienstleistung_0_Stunden()
    {
        OfferPositionDefaults.ServiceHours(null, new TimeOnly(10, 0)).Should().Be(0m);
        OfferPositionDefaults.ServiceHours(new TimeOnly(10, 0), null).Should().Be(0m);
    }

    [Theory]
    [InlineData(PriceLineKind.Rent, 1)]
    [InlineData(PriceLineKind.WarehouseRent, 1)]
    [InlineData(PriceLineKind.Sales, 0)]
    [InlineData(PriceLineKind.Fee, 0)]
    [InlineData(PriceLineKind.FlatNational, 0)]
    public void Periode_einer_neuen_Position_je_Art(PriceLineKind kind, int expected)
    {
        OfferPositionDefaults.Period(kind, new TimeOnly(8, 0), new TimeOnly(12, 0)).Should().Be(expected);
    }

    [Fact]
    public void Periode_einer_neuen_Dienstleistung_sind_die_Stunden_der_Etappe()
    {
        OfferPositionDefaults.Period(PriceLineKind.Service, new TimeOnly(8, 0), new TimeOnly(12, 0)).Should().Be(4m);
    }

    [Fact]
    public void Neue_Summen_wurden_noch_nie_gerechnet_und_nehmen_den_heutigen_Kopf_als_Ausgangslage()
    {
        var totals = OfferTotals.Create(PositionData.OfferId);
        var terms = PositionData.Terms(5m, PositionData.Euro, 0.9345m);

        totals.HasCalculation.Should().BeFalse();
        totals.CalculatedTerms(terms).Should().Be(terms);
        totals.Id.Value.Should().Be(PositionData.OfferId);
    }

    [Fact]
    public void Uebernommene_Summen_gelten_als_gerechnet_mit_dem_Kopf_der_Offerte()
    {
        var totals = OfferTotals.FromLegacy(
            PositionData.OfferId,
            new PriceAmounts(1000m, 50m, 0m, 0m, 0m, 950m),
            new PriceAmounts(1070.09m, 53.50m, 0m, 0m, 0m, 1016.59m),
            PositionData.Euro,
            0.9345m,
            5m);

        totals.IsLegacySnapshot.Should().BeTrue();
        totals.HasCalculation.Should().BeTrue();
        totals.VatAmount.Should().BeNull();
        totals.TotalInclVat.Should().BeNull();
        totals.TotalExclVat.Should().Be(950m);
        totals.CalculatedTerms(PositionData.Terms()).Should().Be(PositionData.Terms(5m, PositionData.Euro, 0.9345m));
    }

    [Fact]
    public void Die_Kopie_der_Summen_traegt_dieselben_Betraege_und_MwSt_Zeilen()
    {
        var totals = OfferTotals.Create(PositionData.OfferId);
        PositionData.Recalculate(PositionData.Terms(), totals, [PositionData.ServiceT05(PositionData.VatA), PositionData.SalesT07(PositionData.VatB)]);
        var target = Guid.NewGuid();

        var copy = totals.CopyTo(target);

        copy.OfferId.Should().Be(target);
        copy.TotalExclVat.Should().Be(totals.TotalExclVat);
        copy.VatAmount.Should().Be(totals.VatAmount);
        copy.TotalInclVat.Should().Be(totals.TotalInclVat);
        copy.VatLines().Should().Equal(totals.VatLines());
        copy.HasCalculation.Should().BeTrue();
    }
}
