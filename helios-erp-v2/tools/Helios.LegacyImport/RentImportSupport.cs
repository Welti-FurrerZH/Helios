using System.Globalization;
using System.Runtime.CompilerServices;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;

[assembly: InternalsVisibleTo("Helios.Modules.Warehouse.Tests")]

namespace Helios.LegacyImport;

// Gemeinsame, reine Teile der Übernahme des Mietkontos (Paket MU; Entwurf Mietkonto, Abschnitt 7):
// Umsetzungen der Altwerte, Zusammenlegen doppelter Konten, Zuordnung der Rechnungsperioden. Ohne
// Datenbank und ohne Bericht, damit sie sich einzeln prüfen lassen. Die Befehle stehen in Rent*.cs.

/// <summary>Reine Umsetzungen der Altwerte des Mietkontos (Entwurf 7.4).</summary>
public static class RentLegacyValues
{
    /// <summary>Schlüssel des Zählers der Projektbuchungen in <c>xst_AutoId</c> (R-54).</summary>
    public const string HistoryCounterKey = "xst_trtCustRentHistoryDetail";

    /// <summary><c>intType</c> → Art des Kontos: 1 Miete, 2 Kundenlager, sonst <c>null</c> (nicht übernommen).</summary>
    public static RentAccountKind? AccountKind(int type) => type switch
    {
        1 => RentAccountKind.Rent,
        2 => RentAccountKind.CustomerStorage,
        _ => null,
    };

    /// <summary>
    /// «Datum (Eingang)» in Schweizer Zeit; leer (NULL, 01.01.1900) → Erstelldatum der Zeile; ohne
    /// beides <paramref name="fallback"/>.
    /// </summary>
    public static DateTimeOffset EnteredAt(DateTime? dateEntered, DateTime? createdAt, DateTimeOffset fallback)
    {
        if (IsSet(dateEntered))
        {
            return OrderImportRun.ToOffset(dateEntered!.Value);
        }

        return IsSet(createdAt) ? OrderImportRun.ToOffset(createdAt!.Value) : fallback;
    }

    /// <summary><c>dtmLastDateTo</c> → <c>LegacyBilledThrough</c>: Datum ohne Zeit; leer → <c>null</c>.</summary>
    public static DateOnly? BilledThrough(DateTime? lastDateTo) => OrderLegacyValues.Date(lastDateTo);

    /// <summary>
    /// «Datum» und «Zeit» der Bewegung (<c>dtmMoveDate</c> + Uhrzeit aus <c>dtmMoveTime</c>) in
    /// Schweizer Zeit. Ohne Uhrzeit gilt die Zeit im Datum; ohne Datum das Erstelldatum der Zeile,
    /// ohne beides <paramref name="fallback"/>.
    /// </summary>
    public static DateTimeOffset MovedAt(DateTime? moveDate, DateTime? moveTime, DateTime? createdAt, DateTimeOffset fallback)
    {
        if (!IsSet(moveDate))
        {
            return IsSet(createdAt) ? OrderImportRun.ToOffset(createdAt!.Value) : fallback;
        }

        var local = moveDate!.Value;
        if (moveTime is { } time && time.TimeOfDay != TimeSpan.Zero)
        {
            local = local.Date + time.TimeOfDay;
        }

        return OrderImportRun.ToOffset(local);
    }

    /// <summary>«Datum (Valuta)»; leer (NULL, 01.01.1900) → Tag der Bewegung in Schweizer Zeit.</summary>
    public static DateOnly ValueDate(DateTime? valueDate, DateTimeOffset movedAt) =>
        OrderLegacyValues.Date(valueDate) ?? RentalValues.SwissDate(movedAt);

    /// <summary>
    /// Neuer Stand des Zählers «rent-export-key» (R-54): das Grösste aus dem Zähler des Altsystems,
    /// dem höchsten Schlüssel im neuen System und dem bisherigen Stand. Nie gesenkt.
    /// </summary>
    public static long CounterValue(long? legacyCounter, long highestHere, long current) =>
        Math.Max(Math.Max(Math.Max(legacyCounter ?? 0L, highestHere), current), 0L);

    /// <summary>Saldo einer Position im Bericht (zwei Stellen, invariante Schreibweise).</summary>
    public static string Amount(decimal value) =>
        decimal.Round(value, RentalValues.QuantityScale, MidpointRounding.AwayFromZero).ToString("0.00", CultureInfo.InvariantCulture);

