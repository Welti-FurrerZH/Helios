using Helios.Modules.Warehouse.Application.Rental.Ledger;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Rental.Ledger;

/// <summary>
/// Lesesicht der Projektbuchungen (Entwurf Mietkonto R-55, R-56; Gesamtplan 4.2 «MU», G-W15). Ohne
/// Verfolgung; Mandant und gelöschte Zeilen über die Filter des Modells.
/// </summary>
/// <remarks>
/// Sortiert und blättert über den eindeutigen Index (tenant_id, export_key) von
/// <c>rent_history_entries</c>; «nur offene» über den gefilterten Index <c>ix_rent_history_entries_pending</c>
/// (tenant_id, export_key) WHERE exported_at IS NULL (Entwurf 3.6). Gesucht wird ab dem Schlüssel nach
/// <c>AfterKey</c>; ohne Gesamtzahl (eine Zeile mehr gelesen sagt, ob eine weitere Seite folgt), damit Einträge,
/// die nie bereitgestellt werden (Stichtag, Bereich ohne Leistungsart), nicht bei jedem Aufruf gezählt werden.
/// Die Läufe (ein Lauf je Tag) werden über ihren Primärschlüssel verbunden.
/// </remarks>
internal sealed class RentLedgerReadStore(WarehouseDbContext context) : IRentLedgerReadStore
{
    public async Task<RentProjectBookingPage> ListProjectBookingsAsync(
        RentProjectBookingFilter filter,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (filter.DepartmentIds.Count == 0)
        {
            return RentProjectBookingPage.Empty;
        }

        var size = Math.Max(1, pageSize);
        var skip = (long)(Math.Max(1, page) - 1) * size;
        if (skip > int.MaxValue)
        {
            return RentProjectBookingPage.Empty;
        }

        var rows = await PageQuery(BookingsQuery(context, filter), (int)skip, size + 1).ToListAsync(cancellationToken);
        return rows.Count > size
            ? new RentProjectBookingPage([.. rows.Take(size)], HasMore: true)
            : new RentProjectBookingPage(rows, HasMore: false);
    }

    public async Task<IReadOnlyList<RentSkippedBookings>> CountWithoutServiceTypeAsync(
        RentProjectBookingFilter filter,
        long afterKey,
        long? throughKey,
        CancellationToken cancellationToken) =>
        await SkippedQuery(context, filter, afterKey, throughKey).ToListAsync(cancellationToken);

    /// <summary>
    /// Einträge abgeschlossener, nicht gescheiterter Läufe ab dem Stichtag (R-55: Bestand nach «Datum von»
    /// der Etappe, Verkauf nach dem Erstelldatum ab Beginn des Stichtags in Schweizer Zeit) aus den Bereichen
    /// mit Leistungsart, Schlüssel nach <c>AfterKey</c>; mit «nur offene» nur unbestätigte. Steht für sich,
    /// damit die Tests die Übersetzung nach SQL ohne Datenbank prüfen.
    /// </summary>
    internal static IQueryable<RentLedgerBooking> BookingsQuery(WarehouseDbContext context, RentProjectBookingFilter filter)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(filter);
        var departments = filter.DepartmentIds.Distinct().ToArray();
        var entries = DueEntries(context, filter, filter.AfterKey)
            .Where(entry => departments.Contains(entry.DepartmentId));
        return from entry in entries
               join run in context.Set<RentHistoryRun>().AsNoTracking() on entry.RunId equals run.Id
               where run.CompletedAt != null && !run.Failed
               select new RentLedgerBooking { Entry = entry, RunDate = run.RunDate };
    }

    /// <summary>
    /// Je Bereich ohne Leistungsart die Einträge, die sonst bereitzustellen wären, im Schlüsselbereich
    /// (<paramref name="afterKey"/>, <paramref name="throughKey"/>].
    /// </summary>
    internal static IQueryable<RentSkippedBookings> SkippedQuery(WarehouseDbContext context, RentProjectBookingFilter filter, long afterKey, long? throughKey)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(filter);
        var departments = filter.DepartmentIds.Distinct().ToArray();
        var entries = DueEntries(context, filter, afterKey)
            .Where(entry => !departments.Contains(entry.DepartmentId));
        if (throughKey is { } last)
        {
            entries = entries.Where(entry => entry.ExportKey <= last);
        }

        var keyed = from entry in entries
                    join run in context.Set<RentHistoryRun>().AsNoTracking() on entry.RunId equals run.Id
                    where run.CompletedAt != null && !run.Failed
                    select new { entry.DepartmentId, entry.ExportKey };
        return keyed
            .GroupBy(entry => entry.DepartmentId)
            .Select(group => new RentSkippedBookings(
                group.Key,
                group.Count(),
                group.Min(entry => entry.ExportKey),
                group.Max(entry => entry.ExportKey)));
    }

    /// <summary>Eine Seite, aufsteigend nach Schlüssel, nur die Spalten des Satzes.</summary>
    internal static IQueryable<RentProjectBookingRow> PageQuery(IQueryable<RentLedgerBooking> bookings, int skip, int take)
    {
        ArgumentNullException.ThrowIfNull(bookings);
        return bookings
            .OrderBy(booking => booking.Entry.ExportKey)
            .Skip(skip)
            .Take(take)
            .Select(booking => new RentProjectBookingRow(
                booking.Entry.ExportKey,
                booking.Entry.Kind,
                booking.RunDate,
                booking.Entry.TaskDateFrom,
                booking.Entry.DossierNumber,
                booking.Entry.OrderNumber,
                booking.Entry.ItemId,
                booking.Entry.Text,
                booking.Entry.Quantity,
                booking.Entry.Balance,
                booking.Entry.DepartmentId,
                booking.Entry.BranchId,
                booking.Entry.CreatedAt,
                booking.Entry.ExportedAt));
    }

    private static IQueryable<RentHistoryEntry> DueEntries(WarehouseDbContext context, RentProjectBookingFilter filter, long afterKey)
    {
        var firstDate = filter.FirstDate;
        var firstInstant = RentalValues.StartOfSwissDay(firstDate).ToUniversalTime();
        var entries = context.Set<RentHistoryEntry>().AsNoTracking().Where(entry => entry.ExportKey > afterKey);
        if (filter.OnlyPending)
        {
            entries = entries.Where(entry => entry.ExportedAt == null);
        }

        return entries.Where(entry =>
            (entry.Kind == RentHistoryEntryKind.Balance && entry.TaskDateFrom >= firstDate)
            || (entry.Kind == RentHistoryEntryKind.Sale && entry.CreatedAt >= firstInstant));
    }
}

/// <summary>Ein Eintrag mit dem Lauftag seines Laufs.</summary>
internal sealed class RentLedgerBooking
{
    public required RentHistoryEntry Entry { get; init; }

    public DateOnly RunDate { get; init; }
}
