using Helios.Modules.Warehouse.Domain.Wms;

namespace Helios.Modules.Warehouse.Application.Wms.Pricing;

/// <summary>
/// Zugriff des Pakets WS auf Preismodell, Distanzen, Auftragsarten und die Zeilen der Schrittkosten (Umsetzung
/// <c>W/Infrastructure/Wms/Pricing/WmsPricingStore.cs</c>). Liest nur, ohne Verfolgung; geändert wird über
/// <see cref="IWmsPriceModelRepository"/> von WK.
/// </summary>
public interface IWmsPricingStore
{
    /// <summary>Das Preismodell des Lagerkunden mit Stufen, Stufengruppen und Preisen (WR-70: eines je Lagerkunde).</summary>
    Task<WmsPriceModel?> FindModelAsync(Guid clientId, CancellationToken ct);

    /// <summary>Die Distanzen des Lagerkunden nach «km von».</summary>
    Task<IReadOnlyList<WmsPriceDistance>> ListDistancesAsync(Guid clientId, CancellationToken ct);

    /// <summary>Die Auftragsarten nach Nummer.</summary>
    Task<IReadOnlyList<WmsLineType>> ListLineTypesAsync(CancellationToken ct);

    /// <summary>Ids der Aufträge (Modul Auftrag) der nicht gelöschten WMS-Aufträge des Lagerkunden (über <c>wms_orders (tenant_id, client_id)</c>).</summary>
    Task<IReadOnlyList<Guid>> ListOrderIdsAsync(Guid clientId, int maxRows, CancellationToken ct);

    /// <summary>Kundenartikel-Zeilen der Etappen (über <c>wms_order_lines (task_id, sequence)</c>) mit der Kategorie des Artikels.</summary>
    Task<IReadOnlyList<WmsStepCostLine>> ListStepCostLinesAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken ct);
}

/// <summary>Kundenartikel-Zeile einer Etappe für die Schrittkosten.</summary>
public sealed record WmsStepCostLine(Guid TaskId, Guid LineId, Guid ItemId, Guid? CategoryId, int LineTypeNumber, decimal Quantity, decimal DeliveredQuantity);
