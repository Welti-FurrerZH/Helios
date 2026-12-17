using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Wms;

/// <summary>Ein Zustandsübergang einer Seriennummer durch eine Buchung (WR-21, WR-26).</summary>
/// <param name="Kind">Art der Buchung.</param>
/// <param name="NewState">Zustand danach; muss dem Übergang nach <see cref="SerialStateRules.Next"/> entsprechen (Ausnahme: <see cref="SerialState.Sold"/>).</param>
/// <param name="LocationId">Fach (Art 4) bei «an Lager» (1, 2), sonst ohne Bedeutung (WR-22).</param>
/// <param name="Quantity">Menge der Journalzeile (bei Seriennummern immer 1, bei Artikelcodes die Menge).</param>
/// <param name="BookingId">Vorgang (<c>wms_bookings.booking_id</c>).</param>
/// <param name="OrderLineId">Kundenartikel-Zeile (Buchung auf Auftrag).</param>
/// <param name="OrderPositionId">Auftragsposition (ERP, Mietkonto).</param>
/// <param name="RentAccountLineId">Zeile des Mietkontos (ERP).</param>
/// <param name="CustomerId">Kunde.</param>
/// <param name="AssetNumber">Asset-Nr. (WR-27).</param>
/// <param name="Remarks">Bemerkung (Text der Buchung bzw. Beschreibung der Handbuchung, WR-45).</param>
public sealed record SerialTransition(
    WmsBookingKind Kind,
    SerialState NewState,
    StorageLocationId? LocationId,
    decimal Quantity,
    Guid? BookingId,
    Guid? OrderLineId,
    Guid? OrderPositionId,
    Guid? RentAccountLineId,
    Guid? CustomerId,
    string AssetNumber,
    string Remarks);

/// <summary>Eine Seriennummer aus der Übernahme (WU; Entwurf «WMS-Kern» 7).</summary>
public sealed record SerialImportData(
    DataOrigin Origin,
    SerialKind Kind,
    string Number,
    Guid ItemId,
    WmsClientId? ClientId,
    SerialState State,
    StorageLocationId? LocationId,
    Guid? OrderLineId,
    Guid? OrderPositionId,
    bool IsPrinted,
    int? LegacyId);

/// <summary>
/// Seriennummer bzw. Artikelcode (Tabelle <c>serial_numbers</c>; Altsystem <c>tblItemSerialNo</c> von ERP und WMS;
/// Entwurf «WMS-Kern» 3.6, E-5). Ein Modell, ein Journal, ein Zustandsmodell (3.14).
/// </summary>
/// <remarks>
/// Jeder Übergang läuft über <see cref="Apply"/> (WR-21) und hängt eine Journalzeile an (WR-26). Die neuen
/// Journalzeilen stehen in <see cref="JournalEntries"/> und werden mit der Seriennummer gespeichert; geladen wird
/// das Journal nicht mit. Artikelcodes (<see cref="SerialKind.ItemCode"/>) haben keine Zustandslogik: Ihr
/// Bestand steht in <c>stock_balances</c>, der Code bestimmt nur den Artikel, nie den Ort (WR-24).
/// </remarks>
public sealed class SerialNumber : AuditableEntity<SerialNumberId>
{
    private readonly List<SerialJournalEntry> _journalEntries = [];

    private SerialNumber(SerialNumberId id, DataOrigin origin, SerialKind kind, string number, Guid itemId, WmsClientId? clientId)
        : base(id)
    {
        Origin = origin;
        Kind = kind;
        Number = number;
        ItemId = itemId;
        ClientId = clientId;
    }

    private SerialNumber()
    {
    }

    /// <summary>Herkunft (fest).</summary>
    public DataOrigin Origin { get; private set; }

    public SerialKind Kind { get; private set; }

    /// <summary>Nummer ohne Leerzeichen, 1 bis 200 Zeichen (WR-20).</summary>
    public string Number { get; private set; } = string.Empty;

    /// <summary>Kundenartikel (<c>wms_items</c>) bzw. Artikel des Moduls Artikel.</summary>
    public Guid ItemId { get; private set; }

    /// <summary>Lagerkunde des Artikels (Pflicht bei Herkunft WMS; Anzeigekopie für Prüfung und Suche).</summary>
    public WmsClientId? ClientId { get; private set; }

    public SerialState State { get; private set; }

    /// <summary>Fach bei «an Lager» (1, 2), sonst leer (WR-22).</summary>
    public StorageLocationId? LocationId { get; private set; }

    /// <summary>Kundenartikel-Zeile der letzten Buchung auf Auftrag.</summary>
    public Guid? OrderLineId { get; private set; }

