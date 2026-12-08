#if HELIOS_LEGACY_IMPORT
using System.Globalization;
using FluentAssertions;
using Helios.LegacyImport;

namespace Helios.Modules.Invoice.Tests.Import;

/// <summary>
/// Regeln für Periodenzahl (Fehler D, F-23) und «von»/«bis» der Perioden (Fehler A) im Befehl
/// «invoices», ohne Export und ohne Datenbank. Alle Daten und Zahlen sind erfunden.
/// </summary>
public sealed class InvoiceLegacyPeriodsTests
{
    private static readonly Func<DateOnly, DateOnly?> NoPrevious = _ => null;

    [Theory]
    [InlineData("1", "0.50", "0.50", InvoiceLegacyPeriodCountSource.LineFactor)]
    [InlineData("3", "2.50", "2.50", InvoiceLegacyPeriodCountSource.LineFactor)]
    [InlineData("0", "0.25", "0.25", InvoiceLegacyPeriodCountSource.LineFactor)]
    [InlineData("-1", "-0.50", "-0.50", InvoiceLegacyPeriodCountSource.LineFactor)]
    [InlineData("1", "1.00", "1", InvoiceLegacyPeriodCountSource.Stored)]
    [InlineData("2", "3.00", "2", InvoiceLegacyPeriodCountSource.Mismatch)]
    [InlineData("0", "0.50", "0", InvoiceLegacyPeriodCountSource.Mismatch)]
    public void Count_nimmt_den_Faktor_nur_wenn_seine_kaufmaennische_Rundung_die_gespeicherte_Zahl_ergibt(
        string stored, string factor, string expected, InvoiceLegacyPeriodCountSource source)
    {
        var result = InvoiceLegacyPeriods.Count(Number(stored), Number(factor));

        result.Period.Should().Be(Number(expected));
        result.Source.Should().Be(source);
    }

    [Fact]
    public void Dates_belassen_die_Daten_der_Periode()
    {
        var result = InvoiceLegacyPeriods.Dates(Day(2026, 1, 1), Day(2026, 1, 31), Day(2025, 1, 1), Day(2025, 12, 31), Day(2026, 6, 30), Day(2026, 7, 2), 1m, _ => Day(2026, 1, 15));

        result.Should().Be(new InvoiceLegacyPeriodDates(Day(2026, 1, 1), Day(2026, 1, 31), InvoiceLegacyDateSource.Period, InvoiceLegacyDateSource.Period));
        result.IsFromMissing.Should().BeFalse();
        result.IsToMissing.Should().BeFalse();
    }

    [Fact]
    public void Dates_lassen_ein_bis_der_Periode_vor_ihrem_von_unveraendert()
    {
        var result = InvoiceLegacyPeriods.Dates(Day(2026, 6, 1), Day(2026, 5, 31), null, null, Day(2026, 6, 30), Day(2026, 7, 2), 1m, NoPrevious);

        result.DateFrom.Should().Be(Day(2026, 6, 1));
        result.DateTo.Should().Be(Day(2026, 5, 31), "nur ein ersetztes «bis» wird angepasst");
    }

    [Fact]
    public void Dates_setzen_ein_ersetztes_bis_vor_dem_von_der_Periode_auf_das_von()
    {
        var result = InvoiceLegacyPeriods.Dates(Day(2026, 6, 1), null, null, null, Day(2026, 3, 31), Day(2026, 4, 2), 1m, NoPrevious);

        result.Should().Be(new InvoiceLegacyPeriodDates(Day(2026, 6, 1), Day(2026, 6, 1), InvoiceLegacyDateSource.Period, InvoiceLegacyDateSource.InvoicePeriodEnd));
        result.IsToMissing.Should().BeTrue();
        result.IsFromMissing.Should().BeFalse();
    }

    [Fact]
    public void Dates_nehmen_ohne_Periodenende_das_Rechnungsdatum_als_bis()
    {
        var result = InvoiceLegacyPeriods.Dates(null, null, null, null, null, Day(2026, 4, 30), 1m, NoPrevious);

        result.Should().Be(new InvoiceLegacyPeriodDates(Day(2026, 4, 1), Day(2026, 4, 30), InvoiceLegacyDateSource.PeriodCount, InvoiceLegacyDateSource.InvoiceDate));
    }

