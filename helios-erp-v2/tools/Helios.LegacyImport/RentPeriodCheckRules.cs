using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;

namespace Helios.LegacyImport;

/// <summary>Warum die Messung das Ende einer alten Periode verschiebt (Bericht Mietperioden, Abschnitt 8 Punkt 6).</summary>
internal enum RentCheckEndReason
{
    /// <summary>Ende = «bis».</summary>
    None = 0,

    /// <summary>Die letzte Rückgabe einer ganz zurückgegebenen Position liegt nach «bis», aber in derselben Zelle: Ende = Rückgabe.</summary>
    ReturnInCell = 1,

    /// <summary>Position geschlossen, im Journal nicht zurückgegeben, Abschlussrechnung mitten in einer Zelle: Ende = Zellende.</summary>
    ClosedWithoutReturn = 2,

    /// <summary>
    /// Ende = «bis»: Rückgabe bzw. Zellende lägen nach «bis» in derselben Zelle, aber eine weitere Periode der Position
    /// reicht über «bis» hinaus und beginnt spätestens dort. Verlängert wird nur die letzte Periode der Position.
    /// </summary>
    FollowedInCell = 3,
}

/// <summary>Messung einer Periode nach der Regel des Nachbaus, berichtigt nach Abschnitt 8 Punkte 4 und 6.</summary>
/// <param name="CheckEnd">Ende <c>E</c> der Messung.</param>
/// <param name="EndReason">Grund, wenn <paramref name="CheckEnd"/> nicht «bis» ist.</param>
/// <param name="RebuiltEnd">Menge × Faktor mit diesem Ende, ohne Mindestmenge.</param>
/// <param name="RebuiltChecked">
/// Wie <paramref name="RebuiltEnd"/>, je Periodenzeile mindestens die Mindestmenge (R-82, Regel der Serie). Für eine
/// Rechnungszeile ohne Serie gilt die Formel der Einzelrechnung über alle Perioden der Zeile
/// (<see cref="RentPeriodCheckRules.SingleInvoiceValue"/>).
/// </param>
/// <param name="NegativeBalance">Der Saldo im Journal ist im Zeitraum negativ (Altdaten, B10).</param>
/// <param name="Cells">Zellen des Rasters, die «von» bis «bis» berühren.</param>
/// <param name="Segments">Die Periodenzeilen des Nachbaus mit diesem Ende.</param>
internal sealed record RentPeriodMeasure(
    DateOnly CheckEnd,
    RentCheckEndReason EndReason,
    decimal RebuiltEnd,
    decimal RebuiltChecked,
    bool NegativeBalance,
    int Cells,
    IReadOnlyList<RentPeriodSegment> Segments);

/// <summary>
/// Reine Regeln des Prüflaufs «rent-period-check» nach dem Bericht zur Regel C-078 (Abschnitt 8). Die Regel des
/// Nachbaus selbst (<see cref="RentPeriodCalculator"/>) bleibt unverändert; hier wird nur bestimmt, womit sie
/// verglichen wird.
/// </summary>
internal static class RentPeriodCheckRules
{
    /// <summary>Eine Zelle Spielraum beim Faktor, bevor er als «von Hand» gilt (Einzelrechnung zählte den ersten Halbmonat 1, MR2:437).</summary>
    public const int FactorSlackCells = 1;

    private const decimal Hundred = 100m;

