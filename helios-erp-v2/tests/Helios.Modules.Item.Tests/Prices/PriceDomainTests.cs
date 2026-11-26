using FluentAssertions;
using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Domain.Prices;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Item.Tests.Prices;

/// <summary>Regeln der Entitäten Preisliste, Periode und Artikelpreis.</summary>
public sealed class PriceDomainTests
{
    private static readonly DateOnly Jan1 = new(2026, 1, 1);
    private static readonly DateOnly Dec31 = new(2026, 12, 31);

    // ----- Preisliste ------------------------------------------------------------------------

    [Fact]
    public void Preisliste_bereinigt_die_Bezeichnung_und_merkt_sich_Bereich_und_alten_Schluessel()
    {
        var department = Guid.NewGuid();

        var list = PriceList.Create(PriceListId.New(), "  Standard \n 2026 ", department, legacyId: 83);

        list.Name.Should().Be("Standard 2026");
        list.DepartmentId.Should().Be(department);
        list.LegacyId.Should().Be(83);
    }

    [Fact]
    public void Preisliste_ohne_Bereich_oder_mit_leerer_Id_hat_keinen_Bereich()
    {
        PriceList.Create(PriceListId.New(), "A", null).DepartmentId.Should().BeNull();
        PriceList.Create(PriceListId.New(), "A", Guid.Empty).DepartmentId.Should().BeNull();
    }

    [Fact]
    public void Preisliste_lehnt_zu_lange_Bezeichnung_ab_und_bleibt_unveraendert()
    {
        var list = PriceList.Create(PriceListId.New(), "Standard", null);

        var act = () => list.Change(new string('x', PriceList.NameMaxLength + 1), Guid.NewGuid());

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("item.price_list.name_too_long");
        list.Name.Should().Be("Standard");
        list.DepartmentId.Should().BeNull();
    }

    [Fact]
    public void Preisliste_braucht_eine_Id()
    {
        var act = () => PriceList.Create(PriceListId.Empty, "A", null);

        act.Should().Throw<ArgumentException>();
    }

    // ----- Periode ---------------------------------------------------------------------------

    [Fact]
    public void Periode_gilt_vom_Von_bis_zum_Bis_Datum_beide_Tage_inklusive()
    {
        var period = PriceListPeriod.Create(PriceListPeriodId.New(), PriceListId.New(), " 2026 ", Jan1, Dec31, legacyId: 140);

        period.Name.Should().Be("2026");
        period.LegacyId.Should().Be(140);
        period.Covers(Jan1).Should().BeTrue();
        period.Covers(Dec31).Should().BeTrue();
        period.Covers(Jan1.AddDays(-1)).Should().BeFalse();
        period.Covers(Dec31.AddDays(1)).Should().BeFalse();
    }

    [Fact]
    public void Periode_darf_einen_einzigen_Tag_dauern_aber_nicht_rueckwaerts_laufen()
    {
        var listId = PriceListId.New();

        PriceListPeriod.Create(PriceListPeriodId.New(), listId, null, Jan1, Jan1).Covers(Jan1).Should().BeTrue();

        var act = () => PriceListPeriod.Create(PriceListPeriodId.New(), listId, null, Dec31, Jan1);
        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("item.price_period.validity_invalid");
    }

    [Fact]
    public void Periode_bleibt_bei_ungueltiger_Aenderung_unveraendert()
    {
        var period = PriceListPeriod.Create(PriceListPeriodId.New(), PriceListId.New(), "2026", Jan1, Dec31);

        var act = () => period.Change("neu", Dec31, Jan1);

        act.Should().Throw<BusinessRuleViolationException>();
        period.Name.Should().Be("2026");
        period.ValidFrom.Should().Be(Jan1);
        period.ValidTo.Should().Be(Dec31);
    }

    [Fact]
    public void Periode_lehnt_zu_lange_Bezeichnung_ab()
    {
        var act = () => PriceListPeriod.Create(
            PriceListPeriodId.New(), PriceListId.New(), new string('x', PriceListPeriod.NameMaxLength + 1), Jan1, Dec31);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("item.price_period.name_too_long");
    }

