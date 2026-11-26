using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Domain.Orders;

/// <summary>Zugriff auf Etappen. Nur Zeilen des aktuellen Mandanten, nur nicht gelöschte.</summary>
public interface IOrderTaskRepository : IRepository<OrderTask, OrderTaskId>
{
    /// <summary>Die Etappen eines Auftrags nach «Datum von», dann Nummer (Original: <c>ORDER BY dtmDateFrom</c>); zum Ändern verfolgt.</summary>
    Task<IReadOnlyList<OrderTask>> ListByOrderAsync(OrderEntryId orderId, CancellationToken cancellationToken = default);

    /// <summary>Die Etappen mehrerer Aufträge in einer Abfrage, nach Auftrag, «Datum von» und Nummer; nur zum Lesen.</summary>
    Task<IReadOnlyList<OrderTask>> ListByOrdersAsync(IReadOnlyCollection<OrderEntryId> orderIds, CancellationToken cancellationToken = default);

    /// <summary>Die nächste Nummer einer Etappe im Auftrag: höchste der nicht gelöschten + 1, sonst 1 (<c>X:73</c>).</summary>
    Task<int> NextNumberAsync(OrderEntryId orderId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Etappen, deren Zeitraum («Datum von» bis «Datum bis», ohne «Datum bis» nur der eine Tag) den
    /// Zeitraum <paramref name="from"/> bis <paramref name="to"/> schneidet, auf Wunsch nur eines
    /// Dispositionsbereichs; nach «Datum von», Auftrag und Nummer; nur zum Lesen.
    /// </summary>
    Task<IReadOnlyList<OrderTask>> ListByDateAsync(
        DateOnly from,
        DateOnly to,
        Guid? schedulingDepartmentId,
        CancellationToken cancellationToken = default);

    /// <summary>Anzahl nicht gelöschter Etappen je Auftrag; Aufträge ohne Etappe fehlen im Ergebnis.</summary>
    Task<IReadOnlyDictionary<OrderEntryId, int>> CountByOrdersAsync(
        IReadOnlyCollection<OrderEntryId> orderIds,
        CancellationToken cancellationToken = default);

    // ---- Tafel der Disposition (Entwurf Disposition 6.2) --------------------------------------
    // Mit Vorgabe-Umsetzung, damit bestehende Umsetzungen der Schnittstelle gültig bleiben; der
    // Datenzugriff (OrderTaskRepository) setzt alle drei um.

    /// <summary>Die nicht gelöschten Etappen mit diesen Ids in einer Abfrage; unbekannte fehlen; nur zum Lesen (G-2).</summary>
    Task<IReadOnlyList<OrderTask>> ListByIdsAsync(IReadOnlyCollection<OrderTaskId> ids, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("ListByIdsAsync ist in dieser Umsetzung nicht vorhanden.");

    /// <summary>
    /// Etappen ohne Zeit für die Liste «Überlappender Auftrag» (G-3): «In Disposition anzeigen»,
    /// «Datum von» ≤ <paramref name="upTo"/>, Status unter 25, weder Depot- noch Kundenzeit «von»;
    /// auf Wunsch nur eines Dispositionsbereichs; älteste zuerst (Datum, Auftrag, Nummer), höchstens
    /// <paramref name="take"/> Zeilen; nur zum Lesen. Die Abfrage läuft über den Index
    /// (Dispositionsbereich, «Datum von») und endet nach <paramref name="take"/> Treffern.
    /// </summary>
    Task<IReadOnlyList<OrderTask>> ListUntimedAsync(
        DateOnly upTo,
        Guid? schedulingDepartmentId,
        int take,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("ListUntimedAsync ist in dieser Umsetzung nicht vorhanden.");

    /// <summary>
    /// Wechselt die Versionsmarke der Etappe beim Speichern, auch wenn sich keines ihrer Felder
    /// geändert hat (G-6): Zuteilungen gehören fachlich zur Etappe, und die Tafel der Disposition
    /// speichert mit der Marke der Etappe. <c>Update</c> allein schreibt eine verfolgte, unveränderte
    /// Zeile nicht.
    /// </summary>
    void Touch(OrderTask entity) => Update(entity);
}

/// <summary>Zugriff auf Positionen. Nur Zeilen des aktuellen Mandanten, nur nicht gelöschte.</summary>
public interface IOrderPositionRepository : IRepository<OrderPosition, OrderPositionId>
{
    /// <summary>Alle Positionen eines Auftrags nach Etappe und Reihenfolge der Erfassung; zum Ändern verfolgt (Neuberechnung).</summary>
    Task<IReadOnlyList<OrderPosition>> ListByOrderAsync(OrderEntryId orderId, CancellationToken cancellationToken = default);

    /// <summary>Die Positionen einer Etappe nach Reihenfolge der Erfassung; zum Ändern verfolgt.</summary>
    Task<IReadOnlyList<OrderPosition>> ListByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default);

    /// <summary>Die Positionen mit dieser Rechnung; zum Ändern verfolgt (<c>ResetInvoiced</c>).</summary>
    Task<IReadOnlyList<OrderPosition>> ListByInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken = default);

    /// <summary>Die nächste Reihenfolge der Erfassung in einer Etappe: höchste + 1 (auch gelöschter), sonst 1.</summary>
    Task<int> NextSequenceAsync(OrderTaskId taskId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Die nicht gelöschten Positionen mehrerer Etappen mit dieser Art der Artikelgruppe in einer
    /// Abfrage, nach Etappe und Reihenfolge der Erfassung; nur zum Lesen (Entwurf Disposition 6.2,
    /// G-2: Dienstleistungs-Positionen für den Bedarf der Tafel). Mit Vorgabe-Umsetzung, damit
    /// bestehende Umsetzungen der Schnittstelle gültig bleiben.
    /// </summary>
    Task<IReadOnlyList<OrderPosition>> ListByTasksAsync(
        IReadOnlyCollection<OrderTaskId> taskIds,
        int groupTypeNumber,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("ListByTasksAsync ist in dieser Umsetzung nicht vorhanden.");
}

/// <summary>Zugriff auf Adressen der Etappen. Nur Zeilen des aktuellen Mandanten, nur nicht gelöschte.</summary>
public interface IOrderTaskAddressRepository : IRepository<OrderTaskAddress, OrderTaskAddressId>
{
    /// <summary>Die Adressen einer Etappe nach Reihenfolge (Original: <c>ORDER BY intSort</c>); zum Ändern verfolgt.</summary>
    Task<IReadOnlyList<OrderTaskAddress>> ListByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default);

    /// <summary>Die Adressen mehrerer Etappen in einer Abfrage, nach Etappe und Reihenfolge; nur zum Lesen.</summary>
    Task<IReadOnlyList<OrderTaskAddress>> ListByTasksAsync(IReadOnlyCollection<OrderTaskId> taskIds, CancellationToken cancellationToken = default);

    /// <summary>Die Reihenfolge einer neuen Adresse: höchste der nicht gelöschten + 1, sonst 1 (Original: Anzahl + 1, <c>X:202</c>).</summary>
    Task<int> NextSortOrderAsync(OrderTaskId taskId, CancellationToken cancellationToken = default);
}

/// <summary>Zugriff auf den Bedarf der Etappen. Nur Zeilen des aktuellen Mandanten, nur nicht gelöschte.</summary>
public interface IOrderTaskRequirementRepository : IRepository<OrderTaskRequirement, OrderTaskRequirementId>
{
    /// <summary>Der Bedarf einer Etappe in der Reihenfolge der Erfassung; zum Ändern verfolgt.</summary>
    Task<IReadOnlyList<OrderTaskRequirement>> ListByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default);

    /// <summary>Der Bedarf mehrerer Etappen in einer Abfrage; nur zum Lesen.</summary>
    Task<IReadOnlyList<OrderTaskRequirement>> ListByTasksAsync(IReadOnlyCollection<OrderTaskId> taskIds, CancellationToken cancellationToken = default);

    /// <summary>Anzahl Bedarfe einer Etappe (R-35: «In Disposition anzeigen» verlangt mindestens einen).</summary>
    Task<int> CountByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default);
}

