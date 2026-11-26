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
}

/// <summary>Eine offene Mietperiode aus dem Mietkonto.</summary>
/// <param name="RentAccountLineId">Zeile des Mietkontos.</param>
/// <param name="Period">Anzahl Perioden (zwei Stellen, F-23).</param>
/// <param name="IsFinalInvoice">«Abschlussrechnung» der Mietposition.</param>
/// <param name="HasReturns">Es gibt Rücklieferungen in der Periode.</param>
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
    bool HasReturns);

/// <summary>Eine fakturierte Mietperiode für die Nachmeldung.</summary>
public sealed record InvoicedRentPeriod(
    Guid RentAccountLineId,
    decimal Quantity,
    decimal Period,
    DateOnly DateFrom,
    DateOnly DateTo,
    bool IsFinalInvoice);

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
}
