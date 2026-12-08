using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;

namespace Helios.LegacyImport;

/// <summary>Einordnung einer Rechnungszeile (Bericht Mietperioden, Abschnitt 2; nur, was sich aus den Daten erkennen lässt).</summary>
internal enum RentLineCause
{
    /// <summary>Gleich nach der Messung.</summary>
    Equal = 0,

    /// <summary>Regel C-078 (R1–R5); enthält Handänderungen, die weder Faktor noch Saldo zeigen.</summary>
    Rule = 1,

    /// <summary>Altdaten: negativer Saldo im Journal (N).</summary>
    NegativeBalance = 2,

    /// <summary>Altdaten: Faktor grösser als der Zeitraum, von Hand (Teil von M1, z. B. Tage statt Halbmonate).</summary>
    FactorBeyondPeriod = 3,

    /// <summary>Altdaten: Artikel mit Pauschalpreis (Teil von M1).</summary>
    FlatPrice = 4,

    /// <summary>Entwurf, nie verbucht (S1); getrennt ausgewiesen.</summary>
    Draft = 5,

    /// <summary>Periode ohne Datum im Altsystem (DD); gesondert ausgewiesen.</summary>
    Undated = 6,

    /// <summary>Gutschrift (Art 2) mit Perioden; getrennt ausgewiesen wie die Entwürfe (Nachprüfung Punkt 6).</summary>
    CreditNote = 7,
}

/// <summary>Womit die Zeit zwischen zwei verbuchten Perioden einer Position gedeckt ist (Nachprüfung Punkt 3).</summary>
internal enum RentGapCover
{
    /// <summary>Durch nichts: Lücke.</summary>
    Open = 0,

    /// <summary>Nur durch einen Entwurf (nie verbucht).</summary>
    Draft = 1,

    /// <summary>Nur durch eine Gutschrift.</summary>
    CreditNote = 2,
}

/// <summary>Eine gemessene Periode.</summary>
/// <param name="Period">Die alte Periode.</param>
/// <param name="IsFinalInvoice">«Abschlussrechnung» der Periode.</param>
/// <param name="Invoice">Rechnung und Rechnungszeile.</param>
/// <param name="PositionId">Position des Mietkontos.</param>
/// <param name="DateMissing">Im Altsystem ohne «von» oder «bis» (Punkt 5).</param>
/// <param name="MinQuantity">Mindestmenge des Artikels (Punkt 4).</param>
/// <param name="Raw">Vergleich wie bisher: Menge × Periode der alten Periode ↔ Regel über «von» bis «bis».</param>
/// <param name="Measure">Messung mit berichtigtem Ende und Mindestmenge.</param>
internal sealed record RentPeriodCheckEntry(
    RentCheckedPeriod Period,
    bool IsFinalInvoice,
    RentPeriodCheckInvoice Invoice,
    Guid PositionId,
    bool DateMissing,
    decimal MinQuantity,
    RentPeriodComparison Raw,
    RentPeriodMeasure Measure);

/// <summary>
/// Vergleich einer Rechnungszeile (Punkte 1, 2, 9): Altwert = Menge × Faktor der Zeile, einmal je Zeile; Nachbau =
/// Summe der gemessenen Perioden der Zeile. Fehlen Perioden der Zeile im Prüflauf (anderer Zeitraum, ohne Position),
/// gilt die Summe der alten Perioden als Altwert.
/// </summary>
internal sealed record RentInvoiceLineResult
{
    public required RentPeriodCheckInvoice Invoice { get; init; }

    public required RentGridKind Grid { get; init; }

    /// <summary>Die gemessenen Perioden der Zeile, nach altem Schlüssel.</summary>
    public required IReadOnlyList<RentPeriodCheckEntry> Periods { get; init; }

    /// <summary>Alle Perioden der Zeile sind im Prüflauf; sonst Altwert aus den Perioden.</summary>
    public required bool IsComplete { get; init; }

    /// <summary>Altwert: Menge × Faktor der Zeile (bzw. Summe der Perioden).</summary>
    public required decimal LegacyValue { get; init; }

    /// <summary>Summe Menge × Periode der alten Perioden (gerundete Periodenzahl, F-23).</summary>
    public required decimal PeriodLegacyValue { get; init; }

