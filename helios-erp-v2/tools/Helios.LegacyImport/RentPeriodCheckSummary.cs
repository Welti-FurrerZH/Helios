using System.Globalization;
using Helios.Modules.Warehouse.Domain.Rental;

namespace Helios.LegacyImport;

/// <summary>Anzahl, abweichende Anzahl, Einheiten und Franken einer Gruppe.</summary>
internal sealed record RentCheckAmount(int Count, int Deviating, decimal Units, decimal Chf)
{
    public static readonly RentCheckAmount None = new(0, 0, 0m, 0m);

    /// <summary>Summe über Rechnungszeilen mit dem gewählten Wert in Einheiten (Franken je Zeile nach Punkt 10).</summary>
    public static RentCheckAmount Of(IEnumerable<RentInvoiceLineResult> lines, Func<RentInvoiceLineResult, decimal> units)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(units);
        var list = lines.ToList();
        return new RentCheckAmount(
            list.Count,
            list.Count(line => Math.Abs(units(line)) >= RentPeriodComparer.Tolerance),
            list.Sum(units),
            list.Sum(line => units(line) * line.ChfPerUnit));
    }

    public RentCheckAmount Plus(RentCheckAmount other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return new RentCheckAmount(Count + other.Count, Deviating + other.Deviating, Units + other.Units, Chf + other.Chf);
    }

    public RentCheckAmount Minus(RentCheckAmount other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return new RentCheckAmount(Count - other.Count, Deviating - other.Deviating, Units - other.Units, Chf - other.Chf);
    }
}

/// <summary>Anzahl, Positionen, Einheiten und Franken von Lücken bzw. von Zeit, die nur ein Entwurf oder eine Gutschrift deckt.</summary>
internal sealed record RentGapAmount(int Count, int Positions, decimal Units, decimal Chf)
{
    public static RentGapAmount Of(IEnumerable<RentGapResult> gaps)
    {
        ArgumentNullException.ThrowIfNull(gaps);
        var list = gaps.ToList();
        return new RentGapAmount(
            list.Count,
            list.Select(gap => gap.PositionId).Distinct().Count(),
            list.Sum(gap => gap.Rebuilt),
            list.Sum(gap => gap.Rebuilt * gap.ChfPerUnit));
    }
}

/// <summary>
/// Die Zahlen der Zusammenfassung wie Abschnitt 2 des Berichts: Regel, Altdaten, Vergleich und Messung, Entwürfe,
/// Gutschriften, Perioden ohne Datum; die Lücken getrennt. Es gilt Rohdifferenz = Regel + Altdaten + Messung +
/// Entwürfe + Gutschriften + ohne Datum.
/// </summary>
internal sealed record RentPeriodCheckFigures
{
    /// <summary>Abweichung wie bisher, über alle verglichenen Perioden.</summary>
    public required RentCheckAmount Raw { get; init; }

    /// <summary>Regel C-078 (mit den gleichen Zeilen; «Deviating» = abweichende Zeilen).</summary>
    public required RentCheckAmount Rule { get; init; }

    public required RentCheckAmount RuleWarehouse { get; init; }

    public required RentCheckAmount RuleRentItems { get; init; }

    public required RentCheckAmount RuleSeries { get; init; }

    public required RentCheckAmount RuleSingle { get; init; }

    /// <summary>Verdeckte Zeilen in der Regel (Stufe 4 des Berichts = Regel; Stufe 3 = Regel ohne diese).</summary>
    public required RentCheckAmount RuleHidden { get; init; }

    public required RentCheckAmount NegativeBalance { get; init; }

    public required RentCheckAmount FactorBeyondPeriod { get; init; }

    public required RentCheckAmount FlatPrice { get; init; }

    /// <summary>Messung: berichtigtes Ende (Anteil der Rohdifferenz, der Messfehler war).</summary>
    public required RentCheckAmount MeasureEnd { get; init; }

    public required RentCheckAmount MeasureMinimum { get; init; }

    public required RentCheckAmount MeasureLineValue { get; init; }

    /// <summary>Entwürfe, Rohdifferenz.</summary>
    public required RentCheckAmount Draft { get; init; }