    /// <summary>
    /// Punkt 6, Ende richtig bestimmen: Liegt die letzte Rückgabe einer ganz zurückgegebenen Position nach «bis», aber
    /// in derselben Zelle, endet die Messung bei der Rückgabe (R-34 zählt dann die Zelle des Mietendes). Ist die
    /// Position geschlossen, ohne Rückgabe im Journal (Saldo &gt; 0), und trägt die Periode oder ihre Rechnungszeile
    /// «Abschlussrechnung» mit «bis» mitten in einer Zelle, endet die Messung am Zellende (Abschluss, R-30). Sonst
    /// «bis»; nie pauschal das Spätere aus «bis» und Rückgabe.
    /// Verlängert wird nur die letzte Periode der Position: Reicht eine weitere Periode der Position über «bis» hinaus
    /// und beginnt sie spätestens am verlängerten Ende (<paramref name="followedFrom"/>), bleibt es bei «bis»
    /// (<see cref="RentCheckEndReason.FollowedInCell"/>); sonst zählten beide Perioden dieselbe Zelle.
    /// </summary>
    /// <param name="dateTo">«bis» der Periode.</param>
    /// <param name="grid">Raster der Position.</param>
    /// <param name="movements">Bewegungen der Position.</param>
    /// <param name="isClosed">Position geschlossen.</param>
    /// <param name="isFinal">Periode oder Rechnungszeile trägt «Abschlussrechnung».</param>
    /// <param name="followedFrom">
    /// Frühestes «von» der übrigen Perioden der Position, die über «bis» hinausreichen (<see cref="FollowedFrom"/>);
    /// <c>null</c>, wenn es keine gibt.
    /// </param>
    public static (DateOnly End, RentCheckEndReason Reason) CheckEnd(
        DateOnly dateTo,
        RentGridKind grid,
        IReadOnlyList<RentMovement> movements,
        bool isClosed,
        bool isFinal,
        DateOnly? followedFrom = null)
    {
        ArgumentNullException.ThrowIfNull(movements);
        var (end, reason) = ExtendedEnd(dateTo, grid, movements, isClosed, isFinal);
        return reason != RentCheckEndReason.None && followedFrom is { } next && next <= end
            ? (dateTo, RentCheckEndReason.FollowedInCell)
            : (end, reason);
    }

    /// <summary>
    /// Frühestes «von» der übrigen Perioden einer Position, die über «bis» der Periode <paramref name="period"/>
    /// hinausreichen; <c>null</c>, wenn es keine gibt (die Periode ist die letzte der Position).
    /// </summary>
    public static DateOnly? FollowedFrom(RentCheckedPeriod period, IEnumerable<RentCheckedPeriod> positionPeriods)
    {
        ArgumentNullException.ThrowIfNull(period);
        ArgumentNullException.ThrowIfNull(positionPeriods);
        return positionPeriods
            .Where(other => other.LegacyId != period.LegacyId && other.DateTo > period.DateTo)
            .Select(other => (DateOnly?)other.DateFrom)
            .Min();
    }

    /// <summary>Punkt 4: Menge × Faktor der Periodenzeilen, die Menge je Zeile mindestens die Mindestmenge (R-82, Regel der Serie).</summary>
    public static decimal Value(IEnumerable<RentPeriodSegment> segments, decimal minQuantity)
    {
        ArgumentNullException.ThrowIfNull(segments);
        return segments.Sum(segment => Math.Max(segment.Quantity, minQuantity) * segment.Period);
    }

    /// <summary>
    /// Punkt 4 für eine Rechnungszeile ohne Serie, nach der Einzelrechnung in Helios (<c>InvoiceLineProposal</c>):
    /// Menge = max(höchste Menge, Mindestmenge), Faktor = Σ(Menge × Periode) ÷ höchste Menge, über alle
    /// Periodenzeilen der Rechnungszeile. Der Faktor bleibt hier ungerundet; die Rundung auf zwei Stellen gehört
    /// weder zur Regel C-078 noch zur Mindestmenge. Ohne Periodenzeile 0.
    /// </summary>
    public static decimal SingleInvoiceValue(IReadOnlyCollection<RentPeriodSegment> segments, decimal minQuantity)
    {
        ArgumentNullException.ThrowIfNull(segments);
        var rented = segments.Count == 0 ? 0m : segments.Max(segment => segment.Quantity);
        if (rented <= 0m)
        {
            return 0m;
        }

        var sum = segments.Sum(segment => segment.Quantity * segment.Period);
        return rented >= minQuantity ? sum : minQuantity * sum / rented;
    }

