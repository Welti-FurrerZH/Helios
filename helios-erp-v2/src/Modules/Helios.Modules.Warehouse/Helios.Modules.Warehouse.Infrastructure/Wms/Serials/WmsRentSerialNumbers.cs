using System.Globalization;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Serials;

/// <summary>
/// Seriennummern der Positionen des Mietkontos (Entwurf «WMS-Kern» 6.3; ersetzt <see cref="UnavailableRentSerialNumbers"/>):
/// Liste für den Druck «Mit Seriennummern» (R-72) und «verkauft» beim Verkauf des ausstehenden Saldos (R-18). Ändert
/// verfolgte Seriennummern und speichert NICHT (der Befehl des Mietkontos speichert einmal).
/// </summary>
internal sealed class WmsRentSerialNumbers(
    WarehouseDbContext context,
    ISerialNumberRepository serials,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : IRentSerialNumbers
{
    /// <summary>Bemerkung der Journalzeile beim Verkauf.</summary>
    public const string SoldRemarks = "Verkauf ausstehender Saldo";

    /// <summary>
    /// Höchstens so viele Journalzeilen je Block von 500 Mietzeilen (das ERP-Journal hat Millionen Zeilen); mehr
    /// liesse sich ohnehin nicht drucken (eine Tabelle des Drucks hat höchstens 5'000 Zeilen).
    /// </summary>
    public const int MaxEntriesPerChunk = 20_000;

    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<IReadOnlyList<RentSerialNumberEntry>> ListAsync(IReadOnlyCollection<Guid> rentAccountLineIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rentAccountLineIds);
        var entries = new List<RentSerialNumberEntry>();
        foreach (var chunk in rentAccountLineIds.Where(id => id != Guid.Empty).Distinct().Chunk(WmsSerialSupport.ChunkSize))
        {
            var found = await Entries(context, chunk).Take(MaxEntriesPerChunk + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
            if (found.Count > MaxEntriesPerChunk)
            {
                // Nie still gekürzt: Regel wie das Repository (WK); die Schnittstelle meldet sie als 422 mit Text.
                throw new BusinessRuleViolationException(
                    WmsRuleNames.SerialJournalTooLarge,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Die gewählten Positionen haben mehr als {MaxEntriesPerChunk} Zeilen von Seriennummern; bitte weniger Konten auf einmal drucken."));
            }

            entries.AddRange(found);
        }

        return entries
            .OrderBy(entry => entry.SerialNumber, StringComparer.Ordinal)
            .ThenBy(entry => entry.CreatedAt)
            .ToList();
    }

    /// <inheritdoc />
    public async Task<Result> MarkSoldAsync(Guid rentAccountLineId, Guid salePositionId, CancellationToken cancellationToken)
    {
        if (rentAccountLineId == Guid.Empty)
        {
            return Result.Ok();
        }

        var byName = WmsValues.Truncate(string.IsNullOrWhiteSpace(currentUser.UserName) ? "System" : currentUser.UserName, WmsValues.UserNameMaxLength);
        try
        {
            // Das Journal der Zeile kommt vollständig oder mit der Regel wms.serial.journal_too_large (Repository, WK).
            var journal = await serials.ListByRentLinesAsync([rentAccountLineId], cancellationToken).ConfigureAwait(false);
            var lastIssues = RentSaleRules.LastIssuesAtCustomer(journal, rentAccountLineId);
            if (lastIssues.Count == 0)
            {
                return Result.Ok();
            }

            foreach (var serial in await serials.GetManyAsync(lastIssues.Keys.ToList(), cancellationToken).ConfigureAwait(false))
            {
                // Wiederholbar: schon verkauft (oder inzwischen zurück) → nichts.
                if (serial.Origin != DataOrigin.Erp || serial.State != SerialState.Issued)
                {
                    continue;
                }

                // Kunde wie im Original (Kunde des Auftrags der Mietzeile, …SaleItemBalanceRentAccountDetail.sql:227-229):
                // der Kunde der letzten Ausgabe auf dieser Mietzeile.
                serial.Apply(
                    new SerialTransition(
                        WmsBookingKind.Dispose,
                        SerialState.Sold,
                        null,
                        1m,
                        null,
                        null,
                        salePositionId == Guid.Empty ? null : salePositionId,
                        rentAccountLineId,
                        lastIssues.TryGetValue(serial.Id, out var issue) ? issue.CustomerId : null,
                        string.Empty,
                        SoldRemarks),
                    clock.UtcNow,
                    byName);
                serials.Update(serial);
            }

            return Result.Ok();
        }
        catch (DomainException exception) when (exception is not ConcurrencyConflictException)
        {
            return Result.Fail(WarehouseErrors.FromException(exception));
        }
    }

    /// <summary>Journalzeilen der Mietzeilen mit der Nummer; Index <c>serial_number_journal (rent_account_line_id)</c> mit Filter.</summary>
    internal static IQueryable<RentSerialNumberEntry> Entries(WarehouseDbContext context, IReadOnlyCollection<Guid> lineIds)
    {
        var ids = lineIds.Select(id => (Guid?)id).ToList();
        return from entry in context.Set<SerialJournalEntry>().AsNoTracking()
               join serial in context.Set<SerialNumber>().AsNoTracking() on entry.SerialNumberId equals serial.Id
               where ids.Contains(entry.RentAccountLineId)
               orderby serial.Number, entry.CreatedAt
               select new RentSerialNumberEntry(entry.RentAccountLineId!.Value, serial.Number, (int)entry.Move, entry.Remarks, entry.CreatedAt);
    }
}

/// <summary>
/// Die reine Regel «beim Kunden» einer Mietzeile (R-18; <c>…SaleItemBalanceRentAccountDetail.sql:196-232</c>).
/// Berichtigt: Das Original nimmt «Zustand 3 auf der Zeile und nie unter 3 auf der Zeile» (sql:203-206) und verkauft
/// damit eine auf derselben Zeile zurückgenommene und wieder ausgegebene Seriennummer nicht; hier zählt die letzte
/// Ausgabe ohne spätere Rücknahme (Register, Bericht WL).
/// </summary>
public static class RentSaleRules
{
    /// <summary>
    /// Seriennummern, deren jüngste Journalzeile dieser Mietzeile «beim Kunden» (3) zeigt und nach der keine Zeile mit
    /// einem Zustand unter 3 (Rücknahme) folgt.
    /// </summary>
    public static IReadOnlyList<SerialNumberId> SerialsAtCustomer(IReadOnlyList<SerialJournalEntry> journal, Guid rentAccountLineId) =>
        LastIssuesAtCustomer(journal, rentAccountLineId).Keys.ToList();

    /// <summary>
    /// Wie <see cref="SerialsAtCustomer"/>, je Seriennummer mit ihrer letzten Ausgabe auf dieser Mietzeile (daraus der
    /// Kunde der Journalzeile «verkauft»).
    /// </summary>
    public static IReadOnlyDictionary<SerialNumberId, SerialJournalEntry> LastIssuesAtCustomer(IReadOnlyList<SerialJournalEntry> journal, Guid rentAccountLineId)
    {
        ArgumentNullException.ThrowIfNull(journal);
        var result = new Dictionary<SerialNumberId, SerialJournalEntry>();
        foreach (var group in journal.Where(entry => entry.RentAccountLineId == rentAccountLineId).GroupBy(entry => entry.SerialNumberId))
        {
            var ordered = group.OrderBy(entry => entry.CreatedAt).ThenBy(entry => entry.Id).ToList();
            var lastIssued = ordered.FindLastIndex(entry => entry.State == SerialState.Issued);
            if (lastIssued >= 0 && !ordered.Skip(lastIssued + 1).Any(entry => entry.State < SerialState.Issued))
            {
                result[group.Key] = ordered[lastIssued];
            }
        }

        return result;
    }
}