    [Fact]
    public void Dates_uebergehen_ein_von_der_Position_nach_dem_bis()
    {
        var result = InvoiceLegacyPeriods.Dates(null, null, Day(2026, 5, 1), null, Day(2026, 3, 31), Day(2026, 4, 2), 2m, NoPrevious);

        result.Should().Be(new InvoiceLegacyPeriodDates(Day(2026, 2, 1), Day(2026, 3, 31), InvoiceLegacyDateSource.PeriodCount, InvoiceLegacyDateSource.InvoicePeriodEnd));
    }

    [Theory]
    [InlineData("0", 2026, 3, 31)]
    [InlineData("-2", 2026, 3, 31)]
    [InlineData("0.5", 2026, 3, 16)]
    [InlineData("0.25", 2026, 3, 16)]
    [InlineData("1", 2026, 3, 1)]
    [InlineData("1.25", 2026, 2, 16)]
    [InlineData("1.5", 2026, 2, 16)]
    [InlineData("2", 2026, 2, 1)]
    public void Dates_rechnen_die_Periodenzahl_in_halben_Monaten_vom_Tag_nach_bis_zurueck(string period, int year, int month, int day)
    {
        var result = InvoiceLegacyPeriods.Dates(null, Day(2026, 3, 31), null, null, null, Day(2026, 4, 2), Number(period), NoPrevious);

        result.DateFrom.Should().Be(Day(year, month, day));
        result.FromSource.Should().Be(InvoiceLegacyDateSource.PeriodCount);
        result.ToSource.Should().Be(InvoiceLegacyDateSource.Period);
    }

    [Theory]
    [InlineData(2026, 2, 28, "1", 2026, 2, 1)]
    [InlineData(2026, 3, 15, "1", 2026, 2, 16)]
    [InlineData(2024, 2, 29, "1", 2024, 2, 1)]
    [InlineData(2026, 3, 15, "0.5", 2026, 3, 1)]
    [InlineData(2026, 2, 28, "0.5", 2026, 2, 16)]
    [InlineData(2026, 3, 15, "1.5", 2026, 2, 1)]
    [InlineData(2026, 4, 19, "1.5", 2026, 3, 16)]
    [InlineData(2026, 4, 9, "0.5", 2026, 4, 1)]
    public void Dates_rechnen_auch_am_Monatsende_und_mitten_im_Monat_richtig(
        int toYear, int toMonth, int toDay, string period, int fromYear, int fromMonth, int fromDay)
    {
        var result = InvoiceLegacyPeriods.Dates(null, Day(toYear, toMonth, toDay), null, null, null, Day(toYear, toMonth, toDay), Number(period), NoPrevious);

        result.DateFrom.Should().Be(Day(fromYear, fromMonth, fromDay), "ein übriger halber Monat endet am Beginn des Halbmonats (1. oder 16.) des Vortags");
    }

    [Fact]
    public void Dates_beginnen_am_Tag_nach_der_frueheren_Periode_wenn_sie_die_Periodenzahl_unterschreitet()
    {
        var result = InvoiceLegacyPeriods.Dates(null, null, null, null, Day(2026, 12, 31), Day(2027, 1, 4), 12m, _ => Day(2026, 6, 30));

        result.Should().Be(new InvoiceLegacyPeriodDates(Day(2026, 7, 1), Day(2026, 12, 31), InvoiceLegacyDateSource.PreviousPeriod, InvoiceLegacyDateSource.InvoicePeriodEnd));
    }

    [Fact]
    public void Dates_begrenzen_eine_Luecke_vor_der_Periode_auf_die_Periodenzahl()
    {
        var result = InvoiceLegacyPeriods.Dates(null, null, null, null, Day(2026, 12, 31), Day(2027, 1, 4), 3m, _ => Day(2025, 12, 31));

        result.Should().Be(new InvoiceLegacyPeriodDates(Day(2026, 10, 1), Day(2026, 12, 31), InvoiceLegacyDateSource.PeriodCount, InvoiceLegacyDateSource.InvoicePeriodEnd));
    }

    [Fact]
    public void Dates_uebergehen_eine_fruehere_Periode_die_nicht_vor_dem_bis_endet()
    {
        var result = InvoiceLegacyPeriods.Dates(null, null, null, null, Day(2026, 12, 31), Day(2027, 1, 4), 1m, _ => Day(2026, 12, 31));

        result.Should().Be(new InvoiceLegacyPeriodDates(Day(2026, 12, 1), Day(2026, 12, 31), InvoiceLegacyDateSource.PeriodCount, InvoiceLegacyDateSource.InvoicePeriodEnd));
    }