    /// <summary>Tiefster Saldo von Beginn <paramref name="from"/> bis Ende <paramref name="to"/> (Saldo zu Beginn und am Ende jedes Tages mit Bewegung).</summary>
    public static decimal Lowest(IReadOnlyList<RentMovement> movements, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(movements);
        var lowest = RentBalance.Before(movements, from);
        foreach (var day in movements.Select(m => m.ValueDate).Where(day => day >= from && day <= to).Distinct())
        {
            lowest = Math.Min(lowest, RentBalance.At(movements, day));
        }

        return lowest;
    }

    /// <summary>Anzahl Zellen des Rasters, die den Zeitraum berühren; 0, wenn «bis» vor «von» liegt.</summary>
    public static int Cells(DateOnly from, DateOnly to, RentGridKind grid)
    {
        var count = 0;
        if (to < from)
        {
            return count;
        }

        var cell = RentGrid.CellOf(from, grid);
        while (cell.Start <= to)
        {
            count++;
            cell = RentGrid.CellOf(cell.End.AddDays(1), grid);
        }

        return count;
    }

    /// <summary>
    /// Punkt 10, Ersatz: Franken je Einheit = Einzelpreis der Rechnungszeile × (1 − Rabatt der Zeile in %). Der
    /// Einzelpreis ist im Altsystem schon in der Hauswährung (<c>decPrice</c>; der Preis in Fremdwährung ist
    /// <c>decPriceFC</c> = Preis ÷ Kurs, <c>usp_INVOv2_InitNewInvoiceDetail.sql:363-365</c>); der Kurs wird deshalb
    /// nicht nochmals angewandt.
    /// </summary>
    public static decimal ChfPerUnit(decimal unitPrice, decimal discountPercent) => unitPrice * (1m - (discountPercent / Hundred));

