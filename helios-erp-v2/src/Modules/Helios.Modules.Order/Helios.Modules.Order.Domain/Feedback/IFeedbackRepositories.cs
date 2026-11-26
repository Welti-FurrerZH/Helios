using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Domain.Feedback;

/// <summary>
/// Zugriff auf die Rückmeldungen der Etappen samt Ist-Zeilen. Nur Zeilen des aktuellen Mandanten,
/// nur nicht gelöschte.
/// </summary>
public interface IOrderTaskReportRepository : IRepository<OrderTaskReport, OrderTaskReportId>
{
    /// <summary>Die Rückmeldung einer Etappe mit ihren Ist-Zeilen; zum Ändern verfolgt.</summary>
    Task<OrderTaskReport?> FindByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default);

    /// <summary>Alle Rückmeldungen eines Auftrags mit ihren Ist-Zeilen; nur zum Lesen.</summary>
    Task<IReadOnlyList<OrderTaskReport>> ListByOrderAsync(OrderEntryId orderId, CancellationToken cancellationToken = default);
}

/// <summary>Zugriff auf Amortisationszeilen. Nur Zeilen des aktuellen Mandanten, nur nicht gelöschte.</summary>
public interface IOrderPositionReportRepository : IRepository<OrderPositionReport, OrderPositionReportId>
{
    /// <summary>Die Amortisationszeile einer Position (höchstens eine); zum Ändern verfolgt.</summary>
    Task<OrderPositionReport?> FindByPositionAsync(OrderPositionId positionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Die gespeicherten Amortisationszeilen eines Dossiers und/oder Auftrags, auf Wunsch einer Etappe
    /// (RF-05; auch Zusatzpositionen und Artikel mit Lagermiete), nach Auftragsnummer, Etappennummer
    /// und Artikeltext (RF-06); höchstens <paramref name="take"/> Zeilen; zum Ändern verfolgt. Ohne
    /// Dossier und ohne Auftrag ist die Liste leer (RF-01).
    /// </summary>
    Task<IReadOnlyList<OrderPositionReport>> ListAsync(FeedbackPositionCriteria criteria, int take, CancellationToken cancellationToken = default);
}

/// <summary>Lesesicht über Auftrag, Etappe und Position für die Rückmeldung; ändert nichts.</summary>
public interface IOrderFeedbackReader
{
    /// <summary>Der Auftrag mit dieser Nummer; nur zum Lesen (zum Ändern über <see cref="IOrderEntryRepository"/> laden).</summary>
    Task<OrderEntry?> FindOrderByNumberAsync(int orderNumber, CancellationToken cancellationToken = default);

