using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Domain;

/// <summary>Verteilung, Reservierung, Geräteliste, Monatsdossier und Buchungsart der Handbuchung (WR-52, WR-53, WR-55, WR-62, WR-93).</summary>
public sealed class OrderRulesTests
{
    private static readonly Guid L1 = Guid.Parse("0a5e0000-0000-4000-8000-0000000000a1");
    private static readonly Guid L2 = Guid.Parse("0a5e0000-0000-4000-8000-0000000000a2");
    private static readonly Guid L3 = Guid.Parse("0a5e0000-0000-4000-8000-0000000000a3");

    [Fact]
    public void Verteilung_in_der_Reihenfolge_der_Zeilen()
    {
        var lines = new[] { new LineOpen(L1, 2m, 0m), new LineOpen(L2, 3m, 0m), new LineOpen(L3, 4m, 0m) };

        var result = LineAllocation.Distribute(4m, lines, allowOverbooking: false);

        result.IsAllocated.Should().BeTrue();
        result.Shares.Should().Equal(new LineShare(L1, 2m), new LineShare(L2, 2m));
    }

    [Fact]
    public void Teillieferung_zaehlt_nur_die_offene_Menge()
    {
        var lines = new[] { new LineOpen(L1, 5m, 4m), new LineOpen(L2, 3m, 3m), new LineOpen(L3, 4m, 1m) };

        var result = LineAllocation.Distribute(3m, lines, allowOverbooking: false);

        result.Shares.Should().Equal(new LineShare(L1, 1m), new LineShare(L3, 2m));
    }

    [Fact]
    public void Rest_auf_die_letzte_Zeile_nur_mit_Ueberbuchen()
    {
        var lines = new[] { new LineOpen(L1, 2m, 0m), new LineOpen(L2, 1m, 0m) };

        LineAllocation.Distribute(5m, lines, allowOverbooking: true).Shares
            .Should().Equal(new LineShare(L1, 2m), new LineShare(L2, 3m));

        var refused = LineAllocation.Distribute(5m, lines, allowOverbooking: false);
        refused.IsAllocated.Should().BeFalse();
        refused.Rule.Should().Be(WmsRuleNames.LineOverbooked);
        refused.Shares.Should().BeEmpty();
    }

    [Fact]
    public void Ohne_Zeile_keine_Verteilung()
    {
        LineAllocation.Distribute(1m, [], allowOverbooking: true).Rule.Should().Be(WmsRuleNames.LineNotOnTask);
    }

    [Fact]
    public void Reserviert_ist_die_offene_Menge_nie_negativ()
    {
        ReservedQuantity.Of([new LineOpen(L1, 5m, 2m), new LineOpen(L2, 3m, 7m), new LineOpen(L3, 1m, 0m)]).Should().Be(4m);
        ReservedQuantity.Of([]).Should().Be(0m);
    }

    [Theory]
    [InlineData("2026-12-17", "2026-12-18")] // Donnerstag → Freitag
    [InlineData("2026-12-18", "2026-12-21")] // Freitag → Montag
    [InlineData("2026-12-19", "2026-12-21")] // Samstag → Montag
    [InlineData("2026-12-20", "2026-12-21")] // Sonntag → Montag
    public void Geraeteliste_bis_zum_naechsten_Arbeitstag(string today, string to)
    {
        var day = DateOnly.Parse(today, System.Globalization.CultureInfo.InvariantCulture);

        var window = DeviceListWindow.For(day, "ZH", new HashSet<string> { "IET" });

        window.Should().Be(new DeviceListWindow(day, DateOnly.Parse(to, System.Globalization.CultureInfo.InvariantCulture)));
        window.Contains(day).Should().BeTrue();
        window.Contains(day.AddDays(-1)).Should().BeFalse();
    }

    [Fact]
    public void Geraeteliste_IET_ohne_Datumsgrenze()
    {
        var window = DeviceListWindow.For(new DateOnly(2026, 12, 17), " iet ", new HashSet<string> { "IET" });

        window.Should().Be(new DeviceListWindow(null, null));
        window.Contains(new DateOnly(2030, 1, 1)).Should().BeTrue();
    }

    [Fact]
    public void Monatsdossier_nach_Monat_und_Jahr_F_WK_17()
    {
        MonthDossierKey.Of(new DateOnly(2026, 12, 31)).Should().Be(new MonthDossierKey(2026, 12));
        MonthDossierKey.Of(new DateOnly(2027, 1, 1)).Should().Be(new MonthDossierKey(2027, 1));
        MonthDossierKey.Of(new DateOnly(2025, 12, 5)).Should().NotBe(MonthDossierKey.Of(new DateOnly(2026, 12, 5)), "derselbe Monat eines anderen Jahrs ist ein anderes Dossier");
        new MonthDossierKey(2027, 1).FirstDay.Should().Be(new DateOnly(2027, 1, 1));
        new MonthDossierKey(2026, 11).Contains(new DateOnly(2025, 11, 30)).Should().BeFalse();
    }

    [Fact]
    public void Name_des_Monatsdossiers_je_Sprache()
    {
        MonthDossierName.Format(2026, 11, "de").Should().Be("Lager Monatsdossier November 2026");
        MonthDossierName.Format(2027, 3, "de").Should().Be("Lager Monatsdossier März 2027");
        MonthDossierName.Format(2027, 3, "fr", "Dossier mensuel {0} {1}").Should().Be("Dossier mensuel mars 2027");
        MonthDossierName.Format(2027, 3, "xx").Should().Be("Lager Monatsdossier März 2027");
    }

    [Theory]
    [InlineData(BookingMode.Store, false, WmsBookingKind.Store)]
    [InlineData(BookingMode.Store, true, WmsBookingKind.ReceiveForOrder)]
    [InlineData(BookingMode.Remove, false, WmsBookingKind.Dispose)]
    [InlineData(BookingMode.Remove, true, WmsBookingKind.IssueForOrder)]
    [InlineData(BookingMode.Move, false, WmsBookingKind.Relocate)]
    public void Buchungsart_der_Handbuchung_WR93(BookingMode mode, bool hasTask, WmsBookingKind expected)
    {
        WmsDeskBookingPlan.KindFor(mode, hasTask).Should().Be(expected);
    }

    [Fact]
    public void Umlagern_mit_Etappe_ist_nicht_zulaessig()
    {
        WmsDeskBookingPlan.KindFor(BookingMode.Move, hasTask: true).Should().BeNull();
    }
}