    public required decimal RebuiltRaw { get; init; }

    public required decimal RebuiltEnd { get; init; }

    public required decimal RebuiltChecked { get; init; }

    public required RentLineCause Cause { get; init; }

    /// <summary>Punkt 9: keine Periode weicht ab, die Zeile aber gegen Menge × Faktor der Zeile.</summary>
    public required bool IsHidden { get; init; }

    /// <summary>Anzahl Positionen des Mietkontos an der Zeile.</summary>
    public int Positions => Periods.Select(entry => entry.PositionId).Distinct().Count();

    /// <summary>Abweichung nach der Messung (Nachbau − Altsystem).</summary>
    public decimal Difference => RebuiltChecked - LegacyValue;

    /// <summary>Abweichung wie bisher, je Periode summiert.</summary>
    public decimal RawDifference => RebuiltRaw - PeriodLegacyValue;

    public bool Deviates => Math.Abs(Difference) >= RentPeriodComparer.Tolerance;

    /// <summary>Wirkung des berichtigten Endes auf die Abweichung (Punkt 6).</summary>
    public decimal EndEffect => RebuiltEnd - RebuiltRaw;

    /// <summary>Wirkung der Mindestmenge auf die Abweichung (Punkt 4).</summary>
    public decimal MinimumEffect => RebuiltChecked - RebuiltEnd;

    /// <summary>Wirkung des Altwerts aus der Rechnungszeile statt aus den Perioden auf die Abweichung (Punkt 1).</summary>
    public decimal LineValueEffect => PeriodLegacyValue - LegacyValue;

    /// <summary>Franken je Einheit (Punkt 10): Total der Zeile ÷ (Menge × Faktor).</summary>
    public decimal ChfPerUnit => RentPeriodCheckRules.ChfPerUnit(Invoice);

    /// <summary>Entwurf, Gutschrift oder Periode ohne Datum: getrennt ausgewiesen, weder Regel noch Altdaten.</summary>
    public bool IsSeparate => RentPeriodCheckEvaluation.IsSeparate(Cause);
}

/// <summary>Zeit zwischen zwei verbuchten Perioden derselben Position, die keine verbuchte Periode deckt (Punkt 7).</summary>
/// <param name="PositionId">Position des Mietkontos.</param>
/// <param name="PositionLegacyId"><c>intRentAccountDID</c>.</param>
/// <param name="DateFrom">Erster Tag.</param>
/// <param name="DateTo">Letzter Tag.</param>
/// <param name="Rebuilt">Der Nachbau in dieser Zeit (Menge je Periodenzeile mindestens die Mindestmenge).</param>
/// <param name="ChfPerUnit">Franken je Einheit der verbuchten Periode davor.</param>
/// <param name="Cover">Lücke oder nur durch Entwurf bzw. Gutschrift gedeckt.</param>
/// <param name="NextToUndated">Die verbuchte Periode davor oder danach hat im Altsystem kein Datum (Ersatzdatum, Lücke unsicher).</param>
internal sealed record RentGapResult(
    Guid PositionId,
    int? PositionLegacyId,
    DateOnly DateFrom,
    DateOnly DateTo,
    decimal Rebuilt,
    decimal ChfPerUnit,
    RentGapCover Cover = RentGapCover.Open,
    bool NextToUndated = false);

/// <summary>Ergebnis der Auswertung.</summary>
/// <param name="Lines">Je Rechnungszeile, nach altem Schlüssel.</param>
/// <param name="Gaps">Je Lücke bzw. je Zeit, die nur ein Entwurf oder eine Gutschrift deckt.</param>
/// <param name="OtherPositionPeriods">Perioden, die an ihrer Rechnungszeile zu einer weiteren Position gehören (Punkt 2).</param>
internal sealed record RentPeriodCheckResult(
    IReadOnlyList<RentInvoiceLineResult> Lines,
    IReadOnlyList<RentGapResult> Gaps,
    IReadOnlySet<int> OtherPositionPeriods);