    /// <summary>Entwürfe nach der Messung.</summary>
    public required RentCheckAmount DraftChecked { get; init; }

    /// <summary>Gutschriften mit Perioden, Rohdifferenz (Nachprüfung Punkt 6).</summary>
    public required RentCheckAmount CreditNote { get; init; }

    /// <summary>Gutschriften nach der Messung.</summary>
    public required RentCheckAmount CreditNoteChecked { get; init; }

    /// <summary>Perioden ohne Datum, Rohdifferenz.</summary>
    public required RentCheckAmount Undated { get; init; }

    /// <summary>Verdeckte Zeilen nach der Messung.</summary>
    public required RentCheckAmount Hidden { get; init; }

    public required int Lines { get; init; }

    public required int LinesWithSeveralPeriods { get; init; }

    public required int LinesWithSeveralPositions { get; init; }

    public required int PartialLines { get; init; }

    public required int ForeignLines { get; init; }

    public required int DraftPeriods { get; init; }

    public required int CreditNotePeriods { get; init; }

    /// <summary>Perioden ohne Datum in den Zeilen der Gruppe «ohne Datum» (passt zu <see cref="Undated"/>).</summary>
    public required int UndatedPeriods { get; init; }

    /// <summary>Perioden ohne Datum an Entwürfen oder Gutschriften (dort gezählt).</summary>
    public required int UndatedPeriodsElsewhere { get; init; }

    public required int EndReturnInCell { get; init; }

    public required int EndClosedWithoutReturn { get; init; }

    /// <summary>Perioden, deren Ende nicht verlängert wurde, weil eine weitere Periode der Position folgt (Nachprüfung Punkt 1).</summary>
    public required int EndFollowedInCell { get; init; }

    /// <summary>Rechnungszeilen, deren Nachbau die Mindestmenge ändert.</summary>
    public required int MinimumApplied { get; init; }

    /// <summary>Lücken zwischen verbuchten Perioden, durch nichts gedeckt.</summary>
    public required RentGapAmount Gaps { get; init; }

    /// <summary>Davon neben einer Periode ohne Datum.</summary>
    public required int GapsNextToUndated { get; init; }

    /// <summary>Zeit zwischen verbuchten Perioden, die nur ein Entwurf deckt.</summary>
    public required RentGapAmount DraftGaps { get; init; }

    /// <summary>Zeit zwischen verbuchten Perioden, die nur eine Gutschrift deckt.</summary>
    public required RentGapAmount CreditNoteGaps { get; init; }

    /// <summary>Altdaten zusammen.</summary>
    public RentCheckAmount Legacy => NegativeBalance.Plus(FactorBeyondPeriod).Plus(FlatPrice);

    /// <summary>Vergleich und Messung zusammen.</summary>
    public RentCheckAmount Measurement => MeasureEnd.Plus(MeasureMinimum).Plus(MeasureLineValue);
}

/// <summary>Zusammenfassung des Prüflaufs im Bericht des Befehls: Zähler, Zeilen und Befunde mit alten Schlüsseln.</summary>
internal static class RentPeriodCheckSummary
{
    public const string PeriodColumn = "intInvoiceItemPeriodID";

    public const string LineColumn = "intInvoiceDID";

    public const string PositionColumn = "intRentAccountDID";

    public const string OtherPosition = "Periode einer weiteren Position an derselben Rechnungszeile (die Zeile zählt einmal)";

    public const string Undated = "Periode ohne Datum im Altsystem (Ersatzdatum der Übernahme; gesondert ausgewiesen)";

    public const string LineRule = "Rechnungszeile weicht nach Regel C-078 ab";

    public const string LineNegative = "Rechnungszeile weicht ab: negativer Saldo im Journal (Altdaten)";

    public const string LineFactor = "Rechnungszeile weicht ab: Faktor grösser als der Zeitraum (Altdaten, von Hand)";

    public const string LineFlat = "Rechnungszeile weicht ab: Pauschalpreis (Altdaten)";

    public const string LineDraft = "Rechnungszeile eines Entwurfs weicht ab (getrennt ausgewiesen)";

    public const string LineCreditNote = "Rechnungszeile einer Gutschrift mit Perioden (getrennt ausgewiesen)";

