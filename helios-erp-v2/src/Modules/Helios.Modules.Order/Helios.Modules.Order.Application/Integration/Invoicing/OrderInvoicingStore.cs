using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;

namespace Helios.Modules.Order.Application.Integration.Invoicing;

/// <summary>
/// Datenzugriff der Angebote des Auftrags an die Rechnung (Entwurf Rechnung 6.4; Auftrag «Welle 7»).
/// Jede Abfrage ist auf ein Dossier, einen Beleg oder höchstens 200 Ids begrenzt und läuft über einen
/// vorhandenen Index (Dossier des Auftrags, Auftrag bzw. Etappe der Position, Rechnung der Position
/// und der Ist-Zeile, Etappe der Rückmeldung). Nur Zeilen des aktuellen Mandanten, nur nicht
/// gelöschte, wo nichts anderes steht.
/// </summary>
/// <remarks>
/// Die Methoden «Load…» liefern verfolgte Zeilen in einer Abfrage: Ihre Änderungen speichert die
/// Klammer des Befehls. Alle übrigen lesen ohne Verfolgung und ändern nichts.
/// </remarks>
public interface IOrderInvoicingStore
{
    /// <summary>
    /// Je Etappe und Art der Position eine Zeile für die Liste «Auftrag» der Rechnung (R-10): Etappen
    /// der nicht gelöschten Aufträge des Dossiers – mit <paramref name="orderId"/> nur dieses Auftrags
    /// und seiner direkten Unteraufträge – mit mindestens einer fakturierbaren Position (R-11) oder
    /// einer Position auf <paramref name="forInvoiceId"/>; nach Auftragsnummer und Etappennummer.
    /// </summary>
    Task<IReadOnlyList<BillableTaskRow>> ListBillableTaskRowsAsync(
        Guid dossierId,
        Guid? orderId,
        Guid? forInvoiceId,
        BillingThresholds thresholds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Die fakturierbaren Positionen (R-11) dieser Etappen und die bereits an
    /// <paramref name="forInvoiceId"/> hängenden, mit Auftrag und Etappe; nach Auftragsnummer,
    /// Etappennummer und Reihenfolge der Erfassung.
    /// </summary>
    Task<IReadOnlyList<BillablePositionRow>> ListBillablePositionsAsync(
        IReadOnlyCollection<Guid> taskIds,
        Guid? forInvoiceId,
        BillingThresholds thresholds,
        CancellationToken cancellationToken = default);

    /// <summary>Die Aufträge mit diesen Ids, auch gelöschte (Vertrag K-4); unbekannte fehlen.</summary>
    Task<IReadOnlyList<OrderEntry>> ListOrdersIncludingDeletedAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Die verschiedenen Rechnungen, an denen Positionen im Status 35 hängen (Entwurf Rechnung 5.10);
    /// mit <paramref name="modifiedBefore"/> nur Positionen, die seither nicht geändert wurden
    /// (Schonfrist für einen Entwurf, der gerade gespeichert wird).
    /// </summary>
    Task<IReadOnlyList<Guid>> ListDraftInvoiceIdsAsync(DateTimeOffset? modifiedBefore = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Je Etappe das Dossier ihres Auftrags (leer, wenn der Auftrag keines trägt); unbekannte und
    /// gelöschte Etappen und Etappen gelöschter Aufträge fehlen.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, Guid?>> ListTaskDossiersAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Je Position das Dossier ihres Auftrags (leer, wenn der Auftrag keines trägt); unbekannte und
    /// gelöschte Positionen und Positionen gelöschter Aufträge fehlen.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, Guid?>> ListPositionDossiersAsync(IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Je Auftrag der höchste Status 35 bis 45 seiner Positionen (R-73), ohne die Positionen an
    /// <paramref name="exceptInvoiceId"/> und ohne <paramref name="exceptPositionIds"/> (deren neuen
    /// Stand kennt der Aufrufer). Aufträge ohne solche Position fehlen im Ergebnis.
    /// </summary>
    Task<IReadOnlyDictionary<OrderEntryId, int>> MaxInvoiceStatusByOrderAsync(
        IReadOnlyCollection<OrderEntryId> orderIds,
        Guid? exceptInvoiceId,
        IReadOnlyCollection<OrderPositionId> exceptPositionIds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Rückgemeldete Stunden und Kilometer je Etappe, Funktion und Art der Ressource: nur Ist-Zeilen
    /// ohne Rechnungsbezug und solche an <paramref name="forInvoiceId"/>; in der Datenbank summiert.
    /// </summary>
    Task<IReadOnlyList<ReportedHoursRow>> ListReportedHoursAsync(
        IReadOnlyCollection<Guid> taskIds,
        Guid? forInvoiceId,
        CancellationToken cancellationToken = default);

    /// <summary>Die Positionen mit diesen Ids in einer Abfrage; unbekannte und gelöschte fehlen; verfolgt.</summary>
    Task<IReadOnlyList<OrderPosition>> LoadPositionsAsync(IReadOnlyCollection<Guid> positionIds, CancellationToken cancellationToken = default);

    /// <summary>Die Positionen mit dieser Rechnung; verfolgt.</summary>
    Task<IReadOnlyList<OrderPosition>> LoadPositionsByInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken = default);

    /// <summary>Die Positionen mit dieser Rechnung, nur Id, Etappe, Status und letzte Änderung; ohne Verfolgung.</summary>
    Task<IReadOnlyList<InvoicePositionLinkDto>> ListPositionLinksByInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken = default);

    /// <summary>Etappe und Funktion der Ist-Zeilen an dieser Rechnung, je Paar einmal; ohne Verfolgung.</summary>
    Task<IReadOnlyList<ReportedFunctionRef>> ListInvoicedFunctionsAsync(Guid invoiceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Wie <see cref="ListInvoicedFunctionsAsync(Guid, CancellationToken)"/>, aber ohne die Paare, von
    /// denen eine Ist-Zeile an der Rechnung seit <paramref name="modifiedBefore"/> geändert wurde
    /// (Schonfrist; nie geänderte zählen als alt).
    /// </summary>
    Task<IReadOnlyList<ReportedFunctionRef>> ListInvoicedFunctionsAsync(Guid invoiceId, DateTimeOffset modifiedBefore, CancellationToken cancellationToken = default);

    /// <summary>
    /// Verschiedene Rechnungen der Ist-Zeilen von Rückmeldungen im Status 35; mit <paramref name="modifiedBefore"/>
    /// nur Rechnungen, deren Ist-Zeilen alle vorher zuletzt geändert wurden (nie geänderte zählen als alt).
    /// </summary>
    Task<IReadOnlyList<Guid>> ListDraftReportInvoiceIdsAsync(DateTimeOffset? modifiedBefore = null, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Guid>>([]);

    /// <summary>Etappe und Funktion der Ist-Zeilen dieser Etappen an einer anderen Rechnung als <paramref name="exceptInvoiceId"/>, je Paar einmal; ohne Verfolgung.</summary>
    Task<IReadOnlyList<ReportedFunctionRef>> ListTakenFunctionsAsync(
        IReadOnlyCollection<Guid> taskIds,
        Guid? exceptInvoiceId,
        CancellationToken cancellationToken = default);

    /// <summary>Die Positionen dieser Etappen mit Status bis 34 (ohne zählenden Rechnungsbezug, R-11); verfolgt.</summary>
    Task<IReadOnlyList<OrderPosition>> LoadOpenPositionsByTasksAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken = default);

    /// <summary>Die Aufträge mit diesen Ids in einer Abfrage; verfolgt.</summary>
    Task<IReadOnlyList<OrderEntry>> LoadOrdersAsync(IReadOnlyCollection<OrderEntryId> orderIds, CancellationToken cancellationToken = default);

    /// <summary>Die Rückmeldungen dieser Etappen samt Ist-Zeilen; verfolgt.</summary>
    Task<IReadOnlyList<OrderTaskReport>> LoadReportsByTasksAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken = default);

    /// <summary>Die Rückmeldungen mit mindestens einer Ist-Zeile an dieser Rechnung, samt Ist-Zeilen; verfolgt.</summary>
    Task<IReadOnlyList<OrderTaskReport>> LoadReportsByInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken = default);
}