/// <summary>
/// Auswertung des Prüflaufs nach Abschnitt 8 des Berichts zur Regel C-078 (ohne Datenbank prüfbar): sammelt die
/// gemessenen Perioden, vergleicht je Rechnungszeile, ordnet ein und misst die Lücken.
/// </summary>
/// <remarks>
/// <see cref="Add"/> misst eine Periode, als wäre sie die letzte ihrer Position; <see cref="Evaluate"/> bestimmt das
/// Ende danach je Position (Nachprüfung Punkt 1) und misst die Perioden neu, die eine Folgeperiode haben.
/// </remarks>
internal sealed class RentPeriodCheckEvaluation(IReadOnlySet<int>? undatedPeriods)
{
    private readonly List<RentPeriodCheckEntry> _entries = [];
    private readonly Dictionary<Guid, RentAccountLine> _positions = [];
    private readonly Dictionary<Guid, decimal> _minimums = [];

    /// <summary>Ob die Perioden ohne Datum bekannt sind (Export vorhanden).</summary>
    public bool KnowsUndated => undatedPeriods is not null;

    /// <summary>Die gemessenen Perioden in der Reihenfolge des Prüflaufs; nach <see cref="Evaluate"/> mit dem Ende je Position.</summary>
    public IReadOnlyList<RentPeriodCheckEntry> Entries => _entries;

    /// <summary>Die Positionen mit gemessenen Perioden.</summary>
    public IReadOnlyDictionary<Guid, RentAccountLine> Positions => _positions;

    /// <summary>Mindestmenge je Position.</summary>
    public decimal MinQuantityOf(Guid positionId) => _minimums.GetValueOrDefault(positionId);

    /// <summary>Misst eine verglichene Periode und hält sie fest.</summary>
    public RentPeriodCheckEntry Add(
        RentCheckedPeriod period,
        bool isFinalInvoice,
        RentPeriodCheckInvoice invoice,
        RentAccountLine position,
        RentPeriodComparison raw,
        decimal minQuantity)
    {
        ArgumentNullException.ThrowIfNull(period);
        ArgumentNullException.ThrowIfNull(invoice);
        ArgumentNullException.ThrowIfNull(position);
        ArgumentNullException.ThrowIfNull(raw);
        var measure = Measure(period, position, isFinalInvoice || invoice.LineIsFinal, minQuantity, followedFrom: null);
        var entry = new RentPeriodCheckEntry(
            period,
            isFinalInvoice,
            invoice,
            position.Id.Value,
            undatedPeriods?.Contains(period.LegacyId) == true,
            minQuantity,
            raw,
            measure);
        _entries.Add(entry);
        _positions.TryAdd(position.Id.Value, position);
        _minimums.TryAdd(position.Id.Value, minQuantity);
        return entry;
    }

    /// <summary>Entwurf, Gutschrift und Periode ohne Datum werden getrennt ausgewiesen.</summary>
    public static bool IsSeparate(RentLineCause cause) => cause is RentLineCause.Draft or RentLineCause.CreditNote or RentLineCause.Undated;

    /// <summary>Bestimmt das Ende je Position, vergleicht je Rechnungszeile und misst die Lücken.</summary>
    public RentPeriodCheckResult Evaluate()
    {
        MeasureEnds();
        var lines = new List<RentInvoiceLineResult>();
        var others = new HashSet<int>();
        foreach (var group in _entries.GroupBy(entry => entry.Invoice.LineId))
        {
            var periods = group.OrderBy(entry => entry.Period.LegacyId).ToList();
            var main = periods[0].PositionId;
            foreach (var entry in periods.Where(entry => entry.PositionId != main))
            {
                others.Add(entry.Period.LegacyId);
            }

            lines.Add(EvaluateLine(periods, _positions[main].Item.Grid));
        }

        var gaps = new List<RentGapResult>();
        foreach (var group in _entries.GroupBy(entry => entry.PositionId))
        {
            gaps.AddRange(GapsOf(_positions[group.Key], group.ToList(), _minimums.GetValueOrDefault(group.Key)));
        }

        return new RentPeriodCheckResult(
            lines.OrderBy(line => line.Invoice.LineLegacyId ?? 0).ThenBy(line => line.Periods[0].Period.LegacyId).ToList(),
            gaps.OrderBy(gap => gap.PositionLegacyId ?? 0).ThenBy(gap => gap.DateFrom).ToList(),
            others);
    }

