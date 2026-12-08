#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Invoice.Domain.Invoices;
using static Helios.Modules.Warehouse.Tests.Rental.Import.RentPeriodCheckFixtures;

namespace Helios.Modules.Warehouse.Tests.Rental.Import;

/// <summary>
/// Auswertung und Zusammenfassung von «rent-period-check» nach dem Bericht zur Regel C-078, Abschnitt 8: Altwert aus
/// der Rechnungszeile, je Zeile einmal, Entwürfe und Perioden ohne Datum getrennt, Mindestmenge, Ende, Lücken,
/// verdeckte Fälle, Franken; die Aufteilung der Rohdifferenz wie Abschnitt 2. Alle Werte sind frei erfunden.
/// </summary>
public sealed class RentPeriodCheckEvaluationTests
{
    private const int UndatedPeriod = 806;

    [Fact]
    public void Die_gerundete_Periodenzahl_ist_Messung_und_nicht_Regel()
    {
        var evaluation = new RentPeriodCheckEvaluation(new HashSet<int>());
        var position = Position(9301);
        Deliver(position, 1, 10m, Date("2025-03-01"));
        Add(evaluation, position, Period(801, "2025-03-16", "2025-03-31", 10m, 1m), InvoiceLineOf(5601, 10m, 0.5m));

        var line = evaluation.Evaluate().Lines.Single();

        line.RawDifference.Should().Be(-5m, "die Periode trägt 1 statt 0.5 (F-23)");
        line.LegacyValue.Should().Be(5m, "Menge × Faktor der Rechnungszeile");
        line.Difference.Should().Be(0m);
        line.Cause.Should().Be(RentLineCause.Equal);
        line.LineValueEffect.Should().Be(5m);
        line.IsHidden.Should().BeFalse();
    }

    [Fact]
    public void Eine_Zeile_ohne_Abweichung_je_Periode_aber_mit_anderem_Zeilenfaktor_ist_verdeckt()
    {
        var evaluation = new RentPeriodCheckEvaluation(new HashSet<int>());
        var position = Position(9302);
        Deliver(position, 1, 10m, Date("2025-03-01"));
        Add(evaluation, position, Period(802, "2025-03-01", "2025-03-31", 10m, 1m), InvoiceLineOf(5602, 10m, 1.5m));

        var line = evaluation.Evaluate().Lines.Single();

        line.Periods.Single().Raw.Deviates.Should().BeFalse();
        line.Difference.Should().Be(-5m);
        line.Cause.Should().Be(RentLineCause.Rule);
        line.IsHidden.Should().BeTrue();
    }

    [Fact]
    public void Eine_Zeile_zaehlt_einmal_und_die_Periode_der_weiteren_Position_ist_ein_Befund()
    {
        var evaluation = new RentPeriodCheckEvaluation(new HashSet<int>());
        var first = Position(9308);
        Deliver(first, 1, 2m, Date("2025-03-01"));
        var second = Position(9309);
        Deliver(second, 2, 3m, Date("2025-03-01"));
        var invoice = InvoiceLineOf(5608, 5m, 0.5m, linePeriodCount: 2);
        Add(evaluation, second, Period(809, "2025-03-01", "2025-03-15", 3m, 1m), invoice);
        Add(evaluation, first, Period(808, "2025-03-01", "2025-03-15", 2m, 1m), invoice);

        var result = evaluation.Evaluate();

        var line = result.Lines.Single();
        line.Positions.Should().Be(2);
        line.IsComplete.Should().BeTrue();
        line.LegacyValue.Should().Be(2.5m, "Menge × Faktor der Zeile, einmal");
        line.RebuiltChecked.Should().Be(2.5m);
        line.Cause.Should().Be(RentLineCause.Equal);
        result.OtherPositionPeriods.Should().BeEquivalentTo(new[] { 809 }, "die Zeile gehört zur Position der Periode mit dem kleinsten Schlüssel");
    }

