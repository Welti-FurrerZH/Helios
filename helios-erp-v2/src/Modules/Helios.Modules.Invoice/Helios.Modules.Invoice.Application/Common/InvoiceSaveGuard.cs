namespace Helios.Modules.Invoice.Application.Common;

/// <summary>Eine Mietperiode mit Mietkonto-Position auf einer anderen, nicht gelöschten Rechnung (R-86).</summary>
/// <param name="InvoiceId">Die Rechnung, die die Periode trägt.</param>
/// <param name="Number">Ihre Rechnungsnummer; leer bei einem Entwurf.</param>
/// <param name="RentAccountLineId">Die Position des Mietkontos.</param>
/// <param name="DateFrom">Beginn der Periode.</param>
/// <param name="DateTo">Ende der Periode.</param>
public sealed record BilledRentPeriodRow(Guid InvoiceId, long? Number, Guid RentAccountLineId, DateOnly DateFrom, DateOnly DateTo);

/// <summary>
/// Eine Mietperiode einer Rechnung, die eine definitive Storno-Gutschrift freigegeben hat (Reg. C-092;
/// <see cref="IInvoiceSaveGuard.ListReleasedRentPeriodsAsync"/>).
/// </summary>
/// <param name="InvoiceId">Die stornierte Rechnung.</param>
/// <param name="RentAccountLineId">Die Position des Mietkontos.</param>
/// <param name="DateFrom">Beginn der Periode.</param>
/// <param name="DateTo">Ende der Periode.</param>
/// <param name="IsLegacy">Die stornierte Rechnung ist eine übernommene verbuchte Rechnung (ihre Zeit trägt <c>LegacyBilledThrough</c>).</param>
public sealed record ReleasedRentPeriodRow(Guid InvoiceId, Guid RentAccountLineId, DateOnly DateFrom, DateOnly DateTo, bool IsLegacy);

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
    /// «Rechnung», ohne übernommene verbuchte (übernommene Entwürfe, Status 35, zählen;
    /// <c>InvoiceSaveGuard.HoldsRentPeriods</c>) und ohne <paramref name="exceptInvoiceId"/>. Eine Periode, die
    /// eine definitive Storno-Gutschrift ihrer Rechnung mit derselben Mietkonto-Position, demselben «von» und
    /// «bis» auf einer unveränderten Abschrift ihrer Position trägt, ist wieder frei und fehlt (Reg. C-092,
    /// <c>InvoiceLinks.CreditedRentPeriods</c>). Gelesen wird gebündelt über den Index der Mietkonto-Position.
    /// </summary>
    Task<IReadOnlyList<BilledRentPeriodRow>> ListBilledRentPeriodsAsync(IReadOnlyCollection<Guid> rentAccountLineIds, Guid exceptInvoiceId, CancellationToken ct);

    /// <summary>
    /// Nachprüfung ST, offen 1: die Perioden dieser Mietkonto-Positionen auf nicht gelöschten Rechnungen der Art
    /// «Rechnung» (auch übernommenen verbuchten), die definitive Storno-Gutschriften freigegeben haben, gleich welche
    /// Gutschrift; dieselbe Regel wie in <see cref="ListBilledRentPeriodsAsync"/>. Die Freigabe an das Mietkonto trägt sie
    /// alle, damit «fakturiert bis» nicht von der Reihenfolge der Stornos abhängt. Gelesen wird gebündelt über den
    /// Index der Mietkonto-Position.
    /// </summary>
    /// <remarks>Ohne eigene Umsetzung (Attrappen der Tests) keine: Die Freigabe trägt dann nur die Perioden der Gutschrift.</remarks>
    Task<IReadOnlyList<ReleasedRentPeriodRow>> ListReleasedRentPeriodsAsync(IReadOnlyCollection<Guid> rentAccountLineIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ReleasedRentPeriodRow>>([]);
}