    /// <summary>
    /// Vergleich und Einordnung einer Rechnungszeile (Punkte 1, 2, 9). Nachbau mit Mindestmenge (Punkt 4): in der
    /// Serie je Periodenzeile, sonst nach der Einzelrechnung über alle Periodenzeilen der Rechnungszeile
    /// (Nachprüfung Punkt 4).
    /// </summary>
    /// <param name="periods">Die gemessenen Perioden der Zeile (mindestens eine).</param>
    /// <param name="grid">Raster der Position der ersten Periode.</param>
    public static RentInvoiceLineResult EvaluateLine(IReadOnlyList<RentPeriodCheckEntry> periods, RentGridKind grid)
    {
        ArgumentNullException.ThrowIfNull(periods);
        ArgumentOutOfRangeException.ThrowIfZero(periods.Count);
        var invoice = periods[0].Invoice;
        var periodLegacy = periods.Sum(entry => entry.Raw.Legacy);
        var complete = invoice.LinePeriodCount == periods.Count;
        var legacy = complete ? invoice.LineQuantity * invoice.LineFactor : periodLegacy;
        var rebuiltRaw = periods.Sum(entry => entry.Raw.Rebuilt);
        var rebuiltChecked = invoice.IsSeries
            ? periods.Sum(entry => entry.Measure.RebuiltChecked)
            : RentPeriodCheckRules.SingleInvoiceValue(periods.SelectMany(entry => entry.Measure.Segments).ToList(), periods[0].MinQuantity);
        return new RentInvoiceLineResult
        {
            Invoice = invoice,
            Grid = grid,
            Periods = periods,
            IsComplete = complete,
            LegacyValue = legacy,
            PeriodLegacyValue = periodLegacy,
            RebuiltRaw = rebuiltRaw,
            RebuiltEnd = periods.Sum(entry => entry.Measure.RebuiltEnd),
            RebuiltChecked = rebuiltChecked,
            Cause = CauseOf(periods, grid, complete, Math.Abs(rebuiltChecked - legacy) >= RentPeriodComparer.Tolerance),
            IsHidden = !periods.Any(entry => entry.Raw.Deviates) && Math.Abs(rebuiltRaw - legacy) >= RentPeriodComparer.Tolerance,
        };
    }

    /// <summary>
    /// Einordnung: Entwurf, Gutschrift und Periode ohne Datum gehen vor; dann gleich; dann Altdaten, soweit erkennbar
    /// (negativer Saldo, Faktor grösser als die Zellen des Zeitraums plus eine, Pauschalpreis); der Rest ist Regel.
    /// </summary>
    public static RentLineCause CauseOf(IReadOnlyList<RentPeriodCheckEntry> periods, RentGridKind grid, bool complete, bool deviates)
    {
        ArgumentNullException.ThrowIfNull(periods);
        var invoice = periods[0].Invoice;
        if (invoice.IsDraft)
        {
            return RentLineCause.Draft;
        }

        if (invoice.IsCreditNote)
        {
            return RentLineCause.CreditNote;
        }

        if (periods.Any(entry => entry.DateMissing))
        {
            return RentLineCause.Undated;
        }

        if (!deviates)
        {
            return RentLineCause.Equal;
        }

        if (periods.Any(entry => entry.Measure.NegativeBalance))
        {
            return RentLineCause.NegativeBalance;
        }

        var unit = RentGrid.UnitOf(grid);
        var cells = periods.Sum(entry => entry.Measure.Cells);
        if (periods.Any(entry => entry.Period.Period > (entry.Measure.Cells + RentPeriodCheckRules.FactorSlackCells) * unit)
            || (complete && invoice.LineFactor > (cells + RentPeriodCheckRules.FactorSlackCells) * unit))
        {
            return RentLineCause.FactorBeyondPeriod;
        }

        return invoice.IsFlatPrice ? RentLineCause.FlatPrice : RentLineCause.Rule;
    }