    /// <summary>
    /// Punkt 10: Franken je Einheit = Total der Rechnungszeile in der Hauswährung (Netto − Rabatte D1 bis D4, also
    /// auch die Rabattstufen 2 bis 4 des Kopfs und ein Pauschalpreis) ÷ (Menge × Faktor der Zeile). Ist Menge × Faktor
    /// 0, gilt <see cref="ChfPerUnit(decimal, decimal)"/>. Der Kurs wird nicht angewandt, das Total ist schon in CHF.
    /// </summary>
    public static decimal ChfPerUnit(RentPeriodCheckInvoice invoice)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        var units = invoice.LineQuantity * invoice.LineFactor;
        return units == 0m ? ChfPerUnit(invoice.UnitPrice, invoice.DiscountPercent) : invoice.TotalAmount / units;
    }

    /// <summary>Misst eine alte Periode nach der Regel des Nachbaus, mit berichtigtem Ende und Mindestmenge.</summary>
    /// <param name="period">Die alte Periode.</param>
    /// <param name="grid">Raster der Position.</param>
    /// <param name="enteredOn">Eingang der Position.</param>
    /// <param name="movements">Bewegungen der Position (<see cref="RentPeriodComparer.Movements"/>).</param>
    /// <param name="isClosed">Position geschlossen.</param>
    /// <param name="isFinal">Periode oder Rechnungszeile trägt «Abschlussrechnung».</param>
    /// <param name="minQuantity">Mindestmenge des Artikels.</param>
    /// <param name="followedFrom">Frühestes «von» der übrigen Perioden der Position nach «bis» (<see cref="FollowedFrom"/>).</param>
    public static RentPeriodMeasure Measure(
        RentCheckedPeriod period,
        RentGridKind grid,
        DateOnly enteredOn,
        IReadOnlyList<RentMovement> movements,
        bool isClosed,
        bool isFinal,
        decimal minQuantity,
        DateOnly? followedFrom = null)
    {
        ArgumentNullException.ThrowIfNull(period);
        ArgumentNullException.ThrowIfNull(movements);
        var (end, reason) = CheckEnd(period.DateTo, grid, movements, isClosed, isFinal, followedFrom);
        var segments = RentPeriodCalculator.Calculate(new RentPeriodInput(grid, enteredOn, period.DateFrom.AddDays(-1), end, movements));
        return new RentPeriodMeasure(
            end,
            reason,
            segments.Sum(segment => segment.Quantity * segment.Period),
            Value(segments, minQuantity),
            Lowest(movements, period.DateFrom, end) < 0m,
            Cells(period.DateFrom, period.DateTo, grid),
            segments);
    }

    /// <summary>
    /// Punkt 7: Lücken zwischen Perioden einer Position (nach «von», dann «bis» geordnet): je Lücke der erste und
    /// der letzte nicht abgedeckte Tag, der Index der Periode, die das Ende davor erreicht hat, und der Index der
    /// Periode danach.
    /// </summary>
    public static IReadOnlyList<(DateOnly From, DateOnly To, int Before, int After)> Gaps(IReadOnlyList<RentCheckedPeriod> ordered)
    {
        ArgumentNullException.ThrowIfNull(ordered);
        var gaps = new List<(DateOnly, DateOnly, int, int)>();
        if (ordered.Count == 0)
        {
            return gaps;
        }

        var reached = ordered[0].DateTo;
        var reachedBy = 0;
        for (var index = 1; index < ordered.Count; index++)
        {
            var period = ordered[index];
            if (period.DateFrom > reached.AddDays(1))
            {
                gaps.Add((reached.AddDays(1), period.DateFrom.AddDays(-1), reachedBy, index));
            }

            if (period.DateTo > reached)
            {
                reached = period.DateTo;
                reachedBy = index;
            }
        }

        return gaps;
    }

    /// <summary>
    /// Teilt die Tage <paramref name="from"/> bis <paramref name="to"/> in aufeinanderfolgende Abschnitte, die von
    /// mindestens einer der Perioden <paramref name="cover"/> abgedeckt sind oder nicht (Nachprüfung Punkt 3:
    /// Zeit nur durch einen Entwurf oder eine Gutschrift gedeckt).
    /// </summary>
    public static IReadOnlyList<(DateOnly From, DateOnly To, bool Covered)> Split(DateOnly from, DateOnly to, IEnumerable<RentCheckedPeriod> cover)
    {
        ArgumentNullException.ThrowIfNull(cover);
        var parts = new List<(DateOnly From, DateOnly To, bool Covered)>();
        if (to < from)
        {
            return parts;
        }

        var cursor = from;
        var done = false;
        foreach (var period in cover.Where(period => period.DateTo >= from && period.DateFrom <= to).OrderBy(period => period.DateFrom).ThenBy(period => period.DateTo))
        {
            if (period.DateTo < cursor)
            {
                continue;
            }

            var start = period.DateFrom > cursor ? period.DateFrom : cursor;
            if (start > cursor)
            {
                parts.Add((cursor, start.AddDays(-1), false));
            }

            var end = period.DateTo < to ? period.DateTo : to;
            if (parts.Count > 0 && parts[^1].Covered && parts[^1].To.AddDays(1) == start)
            {
                parts[^1] = (parts[^1].From, end, true);
            }
            else
            {
                parts.Add((start, end, true));
            }

            if (end == to)
            {
                done = true;
                break;
            }

            cursor = end.AddDays(1);
        }

        if (!done)
        {
            parts.Add((cursor, to, false));
        }

        return parts;
    }

    /// <summary>Wie <see cref="CheckEnd"/> ohne die übrigen Perioden der Position.</summary>
    private static (DateOnly End, RentCheckEndReason Reason) ExtendedEnd(
        DateOnly dateTo,
        RentGridKind grid,
        IReadOnlyList<RentMovement> movements,
        bool isClosed,
        bool isFinal)
    {
        var cell = RentGrid.CellOf(dateTo, grid);
        if (RentBalance.Total(movements) <= 0m)
        {
            return RentBalance.LastReturn(movements) is { } last && last > dateTo && last <= cell.End
                ? (last, RentCheckEndReason.ReturnInCell)
                : (dateTo, RentCheckEndReason.None);
        }

        return isClosed && isFinal && dateTo < cell.End
            ? (cell.End, RentCheckEndReason.ClosedWithoutReturn)
            : (dateTo, RentCheckEndReason.None);
    }
}
