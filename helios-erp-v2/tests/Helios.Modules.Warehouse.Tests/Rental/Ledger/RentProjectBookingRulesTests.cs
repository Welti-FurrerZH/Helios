using FluentAssertions;
using Helios.Modules.Warehouse.Application.Rental.Ledger;
using Helios.Modules.Warehouse.Domain.Rental;

namespace Helios.Modules.Warehouse.Tests.Rental.Ledger;

/// <summary>
/// Regeln der Projektbuchungen aus dem Mietverlauf (Paket MU; Entwurf Mietkonto R-55, R-56): Stichtag,
/// Anzahl, Ansatz, Kostenstelle und die Schlüssel der Bestätigung.
/// </summary>
public sealed class RentProjectBookingRulesTests
{
    private static readonly DateOnly _firstDate = new(2024, 7, 1);

    [Fact]
    public void Bestand_zaehlt_ab_dem_Stichtag_nach_Datum_von_der_Etappe()
    {
        var created = new DateTimeOffset(2026, 11, 2, 4, 0, 0, TimeSpan.Zero);

        RentProjectBookingRules.IsDue(RentHistoryEntryKind.Balance, new DateOnly(2024, 6, 30), created, _firstDate).Should().BeFalse();
        RentProjectBookingRules.IsDue(RentHistoryEntryKind.Balance, new DateOnly(2024, 7, 1), created, _firstDate).Should().BeTrue();
    }

    [Fact]
    public void Verkauf_zaehlt_ab_dem_Stichtag_nach_dem_Erstelldatum_in_Schweizer_Zeit()
    {
        var oldTask = new DateOnly(2019, 3, 4);

        // 30.06.2024 22:30 UTC ist der 01.07.2024 00:30 in Zürich (Sommerzeit).
        RentProjectBookingRules.IsDue(RentHistoryEntryKind.Sale, oldTask, new DateTimeOffset(2024, 6, 30, 22, 30, 0, TimeSpan.Zero), _firstDate)
            .Should().BeTrue();
        RentProjectBookingRules.IsDue(RentHistoryEntryKind.Sale, oldTask, new DateTimeOffset(2024, 6, 30, 21, 30, 0, TimeSpan.Zero), _firstDate)
            .Should().BeFalse();
    }

    [Fact]
    public void Das_Buchungsdatum_ist_Datum_von_der_Etappe()
    {
        RentProjectBookingRules.BookingDate(new DateOnly(2026, 10, 5)).Should().Be(new DateOnly(2026, 10, 5));
    }

    [Fact]
    public void Bei_Verkauf_zaehlt_die_Menge_der_Journalzeile_nicht_der_Saldo()
    {
        // F-12: Der Verkauf setzt den Saldo auf 0; das Original buchte trotzdem den Saldo bzw. die ganze Liefermenge.
        RentProjectBookingRules.Quantity(RentHistoryEntryKind.Sale, quantity: 3m, balance: 0m).Should().Be(3m);
        RentProjectBookingRules.Quantity(RentHistoryEntryKind.Balance, quantity: 10m, balance: 4m).Should().Be(4m);
    }

    [Theory]
    [InlineData(30.0, 1.0)]
    [InlineData(10.0, 0.333333)]
    [InlineData(20.0, 0.666667)]
    public void Der_Ansatz_bei_Bestand_ist_der_Preis_je_Tag_auf_sechs_Stellen(double unitPrice, double expected)
    {
        RentProjectBookingRules.Rate(RentHistoryEntryKind.Balance, hasPrice: true, (decimal)unitPrice, daysPerMonth: 30)
            .Should().Be((decimal)expected);
    }

    [Fact]
    public void Der_Ansatz_bei_Verkauf_ist_der_Preis_und_ohne_Preis_null()
    {
        RentProjectBookingRules.Rate(RentHistoryEntryKind.Sale, hasPrice: true, 45.5m, 30).Should().Be(45.5m);
        RentProjectBookingRules.Rate(RentHistoryEntryKind.Balance, hasPrice: false, 99m, 30).Should().Be(0m);
        RentProjectBookingRules.Rate(RentHistoryEntryKind.Sale, hasPrice: false, 99m, 30).Should().Be(0m);
    }

    [Theory]
    [InlineData(7, "007")]
    [InlineData(42, "042")]
    [InlineData(123, "123")]
    [InlineData(1234, "1234")]
    public void Die_Kostenstelle_ist_die_Spartennummer_dreistellig(int branch, string expected)
    {
        RentProjectBookingRules.CostCenter(branch).Should().Be(expected);
    }

    [Fact]
    public void Ohne_Sparte_bleibt_die_Kostenstelle_leer()
    {
        RentProjectBookingRules.CostCenter(null).Should().BeEmpty();
    }

    [Fact]
    public void Die_Schluessel_der_Bestaetigung_sind_eindeutig_positiv_und_sortiert()
    {
        RentProjectBookingRules.DistinctKeys([5, 3, 5, 0, -1, 4]).Should().Equal(3, 4, 5);
    }

    [Fact]
    public void Bereitgestellt_und_bestaetigt_werden_nur_abgeschlossene_nicht_gescheiterte_Laeufe()
    {
        var now = new DateTimeOffset(2026, 12, 2, 4, 0, 0, TimeSpan.Zero);
        var running = RentHistoryRun.Start(new DateOnly(2026, 12, 2));
        var completed = RentHistoryRun.Start(new DateOnly(2026, 12, 1));
        completed.Complete(now);
        var failed = RentHistoryRun.Start(new DateOnly(2026, 11, 30));
        failed.Fail(now);

        RentProjectBookingRules.IsDeliverable(running).Should().BeFalse();
        RentProjectBookingRules.IsDeliverable(completed).Should().BeTrue();
        RentProjectBookingRules.IsDeliverable(failed).Should().BeFalse();
    }

    [Theory]
    [InlineData(1, 200, 200, true, 201)]
    [InlineData(1, 200, 37, false, 37)]
    [InlineData(3, 200, 200, false, 600)]
    [InlineData(3, 200, 0, false, 400)]
    [InlineData(1, 200, 0, false, 0)]
    public void Die_Gesamtzahl_ist_eine_Untergrenze_die_die_naechste_Seite_richtig_anzeigt(int page, int size, int rows, bool hasMore, int expected)
    {
        RentProjectBookingRules.TotalAtLeast(page, size, rows, hasMore).Should().Be(expected);
    }

    [Fact]
    public void Die_Gesamtzahl_laeuft_bei_grossen_Seiten_nicht_ueber()
    {
        RentProjectBookingRules.TotalAtLeast(int.MaxValue, 200, 0, false).Should().Be(int.MaxValue);
    }

    [Fact]
    public void Der_Zaehlbereich_der_Bereiche_ohne_Leistungsart_folgt_der_Seite()
    {
        RentProjectBookingRules.SkippedRange(1, 500, [510, 520], hasMore: true).Should().Be((500L, (long?)520));
        RentProjectBookingRules.SkippedRange(1, 500, [510, 520], hasMore: false).Should().Be((500L, (long?)null));
        RentProjectBookingRules.SkippedRange(1, 0, [], hasMore: false).Should().Be((0L, (long?)null));
        RentProjectBookingRules.SkippedRange(2, 500, [610, 620], hasMore: true).Should().Be((609L, (long?)620));
        RentProjectBookingRules.SkippedRange(2, 500, [], hasMore: false).Should().BeNull();
    }
}
