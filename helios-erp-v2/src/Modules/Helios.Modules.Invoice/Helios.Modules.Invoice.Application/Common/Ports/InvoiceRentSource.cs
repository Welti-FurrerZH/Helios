using FluentResults;

namespace Helios.Modules.Invoice.Application.Common.Ports;

/// <summary>
/// Port P-R10 (Entwurf «Rechnung» 6.1): offene Mietperioden aus dem Mietkonto und die Nachmeldung
/// der fakturierten Perioden (R-20 Stufe 3, R-87). Das Mietkonto ist nicht gebaut; bis dahin gilt
/// die Ersatz-Umsetzung und <c>GetInvoiceCapabilities.RentAccount = false</c>.
/// </summary>
public interface IInvoiceRentSource
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Die offenen Mietperioden eines Dossiers bis zum Periodenende, wahlweise nur dieser Aufträge.</summary>
    Task<IReadOnlyList<RentPeriodLine>> ListOpenPeriodsAsync(
        Guid dossierId,
        IReadOnlyCollection<Guid>? orderIds,
        DateOnly periodEnd,
        CancellationToken cancellationToken);

    /// <summary>Nachmeldung nach dem Abschliessen: Diese Perioden sind mit der Rechnung fakturiert (wiederholbar).</summary>
    Task<Result> ConfirmInvoicedAsync(Guid invoiceId, IReadOnlyCollection<InvoicedRentPeriod> periods, CancellationToken cancellationToken);

    /// <summary>Ob das Dossier offene Mietpositionen hat; <c>null</c>, wenn das Mietkonto nicht angeschlossen ist.</summary>
    Task<bool?> HasOpenRentItemsAsync(Guid dossierId, CancellationToken cancellationToken);

    /// <summary>
    /// Nachmeldung einer definitiven Storno-Gutschrift (Reg. C-092): Diese Perioden sind wieder frei. Das Mietkonto setzt
    /// «fakturiert bis» zurück, soweit es auf diesen Perioden steht, und öffnet eine Position, die eine stornierte Rechnung
    /// als Abschlussrechnung geschlossen hat. Wiederholbar.
    /// </summary>
    /// <remarks>
    /// Berichtigt (Nachprüfung ST, offen 1): <paramref name="periods"/> trägt je betroffene Mietkonto-Position alle
    /// Perioden, die definitive Storno-Gutschriften freigegeben haben und die keine andere Rechnung wieder hält, je mit
    /// ihrer stornierten Rechnung (<c>RentReleasePlan</c>), nicht nur die der eben gebuchten Gutschrift.
    /// </remarks>
    /// <param name="invoiceId">Die Rechnung, die die eben gebuchte Gutschrift storniert (<c>SourceInvoiceId</c>).</param>
    /// <param name="periods">Die freien Perioden.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<RentReleaseOutcome>> ReleaseCreditedAsync(Guid invoiceId, IReadOnlyCollection<ReleasedRentPeriod> periods, CancellationToken cancellationToken);
}

/// <summary>Eine offene Mietperiode aus dem Mietkonto.</summary>
/// <param name="RentAccountLineId">Zeile des Mietkontos.</param>
/// <param name="Period">Anzahl Perioden (zwei Stellen, F-23).</param>
/// <param name="IsFinalInvoice">«Abschlussrechnung» der Mietposition.</param>
/// <param name="HasReturns">Es gibt Rücklieferungen in der Periode.</param>
/// <param name="Quantity">Lagermenge der Periode; auch mit Festpreis die tatsächliche (für die Periode und die Nachmeldung).</param>
/// <param name="FixedPricePerPeriod">
/// «Festpreis je Periode» der Mietposition in CHF (Reg. C-091): Die Zeile verrechnet Festpreis × <paramref name="Period"/>,
/// unabhängig von der Menge (<c>RentFixedPrice</c>); <c>null</c> = Menge × Preis wie bisher.
/// </param>
public sealed record RentPeriodLine(
    Guid OrderId,
    Guid? TaskId,
    Guid RentAccountLineId,
    Guid ItemId,
    decimal Quantity,
    decimal Period,
    DateOnly DateFrom,
    DateOnly DateTo,
    bool IsFinalInvoice,
    bool HasReturns,
    decimal? FixedPricePerPeriod = null);