    [Fact]
    public void Fehlt_eine_Periode_der_Zeile_gilt_die_Summe_der_Perioden_als_Altwert()
    {
        var evaluation = new RentPeriodCheckEvaluation(new HashSet<int>());
        var position = Position(9310);
        Deliver(position, 1, 6m, Date("2025-03-01"));
        Add(evaluation, position, Period(810, "2025-03-01", "2025-03-31", 6m, 1m), InvoiceLineOf(5610, 6m, 2m, linePeriodCount: 2));

        var line = evaluation.Evaluate().Lines.Single();

        line.IsComplete.Should().BeFalse();
        line.LegacyValue.Should().Be(6m);
        line.Cause.Should().Be(RentLineCause.Equal);
    }

    [Fact]
    public void Entwurf_und_Periode_ohne_Datum_gehen_jeder_anderen_Einordnung_vor()
    {
        var evaluation = new RentPeriodCheckEvaluation(new HashSet<int> { UndatedPeriod });
        var draft = Position(9305);
        Deliver(draft, 1, 4m, Date("2025-03-01"));
        Add(evaluation, draft, Period(805, "2025-03-01", "2025-03-31", 4m, 2m), InvoiceLineOf(5605, 4m, 2m, status: InvoiceStatus.Draft));
        var undated = Position(9306);
        Deliver(undated, 2, 3m, Date("2025-03-01"));
        Add(evaluation, undated, Period(UndatedPeriod, "2025-03-20", "2025-03-20", 3m, 1m), InvoiceLineOf(5606, 3m, 1m));

        var lines = evaluation.Evaluate().Lines;

        lines.Should().HaveCount(2);
        lines[0].Cause.Should().Be(RentLineCause.Draft);
        lines[0].Deviates.Should().BeTrue();
        lines[1].Cause.Should().Be(RentLineCause.Undated);
        lines[1].Periods.Single().DateMissing.Should().BeTrue();
    }

    [Fact]
    public void Altdaten_negativer_Saldo_und_Faktor_ueber_dem_Zeitraum_werden_erkannt()
    {
        var evaluation = new RentPeriodCheckEvaluation(new HashSet<int>());
        var negative = Position(9303, warehouseRent: true);
        Deliver(negative, 1, 5m, Date("2025-01-01"));
        Return(negative, 2, 7m, Date("2025-01-20"));
        Add(evaluation, negative, Period(803, "2025-02-01", "2025-02-28", 5m, 1m), InvoiceLineOf(5603, 5m, 1m));
        var days = Position(9304);
        Deliver(days, 3, 2m, Date("2025-03-01"));
        Add(evaluation, days, Period(804, "2025-03-16", "2025-03-31", 2m, 16m), InvoiceLineOf(5604, 2m, 16m));

        var lines = evaluation.Evaluate().Lines;

        lines[0].Cause.Should().Be(RentLineCause.NegativeBalance);
        lines[0].Periods.Single().Measure.NegativeBalance.Should().BeTrue();
        lines[0].Difference.Should().Be(-5m, "Helios lässt die Zelle mit negativem Saldo weg (B10)");
        lines[1].Cause.Should().Be(RentLineCause.FactorBeyondPeriod, "16 Tage statt eines Halbmonats");
        lines[1].Difference.Should().Be(-31m);
    }

    [Fact]
    public void Die_Mindestmenge_entfernt_die_Abweichung_des_bisherigen_Vergleichs()
    {
        var evaluation = new RentPeriodCheckEvaluation(new HashSet<int>());
        var position = Position(9307, warehouseRent: true);
        Deliver(position, 1, 3m, Date("2025-01-01"));
        Add(evaluation, position, Period(807, "2025-02-01", "2025-02-28", 5m, 1m), InvoiceLineOf(5607, 5m, 1m), minQuantity: 5m);

        var line = evaluation.Evaluate().Lines.Single();

        line.RawDifference.Should().Be(-2m);
        line.MinimumEffect.Should().Be(2m);
        line.Difference.Should().Be(0m);
        line.Cause.Should().Be(RentLineCause.Equal);
    }

