namespace Helios.Modules.Invoice.Application.Common;

/// <summary>Eine Mietperiode mit Mietkonto-Position auf einer anderen, nicht gelöschten Rechnung (R-86).</summary>
/// <param name="InvoiceId">Die Rechnung, die die Periode trägt.</param>
/// <param name="Number">Ihre Rechnungsnummer; leer bei einem Entwurf.</param>
/// <param name="RentAccountLineId">Die Position des Mietkontos.</param>
/// <param name="DateFrom">Beginn der Periode.</param>
/// <param name="DateTo">Ende der Periode.</param>
public sealed record BilledRentPeriodRow(Guid InvoiceId, long? Number, Guid RentAccountLineId, DateOnly DateFrom, DateOnly DateTo);

/// <summary>
/// Schutz des Speicherns gegen eine zweite Rechnung derselben Mietperioden (serie/B8, Nachzug N1): Zwei
/// Läufe der Serienfakturierung oder ein Lauf und eine Einzelrechnung bestehen die Prüfung R-86 im
/// selben Augenblick und speicherten sonst beide. Die Sperre je Auftrag reiht sie; unter der Sperre
/// prüft das Speichern die Perioden gegen die schon gespeicherten Rechnungen.
/// </summary>
/// <remarks>
/// Umsetzung in <c>Helios.Modules.Invoice.Infrastructure</c> (PostgreSQL <c>pg_advisory_xact_lock</c>).
/// Ohne Umsetzung (<c>null</c> im Speicherdienst) gibt es weder Sperre noch Prüfung.
/// </remarks>
public interface IInvoiceSaveGuard
{
    /// <summary>
    /// Sperrt die Aufträge und Mietkonto-Positionen (Nachbesserung N1) bis zum Ende der laufenden Transaktion,
    /// in fester Reihenfolge, damit sich zwei Speichervorgänge nicht gegenseitig blockieren. Nur innerhalb
    /// von <see cref="IInvoiceFinalizeTransaction"/> aufrufen; ein gleichzeitiger Speichervorgang derselben
    /// Aufträge wartet, bis die Transaktion abgeschlossen oder zurückgenommen ist.
    /// </summary>
    Task LockOrdersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct);

    /// <summary>
    /// Die Perioden dieser Mietkonto-Positionen auf anderen nicht gelöschten Rechnungen der Rechnungsart
    /// «Rechnung», ohne übernommene (wie R-86 in der Serie) und ohne <paramref name="exceptInvoiceId"/>.
    /// Gelesen wird gebündelt über den Index der Mietkonto-Position.
    /// </summary>
    Task<IReadOnlyList<BilledRentPeriodRow>> ListBilledRentPeriodsAsync(IReadOnlyCollection<Guid> rentAccountLineIds, Guid exceptInvoiceId, CancellationToken ct);
}