    [Fact]
    public void Dates_rechnen_hoechstens_hundert_Jahre_zurueck()
    {
        var result = InvoiceLegacyPeriods.Dates(null, Day(2026, 12, 31), null, null, null, Day(2027, 1, 4), 50_000m, NoPrevious);

        result.DateFrom.Should().Be(Day(2027 - InvoiceLegacyPeriods.MaxDerivedMonths / 12, 1, 1));
    }

    [Fact]
    public void Dates_bleiben_am_Rand_des_Kalenders_beim_bis()
    {
        InvoiceLegacyPeriods.Dates(null, Day(1, 3, 31), null, null, null, Day(1, 4, 2), 12m, NoPrevious).DateFrom.Should().Be(Day(1, 3, 31));
        InvoiceLegacyPeriods.Dates(null, DateOnly.MaxValue, null, null, null, Day(2026, 4, 2), 1m, NoPrevious).DateFrom.Should().Be(DateOnly.MaxValue);
        InvoiceLegacyPeriods.Dates(null, Day(1, 1, 31), null, null, null, Day(1, 2, 2), 1.5m, NoPrevious).DateFrom.Should().Be(Day(1, 1, 31));
        InvoiceLegacyPeriods.Dates(null, Day(1, 1, 15), null, null, null, Day(1, 2, 2), 0.5m, NoPrevious).DateFrom.Should().Be(Day(1, 1, 1));
    }

    // ---- Überschneidungen übernommener Entwürfe (Fehler C, Nachprüfung RU offen 1) --------------------

    [Fact]
    public void DraftOverlaps_nennen_Entwurfsperioden_ueber_einer_verbuchten_oder_einer_anderen_Entwurfsperiode()
    {
        InvoiceLegacyRentSpan[] spans =
        [
            Span(11, invoice: 1, rentLine: 70, Day(2026, 1, 1), Day(2026, 1, 31), isDraft: false),
            Span(21, invoice: 2, rentLine: 70, Day(2026, 1, 31), Day(2026, 2, 28), isDraft: true), // ein Tag über der verbuchten
            Span(22, invoice: 2, rentLine: 71, Day(2026, 3, 1), Day(2026, 3, 31), isDraft: true),
            Span(31, invoice: 3, rentLine: 71, Day(2026, 3, 16), Day(2026, 4, 15), isDraft: true),
            Span(32, invoice: 3, rentLine: 70, Day(2026, 2, 1), Day(2026, 2, 28), isDraft: true),
            Span(41, invoice: 4, rentLine: 72, Day(2026, 1, 1), Day(2026, 12, 31), isDraft: false),
        ];

        var (withBooked, withDraft) = InvoiceLegacyPeriods.DraftOverlaps(spans);

        withBooked.Should().Equal(21);
        withDraft.Should().Equal(21, 22, 31, 32);
    }

    [Fact]
    public void DraftOverlaps_uebergehen_Perioden_derselben_Rechnung_anderer_Positionen_und_beruehrende_Grenzen()
    {
        InvoiceLegacyRentSpan[] spans =
        [
            Span(11, invoice: 1, rentLine: 70, Day(2026, 1, 1), Day(2026, 1, 31), isDraft: false),
            Span(21, invoice: 2, rentLine: 70, Day(2026, 2, 1), Day(2026, 2, 28), isDraft: true), // beginnt am Tag nach «bis»
            Span(22, invoice: 2, rentLine: 70, Day(2026, 2, 15), Day(2026, 3, 15), isDraft: true), // derselbe Entwurf
            Span(31, invoice: 3, rentLine: 71, Day(2026, 1, 1), Day(2026, 3, 31), isDraft: true), // andere Position
            Span(41, invoice: 4, rentLine: 72, Day(2026, 1, 1), Day(2026, 3, 31), isDraft: false),
            Span(42, invoice: 4, rentLine: 72, Day(2026, 2, 1), Day(2026, 2, 28), isDraft: false), // zwei verbuchte: kein Befund
        ];

        var (withBooked, withDraft) = InvoiceLegacyPeriods.DraftOverlaps(spans);

        withBooked.Should().BeEmpty();
        withDraft.Should().BeEmpty();
    }

    private static DateOnly Day(int year, int month, int day) => new(year, month, day);

    private static InvoiceLegacyRentSpan Span(int id, int invoice, int rentLine, DateOnly from, DateOnly to, bool isDraft) =>
        new(id, invoice, rentLine, from, to, isDraft);

    private static decimal Number(string text) => decimal.Parse(text, NumberStyles.Number, CultureInfo.InvariantCulture);
}
#endif