    [Fact]
    public void Die_Aufteilung_ergibt_genau_die_Rohdifferenz()
    {
        var result = Mixed().Evaluate();

        var figures = RentPeriodCheckSummary.Figures(result);

        figures.Raw.Units.Should().Be(-63.5m);
        figures.Raw.Chf.Should().Be(-635m);
        figures.Rule.Units.Should().Be(-5m);
        figures.Rule.Count.Should().Be(8);
        figures.Rule.Deviating.Should().Be(1);
        figures.Legacy.Units.Should().Be(-65m);
        figures.NegativeBalance.Count.Should().Be(1);
        figures.FactorBeyondPeriod.Count.Should().Be(1);
        figures.FlatPrice.Count.Should().Be(1);
        figures.MeasureEnd.Units.Should().Be(-5m);
        figures.MeasureMinimum.Units.Should().Be(-2m);
        figures.MeasureLineValue.Units.Should().Be(21.5m);
        figures.Measurement.Units.Should().Be(14.5m);
        figures.Draft.Units.Should().Be(-4m);
        figures.CreditNote.Units.Should().Be(-1m);
        figures.CreditNote.Count.Should().Be(1);
        figures.Undated.Units.Should().Be(-3m);
        (figures.Rule.Units + figures.Legacy.Units + figures.Measurement.Units + figures.Draft.Units + figures.CreditNote.Units + figures.Undated.Units)
            .Should().Be(figures.Raw.Units);
        (figures.Rule.Chf + figures.Legacy.Chf + figures.Measurement.Chf + figures.Draft.Chf + figures.CreditNote.Chf + figures.Undated.Chf)
            .Should().Be(figures.Raw.Chf);
        figures.Hidden.Count.Should().Be(2);
        figures.RuleHidden.Count.Should().Be(1);
        figures.RuleHidden.Units.Should().Be(-5m);
        figures.EndReturnInCell.Should().Be(1);
        figures.MinimumApplied.Should().Be(1);
        figures.PartialLines.Should().Be(1);
        figures.UndatedPeriods.Should().Be(1);
        figures.UndatedPeriodsElsewhere.Should().Be(0);
        figures.Gaps.Count.Should().Be(1);
        figures.Gaps.Positions.Should().Be(1);
        figures.Gaps.Units.Should().Be(2m);
        figures.Gaps.Chf.Should().Be(20m);
        figures.GapsNextToUndated.Should().Be(0);
        figures.DraftGaps.Count.Should().Be(0);
    }

