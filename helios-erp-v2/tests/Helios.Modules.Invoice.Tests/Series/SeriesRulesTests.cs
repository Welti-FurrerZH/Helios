using FluentAssertions;
using Helios.Modules.Invoice.Application.Series;
using Helios.Modules.Invoice.Domain.Series;

namespace Helios.Modules.Invoice.Tests.Series;

/// <summary>Reine Regeln der Serienfakturierung (Entwurf 4.15, R-80; Sammeldruck 5.9).</summary>
public sealed class SeriesRulesTests
{
    [Theory]
    [InlineData(2026, 1, 3, 31)]
    [InlineData(2026, 2, 6, 30)]
    [InlineData(2026, 3, 9, 30)]
    [InlineData(2026, 4, 12, 31)]
    public void Das_Quartal_setzt_das_Periodenende_auf_seinen_letzten_Tag(int year, int quarter, int month, int day)
    {
        SeriesRules.QuarterEnd(year, quarter).Should().Be(new DateOnly(year, month, day));
        SeriesRules.QuarterOf(new DateOnly(year, month, 1)).Should().Be(quarter);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void Ein_Quartal_ausserhalb_von_1_bis_4_wird_abgelehnt(int quarter)
    {
        var act = () => SeriesRules.QuarterEnd(2026, quarter);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Derselbe_offene_Zeitraum_traegt_in_jedem_Vorschlag_denselben_Schluessel()
    {
        var line = Guid.NewGuid();
        var from = new DateOnly(2026, 10, 1);
        var to = new DateOnly(2026, 12, 31);

        var key = SeriesRules.RentLineKey(line, from, to);

        key.Should().Be(SeriesRules.RentLineKey(line, from, to));
        key.Should().NotBe(SeriesRules.RentLineKey(line, from, to.AddDays(-1)));
        key.Should().NotBe(SeriesRules.RentLineKey(Guid.NewGuid(), from, to));
        SeriesRules.IsRentLineKey(key).Should().BeTrue();
        SeriesRules.IsRentLineKey("m:1").Should().BeFalse();
        SeriesRules.IsRentLineKey(SeriesRules.StoredLineKey(Guid.NewGuid())).Should().BeFalse();
        SeriesRules.IsRentLineKey(null).Should().BeFalse();
    }

    /// <summary>R-86: Was auf einer nicht gelöschten Rechnung steht, wird nicht erneut vorgeschlagen.</summary>
    [Fact]
    public void Eine_Periode_ist_fakturiert_wenn_sich_der_Zeitraum_derselben_Mietkonto_Position_ueberschneidet()
    {
        var line = Guid.NewGuid();
        BilledRentPeriod[] billed = [new(line, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31))];

        SeriesRules.IsBilled(line, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), billed).Should().BeTrue();
        SeriesRules.IsBilled(line, new DateOnly(2026, 10, 31), new DateOnly(2026, 11, 30), billed).Should().BeTrue("beide Grenzen zählen");
        SeriesRules.IsBilled(line, new DateOnly(2026, 9, 1), new DateOnly(2026, 12, 31), billed).Should().BeTrue("der Zeitraum umfasst die fakturierte Periode");
        SeriesRules.IsBilled(line, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), billed).Should().BeFalse("die nächste Periode ist offen");
        SeriesRules.IsBilled(Guid.NewGuid(), new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), billed).Should().BeFalse("eine andere Mietkonto-Position");
        SeriesRules.IsBilled(line, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), []).Should().BeFalse();
    }

    [Fact]
    public void Der_Sammeldruck_ordnet_nach_Nummer_oder_nach_Kunde_und_dann_Nummer()
    {
        var invoices = new[] { (Number: (long?)30, Customer: "Beta"), (Number: (long?)10, Customer: "Gamma"), (Number: (long?)20, Customer: "alpha"), (Number: (long?)5, Customer: "Beta") };

        var byNumber = SeriesRules.SortForPrint(invoices, SeriesPrintSort.Number, invoice => invoice.Number, invoice => invoice.Customer);
        var byCustomer = SeriesRules.SortForPrint(invoices, SeriesPrintSort.Customer, invoice => invoice.Number, invoice => invoice.Customer);

        byNumber.Select(invoice => invoice.Number).Should().Equal(5, 10, 20, 30);
        byCustomer.Select(invoice => invoice.Number).Should().Equal(20, 5, 30, 10);
    }

    [Fact]
    public void Eine_lange_Meldung_wird_auf_die_Laenge_der_Zeile_des_Laufs_gekuerzt()
    {
        SeriesRules.Shorten("  kurz  ", 20).Should().Be("kurz");
        SeriesRules.Shorten(new string('x', 600), 500).Should().HaveLength(500).And.EndWith("…");
        SeriesRules.Shorten(null, 10).Should().BeEmpty();
    }

    /// <summary>Die Zustände der Maske sind die der Domäne (die Oberfläche erhält sie als Zahl).</summary>
    [Fact]
    public void Die_Zustaende_der_Maske_entsprechen_denen_des_Laufs()
    {
        SeriesRules.ItemState.Proposed.Should().Be((int)InvoiceSeriesItemState.Proposed);
        SeriesRules.ItemState.Saved.Should().Be((int)InvoiceSeriesItemState.Saved);
        SeriesRules.ItemState.Finalized.Should().Be((int)InvoiceSeriesItemState.Finalized);
        SeriesRules.ItemState.Failed.Should().Be((int)InvoiceSeriesItemState.Failed);
        SeriesRules.RunState.Open.Should().Be((int)InvoiceSeriesRunState.Open);
        SeriesRules.RunState.Finalized.Should().Be((int)InvoiceSeriesRunState.Finalized);
    }
}
