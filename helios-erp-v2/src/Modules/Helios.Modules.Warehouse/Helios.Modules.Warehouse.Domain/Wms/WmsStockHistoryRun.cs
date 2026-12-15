using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Wms;

/// <summary>Eine Detailzeile eines Laufs der Bestandshistorie (Momentaufnahme; 3.11).</summary>
/// <param name="ItemId">Kundenartikel.</param>
/// <param name="LocationId">Fach; leer bei Seriennummern ohne Fach.</param>
/// <param name="LocationCode">Platzcode (Momentaufnahme).</param>
/// <param name="ItemNumber">Artikelnummer (Momentaufnahme).</param>
/// <param name="ItemName">Bezeichnung (Momentaufnahme).</param>
/// <param name="Quantity">Zahl der Seriennummern der Gruppe (nicht der Bestand).</param>
public sealed record WmsStockHistoryLineData(Guid ItemId, StorageLocationId? LocationId, string LocationCode, string ItemNumber, string ItemName, decimal Quantity);

/// <summary>
/// Lauf der Bestandshistorie je Lagerkunde und Tag (Tabellen <c>wms_stock_history_runs</c>,
/// <c>wms_stock_history_lines</c>; 3.11, WR-80, WR-82). Ein zweiter Lauf desselben Tags ersetzt Summen und Zeilen
/// (<see cref="Replace"/>).
/// </summary>
public sealed class WmsStockHistoryRun : AuditableEntity<WmsStockHistoryRunId>
{
    private readonly List<WmsStockHistoryLine> _lines = [];

    private WmsStockHistoryRun(WmsStockHistoryRunId id)
        : base(id)
    {
    }

    private WmsStockHistoryRun()
    {
    }

    public WmsClientId ClientId { get; private set; }

    public DateOnly RunDate { get; private set; }

    /// <summary>«Paletten (Seriennummern)» (WR-80).</summary>
    public decimal Pallets { get; private set; }

    /// <summary>Menge (Zahl der gezählten Seriennummern + 1 je Mengenartikel).</summary>
    public decimal TotalQuantity { get; private set; }

    /// <summary>«Anzahl Lagerorte» (WR-82); leer bei übernommenen Läufen ohne Detailzeilen.</summary>
    public int? LocationCount { get; private set; }

    /// <summary>Altsystem <c>intWMSStockHistoryQueueID</c>.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Zähler der Änderungen.</summary>
    public int Revision { get; private set; }

    /// <summary>Die geladenen Detailzeilen.</summary>
    public IReadOnlyList<WmsStockHistoryLine> Lines => _lines.AsReadOnly();

    /// <summary>Legt einen Lauf an.</summary>
    public static WmsStockHistoryRun Create(
        WmsStockHistoryRunId id,
        WmsClientId clientId,
        DateOnly runDate,
        decimal pallets,
        decimal totalQuantity,
        int? locationCount,
        IEnumerable<WmsStockHistoryLineData> lines,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Ein Lauf braucht eine Id.", nameof(id));
        }

        var run = new WmsStockHistoryRun(id)
        {
            ClientId = WmsMasterData.RequiredClient(clientId),
            RunDate = runDate,
            LegacyId = legacyId,
        };
        run.Replace(pallets, totalQuantity, locationCount, lines);
        return run;
    }

    /// <summary>Ersetzt Summen und Detailzeilen (zweiter Lauf desselben Tags; die alten Zeilen werden gelöscht).</summary>
    public void Replace(decimal pallets, decimal totalQuantity, int? locationCount, IEnumerable<WmsStockHistoryLineData> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (locationCount is < 0)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.HistoryLineInvalid, "Die Anzahl Lagerorte ist nie negativ.");
        }

        Pallets = WmsValues.NonNegative(pallets, WmsValues.MaxMoney, WmsValues.Scale, "Paletten");
        TotalQuantity = WmsValues.NonNegative(totalQuantity, WmsValues.MaxMoney, WmsValues.Scale, "Menge");
        LocationCount = locationCount;
        _lines.Clear();
        foreach (var line in lines)
        {
            _lines.Add(new WmsStockHistoryLine(Guid.CreateVersion7(), Id, line));
        }

        Revision++;
    }
}

/// <summary>Detailzeile eines Laufs (<c>wms_stock_history_lines</c>, nur anhängen bzw. mit dem Lauf ersetzt).</summary>
public sealed class WmsStockHistoryLine : Entity<Guid>, IAuditable, IAuditStamp, ITenantScoped, ITenantStamp
{
    internal WmsStockHistoryLine(Guid id, WmsStockHistoryRunId runId, WmsStockHistoryLineData data)
        : base(id)
    {
        if (data.ItemId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.HistoryLineInvalid, "Eine Detailzeile braucht einen Kundenartikel.");
        }

        RunId = runId;
        ItemId = data.ItemId;
        LocationId = data.LocationId is { IsEmpty: false } location ? location : null;
        LocationCode = WmsValues.Truncate(data.LocationCode, WmsValues.ShortTextMaxLength);
        ItemNumber = WmsValues.Truncate(data.ItemNumber, WmsValues.ItemNumberMaxLength);
        ItemName = WmsValues.Truncate(data.ItemName, WmsValues.ItemNameMaxLength);
        Quantity = WmsValues.Quantity(data.Quantity, "Menge");
    }

    private WmsStockHistoryLine()
    {
    }

    public WmsStockHistoryRunId RunId { get; private set; }

    public Guid ItemId { get; private set; }

    public StorageLocationId? LocationId { get; private set; }

    public string LocationCode { get; private set; } = string.Empty;

    public string ItemNumber { get; private set; } = string.Empty;

    public string ItemName { get; private set; } = string.Empty;

    public decimal Quantity { get; private set; }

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
}
