using System.Buffers.Binary;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Domain.Invoices;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;

/// <summary>
/// Umsetzung von <see cref="IInvoiceSaveGuard"/> (serie/B8, Nachzug N1): Sperre je Auftrag mit
/// <c>pg_advisory_xact_lock</c> in der Transaktion des Speicherns und Lesen der schon gespeicherten
/// Mietperioden über den Index auf <c>invoice_line_periods.rent_account_line_id</c>.
/// </summary>
/// <remarks>
/// Die Sperre gilt bis zum Ende der Transaktion und braucht keine Tabelle. Der Schlüssel ist ein fester
/// Namensraum und ein Wert aus der Id des Auftrags; zwei Aufträge mit gleichem Wert warten nur
/// unnötig aufeinander. Gesperrt wird in aufsteigender Reihenfolge der Werte (keine Verklemmung).
/// </remarks>
internal sealed class InvoiceSaveGuard(InvoiceDbContext context) : IInvoiceSaveGuard
{
    /// <summary>Erster Schlüssel der Sperre: Namensraum «Rechnung speichern je Auftrag».</summary>
    public const int LockNamespace = 0x494E_5631;

    /// <summary>Höchstzahl Ids je Abfrage (V K-2).</summary>
    public const int MaxIdsPerCall = 200;

    public async Task LockOrdersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(orderIds);
        var keys = LockKeys(orderIds);
        if (keys.Count == 0)
        {
            return;
        }

        // Ohne Transaktion endete die Sperre mit der Anweisung und schützte nichts.
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Die Sperre je Auftrag gilt nur in der Transaktion des Speicherns.");
        }

        foreach (var key in keys)
        {
            await context.Database
                .ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({LockNamespace}, {key})", ct)
                .ConfigureAwait(false);
        }
    }

    public async Task<IReadOnlyList<BilledRentPeriodRow>> ListBilledRentPeriodsAsync(
        IReadOnlyCollection<Guid> rentAccountLineIds,
        Guid exceptInvoiceId,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(rentAccountLineIds);
        var wanted = rentAccountLineIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return [];
        }

        var except = InvoiceDocumentId.From(exceptInvoiceId);
        var result = new List<BilledRentPeriodRow>();
        foreach (var chunk in wanted.Chunk(MaxIdsPerCall))
        {
            result.AddRange(await BilledPeriodsQuery([.. chunk], except).ToListAsync(ct).ConfigureAwait(false));
        }

        return result;
    }

    /// <summary>
    /// Perioden dieser Mietkonto-Positionen auf anderen nicht gelöschten Rechnungen der Rechnungsart
    /// «Rechnung», ohne übernommene; Mandant und Löschkennzeichen über die Filter des Modells.
    /// </summary>
    internal IQueryable<BilledRentPeriodRow> BilledPeriodsQuery(List<Guid> rentAccountLineIds, InvoiceDocumentId except) =>
        context.Set<InvoiceLinePeriod>()
            .AsNoTracking()
            .Where(period => period.RentAccountLineId != null
                && rentAccountLineIds.Contains(period.RentAccountLineId.Value)
                && period.InvoiceId != except)
            .Join(
                context.Set<InvoiceDocument>().AsNoTracking().Where(invoice => invoice.Kind == InvoiceKind.Invoice && !invoice.IsLegacy),
                period => period.InvoiceId,
                invoice => invoice.Id,
                (period, invoice) => new BilledRentPeriodRow(invoice.Id.Value, invoice.Number, period.RentAccountLineId!.Value, period.DateFrom, period.DateTo));

    /// <summary>Die Werte der Sperre, ohne leere Ids, ohne Doppel, aufsteigend.</summary>
    internal static IReadOnlyList<int> LockKeys(IEnumerable<Guid> ids) =>
        [.. ids.Where(id => id != Guid.Empty).Select(Key).Distinct().Order()];

    /// <summary>Fester Wert aus der Id (die vier Teile zu je 32 Bit verknüpft); gleich in jedem Prozess.</summary>
    internal static int Key(Guid id)
    {
        ReadOnlySpan<byte> bytes = id.ToByteArray();
        return BinaryPrimitives.ReadInt32LittleEndian(bytes)
            ^ BinaryPrimitives.ReadInt32LittleEndian(bytes[4..])
            ^ BinaryPrimitives.ReadInt32LittleEndian(bytes[8..])
            ^ BinaryPrimitives.ReadInt32LittleEndian(bytes[12..]);
    }
}
