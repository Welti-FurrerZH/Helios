using Helios.Modules.Order.Domain.Orders;

namespace Helios.Modules.Order.Domain.PaperLists;

/// <summary>
/// Filter der Maske «Materialschein bearbeiten» (Entwurf Materialschein L-02, L-03). Beide Ansichten
/// zeigen nur Etappen mit mindestens einer Materialposition (Verkauf oder Miete ohne Lagermiete,
/// nicht gelöscht; MS-01, berichtigt F-Ms-13).
/// </summary>
/// <param name="ByLocation">
/// <c>false</c> = Ansicht Bereitstellen: Status genau 15 und Aufträge des Sachbearbeiters
/// <paramref name="ResponsibleUserId"/> (ohne Sachbearbeiter: nichts). <c>true</c> = Ansicht Standort:
/// jeder Status, alle Etappen des Bereichs <paramref name="SchedulingDepartmentId"/> (ohne Bereich:
/// nichts, berichtigt F-Ms-07).
/// </param>
/// <param name="SchedulingDepartmentId">Dispositionsbereich der Etappe (L-11); in der Ansicht Bereitstellen freiwillig.</param>
/// <param name="ResponsibleUserId">Sachbearbeiter des Auftrags; nur in der Ansicht Bereitstellen.</param>
/// <param name="DateFrom">Erster Tag («Datum von» der Etappe).</param>
/// <param name="DateTo">Letzter Tag, eingeschlossen.</param>
public sealed record MaterialSlipTaskCriteria(bool ByLocation, Guid? SchedulingDepartmentId, Guid? ResponsibleUserId, DateOnly DateFrom, DateOnly DateTo);

/// <summary>
/// Filter der Maske «Materialschein drucken» (L-07): Etappen des Tages mit mindestens einer
/// Materialposition im Status ab 15, mit <paramref name="PrintedOnly"/> («Kopie») ab 22.
/// </summary>
/// <param name="Date">Der Tag («Datum von» der Etappe).</param>
/// <param name="SchedulingDepartmentId">Dispositionsbereich der Etappe (L-11); <c>null</c> = alle, auch Etappen ohne Bereich.</param>
/// <param name="PrintedOnly">Nur Etappen mit einer Materialposition im Status ab 22.</param>
public sealed record DeliveryNoteTaskCriteria(DateOnly Date, Guid? SchedulingDepartmentId, bool PrintedOnly);

/// <summary>
/// Filter der Maske «Auftragsscheine drucken» (L-09, L-10): Etappen des Tages mit «In Disposition
/// anzeigen» im Statusfenster. Den Filter «Dossier aktiv» wendet der Aufrufer an (L-13).
/// </summary>
/// <param name="Date">Der Tag («Datum von» der Etappe).</param>
/// <param name="SchedulingDepartmentId">Dispositionsbereich der Etappe (L-11); <c>null</c> = alle.</param>
/// <param name="StatusFrom">Tiefster Status der Etappe.</param>
/// <param name="StatusTo">Höchster Status der Etappe.</param>
/// <param name="RequiresAssignment">Nur Etappen mit mindestens einer nicht gelöschten Zuteilung.</param>
public sealed record OrderSlipTaskCriteria(DateOnly Date, Guid? SchedulingDepartmentId, int StatusFrom, int StatusTo, bool RequiresAssignment);