/// <summary>Eine fakturierte Mietperiode für die Nachmeldung.</summary>
public sealed record InvoicedRentPeriod(
    Guid RentAccountLineId,
    decimal Quantity,
    decimal Period,
    DateOnly DateFrom,
    DateOnly DateTo,
    bool IsFinalInvoice);

/// <summary>
/// Schlüssel einer Mietperiode: Position des Mietkontos, «von» und «bis». Eine definitive Storno-Gutschrift gibt die
/// Periode ihrer Rechnung mit demselben Schlüssel frei (Reg. C-092).
/// </summary>
/// <param name="RentAccountLineId">Position des Mietkontos.</param>
/// <param name="DateFrom">Beginn der Periode.</param>
/// <param name="DateTo">Ende der Periode.</param>
public sealed record RentPeriodKey(Guid RentAccountLineId, DateOnly DateFrom, DateOnly DateTo);

/// <summary>
/// Eine von einer definitiven Storno-Gutschrift freigegebene Mietperiode für die Nachmeldung an das Mietkonto
/// (Reg. C-092; Nachprüfung ST, offen 1 und 3).
/// </summary>
/// <param name="RentAccountLineId">Position des Mietkontos.</param>
/// <param name="DateFrom">Beginn der Periode.</param>
/// <param name="DateTo">Ende der Periode.</param>
/// <param name="InvoiceId">Die stornierte Rechnung, die die Periode verrechnet hatte.</param>
/// <param name="IsLegacyBooked">
/// Die stornierte Rechnung ist eine übernommene verbuchte Rechnung (<c>IsLegacy</c>): Ihre Zeit trägt das Mietkonto in
/// <c>LegacyBilledThrough</c>, nur dann geht dieses zurück.
/// </param>
public sealed record ReleasedRentPeriod(Guid RentAccountLineId, DateOnly DateFrom, DateOnly DateTo, Guid InvoiceId, bool IsLegacyBooked);

/// <summary>Ergebnis der Freigabe im Mietkonto.</summary>
/// <param name="ChangedLineCount">Positionen, deren «fakturiert bis» oder Abschluss sich geändert hat.</param>
/// <param name="StillBilledCount">
/// Freie Perioden der stornierten Rechnung, die noch vor «fakturiert bis» ihrer Position liegen und darum nicht von
/// selbst wieder angeboten werden (Lücke oder abweichendes «bis» der Übernahme); die Gutschrift erhält eine Warnung.
/// </param>
public sealed record RentReleaseOutcome(int ChangedLineCount, int StillBilledCount)
{
    /// <summary>Nichts geändert, nichts offen.</summary>
    public static RentReleaseOutcome None { get; } = new(0, 0);
}

/// <summary>
/// Ersatz-Umsetzung, solange das Mietkonto nicht gebaut ist: keine Perioden, Nachmeldung ohne
/// Wirkung, offene Mietpositionen unbekannt.
/// </summary>
public sealed class UnavailableInvoiceRentSource : IInvoiceRentSource
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<IReadOnlyList<RentPeriodLine>> ListOpenPeriodsAsync(
        Guid dossierId,
        IReadOnlyCollection<Guid>? orderIds,
        DateOnly periodEnd,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RentPeriodLine>>([]);

    /// <inheritdoc />
    public Task<Result> ConfirmInvoicedAsync(Guid invoiceId, IReadOnlyCollection<InvoicedRentPeriod> periods, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok());

    /// <inheritdoc />
    public Task<bool?> HasOpenRentItemsAsync(Guid dossierId, CancellationToken cancellationToken) =>
        Task.FromResult<bool?>(null);

    /// <inheritdoc />
    public Task<Result<RentReleaseOutcome>> ReleaseCreditedAsync(Guid invoiceId, IReadOnlyCollection<ReleasedRentPeriod> periods, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok(RentReleaseOutcome.None));
}