/// <summary>Etappe mit einer Art ihrer Positionen (R-10, R-13); je Etappe mehrere Zeilen.</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="OrderNumber">Auftragsnummer.</param>
/// <param name="TaskNumber">Nummer der Etappe im Auftrag.</param>
/// <param name="DateFrom">«Datum von» der Etappe.</param>
/// <param name="GroupTypeNumber">Art der Artikelgruppe der Positionen dieser Zeile.</param>
/// <param name="IsWarehouseRent">Kennzeichen «Lagermiete» der Positionen dieser Zeile.</param>
/// <param name="IsOnThisInvoice">Die Positionen dieser Zeile hängen an der Rechnung der Abfrage.</param>
public sealed record BillableTaskRow(
    Guid TaskId,
    Guid OrderId,
    int OrderNumber,
    int TaskNumber,
    DateOnly DateFrom,
    int GroupTypeNumber,
    bool IsWarehouseRent,
    bool IsOnThisInvoice);

/// <summary>Position mit Auftragsnummer und Etappe; die Position ist nur zum Lesen geladen.</summary>
public sealed record BillablePositionRow(OrderPosition Position, int OrderNumber, int TaskNumber, DateOnly TaskDateFrom);

/// <summary>Summe der Ist-Zeilen einer Etappe je Funktion und Art der Ressource.</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="FunctionId">Funktion der Ist-Zeilen; leer, wenn keine erfasst ist.</param>
/// <param name="ResourceKind">Art der Ressource (<see cref="OrderResourceKinds"/>).</param>
/// <param name="RowCount">Anzahl Ist-Zeilen.</param>
/// <param name="Hours">Summe der Stunden.</param>
/// <param name="Kilometres">Summe der Kilometer.</param>
public sealed record ReportedHoursRow(Guid TaskId, Guid? FunctionId, int ResourceKind, int RowCount, decimal Hours, decimal Kilometres);
