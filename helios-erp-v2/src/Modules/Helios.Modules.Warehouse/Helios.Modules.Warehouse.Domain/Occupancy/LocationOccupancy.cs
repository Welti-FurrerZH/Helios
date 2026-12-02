using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Occupancy;

/// <summary>
/// Belegung eines Orts durch Kundengüter (Tabelle <c>warehouse.location_occupancies</c>; Entwurf «Lager»
/// 3.5): abgeleitete Zeile für Baum, Inhaltsliste und Löschsperre (R-L04, R-L11).
/// </summary>
/// <remarks>
/// (Gesamtplan G-W04) Den Inhalt schreibt nur das Kundenlager, in derselben Speicherung wie die
/// Güterbuchung; das Lager liest ihn.
/// </remarks>
public sealed class LocationOccupancy : Entity<Guid>, IAuditable, IAuditStamp, ITenantScoped, ITenantStamp
{
    /// <summary>Quelle: Übernahme aus dem Altsystem.</summary>
    public const int SourceMigration = 1;

    /// <summary>Quelle: Kundenlager.</summary>
    public const int SourceCustomerStorage = 2;

    private LocationOccupancy(Guid id)
        : base(id)
    {
    }

    private LocationOccupancy()
    {
    }

    public StorageLocationId LocationId { get; private set; }

    public Guid? CustomerId { get; private set; }

    public Guid? OrderId { get; private set; }

    /// <summary>Auftragsnummer zur Anzeige.</summary>
    public int? OrderNumber { get; private set; }

    public Guid? ItemId { get; private set; }

    /// <summary>Offene Menge (ab 0).</summary>
    public decimal Quantity { get; private set; }

    /// <summary>1 Übernahme, 2 Kundenlager.</summary>
    public int Source { get; private set; }

    /// <summary>Altsystem <c>intCustGoodsID</c>.</summary>
    public int? LegacyGoodsId { get; private set; }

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

    /// <summary>Neue Belegung.</summary>
    public static LocationOccupancy Create(
        Guid id,
        StorageLocationId locationId,
        Guid? customerId,
        Guid? orderId,
        int? orderNumber,
        Guid? itemId,
        decimal quantity,
        int source,
        int? legacyGoodsId = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Eine Belegung braucht eine Id.", nameof(id));
        }

        if (locationId.IsEmpty)
        {
            throw new ArgumentException("Eine Belegung braucht einen Ort.", nameof(locationId));
        }

        if (source is not (SourceMigration or SourceCustomerStorage)
            || quantity < 0m
            || quantity > WarehouseValues.MaxQuantity
            || !WarehouseValues.HasValidScale(quantity))
        {
            throw new BusinessRuleViolationException(
                WarehouseRuleNames.OccupancyInvalid,
                "Eine Belegung braucht die Quelle 1 oder 2 und eine Menge ab 0 mit höchstens zwei Nachkommastellen.");
        }

        return new LocationOccupancy(id)
        {
            LocationId = locationId,
            CustomerId = NonEmpty(customerId),
            OrderId = NonEmpty(orderId),
            OrderNumber = orderNumber is > 0 ? orderNumber : null,
            ItemId = NonEmpty(itemId),
            Quantity = quantity,
            Source = source,
            LegacyGoodsId = legacyGoodsId,
        };
    }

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

    private static Guid? NonEmpty(Guid? value) => value is { } id && id != Guid.Empty ? id : null;
}

/// <summary>Belegungen (Entwurf «Lager» 8.3; geschrieben nur vom Kundenlager, Gesamtplan G-W04).</summary>
public interface ILocationOccupancyRepository
{
    /// <summary>Belegungen der Orte (höchstens 500 Orte je Aufruf), ohne Verfolgung.</summary>
    Task<IReadOnlyList<LocationOccupancy>> ListAtAsync(IReadOnlyCollection<StorageLocationId> ids, CancellationToken ct = default);

    /// <summary>Welche der Orte belegt sind (höchstens 500 Orte je Aufruf; Löschsperre R-L04).</summary>
    Task<IReadOnlySet<StorageLocationId>> OccupiedAsync(IReadOnlyCollection<StorageLocationId> ids, CancellationToken ct = default);

    /// <summary>
    /// Ersetzt die Belegungen des Orts (speichert nicht; der Befehl des Aufrufers speichert einmal). Ein
    /// zweiter Aufruf für denselben Ort vor dem Speichern ersetzt auch die Einträge des ersten; mehr als
    /// 10'000 Belegungen eines Orts scheitern. Ein Gut (<see cref="LocationOccupancy.LegacyGoodsId"/>)
    /// steht je Mandant höchstens einmal (eindeutiger Index).
    /// </summary>
    Task ReplaceAsync(StorageLocationId locationId, IReadOnlyList<LocationOccupancy> entries, CancellationToken ct = default);
}