    /// <summary>Auftragsposition (ERP bzw. über die Kundenartikel-Zeile).</summary>
    public Guid? OrderPositionId { get; private set; }

    /// <summary>Etikett gedruckt (Teil 2 WR-M60).</summary>
    public bool IsPrinted { get; private set; }

    /// <summary>Altsystem <c>intSerialID</c>; eindeutig je Mandant und Herkunft.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Die in diesem Ablauf angehängten (bzw. ausdrücklich geladenen) Journalzeilen.</summary>
    public IReadOnlyList<SerialJournalEntry> JournalEntries => _journalEntries.AsReadOnly();

    /// <summary>«an Lager» (Zustand 1 oder 2).</summary>
    public bool IsInStock => State is SerialState.InStock or SerialState.InStockReturned;

    /// <summary>
    /// Erfasst eine neue Nummer im Zustand 0 (WR-20, WR-47). Die Journalzeile «erfasst» schreibt der Aufrufer mit
    /// <see cref="Apply"/> und <see cref="WmsBookingKind.Register"/>; ob die Nummer schon besteht, prüft er vorher.
    /// </summary>
    public static SerialNumber Register(SerialNumberId id, DataOrigin origin, SerialKind kind, string number, Guid itemId, WmsClientId? clientId)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Eine Seriennummer braucht eine Id.", nameof(id));
        }

        var (normalized, rule) = SerialNumberText.Normalize(number);
        if (normalized is null)
        {
            throw new BusinessRuleViolationException(rule!, SerialNumberText.Message(rule!));
        }

        return new SerialNumber(id, origin, kind, normalized, RequiredItem(itemId), RequiredClient(origin, clientId))
        {
            State = SerialState.Captured,
        };
    }

    /// <summary>Übernimmt eine Nummer mit ihrem Stand (WU). Altdaten: Leerzeichen am Rand fallen weg, sonst wie im Original.</summary>
    public static SerialNumber Import(SerialNumberId id, SerialImportData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (id.IsEmpty)
        {
            throw new ArgumentException("Eine Seriennummer braucht eine Id.", nameof(id));
        }

        var number = WmsValues.Truncate(data.Number, WmsValues.SerialNumberMaxLength);
        if (number.Length == 0)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.SerialNumberRequired, SerialNumberText.Message(WmsRuleNames.SerialNumberRequired));
        }

        return new SerialNumber(id, data.Origin, data.Kind, number, RequiredItem(data.ItemId), RequiredClient(data.Origin, data.ClientId))
        {
            State = data.State,
            LocationId = data.LocationId is { IsEmpty: false } location ? location : null,
            OrderLineId = WmsValues.OptionalId(data.OrderLineId),
            OrderPositionId = WmsValues.OptionalId(data.OrderPositionId),
            IsPrinted = data.IsPrinted,
            LegacyId = data.LegacyId,
        };
    }

    /// <summary>
    /// Wendet einen Übergang an (WR-21, WR-22) und hängt die Journalzeile an (WR-26). Ein unzulässiger Übergang wirft
    /// <see cref="BusinessRuleViolationException"/> mit Regelname (<see cref="WmsRuleNames.SerialState"/>,
    /// <see cref="WmsRuleNames.SerialExists"/>). Verkauf (<see cref="SerialState.Sold"/>): nur Herkunft ERP aus Zustand 3.
    /// </summary>
    /// <param name="transition">Der Übergang.</param>
    /// <param name="at">Zeitpunkt der Bewegung.</param>
    /// <param name="byName">Name des Buchenden.</param>
    /// <returns>Die neue Journalzeile (auch in <see cref="JournalEntries"/>).</returns>
    public SerialJournalEntry Apply(SerialTransition transition, DateTimeOffset at, string byName)
    {
        ArgumentNullException.ThrowIfNull(transition);

        if (Kind == SerialKind.ItemCode)
        {
            return Append(transition, MoveOf(transition.Kind), State, transition.LocationId, WmsValues.Quantity(transition.Quantity, "Menge"), at, byName);
        }

        SerialState next;
        if (transition.NewState == SerialState.Sold)
        {
            if (Origin != DataOrigin.Erp || State != SerialState.Issued)
            {
                throw StateViolation(WmsRuleNames.SerialState, transition.Kind);
            }

            next = SerialState.Sold;
        }
        else
        {
            var (allowed, rule, _) = SerialStateRules.Next(State, transition.Kind);
            if (allowed is null)
            {
                throw StateViolation(rule ?? WmsRuleNames.SerialState, transition.Kind);
            }

            if (allowed.Value != transition.NewState)
            {
                throw new ArgumentException(
                    $"Der Übergang {transition.Kind} führt von {State} nach {allowed.Value}, nicht nach {transition.NewState}.",
                    nameof(transition));
            }

            next = allowed.Value;
        }

        StorageLocationId? location = null;
        if (next is SerialState.InStock or SerialState.InStockReturned)
        {
            location = transition.LocationId is { IsEmpty: false } bin
                ? bin
                : throw new BusinessRuleViolationException(WmsRuleNames.SerialLocationRequired, $"Die Seriennummer {Number} braucht ein Fach.");
        }

        State = next;
        LocationId = location;
        if (transition.Kind is WmsBookingKind.IssueForOrder or WmsBookingKind.ReceiveForOrder)
        {
            OrderLineId = WmsValues.OptionalId(transition.OrderLineId);
            OrderPositionId = WmsValues.OptionalId(transition.OrderPositionId);
        }
        else if (transition.OrderPositionId is { } position && position != Guid.Empty)
        {
            OrderPositionId = position;
        }

        var move = next == SerialState.Sold ? SerialMove.Outbound : MoveOf(transition.Kind, next);
        return Append(transition, move, next, location ?? transition.LocationId, 1m, at, byName);
    }

    /// <summary>
    /// Bewegung des Journals zu einer Buchungsart und dem neuen Zustand: die Angleichung an den Bestand
    /// (<see cref="WmsBookingKind.AlignStock"/>, WR-97) ist Eingang, wenn die Seriennummer an Lager kommt, sonst Ausgang.
    /// </summary>
    private static SerialMove MoveOf(WmsBookingKind kind, SerialState next) => kind == WmsBookingKind.AlignStock
        ? next is SerialState.InStock or SerialState.InStockReturned ? SerialMove.Inbound : SerialMove.Outbound
        : MoveOf(kind);

    /// <summary>Etikett gedruckt.</summary>
    public void MarkPrinted() => IsPrinted = true;

    /// <summary>Bewegung des Journals zu einer Buchungsart.</summary>
    public static SerialMove MoveOf(WmsBookingKind kind) => kind switch
    {
        WmsBookingKind.Register => SerialMove.Captured,
        WmsBookingKind.Store or WmsBookingKind.RelocateIn or WmsBookingKind.ReceiveForOrder => SerialMove.Inbound,
        WmsBookingKind.Dispose or WmsBookingKind.RelocateOut or WmsBookingKind.IssueForOrder => SerialMove.Outbound,
        WmsBookingKind.Relocate => SerialMove.Relocation,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Diese Buchungsart hat keine feste Bewegung des Seriennummer-Journals."),
    };

    private static Guid RequiredItem(Guid itemId) =>
        itemId != Guid.Empty
            ? itemId
            : throw new BusinessRuleViolationException(WmsRuleNames.SerialItemRequired, "Eine Seriennummer gehört zu einem Artikel.");

    private static WmsClientId? RequiredClient(DataOrigin origin, WmsClientId? clientId)
    {
        var client = clientId is { IsEmpty: false } id ? id : (WmsClientId?)null;
        return origin == DataOrigin.Wms && client is null
            ? throw new BusinessRuleViolationException(WmsRuleNames.SerialClientRequired, "Eine Seriennummer eines Kundenartikels braucht den Lagerkunden.")
            : client;
    }

    private BusinessRuleViolationException StateViolation(string rule, WmsBookingKind kind) =>
        new(rule, rule == WmsRuleNames.SerialExists
            ? $"Die Seriennummer {Number} ist schon erfasst."
            : $"Die Seriennummer {Number} ist im Zustand «{SerialStateRules.Text(State, WmsValues.DefaultLanguage)}» und lässt «{kind}» nicht zu.");

    private SerialJournalEntry Append(
        SerialTransition transition,
        SerialMove move,
        SerialState state,
        StorageLocationId? location,
        decimal quantity,
        DateTimeOffset at,
        string byName)
    {
        var entry = new SerialJournalEntry(
            Guid.CreateVersion7(),
            Id,
            new SerialJournalData(
                Origin,
                ItemId,
                move,
                state,
                quantity,
                location is { IsEmpty: false } bin ? bin : null,
                WmsValues.OptionalId(transition.RentAccountLineId),
                WmsValues.OptionalId(transition.OrderPositionId),
                WmsValues.OptionalId(transition.OrderLineId),
                WmsValues.OptionalId(transition.CustomerId),
                WmsValues.OptionalId(transition.BookingId),
                transition.AssetNumber,
                transition.Remarks,
                0,
                at,
                byName,
                null,
                null));
        _journalEntries.Add(entry);
        return entry;
    }
}

