using FluentAssertions;
using Helios.Modules.Quotation.Domain.OfferMailing;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Tests.OfferMailing;

/// <summary>Regeln des automatischen Nachfassens (Entwurf «Offerte» 5.9, F-21 bis F-26; Register C-043).</summary>
public sealed class OfferFollowUpRulesTests
{
    private static readonly DateOnly Wednesday = new(2026, 11, 25);
    private static readonly DateTimeOffset CreatedAfter = new(2026, 4, 27, 0, 0, 0, TimeSpan.Zero);
    private static readonly OfferFollowUpPolicy Policy = new(CreatedAfter, IncludeFlatRateOffers: true);

    private static OfferFollowUpFacts Due(
        int status = OfferStatus.Captured,
        bool isDeleted = false,
        bool isOrdered = false,
        DateTimeOffset? createdAt = null,
        DateOnly? offerDate = null,
        int? daysBack = 14,
        int blocks = 1,
        bool isFlatRate = false,
        decimal total = 1000m,
        bool hasEmail = true) =>
        new(status, isDeleted, isOrdered, createdAt ?? new DateTimeOffset(2026, 10, 1, 8, 0, 0, TimeSpan.Zero), offerDate ?? new DateOnly(2026, 11, 11), daysBack, blocks, isFlatRate, total, hasEmail);

    [Fact]
    public void Eine_offene_Offerte_ist_am_Tag_Offertdatum_plus_Tage_faellig() =>
        OfferFollowUpRules.IsDue(Due(offerDate: Wednesday.AddDays(-14)), Wednesday, Policy).Should().BeTrue();

    [Fact]
    public void Einen_Tag_vorher_ist_sie_noch_nicht_faellig() =>
        OfferFollowUpRules.Check(Due(offerDate: Wednesday.AddDays(-13)), Wednesday, Policy).Should().Be(OfferFollowUpSkipReason.NotYetDue);

    [Theory]
    [InlineData(OfferStatus.FollowedUp)]
    [InlineData(OfferStatus.Negotiating)]
    [InlineData(OfferStatus.Declined)]
    [InlineData(OfferStatus.Ordered)]
    public void Nur_Status_1_wird_nachgefasst(int status) =>
        OfferFollowUpRules.Check(Due(status: status), Wednesday, Policy).Should().Be(OfferFollowUpSkipReason.NotOpen);

    [Fact]
    public void Geloescht_und_umgewandelt_werden_uebergangen()
    {
        OfferFollowUpRules.Check(Due(isDeleted: true), Wednesday, Policy).Should().Be(OfferFollowUpSkipReason.Deleted);
        OfferFollowUpRules.Check(Due(isOrdered: true), Wednesday, Policy).Should().Be(OfferFollowUpSkipReason.Ordered);
    }

    [Fact]
    public void Ein_Stichdatum_gilt_fuer_Kandidaten_und_Kopie_F21()
    {
        OfferFollowUpRules.Check(Due(createdAt: CreatedAfter), Wednesday, Policy).Should().Be(OfferFollowUpSkipReason.CreatedTooEarly);
        OfferFollowUpRules.Check(Due(createdAt: CreatedAfter.AddMinutes(1)), Wednesday, Policy).Should().Be(OfferFollowUpSkipReason.None);
    }

    [Theory]
    [InlineData(2026, 11, 28)]
    [InlineData(2026, 11, 29)]
    public void Am_Wochenende_wird_nicht_nachgefasst_F26(int year, int month, int day) =>
        OfferFollowUpRules.Check(Due(), new DateOnly(year, month, day), Policy).Should().Be(OfferFollowUpSkipReason.Weekend);

    [Fact]
    public void Der_Wochentag_kommt_aus_dem_Datum()
    {
        OfferFollowUpRules.IsWorkday(new DateOnly(2026, 11, 23)).Should().BeTrue();
        OfferFollowUpRules.IsWorkday(new DateOnly(2026, 11, 27)).Should().BeTrue();
        OfferFollowUpRules.IsWorkday(new DateOnly(2026, 11, 28)).Should().BeFalse();
    }

    [Fact]
    public void Ohne_Nachfass_Gruppe_oder_Textblock_wird_uebergangen()
    {
        OfferFollowUpRules.Check(Due(daysBack: null), Wednesday, Policy).Should().Be(OfferFollowUpSkipReason.NoMailText);
        OfferFollowUpRules.Check(Due(blocks: 0), Wednesday, Policy).Should().Be(OfferFollowUpSkipReason.NoTextBlock);
    }

    [Fact]
    public void Ohne_Email_beim_Empfaenger_wird_uebergangen() =>
        OfferFollowUpRules.Check(Due(hasEmail: false), Wednesday, Policy).Should().Be(OfferFollowUpSkipReason.NoRecipientEmail);

    [Fact]
    public void Offerten_mit_Total_0_werden_uebergangen_F23() =>
        OfferFollowUpRules.Check(Due(total: 0m), Wednesday, Policy).Should().Be(OfferFollowUpSkipReason.ZeroTotal);

