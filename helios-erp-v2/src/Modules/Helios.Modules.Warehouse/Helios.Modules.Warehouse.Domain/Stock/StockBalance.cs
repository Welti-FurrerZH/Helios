using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Stock;

/// <summary>
/// Bestand eines Artikels an einem Ort (Tabelle <c>warehouse.stock_balances</c>; Altsystem
/// <c>tblWarehouseDetail</c> mit dem Baumknoten Typ 7; Entwurf «Lager» 3.2).
/// </summary>
/// <remarks>
/// <para>
/// Versionsmarke ja (R-L36), weiches Löschen nein: Eine Zeile mit Menge 0 wird hart entfernt
/// (R-L23); ihre Geschichte steht im Journal. Mit weichem Löschen blockierte die leere Zeile die
/// Eindeutigkeit (Ort, Artikel).
/// </para>
/// <para>
/// Leer ist der Bestand erst bei 0, nicht schon unter 1 (F-L05). Mehr als den Bestand auszulagern
/// wird abgelehnt, nicht still gekürzt (F-L02).
/// </para>
/// </remarks>
public sealed class StockBalance : AggregateRoot<StockBalanceId>, IAuditable, IAuditStamp, ITenantScoped, ITenantStamp
{
    private StockBalance(StockBalanceId id, StorageLocationId locationId, Guid itemId, decimal quantity, DateTimeOffset storedSince, int? legacyDetailId)
        : base(id)
    {
        LocationId = locationId;
        ItemId = itemId;
        Quantity = quantity;
        StoredSince = storedSince;
        LegacyDetailId = legacyDetailId;
    }

    private StockBalance()
    {
    }

    /// <summary>Der Ort (Fach, Container oder Liftvan).</summary>
    public StorageLocationId LocationId { get; private set; }

    /// <summary>Der Artikel.</summary>
    public Guid ItemId { get; private set; }

    /// <summary>Menge &gt; 0; 0 nur zwischen dem Auslagern und dem Entfernen der Zeile.</summary>
    public decimal Quantity { get; private set; }

    /// <summary>«LD Cre.-Datum»: seit wann die Zeile besteht.</summary>
    public DateTimeOffset StoredSince { get; private set; }

    /// <summary>Altsystem <c>intDetailID</c>; nur übernommene Zeilen.</summary>
    public int? LegacyDetailId { get; private set; }

    /// <summary>Der Bestand ist leer und wird entfernt (R-L23).</summary>
    public bool IsEmpty => Quantity == 0m;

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

    /// <summary>Neue Bestandszeile (Einlagern an einem Ort ohne Bestand des Artikels; R-L23).</summary>
    /// <param name="id">Neue Id.</param>
    /// <param name="locationId">Der Ort.</param>
    /// <param name="itemId">Der Artikel.</param>
    /// <param name="quantity">Menge &gt; 0.</param>
    /// <param name="now">«Bestand seit».</param>
    /// <param name="legacyDetailId">Nur Übernahme: <c>intDetailID</c>.</param>
    public static StockBalance Open(StockBalanceId id, StorageLocationId locationId, Guid itemId, decimal quantity, DateTimeOffset now, int? legacyDetailId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Eine Bestandszeile braucht eine Id.", nameof(id));
        }

        if (locationId.IsEmpty)
        {
            throw new ArgumentException("Eine Bestandszeile braucht einen Ort.", nameof(locationId));
        }

        if (itemId == Guid.Empty)
        {
            throw new ArgumentException("Eine Bestandszeile braucht einen Artikel.", nameof(itemId));
        }

        RequirePositive(quantity);
        return new StockBalance(id, locationId, itemId, quantity, now, legacyDetailId);
    }

    /// <summary>Einlagern: Bestand + Menge (Menge &gt; 0).</summary>
    public void Add(decimal quantity)
    {
        RequirePositive(quantity);
        if (Quantity + quantity > WarehouseValues.MaxQuantity)
        {
            throw new BusinessRuleViolationException(WarehouseRuleNames.StockQuantityInvalid, "Der Bestand würde die grösste zulässige Menge überschreiten.");
        }

        Quantity += quantity;
    }

    /// <summary>Auslagern: Bestand − Menge (Menge &gt; 0 und höchstens der Bestand; R-L22, F-L02).</summary>
    public void Remove(decimal quantity)
    {
        RequirePositive(quantity);
        if (quantity > Quantity)
        {
            throw new BusinessRuleViolationException(
                WarehouseRuleNames.StockInsufficient,
                $"Am Ort liegen nur {WarehouseValues.FormatQuantity(Quantity)}; {WarehouseValues.FormatQuantity(quantity)} lassen sich nicht auslagern.");
        }

        Quantity -= quantity;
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

    private static void RequirePositive(decimal quantity)
    {
        if (!WarehouseValues.IsPositiveQuantity(quantity))
        {
            throw new BusinessRuleViolationException(
                WarehouseRuleNames.StockQuantityInvalid,
                "Die Menge muss grösser als 0 sein und darf höchstens zwei Nachkommastellen haben.");
        }
    }
}