/// <summary>Zugriff auf Zuteilungen von Ressourcen. Nur Zeilen des aktuellen Mandanten, nur nicht gelöschte.</summary>
public interface IOrderTaskAssignmentRepository : IRepository<OrderTaskAssignment, OrderTaskAssignmentId>
{
    /// <summary>Die Zuteilungen einer Etappe in der Reihenfolge der Erfassung; zum Ändern verfolgt.</summary>
    Task<IReadOnlyList<OrderTaskAssignment>> ListByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default);

    /// <summary>Die Zuteilungen mehrerer Etappen in einer Abfrage; nur zum Lesen.</summary>
    Task<IReadOnlyList<OrderTaskAssignment>> ListByTasksAsync(IReadOnlyCollection<OrderTaskId> taskIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Belegte Ressourcen: Zuteilungen (Wunsch oder disponiert), deren Zeitraum den Zeitraum
    /// <paramref name="from"/> bis <paramref name="to"/> schneidet, auf Wunsch nur einer Art
    /// (<see cref="OrderResourceKinds"/>); nur zum Lesen. Das Zeitfenster am Tag prüft der Aufrufer.
    /// </summary>
    Task<IReadOnlyList<OrderTaskAssignment>> ListBusyAsync(
        DateOnly from,
        DateOnly to,
        int? resourceKind,
        CancellationToken cancellationToken = default);
}