/// <summary>Die Felder einer Journalzeile (3.6); auch für die Übernahme (WU).</summary>
public sealed record SerialJournalData(
    DataOrigin Origin,
    Guid ItemId,
    SerialMove Move,
    SerialState State,
    decimal Quantity,
    StorageLocationId? LocationId,
    Guid? RentAccountLineId,
    Guid? OrderPositionId,
    Guid? OrderLineId,
    Guid? CustomerId,
    Guid? BookingId,
    string AssetNumber,
    string Remarks,
    int ReadCount,
    DateTimeOffset CreatedAt,
    string CreatedByName,
    int? LegacyId,
    int? LegacyQueueId);

/// <summary>
/// Journalzeile einer Seriennummer (Tabelle <c>serial_number_journal</c>, nur anhängen; Altsystem
/// <c>tblItemSerialNoJournal</c>; 3.6, WR-26). <see cref="CreatedAt"/> ist der Zeitpunkt der Bewegung.
/// </summary>
public sealed class SerialJournalEntry : Entity<Guid>, IAuditable, IAuditStamp, ITenantScoped, ITenantStamp
{
    internal SerialJournalEntry(Guid id, SerialNumberId serialNumberId, SerialJournalData data)
        : base(id)
    {
        SerialNumberId = serialNumberId;
        Origin = data.Origin;
        ItemId = data.ItemId;
        Move = data.Move;
        State = data.State;
        Quantity = data.Quantity;
        LocationId = data.LocationId is { IsEmpty: false } location ? location : null;
        RentAccountLineId = WmsValues.OptionalId(data.RentAccountLineId);
        OrderPositionId = WmsValues.OptionalId(data.OrderPositionId);
        OrderLineId = WmsValues.OptionalId(data.OrderLineId);
        CustomerId = WmsValues.OptionalId(data.CustomerId);
        BookingId = WmsValues.OptionalId(data.BookingId);
        AssetNumber = WmsValues.Truncate(data.AssetNumber, WmsValues.ShortTextMaxLength);
        Remarks = WmsValues.Clean(data.Remarks);
        ReadCount = Math.Max(0, data.ReadCount);
        CreatedByName = WmsValues.Truncate(data.CreatedByName, WmsValues.UserNameMaxLength);
        CreatedAt = data.CreatedAt;
        CreatedBy = WmsValues.Truncate(data.CreatedByName, WmsValues.AuditUserMaxLength);
        LegacyId = data.LegacyId;
        LegacyQueueId = data.LegacyQueueId;
    }

