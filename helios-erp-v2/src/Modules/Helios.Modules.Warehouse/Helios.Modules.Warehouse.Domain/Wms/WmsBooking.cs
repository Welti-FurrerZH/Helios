using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Wms;

/// <summary>
/// Buchungsvorgang des WMS (Tabelle <c>wms_bookings</c>, nur anhängen; Entwurf «WMS-Kern» 3.8, WR-40). Ein zweiter
/// Aufruf mit derselben <see cref="BookingId"/> liefert das gespeicherte Ergebnis (<see cref="ResultJson"/>).
/// </summary>
public sealed class WmsBooking : Entity<Guid>, IAuditable, IAuditStamp, ITenantScoped, ITenantStamp
{
    private WmsBooking(Guid id)
        : base(id)
    {
    }

    private WmsBooking()
    {
    }

    /// <summary>Vorgangsschlüssel des Aufrufers, eindeutig je Mandant.</summary>
    public Guid BookingId { get; private set; }

    public WmsBookingKind Kind { get; private set; }

    public WmsClientId? ClientId { get; private set; }

    /// <summary>Etappe (Buchung auf Auftrag).</summary>
    public Guid? TaskId { get; private set; }

    public Guid? UserId { get; private set; }

    /// <summary>Herkunft (<c>StockMovementOrigin</c>: 1 Maske = Handbuchung, 2 Gerät).</summary>
    public int Origin { get; private set; }

    public DateTimeOffset BookedAt { get; private set; }

    public int LineCount { get; private set; }

    /// <summary>Ergebnis als JSON (Zeilen, Meldungen, Ids der Bewegungen); Spalte <c>result jsonb</c>.</summary>
    public string ResultJson { get; private set; } = "{}";

    /// <summary>Die an <c>IStockBookingService</c> gegebene <c>BookingId</c> (leer ohne Bestandsbuchung).</summary>
    public Guid? StockBookingId { get; private set; }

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

    /// <summary>Hält einen Vorgang fest.</summary>
    /// <param name="id">Id der Zeile.</param>
    /// <param name="bookingId">Vorgangsschlüssel des Aufrufers.</param>
    /// <param name="kind">Art.</param>
    /// <param name="clientId">Lagerkunde.</param>
    /// <param name="taskId">Etappe.</param>
    /// <param name="userId">Buchender.</param>
    /// <param name="origin">Herkunft (1 Maske, 2 Gerät, 9 Übernahme).</param>
    /// <param name="at">Zeitpunkt.</param>
    /// <param name="lineCount">Anzahl Zeilen.</param>
    /// <param name="resultJson">Ergebnis als JSON.</param>
    public static WmsBooking Record(
        Guid id,
        Guid bookingId,
        WmsBookingKind kind,
        WmsClientId? clientId,
        Guid? taskId,
        Guid? userId,
        int origin,
        DateTimeOffset at,
        int lineCount,
        string resultJson)
    {
        if (id == Guid.Empty || bookingId == Guid.Empty)
        {
            throw new ArgumentException("Ein Vorgang braucht eine Id und einen Vorgangsschlüssel.");
        }

        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unbekannte Art eines Vorgangs.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(lineCount);
        return new WmsBooking(id)
        {
            BookingId = bookingId,
            Kind = kind,
            ClientId = clientId is { IsEmpty: false } client ? client : null,
            TaskId = WmsValues.OptionalId(taskId),
            UserId = WmsValues.OptionalId(userId),
            Origin = origin,
            BookedAt = at,
            LineCount = lineCount,
            ResultJson = string.IsNullOrWhiteSpace(resultJson) ? "{}" : resultJson,
        };
    }

    /// <summary>Hält die an den Bestandsdienst gegebene <c>BookingId</c> fest.</summary>
    public void SetStockBooking(Guid stockBookingId) => StockBookingId = WmsValues.OptionalId(stockBookingId);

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

/// <summary>
/// Umlagerung zwischen Ausgang und Eingang (Tabelle <c>wms_relocations</c>; 3.8, WR-46, A-WK-05): eine Zeile je
/// Seriennummer bzw. je Mengenartikel und Herkunftsfach. Offene Umlagerungen älter als
/// <c>OpenRelocationWarnDays</c> sind «Fehlumlagerungen» (A-WK-11).
/// </summary>
public sealed class WmsRelocation : AuditableEntity<WmsRelocationId>
{
    private WmsRelocation(WmsRelocationId id)
        : base(id)
    {
    }

    private WmsRelocation()
    {
    }

    /// <summary>Vorgang des Ausgangs.</summary>
    public Guid OutBookingId { get; private set; }

    public Guid ItemId { get; private set; }

    public SerialNumberId? SerialNumberId { get; private set; }

    /// <summary>Menge des Ausgangs.</summary>
    public decimal Quantity { get; private set; }

    /// <summary>Noch nicht eingegangene Menge.</summary>
    public decimal OpenQuantity { get; private set; }

    public StorageLocationId FromLocationId { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public Guid? StartedByUserId { get; private set; }

    /// <summary>Vorgang des (letzten) Eingangs.</summary>
    public Guid? InBookingId { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public WmsRelocationState State { get; private set; }

    /// <summary>Beginnt eine Umlagerung (Ausgang, WR-46).</summary>
    public static WmsRelocation Start(
        WmsRelocationId id,
        Guid outBookingId,
        Guid itemId,
        SerialNumberId? serialId,
        decimal quantity,
        StorageLocationId from,
        DateTimeOffset at,
        Guid? userId)
    {
        if (id.IsEmpty || outBookingId == Guid.Empty || itemId == Guid.Empty || from.IsEmpty)
        {
            throw new ArgumentException("Eine Umlagerung braucht Id, Vorgang, Artikel und Herkunftsfach.");
        }

        var amount = WmsValues.PositiveQuantity(quantity, "Menge");
        return new WmsRelocation(id)
        {
            OutBookingId = outBookingId,
            ItemId = itemId,
            SerialNumberId = serialId is { IsEmpty: false } serial ? serial : null,
            Quantity = amount,
            OpenQuantity = amount,
            FromLocationId = from,
            StartedAt = at,
            StartedByUserId = WmsValues.OptionalId(userId),
            State = WmsRelocationState.Open,
        };
    }

    /// <summary>
    /// Bucht einen Eingang gegen die Umlagerung (WR-46): höchstens die offene Menge; bei 0 offen ist sie abgeschlossen.
    /// </summary>
    /// <param name="quantity">Eingehende Menge (&gt; 0).</param>
    /// <param name="inBookingId">Vorgang des Eingangs.</param>
    /// <param name="at">Zeitpunkt.</param>
    /// <returns>Die verbrauchte Menge (min(Menge, offene Menge)).</returns>
    public decimal Close(decimal quantity, Guid inBookingId, DateTimeOffset at)
    {
        if (State == WmsRelocationState.Closed)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.RelocationClosed, "Die Umlagerung ist schon abgeschlossen.");
        }

        if (inBookingId == Guid.Empty)
        {
            throw new ArgumentException("Der Eingang braucht einen Vorgang.", nameof(inBookingId));
        }

        var used = Math.Min(WmsValues.PositiveQuantity(quantity, "Menge"), OpenQuantity);
        OpenQuantity -= used;
        InBookingId = inBookingId;
        if (OpenQuantity == 0m)
        {
            State = WmsRelocationState.Closed;
            ClosedAt = at;
        }

        return used;
    }
}
