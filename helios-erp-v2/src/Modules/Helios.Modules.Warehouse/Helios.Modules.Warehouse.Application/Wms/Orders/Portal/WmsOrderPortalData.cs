using System.Text.Json;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Application.Wms.Orders.Portal;

/// <summary>Grenzen und feste Werte der Portalaufträge im Kern (Teil 4 B-4, B-5).</summary>
public static class WmsPortalOrderLimits
{
    /// <summary>Höchstens so viele Einträge je Seite (wie die Liste des Portals).</summary>
    public const int MaxPageSize = 200;

    /// <summary>
    /// Höchstens so viele Aufträge prüft die Suche mit Status-Filter: der Status steht nur im Auftrag und wird über den Port
    /// gelesen. Geprüft werden schmale Zeilen (Auftrag, Etappe, gewünschter Status); heute hat ein Lagerkunde höchstens
    /// rund 3'800 Aufträge über alle Jahre (CompDep 8), die Grenze liegt mit Reserve darüber.
    /// </summary>
    public const int MaxStatusScan = 10_000;

    /// <summary>Höchstens so viele Kundenartikel-Zeilen liest eine Seite der Liste.</summary>
    public const int MaxListLines = 10_000;

    /// <summary>Höchstens so viele Anhänge liest eine Seite der Liste.</summary>
    public const int MaxListDocuments = 2_000;

    /// <summary>Höchstens so viele Kostenstellen je Lagerkunde (WR-P43; das Portal kürzt auf dieselbe Zahl).</summary>
    public const int MaxCostCenters = 1_000;

    /// <summary>Höchstens so viele Anhänge eines Auftrags (das Portal nimmt höchstens 10 je Anfrage an).</summary>
    public const int MaxDocumentsPerOrder = 100;

    /// <summary>Kurze Texte (Referenz, Kostenstelle, Kontakt).</summary>
    public const int ShortTextMaxLength = WmsValues.ShortTextMaxLength;

    /// <summary>Telefon und Mobile.</summary>
    public const int PhoneMaxLength = 50;

    /// <summary>Beschreibung und Bemerkungen (wie das Portal, WR-P47).</summary>
    public const int LongTextMaxLength = 8_000;

    /// <summary>Namen aller Adressen einer Art (Filter «Name 1», «Name 2»).</summary>
    public const int NamesMaxLength = 1_000;

    /// <summary>Etappenname einer Reservation: den Status 14 kennt der Auftrag nicht (Disposition sieht die Reservation so).</summary>
    public const string ReservationTaskName = "Reservation";

    /// <summary>Adressart «von» (Abholort) des Portals.</summary>
    public const int FromAddressKind = 1;

    /// <summary>Adressart «nach» (Lieferort) des Portals.</summary>
    public const int ToAddressKind = 2;
}

/// <summary>Regelnamen der Portalaufträge im Kern.</summary>
public static class WmsPortalOrderRuleNames
{
    /// <summary>Status ausserhalb von WR-P40 (14, 15; beim Ändern 99 = «nicht ändern», nur 14 → 15).</summary>
    public const string StatusInvalid = "wms.portal_order.status_invalid";

    /// <summary>Mehr als <see cref="WmsPortalOrderLimits.MaxDocumentsPerOrder"/> Anhänge an einem Auftrag.</summary>
    public const string TooManyDocuments = "wms.portal_order.too_many_documents";
}

/// <summary>
/// Angaben eines Portalauftrags, die der Auftrag über den Port nicht führt oder die das Portal unverändert zurückliest
/// (WR-P46): Kontakt, Kostenstelle, gewünschter Status, Ausführungszeit, Bemerkungen, Adressen wie erfasst.
/// </summary>
/// <param name="Title">Titel.</param>
/// <param name="OrderDate">Auftragsdatum.</param>
/// <param name="CustomerReference">Kunden-Referenz.</param>
/// <param name="CostCenter">Kostenstelle (Original <c>strContactFax</c>).</param>
/// <param name="ContactPerson">Kontaktperson.</param>
/// <param name="ContactPhone">Telefon.</param>
/// <param name="ContactMobile">Mobile.</param>
/// <param name="ContactEmail">E-Mail.</param>
/// <param name="ExecutionDate">Ausführungsdatum.</param>
/// <param name="ExecutionTime">Ausführungszeit.</param>
/// <param name="Description">Beschreibung.</param>
/// <param name="Remarks">Bemerkungen.</param>
/// <param name="RequestedStatus">14 (Reservation) oder 15 (Auftrag).</param>
/// <param name="Addresses">Adressen wie erfasst.</param>
public sealed record WmsPortalOrderHeader(
    string Title,
    DateOnly? OrderDate,
    string CustomerReference,
    string CostCenter,
    string ContactPerson,
    string ContactPhone,
    string ContactMobile,
    string ContactEmail,
    DateOnly? ExecutionDate,
    TimeOnly? ExecutionTime,
    string Description,
    string Remarks,
    int RequestedStatus,
    IReadOnlyList<WmsPortalOrderAddress> Addresses);