    private SerialJournalEntry()
    {
    }

    public SerialNumberId SerialNumberId { get; private set; }

    public DataOrigin Origin { get; private set; }

    public Guid ItemId { get; private set; }

    public SerialMove Move { get; private set; }

    /// <summary>Zustand nach der Bewegung.</summary>
    public SerialState State { get; private set; }

    /// <summary>Menge (1 bei Seriennummern; F-WK-09).</summary>
    public decimal Quantity { get; private set; }

    public StorageLocationId? LocationId { get; private set; }

    public Guid? RentAccountLineId { get; private set; }

    public Guid? OrderPositionId { get; private set; }

    public Guid? OrderLineId { get; private set; }

    public Guid? CustomerId { get; private set; }

    /// <summary>Vorgang (<c>wms_bookings.booking_id</c>).</summary>
    public Guid? BookingId { get; private set; }

    public string AssetNumber { get; private set; } = string.Empty;

    public string Remarks { get; private set; } = string.Empty;

    /// <summary>Altsystem <c>intReadCount</c>.</summary>
    public int ReadCount { get; private set; }

    public string CreatedByName { get; private set; } = string.Empty;

    /// <summary>Altsystem <c>intSerialJournalID</c>; eindeutig je Mandant und Herkunft.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Altsystem <c>intQueueID</c> (Altvorgang).</summary>
    public int? LegacyQueueId { get; private set; }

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

    /// <summary>Übernimmt eine Journalzeile (WU).</summary>
    public static SerialJournalEntry Import(Guid id, SerialNumberId serialNumberId, SerialJournalData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (id == Guid.Empty || serialNumberId.IsEmpty)
        {
            throw new ArgumentException("Journalzeile und Seriennummer brauchen eine Id.");
        }

        return new SerialJournalEntry(id, serialNumberId, data with { Quantity = WmsValues.Quantity(data.Quantity, "Menge") });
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
}