    /// <summary>
    /// Etappen nach Statusfenster (RF-20), Auftragsnummer, Dossier und Datum (RF-21), über alle
    /// Bereiche (RF-22), sortiert nach Auftragsnummer und Etappennummer (RF-23); auf dem Server
    /// geblättert.
    /// </summary>
    /// <remarks>
    /// Datum: «von» und «bis» → «Datum von» der Etappe ≥ von und «Datum bis» der Etappe ≤ bis (ohne
    /// «Datum bis» erfüllt); nur «von» → «Datum von» der Etappe = dieser Tag; nur «bis» → «Datum von»
    /// der Etappe ≤ bis (berichtigt F-Rm-09: Im Original scheitert diese Suche).
    /// </remarks>
    Task<FeedbackTaskPage> SearchTasksAsync(FeedbackTaskCriteria criteria, int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Vorschlagszeilen der Amortisation (RF-02): Positionen der Arten 1 und 3 ohne Lagermiete und
    /// ohne Amortisationszeile, mit Auftrag und Etappe; nach Auftragsnummer, Etappennummer und
    /// Artikeltext (RF-06); höchstens <paramref name="take"/> Zeilen. Ohne Dossier und ohne Auftrag
    /// ist die Liste leer (RF-01).
    /// </summary>
    Task<IReadOnlyList<FeedbackPositionRow>> ListMaterialPositionsAsync(FeedbackPositionCriteria criteria, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Die Zeilen des Drucks «Amortisation Packmaterial» (RF-12): gespeicherte Amortisationszeilen
    /// der Arten 1 und 3 ohne Lagermiete, deren Etappe im Zeitraum beginnt, auf Wunsch nach Bereich
    /// des Auftrags, Dossier, Auftrag und Etappe; nach Auftragsnummer, Etappennummer und Artikeltext;
    /// höchstens <paramref name="take"/> Zeilen.
    /// </summary>
    Task<IReadOnlyList<AmortizationLine>> ListAmortizationLinesAsync(AmortizationFilter filter, int take, CancellationToken cancellationToken = default);
}

/// <summary>Suche nach Etappen für den Reiter «Arbeitszeiten» (RF-20, RF-21).</summary>
/// <param name="StatusFrom">Kleinster Status der Etappe (<see cref="FeedbackStatusWindow.For"/>).</param>
/// <param name="StatusTo">Grösster Status der Etappe.</param>
/// <param name="OrderNumber">Auftragsnummer, genau.</param>
/// <param name="DossierId">Dossier des Auftrags.</param>
/// <param name="DateFrom">Datum von.</param>
/// <param name="DateTo">Datum bis.</param>
public sealed record FeedbackTaskCriteria(int StatusFrom, int StatusTo, int? OrderNumber, Guid? DossierId, DateOnly? DateFrom, DateOnly? DateTo);

/// <summary>Treffer der Suche nach Etappen (RF-23). Zeit = Kunden-Zeit der Etappe.</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="TaskNumber">Nummer der Etappe im Auftrag.</param>
/// <param name="TaskStatus">Status der Etappe.</param>
/// <param name="DateFrom">Datum von der Etappe.</param>
/// <param name="DateTo">Datum bis der Etappe.</param>
/// <param name="TimeFrom">Kunden-Zeit von.</param>
/// <param name="TimeTo">Kunden-Zeit bis.</param>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="OrderNumber">Auftragsnummer.</param>
/// <param name="SourceOrderNumber">Nummer des Referenzauftrags («Referenz Auftrags-Nr.»).</param>
/// <param name="CustomerId">Kunde des Auftrags.</param>
/// <param name="DossierId">Dossier des Auftrags.</param>
/// <param name="HasReport">Die Etappe hat eine (nicht gelöschte) Rückmeldung.</param>
public sealed record FeedbackTaskRow(
    Guid TaskId,
    int TaskNumber,
    int TaskStatus,
    DateOnly DateFrom,
    DateOnly? DateTo,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo,
    Guid OrderId,
    int OrderNumber,
    int? SourceOrderNumber,
    Guid? CustomerId,
    Guid? DossierId,
    bool HasReport);

/// <summary>Eine Seite der Suche nach Etappen mit der Gesamtzahl der Treffer.</summary>
public sealed record FeedbackTaskPage(IReadOnlyList<FeedbackTaskRow> Items, int TotalCount);

/// <summary>
/// Auswahl des Reiters «Auftragsdetail»: Dossier und/oder Auftrag; die Etappe wirkt nur zusammen mit
/// dem Auftrag (RF-01).
/// </summary>
public sealed record FeedbackPositionCriteria(Guid? DossierId, Guid? OrderId, Guid? TaskId);

/// <summary>
/// Position der Arten 1 und 3 ohne Lagermiete und ohne Amortisationszeile, mit Auftrag und Etappe
/// (RF-02). Die Position ist nur zum Lesen geladen.
/// </summary>
public sealed record FeedbackPositionRow(OrderPosition Position, int OrderNumber, int TaskNumber, DateOnly TaskDateFrom);

/// <summary>
/// Filter des Drucks «Amortisation Packmaterial» (RF-12): «Datum von» der Etappe im Zeitraum, Bereich
/// des Auftrags, Dossier, Auftrag, Etappe.
/// </summary>
public sealed record AmortizationFilter(Guid? DepartmentId, DateOnly DateFrom, DateOnly DateTo, Guid? DossierId, Guid? OrderId, Guid? TaskId);
