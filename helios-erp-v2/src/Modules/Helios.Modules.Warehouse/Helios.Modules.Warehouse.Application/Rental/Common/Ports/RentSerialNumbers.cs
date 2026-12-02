using FluentResults;

namespace Helios.Modules.Warehouse.Application.Rental.Common.Ports;

/// <summary>
/// Port zu den Seriennummern (Entwurf Mietkonto 8.4, R-18, R-72): kommt mit dem WMS; bis dahin ohne Adapter.
/// </summary>
public interface IRentSerialNumbers
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Seriennummern der Positionen für den Druck «Mit Seriennummern» (R-72).</summary>
    Task<IReadOnlyList<RentSerialNumberEntry>> ListAsync(IReadOnlyCollection<Guid> rentAccountLineIds, CancellationToken cancellationToken);

    /// <summary>Setzt die Seriennummern der Position auf «verkauft» (R-18).</summary>
    Task<Result> MarkSoldAsync(Guid rentAccountLineId, Guid salePositionId, CancellationToken cancellationToken);
}

/// <summary>Eine Seriennummer einer Position.</summary>
public sealed record RentSerialNumberEntry(Guid RentAccountLineId, string SerialNumber, int MoveType, string Remarks, DateTimeOffset CreatedAt);

/// <summary>
/// Ersatz-Umsetzung bis zum WMS: keine Seriennummern; «verkauft» setzen ist ein Erfolg ohne Wirkung (R-18:
/// der Verkauf scheitert nicht daran).
/// </summary>
public sealed class UnavailableRentSerialNumbers : IRentSerialNumbers
{
    /// <summary>Kurzname des Ports.</summary>
    public const string PortName = "rent_serial_numbers";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<IReadOnlyList<RentSerialNumberEntry>> ListAsync(IReadOnlyCollection<Guid> rentAccountLineIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RentSerialNumberEntry>>([]);

    /// <inheritdoc />
    public Task<Result> MarkSoldAsync(Guid rentAccountLineId, Guid salePositionId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok());
}
