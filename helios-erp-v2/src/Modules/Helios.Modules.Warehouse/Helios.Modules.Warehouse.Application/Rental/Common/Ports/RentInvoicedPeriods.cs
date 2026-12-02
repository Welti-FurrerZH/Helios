namespace Helios.Modules.Warehouse.Application.Rental.Common.Ports;

/// <summary>
/// Port zur Rechnung (Entwurf Mietkonto 6.1, 8.4): spätestes «bis» der Perioden auf nicht gelöschten Rechnungen
/// je Position (R-31; auch Entwürfe, RE R-86). Adapter: <c>I/Warehouse/Rental/RentInvoicedPeriodsAdapter.cs</c>
/// (Paket MV) über <c>ListRentLineBillings</c>.
/// </summary>
public interface IRentInvoicedPeriods
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Je Position mit Perioden das späteste «bis» (höchstens 200 Ids je Aufruf im Adapter).</summary>
    Task<IReadOnlyList<RentLineBilling>> GetAsync(IReadOnlyCollection<Guid> rentAccountLineIds, CancellationToken cancellationToken);
}

/// <summary>Fakturiert bis einer Position laut Rechnung.</summary>
public sealed record RentLineBilling(Guid RentAccountLineId, DateOnly BilledThrough, Guid LastInvoiceId, bool LastIsFinal);

/// <summary>
/// Ersatz-Umsetzung, solange die Rechnung nicht angeschlossen ist: keine Perioden (dann gelten nur
/// <c>LegacyBilledThrough</c> und <c>LastInvoicedThrough</c>, Entwurf 6.1).
/// </summary>
public sealed class UnavailableRentInvoicedPeriods : IRentInvoicedPeriods
{
    /// <summary>Kurzname des Ports.</summary>
    public const string PortName = "rent_invoiced_periods";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<IReadOnlyList<RentLineBilling>> GetAsync(IReadOnlyCollection<Guid> rentAccountLineIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RentLineBilling>>([]);
}