    /// <summary>
    /// Punkt 7 nach der Nachprüfung (Punkt 3): Lücken zwischen den verbuchten Perioden einer Position
    /// (<see cref="RentPeriodCheckInvoice.CoversTime"/>; Perioden ohne Datum zählen mit ihrem Ersatzdatum als Deckung,
    /// die Lücke daneben ist gekennzeichnet). Zeit darin, die nur ein Entwurf bzw. nur eine Gutschrift deckt, steht
    /// getrennt. Je Abschnitt der Nachbau mit Mindestmenge je Periodenzeile.
    /// </summary>
    public static IReadOnlyList<RentGapResult> GapsOf(RentAccountLine position, IReadOnlyList<RentPeriodCheckEntry> entries, decimal minQuantity)
    {
        ArgumentNullException.ThrowIfNull(position);
        ArgumentNullException.ThrowIfNull(entries);
        var booked = entries
            .Where(entry => entry.Invoice.CoversTime)
            .OrderBy(entry => entry.Period.DateFrom)
            .ThenBy(entry => entry.Period.DateTo)
            .ToList();
        var gaps = RentPeriodCheckRules.Gaps(booked.Select(entry => entry.Period).ToList());
        if (gaps.Count == 0)
        {
            return [];
        }

        var drafts = entries.Where(entry => entry.Invoice.IsDraft).Select(entry => entry.Period).ToList();
        var credits = entries.Where(entry => !entry.Invoice.IsDraft && entry.Invoice.IsCreditNote).Select(entry => entry.Period).ToList();
        var movements = RentPeriodComparer.Movements(position);
        var enteredOn = RentalValues.SwissDate(position.EnteredAt);
        var result = new List<RentGapResult>();
        foreach (var gap in gaps)
        {
            var parts = new List<(DateOnly From, DateOnly To, RentGapCover Cover)>();
            foreach (var part in RentPeriodCheckRules.Split(gap.From, gap.To, drafts))
            {
                if (part.Covered)
                {
                    parts.Add((part.From, part.To, RentGapCover.Draft));
                    continue;
                }

                parts.AddRange(RentPeriodCheckRules.Split(part.From, part.To, credits)
                    .Select(rest => (rest.From, rest.To, rest.Covered ? RentGapCover.CreditNote : RentGapCover.Open)));
            }

            var nextToUndated = booked[gap.Before].DateMissing || booked[gap.After].DateMissing;
            var chfPerUnit = RentPeriodCheckRules.ChfPerUnit(booked[gap.Before].Invoice);
            result.AddRange(parts.Select(part => new RentGapResult(
                position.Id.Value,
                position.LegacyId,
                part.From,
                part.To,
                RentPeriodCheckRules.Value(
                    RentPeriodCalculator.Calculate(new RentPeriodInput(position.Item.Grid, enteredOn, part.From.AddDays(-1), part.To, movements)),
                    minQuantity),
                chfPerUnit,
                part.Cover,
                nextToUndated)));
        }

        return result;
    }

    /// <summary>
    /// Nachprüfung Punkt 1: Das Ende wird je Position bestimmt. Eine Periode, deren Ende bis zur Rückgabe bzw. zum
    /// Zellende verlängert wurde, wird neu gemessen, wenn eine weitere Periode derselben Position über ihr «bis»
    /// hinausreicht und spätestens am verlängerten Ende beginnt; dann gilt «bis».
    /// </summary>
    private void MeasureEnds()
    {
        foreach (var group in _entries.Select((entry, index) => (Entry: entry, Index: index)).GroupBy(item => item.Entry.PositionId).ToList())
        {
            var periods = group.Select(item => item.Entry.Period).ToList();
            foreach (var (entry, index) in group)
            {
                if (entry.Measure.EndReason is not (RentCheckEndReason.ReturnInCell or RentCheckEndReason.ClosedWithoutReturn))
                {
                    continue;
                }

                var followedFrom = RentPeriodCheckRules.FollowedFrom(entry.Period, periods);
                if (followedFrom is { } next && next <= entry.Measure.CheckEnd)
                {
                    _entries[index] = entry with { Measure = Measure(entry.Period, _positions[group.Key], entry.IsFinalInvoice || entry.Invoice.LineIsFinal, entry.MinQuantity, next) };
                }
            }
        }
    }

    private static RentPeriodMeasure Measure(RentCheckedPeriod period, RentAccountLine position, bool isFinal, decimal minQuantity, DateOnly? followedFrom) =>
        RentPeriodCheckRules.Measure(
            period,
            position.Item.Grid,
            RentalValues.SwissDate(position.EnteredAt),
            RentPeriodComparer.Movements(position),
            position.IsClosed,
            isFinal,
            minQuantity,
            followedFrom);
}
