using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Inventory;

/// <summary>
/// Zählung («Inventar Journal»; Tabelle <c>warehouse.inventory_counts</c>; Altsystem
/// <c>tblWarehouseInventoryJournal</c>; Entwurf «Lager» 3.4). Teil des Aggregats
/// <see cref="InventoryRun"/>; geändert nur über den Lauf.
/// </summary>
public sealed class InventoryCount : Entity<Guid>, IAuditable, IAuditStamp, ITenantScoped, ITenantStamp
{
    internal InventoryCount(
        InventoryRunId runId,
        StorageLocationId? locationId,
        Guid? itemId,
        string serialNumber,
        decimal quantity,
        int status,
        Guid? countedByUserId,
        string countedByName,
        DateTimeOffset countedAt,
        InventoryCountOrigin origin,
        int? legacyId)
        : base(Guid.CreateVersion7())
    {
        RunId = runId;
        LocationId = locationId;
        ItemId = itemId;
        SerialNumber = serialNumber;
        Quantity = quantity;
        Status = status;
        CountedByUserId = countedByUserId;
        CountedByName = countedByName;
        CountedAt = countedAt;
        Origin = origin;
        LegacyId = legacyId;
    }

    private InventoryCount()
    {
    }

    public InventoryRunId RunId { get; private set; }

    /// <summary>Gezählter Ort (Fach, Container, Liftvan); fehlt nur in Altdaten.</summary>
    public StorageLocationId? LocationId { get; private set; }

    /// <summary>Gezählter Artikel; fehlt nur in Altdaten.</summary>
    public Guid? ItemId { get; private set; }

    /// <summary>Seriennummer; leer ohne (R-L41: je Lauf einmal).</summary>
    public string SerialNumber { get; private set; } = string.Empty;

    /// <summary>Gezählte Menge ab 0.</summary>
    public decimal Quantity { get; private set; }

    /// <summary>1 erfasst, 2 komprimiert, 3 verbucht.</summary>
    public int Status { get; private set; }

    /// <summary>Inventurzeile, in die die Zählung komprimiert wurde.</summary>
    public Guid? LineId { get; private set; }

    public Guid? CountedByUserId { get; private set; }

    /// <summary>Name des Zählenden; nur aus der Übernahme.</summary>
    public string CountedByName { get; private set; } = string.Empty;

    public DateTimeOffset CountedAt { get; private set; }

    public InventoryCountOrigin Origin { get; private set; }

    /// <summary>Altsystem <c>intInventoryJournalID</c>.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Die Zählung lässt sich komprimieren: Status 1 mit Ort und Artikel.</summary>
    public bool IsCompressible => Status == 1 && LocationId is { IsEmpty: false } && ItemId is { } item && item != Guid.Empty;

    /// <inheritdoc />
    public Guid TenantId { get; private set; }

    /// <inheritdoc />
    public DateTimeOffset CreatedAt { get; private set; }

    /// <inheritdoc />
    public string CreatedBy { get; private set; } = string.Empty;

    /// <inheritdoc />
    public DateTimeOffset? ModifiedAt { get; private set; }

    /// <inheritdoc />
    public string? ModifiedBy { get; private set; }

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetTenant(Guid tenantId) => TenantId = tenantId;

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetCreated(DateTimeOffset createdAt, string createdBy)
    {
        CreatedAt = createdAt;
        CreatedBy = createdBy;
    }

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetModified(DateTimeOffset modifiedAt, string modifiedBy)
    {
        ModifiedAt = modifiedAt;
        ModifiedBy = modifiedBy;
    }

    internal void CompressInto(Guid lineId)
    {
        LineId = lineId;
        Status = 2;
    }

    internal void MarkBooked() => Status = 3;
}