/// <summary>
/// Portaldaten eines Lagerauftrags (Tabelle <c>wms_order_portal_data</c>, eine Zeile je Helios-Auftrag): die Kopie des
/// Auftragskopfs, die im Original die WMS-Datenbank selbst führte (<c>tblOrder</c>, <c>tblOrderAddress</c> von XS:Lager,
/// <c>WP/usp_WEBAPI_ORDE_GetOrder.sql:216-237</c>), dazu die Felder, die der Port zum Auftrag nicht trägt. Suche und
/// Kostenstellen des Portals laufen über diese Zeile (Index je Lagerkunde).
/// </summary>
public sealed class WmsOrderPortalData : AuditableEntity<Guid>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private WmsOrderPortalData(Guid id)
        : base(id)
    {
    }

    private WmsOrderPortalData()
    {
    }

    /// <summary>Helios-Auftrag (eindeutig je Mandant).</summary>
    public Guid OrderId { get; private set; }

    /// <summary>Etappe 1 des Auftrags.</summary>
    public Guid TaskId { get; private set; }

    public WmsClientId ClientId { get; private set; }

    /// <summary>Auftragsnummer (ändert nicht).</summary>
    public int OrderNumber { get; private set; }

    public int TaskNumber { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public DateOnly? OrderDate { get; private set; }

    public string CustomerReference { get; private set; } = string.Empty;

    public string CostCenter { get; private set; } = string.Empty;

    public string ContactPerson { get; private set; } = string.Empty;

    public string ContactPhone { get; private set; } = string.Empty;

    public string ContactMobile { get; private set; } = string.Empty;

    public string ContactEmail { get; private set; } = string.Empty;

    public DateOnly? ExecutionDate { get; private set; }

    public TimeOnly? ExecutionTime { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public string Remarks { get; private set; } = string.Empty;

    /// <summary>Gewünschter Status des Portals: 14 (Reservation) oder 15 (Auftrag); nie 99 (WR-P40).</summary>
    public int RequestedStatus { get; private set; }

    /// <summary>Namen der Adressen der Art 1 (Filter «Name 1»).</summary>
    public string Names1 { get; private set; } = string.Empty;

    /// <summary>Namen der Adressen der Art 2 (Filter «Name 2»).</summary>
    public string Names2 { get; private set; } = string.Empty;

    /// <summary>Adressen wie erfasst (JSON).</summary>
    public string? AddressesJson { get; private set; }

    /// <summary>Legt die Portaldaten eines neuen Lagerauftrags an.</summary>
    public static WmsOrderPortalData Create(
        Guid id,
        Guid orderId,
        Guid taskId,
        WmsClientId clientId,
        int orderNumber,
        int taskNumber,
        WmsPortalOrderHeader header)
    {
        if (id == Guid.Empty || orderId == Guid.Empty || taskId == Guid.Empty || clientId.IsEmpty)
        {
            throw new ArgumentException("Portaldaten brauchen Id, Auftrag, Etappe und Lagerkunde.");
        }

        var data = new WmsOrderPortalData(id)
        {
            OrderId = orderId,
            TaskId = taskId,
            ClientId = clientId,
            OrderNumber = orderNumber,
            TaskNumber = taskNumber,
        };
        data.Apply(header);
        return data;
    }

    /// <summary>Übernimmt alle Angaben (Portal).</summary>
    public void Apply(WmsPortalOrderHeader header)
    {
        ArgumentNullException.ThrowIfNull(header);
        if (header.RequestedStatus is not (WmsPortalOrderStatuses.Reservation or WmsPortalOrderStatuses.Entered))
        {
            throw new ArgumentOutOfRangeException(nameof(header), header.RequestedStatus, "Gespeichert werden nur die Status 14 und 15.");
        }

        ApplyOrderFields(header);
        CostCenter = WmsValues.Truncate(WmsValues.Clean(header.CostCenter), WmsPortalOrderLimits.ShortTextMaxLength);
        ContactPerson = WmsValues.Truncate(WmsValues.Clean(header.ContactPerson), WmsPortalOrderLimits.ShortTextMaxLength);
        ContactPhone = WmsValues.Truncate(WmsValues.Clean(header.ContactPhone), WmsPortalOrderLimits.PhoneMaxLength);
        ContactMobile = WmsValues.Truncate(WmsValues.Clean(header.ContactMobile), WmsPortalOrderLimits.PhoneMaxLength);
        ContactEmail = WmsValues.Truncate(WmsValues.Clean(header.ContactEmail), WmsValues.EmailMaxLength);
        Remarks = Keep(header.Remarks, WmsPortalOrderLimits.LongTextMaxLength);
        RequestedStatus = header.RequestedStatus;
    }

    /// <summary>
    /// Übernimmt nur die Felder, die auch die Masken des WMS führen (Titel, Daten, Referenz, Beschreibung, Adressen); Kontakt,
    /// Kostenstelle, Bemerkungen und Status bleiben.
    /// </summary>
    public void ApplyOrderFields(WmsPortalOrderHeader header)
    {
        ArgumentNullException.ThrowIfNull(header);
        Title = WmsValues.Truncate(WmsValues.Clean(header.Title), WmsValues.NameMaxLength);
        OrderDate = header.OrderDate;
        CustomerReference = WmsValues.Truncate(WmsValues.Clean(header.CustomerReference), WmsPortalOrderLimits.ShortTextMaxLength);
        ExecutionDate = header.ExecutionDate;
        ExecutionTime = header.ExecutionTime;
        Description = Keep(header.Description, WmsPortalOrderLimits.LongTextMaxLength);
        var addresses = header.Addresses ?? [];
        Names1 = Names(addresses, WmsPortalOrderLimits.FromAddressKind);
        Names2 = Names(addresses, WmsPortalOrderLimits.ToAddressKind);
        AddressesJson = addresses.Count == 0 ? null : JsonSerializer.Serialize(addresses, JsonOptions);
    }

    /// <summary>
    /// Übernimmt den Kopf aus dem Auftrag nach dem Speichern in der Maske «Auftrag» (Paket WAK): Titel, Auftragsdatum,
    /// Referenz, Kontakt und Kostenstelle. Ausführung, Beschreibung, Adressen, Bemerkungen und Status bleiben.
    /// </summary>
    /// <param name="head">Kopf nach dem Speichern.</param>
    /// <param name="previous">
    /// Kopf vor dem Speichern: ein Feld, das in der Maske nicht geändert wurde, behält einen längeren Wert der Portaldaten,
    /// den der Auftrag nur gekürzt oder leer führt (Kostenstelle: Portal 200, Auftrag 50 Zeichen; E-Mail 255 bzw. 254). Ohne
    /// <paramref name="previous"/> gilt jedes Feld des Auftrags.
    /// </param>
    public void ApplyOrderHead(WmsPortalOrderHead head, WmsPortalOrderHead? previous = null)
    {
        ArgumentNullException.ThrowIfNull(head);
        Title = HeadField(Title, previous?.Title, head.Title, WmsValues.NameMaxLength);
        OrderDate = head.OrderDate;
        CustomerReference = HeadField(CustomerReference, previous?.CustomerReference, head.CustomerReference, WmsPortalOrderLimits.ShortTextMaxLength);
        CostCenter = HeadField(CostCenter, previous?.CostCenter, head.CostCenter, WmsPortalOrderLimits.ShortTextMaxLength);
        ContactPerson = HeadField(ContactPerson, previous?.ContactPerson, head.ContactPerson, WmsPortalOrderLimits.ShortTextMaxLength);
        ContactPhone = HeadField(ContactPhone, previous?.ContactPhone, head.ContactPhone, WmsPortalOrderLimits.PhoneMaxLength);
        ContactMobile = HeadField(ContactMobile, previous?.ContactMobile, head.ContactMobile, WmsPortalOrderLimits.PhoneMaxLength);
        ContactEmail = HeadField(ContactEmail, previous?.ContactEmail, head.ContactEmail, WmsValues.EmailMaxLength);
    }

    /// <summary>Die Adressen wie erfasst.</summary>
    public IReadOnlyList<WmsPortalOrderAddress> Addresses() =>
        string.IsNullOrEmpty(AddressesJson)
            ? []
            : JsonSerializer.Deserialize<List<WmsPortalOrderAddress>>(AddressesJson, JsonOptions) ?? [];

    /// <summary>
    /// Ein Kopffeld aus dem Auftrag: in der Maske geändert (oder ohne Vorstand) gilt der Wert des Auftrags. Unverändert
    /// bleibt der Wert der Portaldaten nur, wenn er länger ist und mit dem Wert des Auftrags beginnt (der Auftrag führt ihn
    /// gekürzt oder leer); jede andere Abweichung gleicht der Wert des Auftrags aus.
    /// </summary>
    /// <remarks>
    /// Leer im Auftrag zählt als gekürzt (Abgleich N2K): Übernommene Aufträge tragen in den Portaldaten Kontakt und
    /// Kostenstelle aus <c>tblOrder</c> des WMS (Paket WUP), der Auftrag kann sie leer führen (mit <c>--create-missing</c>
    /// angelegt oder im ERP leer). Eine Kopfänderung, die diese Felder in der Maske nicht berührt, löscht sie im Portal nicht.
    /// </remarks>
    private static string HeadField(string current, string? before, string? after, int maxLength)
    {
        var value = WmsValues.Truncate(after, maxLength);
        var unchanged = before is not null && string.Equals(WmsValues.Clean(before), WmsValues.Clean(after), StringComparison.Ordinal);
        return unchanged && current.Length > value.Length && current.StartsWith(value, StringComparison.Ordinal)
            ? current
            : value;
    }

    /// <summary>Langer Text mit Zeilenumbrüchen unverändert (WR-P47), nur gekürzt.</summary>
    private static string Keep(string? value, int maxLength) =>
        value is null ? string.Empty : value.Length <= maxLength ? value : value[..maxLength];

    private static string Names(IReadOnlyList<WmsPortalOrderAddress> addresses, int kind) =>
        WmsValues.Truncate(
            string.Join(" / ", addresses
                .Where(address => address is not null && address.Kind == kind)
                .Select(address => WmsValues.Clean(address.Name))
                .Where(name => name.Length > 0)),
            WmsPortalOrderLimits.NamesMaxLength);
}

/// <summary>Status der Portalaufträge im Kern (WR-P40).</summary>
public static class WmsPortalOrderStatuses
{
    /// <summary>Reservation.</summary>
    public const int Reservation = 14;

    /// <summary>Auftrag (erfasst).</summary>
    public const int Entered = 15;

    /// <summary>Beim Ändern: Status nicht ändern.</summary>
    public const int Keep = 99;

    /// <summary>
    /// Status für das Portal: Der Auftrag kennt 14 nicht und legt jede Etappe mit 15 an (R-32); solange sie dort steht,
    /// gilt der gewünschte Status der Portaldaten.
    /// </summary>
    public static int Of(int? taskStatus, int? requested) =>
        (taskStatus is null or Entered) && requested == Reservation ? Reservation : taskStatus ?? requested ?? Entered;
}

/// <summary>Ein Portalauftrag mit der Versionsmarke des WMS-Teils.</summary>
/// <param name="Data">Die Portaldaten (ohne Verfolgung).</param>
/// <param name="Version">Zähler der Änderungen des WMS-Teils (<c>wms_orders.revision</c>).</param>
/// <param name="PortalAccountId">Anlegendes Portalkonto.</param>
/// <param name="LegacyOrderUserId">Bearbeiter im Altsystem (Teil 4 B-6).</param>
public sealed record WmsOrderPortalEntry(WmsOrderPortalData Data, uint Version, Guid? PortalAccountId, int? LegacyOrderUserId);

/// <summary>Eine Seite der Suche.</summary>
public sealed record WmsOrderPortalEntryPage(IReadOnlyList<WmsOrderPortalEntry> Items, int TotalCount);

/// <summary>Schmale Zeile für die Suche mit Status-Filter: Auftrag, Etappe 1 und gewünschter Status der Portaldaten.</summary>
public sealed record WmsPortalStatusCandidate(Guid OrderId, Guid TaskId, int RequestedStatus);

/// <summary>Ein vorhandener Anhang aus dem Portal: Dateiname und SHA-256 des Inhalts (Doppel beim erneuten Senden).</summary>
public sealed record WmsPortalAttachmentKey(Guid Id, string FileName, string Sha256);

/// <summary>Kundenartikel-Zeile für die Ansicht des Portals.</summary>
public sealed record WmsPortalLineRow(
    Guid LineId,
    Guid TaskId,
    int Sequence,
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    decimal Quantity,
    decimal? Duration,
    int LineTypeNumber,
    string Room,
    decimal UnitPrice);

/// <summary>
/// Ablage der Portaldaten (<c>wms_order_portal_data</c>) und Leser für Suche, Zeilen, Anhänge und Kostenstellen. Jede
/// Abfrage ist begrenzt und über den Lagerkunden bzw. Auftrag indiziert.
/// </summary>
public interface IWmsOrderPortalDataStore
{
    /// <summary>Die Portaldaten des Auftrags (verfolgt); <c>null</c>, wenn keine.</summary>
    Task<WmsOrderPortalData?> GetByOrderAsync(Guid orderId, CancellationToken cancellationToken);

    void Add(WmsOrderPortalData data);

    /// <summary>Löscht weich.</summary>
    void Remove(WmsOrderPortalData data);

    /// <summary>Ein Auftrag des Lagerkunden (nicht gelöscht); <c>null</c> für fremde oder unbekannte.</summary>
    Task<WmsOrderPortalEntry?> FindAsync(Guid clientId, Guid orderId, CancellationToken cancellationToken);

    /// <summary>Die Aufträge des Lagerkunden unter den Ids (nicht gelöscht; fremde fehlen in der Liste).</summary>
    Task<IReadOnlyList<WmsOrderPortalEntry>> FindManyAsync(Guid clientId, IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken);

    /// <summary>
    /// Aufträge des Lagerkunden nach Filter (ohne <see cref="WmsPortalOrderFilter.PortalStatus"/>, den prüft der Aufrufer
    /// über den Auftrag), sortiert, ab <paramref name="skip"/> höchstens <paramref name="take"/>, mit der Gesamtzahl.
    /// </summary>
    Task<WmsOrderPortalEntryPage> SearchAsync(
        Guid clientId,
        WmsPortalOrderFilter filter,
        WmsPortalOrderSort sort,
        bool descending,
        int skip,
        int take,
        CancellationToken cancellationToken);

    /// <summary>
    /// Wie <see cref="SearchAsync"/>, aber nur Auftrag, Etappe und gewünschter Status, in derselben Folge, höchstens
    /// <paramref name="limit"/> (Suche mit Status-Filter).
    /// </summary>
    Task<IReadOnlyList<WmsPortalStatusCandidate>> ListStatusCandidatesAsync(
        Guid clientId,
        WmsPortalOrderFilter filter,
        WmsPortalOrderSort sort,
        bool descending,
        int limit,
        CancellationToken cancellationToken);

    /// <summary>Kundenartikel-Zeilen der Etappen in ihrer Folge, höchstens <paramref name="limit"/>.</summary>
    Task<IReadOnlyList<WmsPortalLineRow>> ListLinesAsync(IReadOnlyCollection<Guid> taskIds, int limit, CancellationToken cancellationToken);

    /// <summary>Anhänge aus dem Portal (Art 2) der Aufträge, höchstens <paramref name="limit"/>.</summary>
    Task<IReadOnlyList<WmsTaskDocumentInfo>> ListAttachmentsAsync(IReadOnlyCollection<Guid> orderIds, int limit, CancellationToken cancellationToken);

    /// <summary>Dateiname und SHA-256 der Anhänge aus dem Portal (Art 2) eines Auftrags, höchstens <paramref name="limit"/>.</summary>
    Task<IReadOnlyList<WmsPortalAttachmentKey>> ListAttachmentKeysAsync(Guid orderId, int limit, CancellationToken cancellationToken);

    /// <summary>Die nicht leeren Kostenstellen der Aufträge des Lagerkunden, ohne Doppel, sortiert (WR-P43).</summary>
    Task<IReadOnlyList<string>> ListCostCentersAsync(Guid clientId, int limit, CancellationToken cancellationToken);
}