    [Fact]
    public void Pauschalofferten_lassen_sich_per_Einstellung_ausnehmen()
    {
        OfferFollowUpRules.Check(Due(isFlatRate: true), Wednesday, Policy).Should().Be(OfferFollowUpSkipReason.None);
        OfferFollowUpRules.Check(Due(isFlatRate: true), Wednesday, Policy with { IncludeFlatRateOffers = false })
            .Should().Be(OfferFollowUpSkipReason.FlatRateExcluded);
    }

    [Theory]
    [InlineData(7, 59, false)]
    [InlineData(8, 0, true)]
    [InlineData(16, 59, true)]
    [InlineData(17, 0, false)]
    public void Das_Versandfenster_schliesst_den_Beginn_ein_und_das_Ende_aus(int hour, int minute, bool inside) =>
        OfferFollowUpRules.IsInWindow(new TimeOnly(hour, minute), new TimeOnly(8, 0), new TimeOnly(17, 0)).Should().Be(inside);

    [Fact]
    public void Ein_Fenster_ueber_Mitternacht_ist_moeglich()
    {
        OfferFollowUpRules.IsInWindow(new TimeOnly(23, 0), new TimeOnly(22, 0), new TimeOnly(6, 0)).Should().BeTrue();
        OfferFollowUpRules.IsInWindow(new TimeOnly(5, 59), new TimeOnly(22, 0), new TimeOnly(6, 0)).Should().BeTrue();
        OfferFollowUpRules.IsInWindow(new TimeOnly(12, 0), new TimeOnly(22, 0), new TimeOnly(6, 0)).Should().BeFalse();
    }

    [Fact]
    public void Pauschal_Rabatt_auf_den_Pauschalbetrag_auf_5_Rappen_F23()
    {
        var result = OfferFollowUpRules.ApplyDiscount(new OfferFollowUpPricing(true, 1234.55m, 0m, HomeCurrencyIsChf: true), [], 2.5m);

        result.Target.Should().Be(OfferFollowUpDiscountTarget.FlatTotal);
        // 1234.55 × 0.975 = 1203.68625 → 1203.70
        result.FlatTotal.Should().Be(1203.70m);
        result.LineDiscounts.Should().BeEmpty();
    }

    [Fact]
    public void Pauschal_ohne_CHF_als_Hauswaehrung_auf_Rappen() =>
        OfferFollowUpRules.ApplyDiscount(new OfferFollowUpPricing(true, 1234.55m, 0m, HomeCurrencyIsChf: false), [], 2.5m)
            .FlatTotal.Should().Be(1203.69m);

    [Fact]
    public void Mit_Gesamtrabatt_steigt_er_um_den_Satz_F24()
    {
        var result = OfferFollowUpRules.ApplyDiscount(new OfferFollowUpPricing(false, 0m, 10m, true), [Line(PriceLineKind.Service, 0m)], 5m);

        result.Target.Should().Be(OfferFollowUpDiscountTarget.HeaderDiscount);
        result.HeaderDiscountPercent.Should().Be(15m);
        result.LineDiscounts.Should().BeEmpty();
    }

    [Fact]
    public void Der_Gesamtrabatt_steigt_hoechstens_auf_100() =>
        OfferFollowUpRules.ApplyDiscount(new OfferFollowUpPricing(false, 0m, 98m, true), [], 5m).HeaderDiscountPercent.Should().Be(100m);

    [Fact]
    public void Ohne_Gesamtrabatt_steigt_der_Rabatt_jeder_berechtigten_Zeile_ausser_Gebuehren()
    {
        var service = Line(PriceLineKind.Service, 10m);
        var sale = Line(PriceLineKind.Sales, 0m);
        var notAllowed = Line(PriceLineKind.Sales, 0m, isDiscountAllowed: false);
        var fee = Line(PriceLineKind.Fee, 0m);
        var full = Line(PriceLineKind.Rent, 100m);

        var result = OfferFollowUpRules.ApplyDiscount(new OfferFollowUpPricing(false, 0m, 0m, true), [service, sale, notAllowed, fee, full], 2.5m);

        result.Target.Should().Be(OfferFollowUpDiscountTarget.LineDiscounts);
        result.LineDiscounts.Should().BeEquivalentTo(new Dictionary<Guid, decimal> { [service.Id] = 12.5m, [sale.Id] = 2.5m });
    }

    [Fact]
    public void Ein_Satz_ausserhalb_0_bis_100_ist_ein_Fehler()
    {
        var act = () => OfferFollowUpRules.ApplyDiscount(new OfferFollowUpPricing(false, 0m, 0m, true), [], 101m);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData("5", 5)]
    [InlineData("2.5", 2.5)]
    [InlineData("12.75", 12.75)]
    [InlineData("10", 10.00)]
    public void Der_Satz_steht_ohne_ueberfluessige_Nullen_F25(string expected, decimal rate) =>
        OfferFollowUpRules.FormatRate(rate).Should().Be(expected);

    private static OfferFollowUpLine Line(PriceLineKind kind, decimal discount, bool isDiscountAllowed = true) =>
        new(Guid.NewGuid(), kind, isDiscountAllowed, discount);
}
