using FluentResults;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Warehouse.Application.Common.Ports;

/// <summary>Bestellte Menge einer Position im Zeitraum (R-L53).</summary>
public sealed record WarehouseDemandRow(
    Guid OrderId,
    int OrderNumber,
    Guid TaskId,
    int TaskNumber,
    DateOnly DateFrom,
    Guid? CustomerId,
    Guid ItemId,
    decimal Quantity);

/// <summary>
/// Port P-L5 (Entwurf «Lager» 6.1): Mietartikel- und Verkaufsartikelbestellungen für die Drucklisten.
/// Adapter: <c>Integration/Warehouse/Printing/WarehouseDemandSourceAdapter.cs</c> (Paket LD).
/// </summary>
public interface IWarehouseDemandSource
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Positionen der Gruppenart mit Etappendatum im Zeitraum, je Bereich des Auftrags.</summary>
    Task<Result<IReadOnlyList<WarehouseDemandRow>>> ListDemandAsync(DateOnly from, DateOnly to, Guid departmentId, int groupTypeNumber, CancellationToken cancellationToken);
}

/// <summary>Ersatz-Umsetzung: Fehler <c>integration.warehouse_demand_source.unavailable</c>; die zwei Bestelllisten sind gesperrt.</summary>
public sealed class UnavailableWarehouseDemandSource : IWarehouseDemandSource
{
    /// <summary>Kurzname des Ports.</summary>
    public const string PortName = "warehouse_demand_source";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<WarehouseDemandRow>>> ListDemandAsync(DateOnly from, DateOnly to, Guid departmentId, int groupTypeNumber, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<IReadOnlyList<WarehouseDemandRow>>(IntegrationErrors.Unavailable(PortName)));
}