    [Fact]
    public void Periode_braucht_Id_und_Preisliste()
    {
        var withoutId = () => PriceListPeriod.Create(PriceListPeriodId.Empty, PriceListId.New(), null, Jan1, Dec31);
        var withoutList = () => PriceListPeriod.Create(PriceListPeriodId.New(), PriceListId.Empty, null, Jan1, Dec31);

        withoutId.Should().Throw<ArgumentException>();
        withoutList.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(2026, 12, 31, 2027, 6, 30, true)] // berührt am letzten Tag
    [InlineData(2025, 1, 1, 2026, 1, 1, true)] // berührt am ersten Tag
    [InlineData(2026, 3, 1, 2026, 3, 31, true)] // liegt darin
    [InlineData(2025, 1, 1, 2027, 12, 31, true)] // umschliesst
    [InlineData(2027, 1, 1, 2027, 12, 31, false)] // schliesst an
    [InlineData(2025, 1, 1, 2025, 12, 31, false)] // geht voraus
    public void Ueberschneidung_zaehlt_die_Randtage_mit(int fromYear, int fromMonth, int fromDay, int toYear, int toMonth, int toDay, bool expected)
    {
        var period = PriceListPeriod.Create(PriceListPeriodId.New(), PriceListId.New(), null, Jan1, Dec31);

        period.Overlaps(new DateOnly(fromYear, fromMonth, fromDay), new DateOnly(toYear, toMonth, toDay)).Should().Be(expected);
    }

    [Fact]
    public void EnsureNoOverlap_lehnt_ueberschneidende_Periode_ab_und_laesst_anschliessende_zu()
    {
        var listId = PriceListId.New();
        var existing = PriceListPeriod.Create(PriceListPeriodId.New(), listId, null, Jan1, Dec31);
        var others = new[] { existing };

        var overlapping = () => PriceListPeriod.EnsureNoOverlap(others, null, new DateOnly(2026, 12, 31), new DateOnly(2027, 12, 31));
        var following = () => PriceListPeriod.EnsureNoOverlap(others, null, new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31));

        overlapping.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("item.price_period.overlap");
        following.Should().NotThrow();
    }

    [Fact]
    public void EnsureNoOverlap_uebergeht_die_Periode_selbst_und_geloeschte_Perioden()
    {
        var listId = PriceListId.New();
        var self = PriceListPeriod.Create(PriceListPeriodId.New(), listId, null, Jan1, Dec31);
        var deleted = PriceListPeriod.Create(PriceListPeriodId.New(), listId, null, Jan1, Dec31);
        deleted.MarkDeleted(DateTimeOffset.UtcNow, "anna");

        var act = () => PriceListPeriod.EnsureNoOverlap([self, deleted], self.Id, Jan1, Dec31);

        act.Should().NotThrow();
    }

    // ----- Artikelpreis ----------------------------------------------------------------------

    [Fact]
    public void Preis_merkt_sich_Periode_Artikel_Betrag_und_alten_Schluessel()
    {
        var periodId = PriceListPeriodId.New();
        var itemId = ItemId.New();

        var price = ItemPrice.Create(ItemPriceId.New(), periodId, itemId, 12.35m, legacyId: 17903);

        price.PeriodId.Should().Be(periodId);
        price.ItemId.Should().Be(itemId);
        price.Price.Should().Be(12.35m);
        price.LegacyId.Should().Be(17903);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-25)]
    [InlineData(99_999_999)]
    public void Preis_darf_null_negativ_und_gross_sein(int amount)
    {
        var price = ItemPrice.Create(ItemPriceId.New(), PriceListPeriodId.New(), ItemId.New(), amount);

        price.Price.Should().Be(amount);
    }

    [Fact]
    public void Preis_ausserhalb_des_Bereichs_wird_abgelehnt()
    {
        var tooHigh = () => ItemPrice.Create(ItemPriceId.New(), PriceListPeriodId.New(), ItemId.New(), ItemPrice.PriceMax + 0.01m);
        var tooLow = () => ItemPrice.Create(ItemPriceId.New(), PriceListPeriodId.New(), ItemId.New(), ItemPrice.PriceMin - 0.01m);

        tooHigh.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("item.price.out_of_range");
        tooLow.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("item.price.out_of_range");
    }

    [Fact]
    public void Preis_mit_mehr_als_zwei_Nachkommastellen_wird_abgelehnt_und_bleibt_unveraendert()
    {
        var price = ItemPrice.Create(ItemPriceId.New(), PriceListPeriodId.New(), ItemId.New(), 10m);

        var act = () => price.ChangePrice(10.005m);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("item.price.precision");
        price.Price.Should().Be(10m);
    }

    [Fact]
    public void Preis_braucht_Id_Periode_und_Artikel()
    {
        var withoutId = () => ItemPrice.Create(ItemPriceId.Empty, PriceListPeriodId.New(), ItemId.New(), 1m);
        var withoutPeriod = () => ItemPrice.Create(ItemPriceId.New(), PriceListPeriodId.Empty, ItemId.New(), 1m);
        var withoutItem = () => ItemPrice.Create(ItemPriceId.New(), PriceListPeriodId.New(), ItemId.Empty, 1m);

        withoutId.Should().Throw<ArgumentException>();
        withoutPeriod.Should().Throw<ArgumentException>();
        withoutItem.Should().Throw<ArgumentException>();
    }
}