/// <summary>
/// Inventurzeile («Inventardetail», komprimiert; Tabelle <c>warehouse.inventory_lines</c>; Altsystem
/// <c>tblWarehouseInventoryDetail</c>; Entwurf «Lager» 3.4). Teil des Aggregats <see cref="InventoryRun"/>.
/// </summary>
public sealed class InventoryLine : Entity<Guid>, IAuditable, IAuditStamp, ITenantScoped, ITenantStamp
{
    internal InventoryLine(InventoryRunId runId, StorageLocationId locationId, Guid itemId, decimal countedQuantity, int? legacyId = null)
        : base(Guid.CreateVersion7())
    {
        RunId = runId;
        LocationId = locationId;
        ItemId = itemId;
        CountedQuantity = countedQuantity;
        Status = 2;
        LegacyId = legacyId;
    }

    private InventoryLine()
    {
    }

    public InventoryRunId RunId { get; private set; }

    public StorageLocationId LocationId { get; private set; }

    public Guid ItemId { get; private set; }

    /// <summary>«Menge Inventar»: Summe der komprimierten Zählungen.</summary>
    public decimal CountedQuantity { get; private set; }

    /// <summary>2 komprimiert, 3 verbucht.</summary>
    public int Status { get; private set; }

    /// <summary>Art der Korrekturbewegung (1 Einlagerung, 2 Auslagerung); leer ohne Differenz.</summary>
    public StockMovementKind? MoveKind { get; private set; }

    /// <summary>«Menge an Lager» beim Verbuchen (neu).</summary>
    public decimal? SystemQuantity { get; private set; }

    /// <summary>«Effektive Lagermenge (Korrektur)» beim Verbuchen (neu).</summary>
    public decimal? CorrectedQuantity { get; private set; }

    /// <summary>Die Korrekturbewegung.</summary>
    public StockMovementId? MovementId { get; private set; }

    /// <summary>Altsystem <c>intWarehouseInventoryDID</c>.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Verbucht (Status 3).</summary>
    public bool IsBooked => Status == 3;

    /// <inheritdoc />
    public Guid TenantId { get; private set; }

    /// <inheritdoc />
    public DateTimeOffset CreatedAt { get; private set; }

    /// <inheritdoc />
    public string CreatedBy { get; private set; } = string.Empty;

    /// <inheritdoc />
    public DateTimeOffset? ModifiedAt { get; private set; }

    /// <inheritdoc />
    public string? ModifiedBy { get; private set; }

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetTenant(Guid tenantId) => TenantId = tenantId;

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetCreated(DateTimeOffset createdAt, string createdBy)
    {
        CreatedAt = createdAt;
        CreatedBy = createdBy;
    }

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetModified(DateTimeOffset modifiedAt, string modifiedBy)
    {
        ModifiedAt = modifiedAt;
        ModifiedBy = modifiedBy;
    }

    internal void Increase(decimal quantity) => CountedQuantity += quantity;

    internal void Book(InventoryLineBooking booking)
    {
        Status = 3;
        SystemQuantity = booking.SystemQuantity;
        CorrectedQuantity = booking.CorrectedQuantity;
        MoveKind = booking.Kind;
        MovementId = booking.MovementId;
    }

    internal void Restore(int status, StockMovementKind? moveKind, decimal? systemQuantity, decimal? correctedQuantity, StockMovementId? movementId)
    {
        Status = status;
        MoveKind = moveKind;
        SystemQuantity = systemQuantity;
        CorrectedQuantity = correctedQuantity;
        MovementId = movementId;
    }
}

/// <summary>Ergebnis des Verbuchens einer Inventurzeile (R-L44).</summary>
/// <param name="LineId">Die Inventurzeile.</param>
/// <param name="SystemQuantity">«Menge an Lager» beim Verbuchen.</param>
/// <param name="CorrectedQuantity">Die Korrektur (ab 0, F-L19).</param>
/// <param name="Kind">Einlagerung oder Auslagerung; leer, wenn Korrektur = Bestand.</param>
/// <param name="MovementId">Die Korrekturbewegung; leer ohne Differenz.</param>
public sealed record InventoryLineBooking(Guid LineId, decimal SystemQuantity, decimal CorrectedQuantity, StockMovementKind? Kind, StockMovementId? MovementId);