    private static bool IsSet(DateTime? value) => value is { } date && date.Year > OrderLegacyValues.EmptyDateYear;
}

/// <summary>
/// Was der Export zu «fakturiert bis» einer Position liefert (<c>exports/rent-accounts.tblCustRentAccountDetail.sql</c>;
/// Prüfbericht Mietperioden, Abschnitt 4, Fehler A bis C).
/// </summary>
/// <param name="LastDateTo">Spätestes «bis» der verbuchten Perioden (mit Ersatzdatum, Fehler A und C).</param>
/// <param name="LineDateFrom">Frühestes «von» dieser Position auf der Rechnungszeile, die <paramref name="LastDateTo"/> bestimmt.</param>
/// <param name="LineFactor">Faktor dieser Rechnungszeile (<c>decHRPeriod</c>); leer, wenn die Zeile fehlt oder nicht zur Position gehört.</param>
/// <param name="UnbookedLastDateTo">Spätestes «bis» auf Entwürfen und fehlenden oder gelöschten Rechnungen (zählt nicht).</param>
public sealed record RentBilledThroughSource(
    DateOnly? LastDateTo,
    DateOnly? LineDateFrom,
    decimal? LineFactor,
    DateOnly? UnbookedLastDateTo);

/// <summary>Das übernommene «fakturiert bis» einer Position und was daran auffällt.</summary>
/// <param name="Value">Wert für <c>LegacyBilledThrough</c>.</param>
/// <param name="IsMidCell">Das «bis» des Altsystems fällt nicht auf ein Zellende des Rasters (Fehler B).</param>
/// <param name="MovedToCellEnd">Auf das Zellende gesetzt, weil die Rechnungszeile die Zelle abdeckt.</param>
/// <param name="IsFarFuture">Mehr als <see cref="RentBilledThroughRules.FarFutureMonths"/> Monate nach dem Stichtag.</param>
/// <param name="IsUnbookedLater">Ein Entwurf (oder eine fehlende bzw. gelöschte Rechnung) reicht weiter als <paramref name="Value"/>.</param>
public sealed record RentBilledThroughResult(
    DateOnly? Value,
    bool IsMidCell,
    bool MovedToCellEnd,
    bool IsFarFuture,
    bool IsUnbookedLater);

/// <summary>
/// «Fakturiert bis» einer übernommenen Position (<c>LegacyBilledThrough</c>, Entwurf Mietkonto 7.4, R-31) nach
/// dem Prüfbericht Mietperioden, Abschnitt 4: Zellende (Fehler B), unplausible Zukunft, Entwurf mit späterem
/// «bis» (Fehler C). Rein, ohne Bericht; die Befunde schreibt <c>RentAccountImportFlow</c>.
/// </summary>
public static class RentBilledThroughRules
{
    /// <summary>Ein «bis» mehr als so viele Monate nach dem Stichtag des Laufs ist unplausibel (Befund, Wert bleibt).</summary>
    public const int FarFutureMonths = 24;

    /// <param name="source">Angaben des Exports.</param>
    /// <param name="grid">Raster der Position (Lagermiete Monat, sonst Halbmonat; R-33, Reg. C-078).</param>
    /// <param name="keyDate">Stichtag des Laufs (Schweizer Tag).</param>
    /// <remarks>
    /// Ein «bis» mitten in einer Zelle wird nur dann auf das Zellende gesetzt, wenn der Faktor der
    /// Rechnungszeile alle Zellen von ihrem «von» bis zur Zelle mit dem «bis» bezahlt
    /// (<see cref="CoversCell"/>). Begründung: Helios beginnt nach «fakturiert bis» und zählt eine
    /// angebrochene Zelle ganz (R-32, R-34). Bleibt ein mitten in der Zelle liegendes «bis» stehen, obwohl die
    /// Zeile die Zelle bezahlt hat, fakturiert Helios die Zelle ein zweites Mal; das verhindert das Zellende.
    /// Setzt man es dagegen ohne diesen Nachweis, behauptet die Übernahme eine Fakturierung, die die Daten
    /// nicht zeigen: Das Altsystem setzte «bis» auf den Stichtag des Laufs (F-08), der Faktor ist oft von Hand
    /// geändert oder gerundet, und der Rest der Zelle ginge still verloren. Ein doppelt fakturierter Rest ist
    /// dagegen über den Befund vor dem ersten Lauf sichtbar und von Hand prüfbar. Darum gilt ohne Nachweis
    /// der Wert des Altsystems.
    /// </remarks>
    public static RentBilledThroughResult Evaluate(RentBilledThroughSource source, RentGridKind grid, DateOnly keyDate)
    {
        ArgumentNullException.ThrowIfNull(source);
        var value = source.LastDateTo;
        var isMidCell = false;
        var moved = false;
        if (value is { } billed && RentGrid.CellOf(billed, grid).End != billed)
        {
            isMidCell = true;
            if (source.LineDateFrom is { } from && CoversCell(from, billed, source.LineFactor, grid))
            {
                value = RentGrid.CellOf(billed, grid).End;
                moved = true;
            }
        }

        var isFarFuture = value is { } result && result > keyDate.AddMonths(FarFutureMonths);
        var isUnbookedLater = source.UnbookedLastDateTo is { } unbooked && (value is null || unbooked > value.Value);
        return new RentBilledThroughResult(value, isMidCell, moved, isFarFuture, isUnbookedLater);
    }