    [Fact]
    public void Der_Bericht_trennt_Regel_Altdaten_Vergleich_und_Luecken_und_nennt_die_alten_Schluessel()
    {
        var result = Mixed().Evaluate();
        var report = new OrderImportReport { Command = RentPeriodCheck.Command, DryRun = true, LegacyCompanyId = 1 };
        var run = new OrderImportRun(Id(1), dryRun: true, legacyCompanyId: 1, report);

        RentPeriodCheckSummary.Report(run, result, knowsUndated: true);

        report.Issues.Should().Contain(issue => issue.StartsWith("Aufteilung der Rohdifferenz", StringComparison.Ordinal)
            && issue.Contains(
                "Regel C-078 -5.00 / -50.00; Altdaten -65.00 / -650.00; Vergleich und Messung +14.50 / +145.00; Entwürfe -4.00 / -40.00; " +
                "Gutschriften -1.00 / -10.00; Perioden ohne Datum -3.00 / -30.00; Summe -63.50 / -635.00",
                StringComparison.Ordinal)
            && issue.Contains("Lücken, nicht in der Summe: +2.00 / +20.00", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.StartsWith("Regel C-078", StringComparison.Ordinal)
            && issue.Contains("1 von 8 Rechnungszeilen weichen ab", StringComparison.Ordinal)
            && issue.Contains("davon verdeckt 1 Zeilen -5.00 / -50.00, ohne die verdeckten 0.00 / 0.00 (Stufe 3 des Berichts", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.StartsWith("Lücken zwischen", StringComparison.Ordinal)
            && issue.Contains("1 Lücken an 1 Positionen, davon 0 neben einer Periode ohne Datum", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.StartsWith("Gutschriften mit Perioden", StringComparison.Ordinal) && issue.Contains("1 Perioden in 1 Rechnungszeilen", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.StartsWith("Perioden ohne Datum im Altsystem", StringComparison.Ordinal)
            && issue.Contains("1 Perioden in 1 Rechnungszeilen", StringComparison.Ordinal));
        report.Counts["Rechnungszeilen geprüft"].Should().Be(14);
        report.Counts["Rechnungszeilen einer Gutschrift"].Should().Be(1);
        report.Counts["Perioden ohne Datum im Altsystem"].Should().Be(1);
        run.Findings.CountOf(RentPeriodCheckSummary.OtherPosition).Should().Be(1);
        run.Findings.CountOf(RentPeriodCheckSummary.Undated).Should().Be(1);
        run.Findings.CountOf(RentPeriodCheckSummary.LineRule).Should().Be(1);
        run.Findings.CountOf(RentPeriodCheckSummary.LineNegative).Should().Be(1);
        run.Findings.CountOf(RentPeriodCheckSummary.LineFactor).Should().Be(1);
        run.Findings.CountOf(RentPeriodCheckSummary.LineFlat).Should().Be(1);
        run.Findings.CountOf(RentPeriodCheckSummary.LineDraft).Should().Be(1);
        run.Findings.CountOf(RentPeriodCheckSummary.LineCreditNote).Should().Be(1);
        run.Findings.CountOf(RentPeriodCheckSummary.LineHidden).Should().Be(2);
        run.Findings.CountOf(RentPeriodCheckSummary.LinePartial).Should().Be(1);
        run.Findings.CountOf(RentPeriodCheckSummary.Gap).Should().Be(1);

        run.Finish();
        report.Issues.Should().Contain(issue => issue.Contains(RentPeriodCheckSummary.LineRule, StringComparison.Ordinal) && issue.Contains("intInvoiceDID: 5602", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains(RentPeriodCheckSummary.OtherPosition, StringComparison.Ordinal) && issue.Contains("intInvoiceItemPeriodID: 809", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.Contains(RentPeriodCheckSummary.Gap, StringComparison.Ordinal) && issue.Contains("intRentAccountDID: 9313", StringComparison.Ordinal));
    }

    [Fact]
    public void Ohne_Export_der_Perioden_sagt_der_Bericht_dass_Perioden_ohne_Datum_nicht_feststellbar_sind()
    {
        var evaluation = new RentPeriodCheckEvaluation(null);
        var position = Position(9320);
        Deliver(position, 1, 1m, Date("2025-03-01"));
        Add(evaluation, position, Period(820, "2025-03-20", "2025-03-20", 1m, 1m), InvoiceLineOf(5620, 1m, 1m));
        var report = new OrderImportReport { Command = RentPeriodCheck.Command, DryRun = true, LegacyCompanyId = 1 };
        var run = new OrderImportRun(Id(1), dryRun: true, legacyCompanyId: 1, report);

        evaluation.KnowsUndated.Should().BeFalse();
        evaluation.Entries.Single().DateMissing.Should().BeFalse();
        RentPeriodCheckSummary.Report(run, evaluation.Evaluate(), evaluation.KnowsUndated);

        report.Issues.Should().Contain(issue => issue.StartsWith("Perioden ohne Datum: nicht feststellbar", StringComparison.Ordinal));
    }

    [Fact]
    public void Der_bisherige_Vergleich_schreibt_seine_Zeile_vor_den_Befunden_und_Finish_bleibt_gleich()
    {
        var report = new OrderImportReport { Command = RentPeriodCheck.Command, DryRun = true, LegacyCompanyId = 1 };
        var run = new OrderImportRun(Id(1), dryRun: true, legacyCompanyId: 1, report);
        var totals = new RentPeriodCheckTotals();
        totals.Add(run, Period(830, "2025-02-01", "2025-02-28", 1m, 1m), line: null);

        totals.Summarize(run);

        report.Issues.Should().ContainSingle().Which.Should().StartWith("Menge × Faktor:");
        run.Finish();
        report.Issues.Should().Contain(issue => issue.Contains("intInvoiceItemPeriodID: 830", StringComparison.Ordinal));
    }

    [Fact]
    public void Zwei_Perioden_in_derselben_Zelle_zaehlen_die_Zelle_einmal()
    {
        var evaluation = new RentPeriodCheckEvaluation(new HashSet<int>());
        var position = Position(9401, warehouseRent: true);
        Deliver(position, 1, 9m, Date("2025-09-01"));
        Return(position, 2, 9m, Date("2025-09-20"));
        var invoice = InvoiceLineOf(5641, 9m, 1m, linePeriodCount: 2);
        Add(evaluation, position, Period(841, "2025-09-01", "2025-09-10", 9m, 1m), invoice);
        Add(evaluation, position, Period(842, "2025-09-11", "2025-09-20", 9m, 1m), invoice, isFinalInvoice: true);

        evaluation.Entries[0].Measure.EndReason.Should().Be(RentCheckEndReason.ReturnInCell, "vor der Auswertung kennt die Periode ihre Folgeperiode nicht");
        var result = evaluation.Evaluate();

        var first = evaluation.Entries.Single(entry => entry.Period.LegacyId == 841);
        var second = evaluation.Entries.Single(entry => entry.Period.LegacyId == 842);
        first.Measure.EndReason.Should().Be(RentCheckEndReason.FollowedInCell);
        first.Measure.CheckEnd.Should().Be(Date("2025-09-10"));
        first.Measure.RebuiltChecked.Should().Be(0m);
        second.Measure.EndReason.Should().Be(RentCheckEndReason.None, "die Rückgabe liegt nicht nach «bis»");
        second.Measure.RebuiltChecked.Should().Be(9m);
        result.Lines.Should().ContainSingle().Which.RebuiltChecked.Should().Be(9m, "der September zählt einmal, nicht 18");
        result.Lines[0].Cause.Should().Be(RentLineCause.Equal, "Menge × Faktor der Zeile 9 × 1");
        RentPeriodCheckSummary.Figures(result).EndFollowedInCell.Should().Be(1);

        evaluation.Evaluate().Lines.Sum(line => line.RebuiltChecked).Should().Be(9m, "die Auswertung ist wiederholbar");
    }

    [Fact]
    public void Ohne_Serie_rechnet_der_Nachbau_die_Mindestmenge_wie_die_Einzelrechnung()
    {
        var evaluation = new RentPeriodCheckEvaluation(new HashSet<int>());
        var single = Position(9402, warehouseRent: true);
        Deliver(single, 1, 3m, Date("2025-01-01"));
        Deliver(single, 2, 7m, Date("2025-02-01"));
        Add(evaluation, single, Period(851, "2025-01-01", "2025-02-28", 10m, 2m), InvoiceLineOf(5651, 10m, 1.3m), minQuantity: 5m);
        var series = Position(9403, warehouseRent: true);
        Deliver(series, 3, 3m, Date("2025-01-01"));
        Deliver(series, 4, 7m, Date("2025-02-01"));
        Add(evaluation, series, Period(852, "2025-01-01", "2025-02-28", 10m, 2m), InvoiceLineOf(5652, 10m, 1.3m, isSeries: true), minQuantity: 5m);

        var lines = evaluation.Evaluate().Lines;

        lines[0].RebuiltEnd.Should().Be(13m);
        lines[0].RebuiltChecked.Should().Be(13m, "Menge max(10, 5), Faktor 13 ÷ 10");
        lines[0].MinimumEffect.Should().Be(0m);
        lines[0].Cause.Should().Be(RentLineCause.Equal);
        lines[1].RebuiltChecked.Should().Be(15m, "Serie: je Periodenzeile max(3, 5) und max(10, 5)");
        lines[1].MinimumEffect.Should().Be(2m);
        lines[1].Cause.Should().Be(RentLineCause.Rule);
    }

    [Fact]
    public void Die_Zusammenfassung_rechnet_Franken_aus_dem_Total_der_Zeile_mit_Rabattstufen_und_Fremdwaehrung()
    {
        var evaluation = new RentPeriodCheckEvaluation(new HashSet<int>());
        var position = Position(9404);
        Deliver(position, 1, 4m, Date("2025-03-01"));
        var invoice = InvoiceLineOf(5661, 4m, 0.5m, unitPrice: 20m) with { DiscountPercent = 10m, TotalAmount = 15m, ExchangeRate = 0.95m };
        Add(evaluation, position, Period(861, "2025-03-01", "2025-03-31", 4m, 0.5m), invoice);
        var report = new OrderImportReport { Command = RentPeriodCheck.Command, DryRun = true, LegacyCompanyId = 1 };
        var run = new OrderImportRun(Id(1), dryRun: true, legacyCompanyId: 1, report);

        var figures = RentPeriodCheckSummary.Report(run, evaluation.Evaluate(), knowsUndated: true);

        figures.Rule.Units.Should().Be(2m, "Nachbau 4 × 1, Altsystem 4 × 0.5");
        figures.Rule.Chf.Should().Be(15m, "Total 15 nach den Rabattstufen ÷ (4 × 0.5) = 7.50 je Einheit, ohne Kurs");
        figures.ForeignLines.Should().Be(1);
        report.Issues.Should().Contain(issue => issue.StartsWith("Regel C-078", StringComparison.Ordinal) && issue.Contains("+2.00 / +15.00", StringComparison.Ordinal));
        report.Issues.Should().Contain(issue => issue.StartsWith("Rechnungszeilen:", StringComparison.Ordinal) && issue.Contains("(1 Zeilen in Fremdwährung)", StringComparison.Ordinal));
    }

    [Fact]
    public void Eine_Periode_ohne_Datum_deckt_mit_ihrem_Ersatzdatum_und_die_Luecken_daneben_sind_gekennzeichnet()
    {
        var evaluation = new RentPeriodCheckEvaluation(new HashSet<int> { 872 });
        var position = Position(9405, warehouseRent: true);
        Deliver(position, 1, 2m, Date("2025-01-01"));
        Add(evaluation, position, Period(871, "2025-01-01", "2025-01-31", 2m, 1m), InvoiceLineOf(5671, 2m, 1m));
        Add(evaluation, position, Period(872, "2025-02-01", "2025-02-28", 2m, 1m), InvoiceLineOf(5672, 2m, 1m));
        Add(evaluation, position, Period(873, "2025-04-01", "2025-04-30", 2m, 1m), InvoiceLineOf(5673, 2m, 1m));
        var report = new OrderImportReport { Command = RentPeriodCheck.Command, DryRun = true, LegacyCompanyId = 1 };
        var run = new OrderImportRun(Id(1), dryRun: true, legacyCompanyId: 1, report);

        var result = evaluation.Evaluate();
        var figures = RentPeriodCheckSummary.Report(run, result, knowsUndated: true);

        result.Gaps.Should().ContainSingle().Which.Should().Be(
            new RentGapResult(position.Id.Value, 9405, Date("2025-03-01"), Date("2025-03-31"), 2m, 10m, RentGapCover.Open, NextToUndated: true),
            "der Februar ist durch die Periode ohne Datum gedeckt, der März liegt daneben");
        figures.Gaps.Count.Should().Be(1);
        figures.GapsNextToUndated.Should().Be(1);
        run.Findings.CountOf(RentPeriodCheckSummary.GapNextToUndated).Should().Be(1);
        run.Findings.CountOf(RentPeriodCheckSummary.Gap).Should().Be(0);
    }

    [Fact]
    public void Zeit_nur_durch_Entwurf_oder_Gutschrift_gedeckt_steht_getrennt_von_den_Luecken()
    {
        var evaluation = new RentPeriodCheckEvaluation(new HashSet<int>());
        var position = Position(9406);
        Deliver(position, 1, 4m, Date("2025-01-01"));
        Add(evaluation, position, Period(881, "2025-01-01", "2025-01-31", 4m, 1m), InvoiceLineOf(5681, 4m, 1m));
        Add(evaluation, position, Period(882, "2025-04-01", "2025-04-30", 4m, 1m), InvoiceLineOf(5682, 4m, 1m));
        Add(evaluation, position, Period(883, "2025-02-01", "2025-02-28", 4m, 1m), InvoiceLineOf(5683, 4m, 1m, status: InvoiceStatus.Draft));
        Add(evaluation, position, Period(884, "2025-03-01", "2025-03-15", 4m, 0.5m), InvoiceLineOf(5684, 4m, 0.5m, kind: InvoiceKind.CreditNote));
        var report = new OrderImportReport { Command = RentPeriodCheck.Command, DryRun = true, LegacyCompanyId = 1 };
        var run = new OrderImportRun(Id(1), dryRun: true, legacyCompanyId: 1, report);

        var result = evaluation.Evaluate();
        var figures = RentPeriodCheckSummary.Report(run, result, knowsUndated: true);

        result.Gaps.Select(gap => (gap.DateFrom, gap.DateTo, gap.Cover, gap.Rebuilt)).Should().Equal(
            (Date("2025-02-01"), Date("2025-02-28"), RentGapCover.Draft, 4m),
            (Date("2025-03-01"), Date("2025-03-15"), RentGapCover.CreditNote, 2m),
            (Date("2025-03-16"), Date("2025-03-31"), RentGapCover.Open, 2m));
        figures.Gaps.Units.Should().Be(2m);
        figures.DraftGaps.Units.Should().Be(4m);
        figures.DraftGaps.Chf.Should().Be(40m);
        figures.CreditNoteGaps.Count.Should().Be(1);
        result.Lines.Select(line => line.Cause).Should().Equal(RentLineCause.Equal, RentLineCause.Equal, RentLineCause.Draft, RentLineCause.CreditNote);
        figures.Rule.Count.Should().Be(2, "Entwurf und Gutschrift zählen nicht zur Regel");
        run.Findings.CountOf(RentPeriodCheckSummary.Gap).Should().Be(1);
        run.Findings.CountOf(RentPeriodCheckSummary.GapDraft).Should().Be(1);
        run.Findings.CountOf(RentPeriodCheckSummary.GapCreditNote).Should().Be(1);
        run.Findings.CountOf(RentPeriodCheckSummary.LineCreditNote).Should().Be(1);
        report.Counts["Zeiten nur durch einen Entwurf gedeckt"].Should().Be(1);
        report.Issues.Should().Contain(issue => issue.StartsWith("Aufteilung der Rohdifferenz", StringComparison.Ordinal)
            && issue.Contains("Lücken, nicht in der Summe: +2.00 / +20.00; nur durch Entwurf gedeckt +4.00 / +40.00", StringComparison.Ordinal));
    }

    /// <summary>Vierzehn Rechnungszeilen, jede Art der Einordnung mindestens einmal, dazu eine Lücke im Februar.</summary>
    private static RentPeriodCheckEvaluation Mixed()
    {
        var evaluation = new RentPeriodCheckEvaluation(new HashSet<int> { UndatedPeriod });

        var rounding = Position(9301);
        Deliver(rounding, 1, 10m, Date("2025-03-01"));
        Add(evaluation, rounding, Period(801, "2025-03-16", "2025-03-31", 10m, 1m), InvoiceLineOf(5601, 10m, 0.5m));

        var hidden = Position(9302);
        Deliver(hidden, 2, 10m, Date("2025-03-01"));
        Add(evaluation, hidden, Period(802, "2025-03-01", "2025-03-31", 10m, 1m), InvoiceLineOf(5602, 10m, 1.5m));

        var negative = Position(9303, warehouseRent: true);
        Deliver(negative, 3, 5m, Date("2025-01-01"));
        Return(negative, 4, 7m, Date("2025-01-20"));
        Add(evaluation, negative, Period(803, "2025-02-01", "2025-02-28", 5m, 1m), InvoiceLineOf(5603, 5m, 1m));

        var days = Position(9304);
        Deliver(days, 5, 2m, Date("2025-03-01"));
        Add(evaluation, days, Period(804, "2025-03-16", "2025-03-31", 2m, 16m), InvoiceLineOf(5604, 2m, 16m));

        var draft = Position(9305);
        Deliver(draft, 6, 4m, Date("2025-03-01"));
        Add(evaluation, draft, Period(805, "2025-03-01", "2025-03-31", 4m, 2m), InvoiceLineOf(5605, 4m, 2m, status: InvoiceStatus.Draft));

        var undated = Position(9306);
        Deliver(undated, 7, 3m, Date("2025-03-01"));
        Add(evaluation, undated, Period(UndatedPeriod, "2025-03-20", "2025-03-20", 3m, 1m), InvoiceLineOf(5606, 3m, 1m));

        var minimum = Position(9307, warehouseRent: true);
        Deliver(minimum, 8, 3m, Date("2025-01-01"));
        Add(evaluation, minimum, Period(807, "2025-02-01", "2025-02-28", 5m, 1m), InvoiceLineOf(5607, 5m, 1m), minQuantity: 5m);

        var first = Position(9308);
        Deliver(first, 9, 2m, Date("2025-03-01"));
        var second = Position(9309);
        Deliver(second, 10, 3m, Date("2025-03-01"));
        var shared = InvoiceLineOf(5608, 5m, 0.5m, linePeriodCount: 2);
        Add(evaluation, first, Period(808, "2025-03-01", "2025-03-15", 2m, 1m), shared);
        Add(evaluation, second, Period(809, "2025-03-01", "2025-03-15", 3m, 1m), shared);

        var partial = Position(9310);
        Deliver(partial, 11, 6m, Date("2025-03-01"));
        Add(evaluation, partial, Period(810, "2025-03-01", "2025-03-31", 6m, 1m), InvoiceLineOf(5610, 6m, 2m, linePeriodCount: 2));

        var returned = Position(9311);
        Deliver(returned, 12, 10m, Date("2025-03-01"));
        Return(returned, 13, 10m, Date("2025-03-12"));
        Add(evaluation, returned, Period(811, "2025-03-01", "2025-03-10", 10m, 1m), InvoiceLineOf(5611, 10m, 0.5m), isFinalInvoice: true);

        var flat = Position(9312);
        Deliver(flat, 14, 1m, Date("2025-03-01"));
        Add(evaluation, flat, Period(812, "2025-03-01", "2025-03-31", 1m, 1m), InvoiceLineOf(5612, 30m, 1m) with { IsFlatPrice = true });

        var gap = Position(9313, warehouseRent: true);
        Deliver(gap, 15, 2m, Date("2025-01-01"));
        Add(evaluation, gap, Period(813, "2025-01-01", "2025-01-31", 2m, 1m), InvoiceLineOf(5613, 2m, 1m));
        Add(evaluation, gap, Period(814, "2025-03-01", "2025-03-31", 2m, 1m), InvoiceLineOf(5614, 2m, 1m));

        var credit = Position(9314);
        Deliver(credit, 16, 2m, Date("2025-03-01"));
        Add(evaluation, credit, Period(815, "2025-03-01", "2025-03-31", 2m, 1.5m), InvoiceLineOf(5615, 2m, 1.5m, kind: InvoiceKind.CreditNote));
        return evaluation;
    }
}
#endif