    public const string LineHidden = "Rechnungszeile ohne Abweichung je Periode weicht gegen Menge × Faktor der Zeile ab (verdeckt)";

    public const string LinePartial = "Rechnungszeile nur teilweise im Prüflauf (Perioden ausserhalb des Zeitraums oder ohne Position); Altwert aus den Perioden";

    public const string Gap = "Lücke zwischen zwei verbuchten Perioden derselben Position";

    public const string GapNextToUndated = "Lücke neben einer Periode ohne Datum (Ersatzdatum; Lücke unsicher)";

    public const string GapDraft = "Zeit zwischen zwei verbuchten Perioden nur durch einen Entwurf gedeckt (nie verbucht)";

    public const string GapCreditNote = "Zeit zwischen zwei verbuchten Perioden nur durch eine Gutschrift gedeckt";

    /// <summary>Rechnet die Zahlen der Zusammenfassung.</summary>
    public static RentPeriodCheckFigures Figures(RentPeriodCheckResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var lines = result.Lines;
        var main = lines.Where(line => !line.IsSeparate).ToList();
        var rule = main.Where(line => line.Cause is RentLineCause.Rule or RentLineCause.Equal).ToList();
        var drafts = lines.Where(line => line.Cause == RentLineCause.Draft).ToList();
        var credits = lines.Where(line => line.Cause == RentLineCause.CreditNote).ToList();
        var undated = lines.Where(line => line.Cause == RentLineCause.Undated).ToList();
        var mainPeriods = main.SelectMany(line => line.Periods).ToList();
        var openGaps = result.Gaps.Where(gap => gap.Cover == RentGapCover.Open).ToList();
        return new RentPeriodCheckFigures
        {
            Raw = RentCheckAmount.Of(lines, line => line.RawDifference),
            Rule = RentCheckAmount.Of(rule, line => line.Difference),
            RuleWarehouse = RentCheckAmount.Of(rule.Where(line => line.Grid == RentGridKind.Month), line => line.Difference),
            RuleRentItems = RentCheckAmount.Of(rule.Where(line => line.Grid != RentGridKind.Month), line => line.Difference),
            RuleSeries = RentCheckAmount.Of(rule.Where(line => line.Invoice.IsSeries), line => line.Difference),
            RuleSingle = RentCheckAmount.Of(rule.Where(line => !line.Invoice.IsSeries), line => line.Difference),
            RuleHidden = RentCheckAmount.Of(rule.Where(line => line.IsHidden), line => line.Difference),
            NegativeBalance = RentCheckAmount.Of(main.Where(line => line.Cause == RentLineCause.NegativeBalance), line => line.Difference),
            FactorBeyondPeriod = RentCheckAmount.Of(main.Where(line => line.Cause == RentLineCause.FactorBeyondPeriod), line => line.Difference),
            FlatPrice = RentCheckAmount.Of(main.Where(line => line.Cause == RentLineCause.FlatPrice), line => line.Difference),
            MeasureEnd = RentCheckAmount.Of(main, line => -line.EndEffect),
            MeasureMinimum = RentCheckAmount.Of(main, line => -line.MinimumEffect),
            MeasureLineValue = RentCheckAmount.Of(main, line => -line.LineValueEffect),
            Draft = RentCheckAmount.Of(drafts, line => line.RawDifference),
            DraftChecked = RentCheckAmount.Of(drafts, line => line.Difference),
            CreditNote = RentCheckAmount.Of(credits, line => line.RawDifference),
            CreditNoteChecked = RentCheckAmount.Of(credits, line => line.Difference),
            Undated = RentCheckAmount.Of(undated, line => line.RawDifference),
            Hidden = RentCheckAmount.Of(main.Where(line => line.IsHidden), line => line.Difference),
            Lines = lines.Count,
            LinesWithSeveralPeriods = lines.Count(line => line.Periods.Count > 1),
            LinesWithSeveralPositions = lines.Count(line => line.Positions > 1),
            PartialLines = main.Count(line => !line.IsComplete),
            ForeignLines = lines.Count(line => line.Invoice.IsForeign),
            DraftPeriods = drafts.Sum(line => line.Periods.Count),
            CreditNotePeriods = credits.Sum(line => line.Periods.Count),
            UndatedPeriods = undated.Sum(line => line.Periods.Count(entry => entry.DateMissing)),
            UndatedPeriodsElsewhere = drafts.Concat(credits).Sum(line => line.Periods.Count(entry => entry.DateMissing)),
            EndReturnInCell = mainPeriods.Count(entry => entry.Measure.EndReason == RentCheckEndReason.ReturnInCell),
            EndClosedWithoutReturn = mainPeriods.Count(entry => entry.Measure.EndReason == RentCheckEndReason.ClosedWithoutReturn),
            EndFollowedInCell = mainPeriods.Count(entry => entry.Measure.EndReason == RentCheckEndReason.FollowedInCell),
            MinimumApplied = main.Count(line => line.RebuiltChecked != line.RebuiltEnd),
            Gaps = RentGapAmount.Of(openGaps),
            GapsNextToUndated = openGaps.Count(gap => gap.NextToUndated),
            DraftGaps = RentGapAmount.Of(result.Gaps.Where(gap => gap.Cover == RentGapCover.Draft)),
            CreditNoteGaps = RentGapAmount.Of(result.Gaps.Where(gap => gap.Cover == RentGapCover.CreditNote)),
        };
    }

