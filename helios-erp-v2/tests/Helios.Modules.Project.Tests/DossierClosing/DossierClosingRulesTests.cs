using FluentAssertions;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Application.DossierClosing;

namespace Helios.Modules.Project.Tests.DossierClosing;

/// <summary>Reine Regeln des Abschlusses (R-26 bis R-28, Annahme aus Entwurf 8.4, Paket 4).</summary>
public sealed class DossierClosingRulesTests
{
    private static readonly DateOnly Task1 = new(2026, 11, 20);
    private static readonly DateOnly Invoice1 = new(2026, 11, 22);

    [Fact]
    public void Fruehestes_Datum_ist_das_spaetere_aus_Etappe_und_Rechnung()
    {
        DossierClosingRules.EarliestClosingDate(null, null).Should().BeNull();
        DossierClosingRules.EarliestClosingDate(Task1, null).Should().Be(Task1);
        DossierClosingRules.EarliestClosingDate(null, Invoice1).Should().Be(Invoice1);
        DossierClosingRules.EarliestClosingDate(Task1, Invoice1).Should().Be(Invoice1);
        DossierClosingRules.EarliestClosingDate(Invoice1, Task1).Should().Be(Invoice1);
    }

    [Fact]
    public void Fruehestes_Datum_zaehlt_nur_bekannte_Teile()
    {
        // Ein Adapter, der nur den Auftrag kennt, darf ein Rechnungsdatum nicht ins Spiel bringen.
        var ordersOnly = new DossierClosingFacts(Task1, Invoice1, false, 1, OrdersKnown: true, InvoicesKnown: false, RentAccountKnown: false);
        var nothing = new DossierClosingFacts(Task1, Invoice1, true, 1, OrdersKnown: false, InvoicesKnown: false, RentAccountKnown: false);

        DossierClosingRules.EarliestClosingDate(ordersOnly).Should().Be(Task1);
        DossierClosingRules.EarliestClosingDate(nothing).Should().BeNull();
        DossierClosingRules.HasOpenRentItems(nothing).Should().BeFalse();
    }

    [Fact]
    public void Auftraege_kennt_der_Auftrag_sonst_zaehlen_die_eigenen_Verknuepfungen()
    {
        var known = FakeDossierClosingFacts.Complete(orderCount: 0);

        DossierClosingRules.HasOrders(known, linkedOrderCount: 3).Should().BeFalse();
        DossierClosingRules.HasOrders(known with { OrderCount = 2 }, linkedOrderCount: 0).Should().BeTrue();
        DossierClosingRules.HasOrders(DossierClosingFacts.Unknown, linkedOrderCount: 0).Should().BeFalse();
        DossierClosingRules.HasOrders(DossierClosingFacts.Unknown, linkedOrderCount: 1).Should().BeTrue();
    }

    [Fact]
    public void Ohne_vollstaendige_Fakten_nur_ein_Dossier_ohne_Auftraege()
    {
        var ordersOnly = new DossierClosingFacts(Task1, null, false, 1, OrdersKnown: true, InvoicesKnown: false, RentAccountKnown: false);

        DossierClosingRules.Check(Invoice1, DossierClosingFacts.Unknown, hasOrders: false).Should().Be(DossierClosingProblem.None);
        DossierClosingRules.Check(Invoice1, DossierClosingFacts.Unknown, hasOrders: true).Should().Be(DossierClosingProblem.FactsIncomplete);
        DossierClosingRules.Check(Invoice1, ordersOnly, hasOrders: true).Should().Be(DossierClosingProblem.FactsIncomplete);
        DossierClosingFacts.Unknown.IsComplete.Should().BeFalse();
        FakeDossierClosingFacts.Complete().IsComplete.Should().BeTrue();
    }

    [Fact]
    public void Offenes_Mietartikelkonto_verhindert_jeden_Abschluss()
    {
        var facts = FakeDossierClosingFacts.Complete(latestTask: Task1, openRentItems: true);

        DossierClosingRules.Check(new DateOnly(2099, 12, 31), facts, hasOrders: true).Should().Be(DossierClosingProblem.OpenRentItems);
        DossierClosingRules.CanClose(new DateOnly(2099, 12, 31), facts, hasOrders: true).Should().BeFalse();
    }

    [Fact]
    public void Datum_vor_dem_fruehesten_wird_abgelehnt_der_Tag_selbst_nicht()
    {
        var facts = FakeDossierClosingFacts.Complete(latestTask: Task1, latestInvoice: Invoice1);

        DossierClosingRules.Check(Invoice1.AddDays(-1), facts, hasOrders: true).Should().Be(DossierClosingProblem.BeforeEarliestDate);
        DossierClosingRules.Check(Invoice1, facts, hasOrders: true).Should().Be(DossierClosingProblem.None);
        DossierClosingRules.Check(Invoice1.AddDays(30), facts, hasOrders: true).Should().Be(DossierClosingProblem.None);
    }

    [Fact]
    public void Reihenfolge_der_Pruefungen_Fakten_vor_Mietkonto_vor_Datum()
    {
        var incomplete = new DossierClosingFacts(Task1, null, true, 1, OrdersKnown: true, InvoicesKnown: false, RentAccountKnown: true);
        var openRent = FakeDossierClosingFacts.Complete(latestTask: Task1, openRentItems: true);

        DossierClosingRules.Check(Task1.AddDays(-5), incomplete, hasOrders: true).Should().Be(DossierClosingProblem.FactsIncomplete);
        DossierClosingRules.Check(Task1.AddDays(-5), openRent, hasOrders: true).Should().Be(DossierClosingProblem.OpenRentItems);
    }
}