/// <summary>Zugriff auf Verkehrsträger samt Kalkulationszeilen. Nur Zeilen des aktuellen Mandanten, nur nicht gelöschte.</summary>
public interface IOrderCarrierRepository : IRepository<OrderCarrier, OrderCarrierId>
{
    /// <summary>Die Verkehrsträger eines Auftrags nach Reihenfolge; zum Ändern verfolgt.</summary>
    Task<IReadOnlyList<OrderCarrier>> ListByOrderAsync(OrderEntryId orderId, CancellationToken cancellationToken = default);
}

/// <summary>Zugriff auf Schadenfälle samt Journal. Nur Zeilen des aktuellen Mandanten, nur nicht gelöschte.</summary>
public interface IOrderClaimRepository : IRepository<OrderClaim, OrderClaimId>
{
    /// <summary>Die Schadenfälle eines Auftrags in der Reihenfolge der Erfassung; zum Ändern verfolgt.</summary>
    Task<IReadOnlyList<OrderClaim>> ListByOrderAsync(OrderEntryId orderId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Zugriff auf die Summen der Aufträge; Schlüssel ist die Id des Auftrags. Nur Zeilen des aktuellen
/// Mandanten, nur nicht gelöschte.
/// </summary>
public interface IOrderTotalsRepository : IRepository<OrderTotals, OrderEntryId>
{
    /// <summary>Die Summen mehrerer Aufträge in einer Abfrage; Aufträge ohne Summenzeile fehlen; nur zum Lesen.</summary>
    Task<IReadOnlyList<OrderTotals>> ListByOrdersAsync(IReadOnlyCollection<OrderEntryId> orderIds, CancellationToken cancellationToken = default);
}

/// <summary>
/// Vergibt Auftragsnummern aus dem Zähler je Bereichsnummer (Tabelle
/// <c>orders.order_number_counters</c>; Entwurf Auftrag 3.10; Vertrag 5, V-06).
/// </summary>
public interface IOrderNumberAllocator
{
    /// <summary>
    /// Liefert die nächste Nummer im Block des Bereichs
    /// <c>[Nummer × 100'000 + 1, (Nummer + 1) × 100'000 − 1]</c>: das Grössere aus «Zähler + 1» und
    /// «höchste vorhandene Nummer im Block + 1» (auch gelöschter Aufträge), mindestens
    /// <c>Nummer × 100'000 + 1</c>. Bereiche mit gleicher Nummer teilen den Zähler. Jeder Aufruf liefert
    /// eine andere Nummer, auch bei gleichzeitigen Aufrufen; scheitert das Speichern danach, bleibt die
    /// Nummer unbenutzt.
    /// </summary>
    /// <param name="departmentNumber">
    /// Nummer des Bereichs (nicht das Kürzel), 0 bis <see cref="Calculation.OrderNumbering.MaxDepartmentNumber"/>.
    /// </param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    /// <exception cref="Helios.Shared.Domain.Exceptions.BusinessRuleViolationException">
    /// Regel <see cref="Calculation.OrderNumbering.BlockExhaustedRule"/>, wenn der Block voll ist (F-11:
    /// das Original liefe in den Block des nächsten Bereichs);
    /// <see cref="Calculation.OrderNumbering.DepartmentNumberOutOfRangeRule"/> bei einer ungültigen
    /// Bereichsnummer.
    /// </exception>
    Task<int> NextAsync(int departmentNumber, CancellationToken cancellationToken = default);
}