    /// <summary>Schreibt Zähler, Zeilen und Befunde in den Bericht (vor <c>run.Finish()</c>).</summary>
    /// <param name="run">Der Lauf.</param>
    /// <param name="result">Ergebnis der Auswertung.</param>
    /// <param name="knowsUndated">Der Export der Perioden lag vor (Punkt 5).</param>
    public static RentPeriodCheckFigures Report(OrderImportRun run, RentPeriodCheckResult result, bool knowsUndated)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(result);
        var figures = Figures(result);
        AddFindings(run, result);
        var report = run.Report;
        report.Count("Rechnungszeilen geprüft", figures.Lines);
        report.Count("Rechnungszeilen mit Abweichung: Regel C-078", figures.Rule.Deviating);
        report.Count("Rechnungszeilen mit Abweichung: Altdaten", figures.Legacy.Count);
        report.Count("Rechnungszeilen eines Entwurfs", figures.Draft.Count);
        report.Count("Rechnungszeilen einer Gutschrift", figures.CreditNote.Count);
        report.Count("Rechnungszeilen mit Periode ohne Datum", figures.Undated.Count);
        report.Count("Perioden ohne Datum im Altsystem", figures.UndatedPeriods + figures.UndatedPeriodsElsewhere);
        report.Count("Lücken zwischen verbuchten Perioden", figures.Gaps.Count);
        report.Count("Zeiten nur durch einen Entwurf gedeckt", figures.DraftGaps.Count);
        report.Count("Zeiten nur durch eine Gutschrift gedeckt", figures.CreditNoteGaps.Count);

