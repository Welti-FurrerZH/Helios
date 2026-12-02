using System.Globalization;
using Helios.Modules.Warehouse.Domain.Rental;

namespace Helios.Modules.Warehouse.Application.Rental.Ledger;

/// <summary>
/// Reine Regeln der Projektbuchungen aus dem Mietverlauf (Entwurf Mietkonto 4.10, R-55, R-56; Original
/// <c>usp_PROJ_TransferProjectCosts.sql:35-100</c>). Ohne Datenbank, einzeln geprüft.
/// </summary>
public static class RentProjectBookingRules
{
    /// <summary>Stellen des Ansatzes (der Preis je Tag ist bei Bestand ein Bruchteil des Monatspreises).</summary>
    public const int RateScale = 6;

    /// <summary>Länge der Kostenstelle, bis zu der mit führenden Nullen aufgefüllt wird.</summary>
    public const int CostCenterLength = 3;

    /// <summary>
    /// Datum der Buchung: «Datum von» der Etappe, auch bei Verkauf (Original <c>:48-50</c>, am
    /// 02.07.2024 vom Erstelldatum zurückgestellt).
    /// </summary>
    public static DateOnly BookingDate(DateOnly taskDateFrom) => taskDateFrom;

    /// <summary>
    /// Stichtag der Bereitstellung (Original <c>:99-100</c>): bei Bestand das «Datum von» der Etappe, bei
    /// Verkauf das Erstelldatum des Eintrags (Schweizer Tag); bereitgestellt ab <paramref name="firstDate"/>.
    /// </summary>
    public static bool IsDue(RentHistoryEntryKind kind, DateOnly taskDateFrom, DateTimeOffset createdAt, DateOnly firstDate) =>
        (kind == RentHistoryEntryKind.Sale ? RentalValues.SwissDate(createdAt) : taskDateFrom) >= firstDate;

    /// <summary>Anzahl: bei Bestand der Saldo, bei Verkauf die Menge des Eintrags (Original <c>:62</c>).</summary>
    public static decimal Quantity(RentHistoryEntryKind kind, decimal quantity, decimal balance) =>
        kind == RentHistoryEntryKind.Sale ? quantity : balance;

    /// <summary>
    /// Ansatz (Original <c>:67</c>): Preis der Preisliste am Lauftag, bei Bestand geteilt durch die Tage
    /// je Monat. Ohne Preis 0. Auf <see cref="RateScale"/> Stellen.
    /// </summary>
    public static decimal Rate(RentHistoryEntryKind kind, bool hasPrice, decimal unitPrice, int daysPerMonth)
    {
        if (!hasPrice)
        {
            return 0m;
        }

        var rate = kind == RentHistoryEntryKind.Sale || daysPerMonth <= 0 ? unitPrice : unitPrice / daysPerMonth;
        return decimal.Round(rate, RateScale, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Kostenstelle = Nummer der Sparte des Auftrags, ein- und zweistellige mit Nullen auf drei Stellen
    /// (Original <c>:70-77</c>); ohne Sparte leer.
    /// </summary>
    public static string CostCenter(int? branchNumber) =>
        branchNumber is { } number
            ? number >= 0
                ? number.ToString(CultureInfo.InvariantCulture).PadLeft(CostCenterLength, '0')
                : number.ToString(CultureInfo.InvariantCulture)
            : string.Empty;

    /// <summary>Die Schlüssel ohne Doppel, aufsteigend, nur grösser als 0.</summary>
    public static IReadOnlyList<long> DistinctKeys(IEnumerable<long> exportKeys)
    {
        ArgumentNullException.ThrowIfNull(exportKeys);
        return [.. exportKeys.Where(key => key > 0).Distinct().Order()];
    }

    /// <summary>
    /// Ein Lauf, dessen Einträge bereitgestellt und bestätigt werden: abgeschlossen und nicht gescheitert
    /// (dieselbe Bedingung wie die Lesesicht). Ein laufender Lauf bleibt unberührt, sonst wechselte seine
    /// Versionsmarke und das nächste Speichern des Nachtlaufs scheiterte.
    /// </summary>
    public static bool IsDeliverable(RentHistoryRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.CompletedAt is not null && !run.Failed;
    }

    /// <summary>
    /// Untergrenze der Gesamtzahl für <c>PagedResult</c> ohne Zählen: alle Zeilen der Seiten davor, die der
    /// Seite und eine, wenn noch mehr folgen. Damit stimmt <c>HasNextPage</c>; die Zahl selbst ist erst auf der
    /// letzten Seite genau.
    /// </summary>
    public static int TotalAtLeast(int page, int pageSize, int rowCount, bool hasMore)
    {
        var total = ((long)Math.Max(1, page) - 1) * Math.Max(1, pageSize) + Math.Max(0, rowCount) + (hasMore ? 1 : 0);
        return (int)Math.Min(total, int.MaxValue);
    }

    /// <summary>
    /// Schlüsselbereich (nach, bis), in dem die Einträge der Bereiche ohne Leistungsart fürs Protokoll gezählt
    /// werden: auf Seite 1 ab <paramref name="afterKey"/>, sonst ab dem ersten Schlüssel der Seite; bis zum
    /// letzten Schlüssel der Seite, auf der letzten Seite ohne Grenze. <c>null</c>: nicht zählen (leere Seite
    /// nach Seite 1).
    /// </summary>
    public static (long AfterKey, long? ThroughKey)? SkippedRange(int page, long afterKey, IReadOnlyList<long> pageKeys, bool hasMore)
    {
        ArgumentNullException.ThrowIfNull(pageKeys);
        long? lower = page <= 1 ? Math.Max(0L, afterKey) : pageKeys.Count > 0 ? pageKeys[0] - 1 : null;
        if (lower is null)
        {
            return null;
        }

        long? upper = hasMore && pageKeys.Count > 0 ? pageKeys[^1] : null;
        return (lower.Value, upper);
    }
}