    /// <summary>
    /// Die Rechnungszeile hat die Zelle mit <paramref name="to"/> nachweislich ganz bezahlt: Ihr Faktor ist
    /// mindestens die Summe der Zellen (0.5 je Halbmonat, 1 je Monat) von der Zelle mit <paramref name="from"/>
    /// bis zur Zelle mit <paramref name="to"/>, jede angebrochene Zelle ganz gezählt wie in Helios (R-34).
    /// Ohne Faktor, mit Faktor ≤ 0 oder mit «von» nach «bis» ist nichts nachgewiesen.
    /// </summary>
    public static bool CoversCell(DateOnly from, DateOnly to, decimal? factor, RentGridKind grid)
    {
        if (factor is not { } paid || paid <= 0m || from > to)
        {
            return false;
        }

        var unit = RentGrid.UnitOf(grid);
        var needed = 0m;
        var cell = RentGrid.CellOf(from, grid);
        while (cell.Start <= to)
        {
            needed += unit;
            if (needed > paid)
            {
                return false;
            }

            cell = RentGrid.CellOf(cell.End.AddDays(1), grid);
        }

        return true;
    }
}

/// <summary>Ein Konto des Altsystems, das übernommen werden kann (Firma, Art, Kunde geprüft).</summary>
/// <param name="LegacyId"><c>intRentAccountID</c>.</param>
/// <param name="CustomerId">Kunde im neuen System.</param>
/// <param name="Kind">Art des Kontos.</param>
/// <param name="DepartmentId">Bereich bei der Anlage im neuen System; leer erlaubt.</param>
public sealed record RentAccountCandidate(int LegacyId, Guid CustomerId, RentAccountKind Kind, Guid? DepartmentId);

/// <summary>
/// Alle Konten des Altsystems zu einem Kunden und einer Art (Entwurf 7.4): übernommen wird das Konto mit
/// dem kleinsten Schlüssel (<see cref="Keep"/>); die Positionen der übrigen hängen daran.
/// </summary>
/// <param name="Keep">Das Konto, das entsteht (kleinster Schlüssel).</param>
/// <param name="Members">Alle alten Schlüssel der Gruppe, aufsteigend (mit <see cref="Keep"/>).</param>
/// <param name="ExistingTarget">Konto im neuen System, an das die Gruppe gehängt wird; <c>null</c> = neu anlegen.</param>
/// <param name="IsLegacyTarget">Das Ziel ist ein bereits übernommenes Konto der Gruppe (sonst ein im neuen System angelegtes).</param>
public sealed record RentAccountGroup(
    RentAccountCandidate Keep,
    IReadOnlyList<int> Members,
    RentAccountId? ExistingTarget,
    bool IsLegacyTarget)
{
    /// <summary>Alte Schlüssel der zusammengelegten Konten (ohne <see cref="Keep"/>).</summary>
    public IEnumerable<int> Merged => Members.Where(id => id != Keep.LegacyId);
}

/// <summary>Bildet die Gruppen der Konten (Entwurf 7.4, Eindeutigkeit 3.1: ein Konto je Kunde und Art).</summary>
public static class RentAccountPlanner
{
    /// <param name="candidates">Übernehmbare Konten des Exports.</param>
    /// <param name="byLegacyId">Bereits übernommene Konten: alter Schlüssel → Id.</param>
    /// <param name="byCustomerKind">Nicht gelöschte Konten im neuen System je Kunde und Art.</param>
    public static IReadOnlyList<RentAccountGroup> Plan(
        IEnumerable<RentAccountCandidate> candidates,
        IReadOnlyDictionary<int, RentAccountId> byLegacyId,
        IReadOnlyDictionary<(Guid CustomerId, RentAccountKind Kind), RentAccountId> byCustomerKind)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(byLegacyId);
        ArgumentNullException.ThrowIfNull(byCustomerKind);