        report.Issues.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"Aufteilung der Rohdifferenz nach Rechnungszeilen (Bericht Mietperioden, Abschnitt 2; Einheiten / CHF): " +
            $"Regel C-078 {Pair(figures.Rule)}; Altdaten {Pair(figures.Legacy)}; Vergleich und Messung {Pair(figures.Measurement)}; " +
            $"Entwürfe {Pair(figures.Draft)}; Gutschriften {Pair(figures.CreditNote)}; Perioden ohne Datum {Pair(figures.Undated)}; Summe {Pair(figures.Raw)}. " +
            $"Lücken, nicht in der Summe: {Units(figures.Gaps.Units)} / {Chf(figures.Gaps.Chf)}; " +
            $"nur durch Entwurf gedeckt {Units(figures.DraftGaps.Units)} / {Chf(figures.DraftGaps.Chf)}."));
        report.Issues.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"Regel C-078 (Altwert = Menge × Faktor der Rechnungszeile, je Zeile einmal; Nachbau mit Mindestmenge und Ende nach Punkt 6): " +
            $"{figures.Rule.Deviating} von {figures.Rule.Count} Rechnungszeilen weichen ab, {Pair(figures.Rule)}, " +
            $"davon verdeckt {figures.RuleHidden.Count} Zeilen {Pair(figures.RuleHidden)}, ohne die verdeckten {Pair(figures.Rule.Minus(figures.RuleHidden))} " +
            $"(Stufe 3 des Berichts; mit den verdeckten Stufe 4); " +
            $"Lagermiete {Pair(figures.RuleWarehouse)}, Mietartikel {Pair(figures.RuleRentItems)}; " +
            $"Serie {Pair(figures.RuleSeries)}, Einzelrechnung {Pair(figures.RuleSingle)}. " +
            $"Handänderungen im Altsystem, die weder Faktor noch Saldo zeigen (z. B. Faktor einer Serie von Hand gesetzt), bleiben hier enthalten."));
        report.Issues.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"Altdaten: negativer Saldo im Journal {figures.NegativeBalance.Count} Zeilen, {Pair(figures.NegativeBalance)}; " +
            $"Faktor grösser als der Zeitraum (von Hand) {figures.FactorBeyondPeriod.Count} Zeilen, {Pair(figures.FactorBeyondPeriod)}; " +
            $"Pauschalpreis {figures.FlatPrice.Count} Zeilen, {Pair(figures.FlatPrice)}."));
        report.Issues.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"Vergleich und Messung (Anteil der Rohdifferenz, der Messfehler des bisherigen Vergleichs war): " +
            $"Ende {Pair(figures.MeasureEnd)} ({figures.EndReturnInCell} Perioden bis zur Rückgabe in derselben Zelle, " +
            $"{figures.EndClosedWithoutReturn} bis Zellende beim Abschluss ohne Rückgabe, {figures.EndFollowedInCell} nicht verlängert, " +
            $"weil eine weitere Periode der Position folgt); " +
            $"Mindestmenge {Pair(figures.MeasureMinimum)} ({figures.MinimumApplied} Rechnungszeilen; Serie je Periodenzeile, " +
            $"Einzelrechnung Menge = max(höchste Menge, Mindestmenge), Faktor = Σ(Menge × Periode) ÷ höchste Menge); " +
            $"Altwert aus der Rechnungszeile statt aus der gerundeten Periodenzahl {Pair(figures.MeasureLineValue)} " +
            $"({figures.PartialLines} Zeilen nur teilweise im Prüflauf, dort Altwert aus den Perioden)."));
        report.Issues.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"Entwürfe (Status unter 40, nie verbucht; getrennt): {figures.DraftPeriods} Perioden in {figures.Draft.Count} Rechnungszeilen, " +
            $"{figures.DraftChecked.Deviating} Zeilen weichen ab; Rohdifferenz {Pair(figures.Draft)}, nach der Messung {Pair(figures.DraftChecked)}."));
        report.Issues.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"Gutschriften mit Perioden (Art 2, verbucht; getrennt, zählen nicht für «fakturiert bis»): {figures.CreditNotePeriods} Perioden in " +
            $"{figures.CreditNote.Count} Rechnungszeilen, {figures.CreditNoteChecked.Deviating} Zeilen weichen ab; Rohdifferenz {Pair(figures.CreditNote)}, " +
            $"nach der Messung {Pair(figures.CreditNoteChecked)}."));
        report.Issues.Add(knowsUndated
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"Perioden ohne Datum im Altsystem ({InvoiceImport.PeriodFile}; gesondert): {figures.UndatedPeriods} Perioden in {figures.Undated.Count} " +
                $"Rechnungszeilen, Rohdifferenz {Pair(figures.Undated)}; dazu {figures.UndatedPeriodsElsewhere} Perioden ohne Datum an Entwürfen " +
                $"oder Gutschriften (dort gezählt). Ihr Datum ist ein Ersatz der Übernahme.")
            : $"Perioden ohne Datum: nicht feststellbar, {InvoiceImport.PeriodFile} fehlt im Export-Ordner; sie stecken in Regel bzw. Altdaten.");
        report.Issues.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"Lücken zwischen verbuchten Perioden einer Position (Status ab 40, Art «Rechnung»; Perioden ohne Datum zählen mit ihrem Ersatzdatum): " +
            $"{figures.Gaps.Count} Lücken an {figures.Gaps.Positions} Positionen, davon {figures.GapsNextToUndated} neben einer Periode ohne Datum (unsicher); " +
            $"der Nachbau ergäbe dort {Units(figures.Gaps.Units)} Einheiten, CHF {Chf(figures.Gaps.Chf)}. Hinweis auf fehlende oder nie gestellte Rechnungen; " +
            $"Helios fakturiert vor «fakturiert bis» nichts nach. Getrennt: nur durch einen Entwurf gedeckt {figures.DraftGaps.Count} Zeiten an " +
            $"{figures.DraftGaps.Positions} Positionen, {Units(figures.DraftGaps.Units)} / {Chf(figures.DraftGaps.Chf)}; nur durch eine Gutschrift gedeckt " +
            $"{figures.CreditNoteGaps.Count} Zeiten an {figures.CreditNoteGaps.Positions} Positionen, {Units(figures.CreditNoteGaps.Units)} / {Chf(figures.CreditNoteGaps.Chf)}."));
        report.Issues.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"Verdeckt (Punkt 9): {figures.Hidden.Count} Rechnungszeilen ohne Abweichung je Periode weichen gegen Menge × Faktor der Zeile ab; " +
            $"nach der Messung {Pair(figures.Hidden)} (in den Gruppen oben enthalten, in der Regel {figures.RuleHidden.Count} Zeilen)."));
        report.Issues.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"Rechnungszeilen: {figures.Lines} geprüft, {figures.LinesWithSeveralPeriods} mit mehreren Perioden, {figures.LinesWithSeveralPositions} mit mehreren " +
            $"Positionen ({result.OtherPositionPeriods.Count} Perioden einer weiteren Position). CHF = Einheiten × Total der Zeile ÷ (Menge × Faktor der Zeile), " +
            $"das Total nach allen Rabatten der Zeile und des Kopfs (D1 bis D4) in CHF; ohne Menge × Faktor Einzelpreis × (1 − Rabatt der Zeile). " +
            $"Der Kurs wird nicht angewandt ({figures.ForeignLines} Zeilen in Fremdwährung)."));
        return figures;
    }

    private static void AddFindings(OrderImportRun run, RentPeriodCheckResult result)
    {
        foreach (var periodId in result.OtherPositionPeriods.Order())
        {
            run.Findings.Add(OtherPosition, PeriodColumn, periodId);
        }

        foreach (var line in result.Lines)
        {
            var key = line.Invoice.LineLegacyId ?? 0;
            foreach (var entry in line.Periods.Where(entry => entry.DateMissing))
            {
                run.Findings.Add(Undated, PeriodColumn, entry.Period.LegacyId);
            }

            if (!line.IsSeparate && !line.IsComplete)
            {
                run.Findings.Add(LinePartial, LineColumn, key);
            }

            if (line.IsHidden && !line.IsSeparate)
            {
                run.Findings.Add(LineHidden, LineColumn, key);
            }

            var text = line.Cause switch
            {
                RentLineCause.Rule => LineRule,
                RentLineCause.NegativeBalance => LineNegative,
                RentLineCause.FactorBeyondPeriod => LineFactor,
                RentLineCause.FlatPrice => LineFlat,
                RentLineCause.Draft when line.Deviates => LineDraft,
                RentLineCause.CreditNote => LineCreditNote,
                _ => null,
            };
            if (text is not null)
            {
                run.Findings.Add(text, LineColumn, key);
            }
        }

        foreach (var gap in result.Gaps)
        {
            var text = gap.Cover switch
            {
                RentGapCover.Draft => GapDraft,
                RentGapCover.CreditNote => GapCreditNote,
                _ => gap.NextToUndated ? GapNextToUndated : Gap,
            };
            run.Findings.Add(text, PositionColumn, gap.PositionLegacyId ?? 0);
        }
    }

    private static string Pair(RentCheckAmount amount) => $"{Units(amount.Units)} / {Chf(amount.Chf)}";

    /// <summary>Einheiten mit Vorzeichen, zwei Stellen.</summary>
    internal static string Units(decimal value) =>
        decimal.Round(value, 2, MidpointRounding.AwayFromZero).ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture);

    /// <summary>Franken mit Vorzeichen, zwei Stellen.</summary>
    internal static string Chf(decimal value) => Units(value);
}