/// <summary>Eine Etappe in einer der Listen, mit den Angaben ihres Auftrags.</summary>
/// <param name="TaskId">Id der Etappe.</param>
/// <param name="OrderId">Id des Auftrags.</param>
/// <param name="OrderNumber">Auftragsnummer.</param>
/// <param name="TaskNumber">Nummer der Etappe im Auftrag.</param>
/// <param name="TaskName">Beschreibung der Etappe.</param>
/// <param name="TaskStatus">Status der Etappe.</param>
/// <param name="DateFrom">«Datum von» der Etappe.</param>
/// <param name="DepotTimeFrom">Depot-Zeit von.</param>
/// <param name="LocationId">Standort des Bereichs (L-05).</param>
/// <param name="CustomerId">Debitor des Auftrags.</param>
/// <param name="CustomerAddressId">Auftragsadresse des Kunden.</param>
/// <param name="DossierId">Dossier des Auftrags.</param>
/// <param name="HasPrintedMaterial">
/// Mindestens eine Materialposition im Status ab 22 (L-08). Nur die Liste «Materialschein drucken»
/// ermittelt den Wert; die anderen Listen liefern <c>false</c>.
/// </param>
public sealed record PaperTaskRecord(
    Guid TaskId,
    Guid OrderId,
    int OrderNumber,
    int TaskNumber,
    string TaskName,
    int TaskStatus,
    DateOnly DateFrom,
    TimeOnly? DepotTimeFrom,
    Guid? LocationId,
    Guid? CustomerId,
    Guid? CustomerAddressId,
    Guid? DossierId,
    bool HasPrintedMaterial);

/// <summary>Eine Seite der Maske «Materialschein bearbeiten» mit der Anzahl aller Treffer.</summary>
/// <param name="Items">Die Zeilen der Seite.</param>
/// <param name="TotalCount">Anzahl aller Treffer.</param>
public sealed record PaperTaskPage(IReadOnlyList<PaperTaskRecord> Items, int TotalCount);

/// <summary>
/// Lesesicht der vier Masken rund um den Materialschein (Entwurf Materialschein 4.3, 8.3 Paket M2).
/// Liest ohne Verfolgung und ändert nichts; nur nicht gelöschte Etappen nicht gelöschter Aufträge des
/// Mandanten. Jede Abfrage ist über «Datum von» begrenzt (ein Tag bzw. höchstens 31 Tage).
/// </summary>
public interface IOrderPaperListReader
{
    /// <summary>L-02, L-03, L-06: eine Seite, sortiert nach Datum, Auftragsnummer, Etappennummer.</summary>
    Task<PaperTaskPage> ListMaterialSlipTasksAsync(MaterialSlipTaskCriteria criteria, int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>L-07, L-08: höchstens <paramref name="take"/> Zeilen, sortiert nach Datum, Auftragsnummer, Etappennummer.</summary>
    Task<IReadOnlyList<PaperTaskRecord>> ListDeliveryNoteTasksAsync(DeliveryNoteTaskCriteria criteria, int take, CancellationToken cancellationToken = default);

    /// <summary>L-09, L-10: höchstens <paramref name="take"/> Zeilen, sortiert nach Datum absteigend, Depot-Zeit (ohne Zeit zuletzt), Auftragsnummer, Etappennummer.</summary>
    Task<IReadOnlyList<PaperTaskRecord>> ListOrderSlipTasksAsync(OrderSlipTaskCriteria criteria, int take, CancellationToken cancellationToken = default);
}

/// <summary>
/// Lädt die Etappen eines Sammelbefehls (Speichern der Maske «Materialschein bearbeiten», Sammeldruck)
/// in einem Zugriff zum Ändern. <c>IOrderTaskRepository.ListByIdsAsync</c> liest ohne Verfolgung und
/// taugt dafür nicht; je Etappe ein <c>GetByIdAsync</c> wären bis zu 500 Zugriffe.
/// </summary>
public interface IOrderPaperTaskStore
{
    /// <summary>
    /// Die nicht gelöschten Etappen des Mandanten mit diesen Ids, verfolgt; unbekannte fehlen. Die
    /// Reihenfolge ist nicht festgelegt.
    /// </summary>
    /// <param name="taskIds">Die Ids; der Aufrufer begrenzt die Anzahl (höchstens 500).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyList<OrderTask>> ListForUpdateAsync(IReadOnlyCollection<OrderTaskId> taskIds, CancellationToken cancellationToken = default);
}