        var groups = new List<RentAccountGroup>();
        foreach (var group in candidates
                     .GroupBy(candidate => (candidate.CustomerId, candidate.Kind))
                     .Select(group => group.OrderBy(candidate => candidate.LegacyId).ToList())
                     .OrderBy(group => group[0].LegacyId))
        {
            var members = group.Select(candidate => candidate.LegacyId).ToList();
            var keep = group[0];

            // Ein früherer Lauf hat ein Konto der Gruppe schon übernommen: daran bleibt alles hängen.
            var legacyTarget = members
                .Where(byLegacyId.ContainsKey)
                .Select(id => (RentAccountId?)byLegacyId[id])
                .FirstOrDefault();
            if (legacyTarget is { } existing)
            {
                groups.Add(new RentAccountGroup(keep, members, existing, IsLegacyTarget: true));
                continue;
            }

            groups.Add(byCustomerKind.TryGetValue((keep.CustomerId, keep.Kind), out var here)
                ? new RentAccountGroup(keep, members, here, IsLegacyTarget: false)
                : new RentAccountGroup(keep, members, null, IsLegacyTarget: false));
        }

        return groups;
    }
}

/// <summary>Eine Rechnungsperiode ohne Verweis auf die Position des Mietkontos.</summary>
/// <param name="PeriodId">Id der Periode (<c>invoice_line_periods.id</c>).</param>
/// <param name="LegacyLineId">Alter Schlüssel der Position (<c>LegacyRentAccountLineId</c>).</param>
public readonly record struct RentLinkCandidate(Guid PeriodId, int LegacyLineId);

/// <summary>Ergebnis der Zuordnung eines Blocks von Rechnungsperioden.</summary>
/// <param name="PeriodIds">Zu setzende Perioden.</param>
/// <param name="LineIds">Die Position je Periode (gleiche Reihenfolge).</param>
/// <param name="MissingLineIds">Alte Schlüssel von Positionen, die es im neuen System nicht gibt.</param>
public sealed record RentLinkBlock(IReadOnlyList<Guid> PeriodIds, IReadOnlyList<Guid> LineIds, IReadOnlyList<int> MissingLineIds);

/// <summary>Ordnet Rechnungsperioden über den alten Schlüssel der Position zu (<c>rent-links</c>).</summary>
public static class RentLinkPlanner
{
    public static RentLinkBlock Plan(IEnumerable<RentLinkCandidate> periods, IReadOnlyDictionary<int, Guid> linesByLegacyId)
    {
        ArgumentNullException.ThrowIfNull(periods);
        ArgumentNullException.ThrowIfNull(linesByLegacyId);
        var periodIds = new List<Guid>();
        var lineIds = new List<Guid>();
        var missing = new List<int>();
        foreach (var period in periods)
        {
            if (period.LegacyLineId > 0 && linesByLegacyId.TryGetValue(period.LegacyLineId, out var lineId))
            {
                periodIds.Add(period.PeriodId);
                lineIds.Add(lineId);
            }
            else
            {
                missing.Add(period.LegacyLineId);
            }
        }

        return new RentLinkBlock(periodIds, lineIds, missing);
    }

    /// <summary>
    /// Eine Anweisung je Block: setzt den Verweis nur, wo er leer ist (wiederholbar, ein im neuen System
    /// gesetzter Verweis bleibt). Platzhalter: {0} Perioden, {1} Positionen (je <c>uuid[]</c>), {2} Mandant.
    /// </summary>
    /// <param name="table">Tabelle mit Schema, z. B. <c>invoice.invoice_line_periods</c> (aus dem Modell).</param>
    public static string UpdateSql(string table, string idColumn, string lineColumn, string tenantColumn) =>
        $$"""
        UPDATE {{table}} AS p
        SET {{lineColumn}} = m.line_id
        FROM unnest({0}::uuid[], {1}::uuid[]) AS m(id, line_id)
        WHERE p.{{idColumn}} = m.id AND p.{{tenantColumn}} = {2} AND p.{{lineColumn}} IS NULL
        """;
}
