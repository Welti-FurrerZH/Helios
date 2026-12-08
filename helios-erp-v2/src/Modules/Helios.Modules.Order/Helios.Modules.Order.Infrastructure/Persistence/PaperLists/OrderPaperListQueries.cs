using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Domain.PaperLists;

namespace Helios.Modules.Order.Infrastructure.Persistence.PaperLists;

/// <summary>
/// Die Abfragen der Lesesicht <see cref="OrderPaperListReader"/> als reine Verknüpfung von Quellen
/// (Entwurf Materialschein 4.3): Dieselben Ausdrücke laufen gegen die Datenbank und, in den Tests,
/// gegen Listen im Speicher. Die Quellen liefern nur nicht gelöschte Zeilen des Mandanten (in der
/// Datenbank über die Filter des Modells).
/// </summary>
/// <remarks>
/// Jede Abfrage ist über <c>order_tasks.date_from</c> begrenzt (ein Tag oder höchstens 31 Tage) und
/// nutzt die Indizes <c>(tenant_id, date_from)</c> bzw. <c>(scheduling_department_id, date_from)</c>;
/// Material und Zuteilung sind <c>EXISTS</c> über <c>order_positions (task_id)</c> und
/// <c>order_task_assignments (task_id)</c>, der Auftrag hängt über den Primärschlüssel daran.
/// </remarks>
internal static class OrderPaperListQueries
{
    /// <summary>
    /// Hat die Abfrage der Maske «Materialschein bearbeiten» einen Rahmen? Die Ansicht Standort braucht
    /// den Bereich (berichtigt F-Ms-07), die Ansicht Bereitstellen den Sachbearbeiter, und der Zeitraum
    /// darf nicht leer sein. Ohne Rahmen liefert die Lesesicht nichts, statt alles zu lesen.
    /// </summary>
    public static bool HasScope(MaterialSlipTaskCriteria criteria) =>
        criteria.DateTo >= criteria.DateFrom
        && (criteria.ByLocation ? Id(criteria.SchedulingDepartmentId) is not null : Id(criteria.ResponsibleUserId) is not null);

    /// <summary>Eine gesetzte Id; die leere Id gilt als «keine».</summary>
    public static Guid? Id(Guid? value) => value is { } id && id != Guid.Empty ? id : null;

    /// <summary>
    /// L-02, L-03 (MS-01, berichtigt F-Ms-13): die Etappen der Maske «Materialschein bearbeiten»,
    /// unsortiert. Der Aufrufer prüft vorher <see cref="HasScope"/>.
    /// </summary>
    public static IQueryable<Match> MaterialSlipMatches(
        IQueryable<OrderTask> tasks,
        IQueryable<OrderEntry> orders,
        IQueryable<OrderPosition> positions,
        MaterialSlipTaskCriteria criteria)
    {
        var dateFrom = criteria.DateFrom;
        var dateTo = criteria.DateTo;
        var query =
            from task in tasks
            join order in orders on task.OrderId equals order.Id
            where task.DateFrom >= dateFrom && task.DateFrom <= dateTo
                && positions.Any(position => position.TaskId == task.Id
                    && (position.GroupTypeNumber == AmortizationRules.SaleGroupType || position.GroupTypeNumber == AmortizationRules.RentGroupType)
                    && !position.IsWarehouseRent)
            select new Match { Task = task, Order = order };

        if (Id(criteria.SchedulingDepartmentId) is { } departmentId)
        {
            query = query.Where(match => match.Task.SchedulingDepartmentId == departmentId);
        }

        if (!criteria.ByLocation)
        {
            // L-02: genau «erfasst», nur die Aufträge des Sachbearbeiters (nie «ohne Sachbearbeiter»).
            var responsibleUserId = Id(criteria.ResponsibleUserId) ?? Guid.Empty;
            query = query.Where(match => match.Task.Status == OrderStatusRules.Captured && match.Order.ResponsibleUserId == responsibleUserId);
        }

        return query;
    }

    /// <summary>L-06: eine Seite nach Datum, Auftragsnummer, Etappennummer.</summary>
    public static IQueryable<Row> MaterialSlipPage(IQueryable<Match> matches, int skip, int take) =>
        Rows(
            matches
                .OrderBy(match => match.Task.DateFrom)
                .ThenBy(match => match.Order.Number)
                .ThenBy(match => match.Task.Number)
                .ThenBy(match => match.Task.Id)
                .Skip(skip)
                .Take(take));

    /// <summary>
    /// L-07, L-08: die Etappen des Tages mit einer Materialposition ab Status 15 (mit «Kopie» ab 22),
    /// nach Datum, Auftragsnummer, Etappennummer; «gedruckt» = eine Materialposition ab 22.
    /// </summary>
    public static IQueryable<Row> DeliveryNoteRows(
        IQueryable<OrderTask> tasks,
        IQueryable<OrderEntry> orders,
        IQueryable<OrderPosition> positions,
        DeliveryNoteTaskCriteria criteria,
        int take)
    {
        var date = criteria.Date;
        var minimum = criteria.PrintedOnly ? OrderStatusRules.DeliverySlipPrinted : OrderStatusRules.Captured;
        var query =
            from task in tasks
            join order in orders on task.OrderId equals order.Id
            where task.DateFrom == date
                && positions.Any(position => position.TaskId == task.Id
                    && (position.GroupTypeNumber == AmortizationRules.SaleGroupType || position.GroupTypeNumber == AmortizationRules.RentGroupType)
                    && !position.IsWarehouseRent
                    && position.Status >= minimum)
            select new Match { Task = task, Order = order };

        if (Id(criteria.SchedulingDepartmentId) is { } departmentId)
        {
            query = query.Where(match => match.Task.SchedulingDepartmentId == departmentId);
        }

        return query
            .OrderBy(match => match.Task.DateFrom)
            .ThenBy(match => match.Order.Number)
            .ThenBy(match => match.Task.Number)
            .ThenBy(match => match.Task.Id)
            .Take(take)
            .Select(match => new Row
            {
                TaskId = match.Task.Id,
                OrderId = match.Order.Id,
                OrderNumber = match.Order.Number,
                TaskNumber = match.Task.Number,
                TaskName = match.Task.Name,
                TaskStatus = match.Task.Status,
                DateFrom = match.Task.DateFrom,
                DepotTimeFrom = match.Task.DepotTimeFrom,
                LocationId = match.Task.LocationId,
                CustomerId = match.Order.CustomerId,
                CustomerAddressId = match.Order.CustomerAddressId,
                DossierId = match.Order.DossierId,
                HasPrintedMaterial = positions.Any(position => position.TaskId == match.Task.Id
                    && (position.GroupTypeNumber == AmortizationRules.SaleGroupType || position.GroupTypeNumber == AmortizationRules.RentGroupType)
                    && !position.IsWarehouseRent
                    && position.Status >= OrderStatusRules.DeliverySlipPrinted),
            });
    }

    /// <summary>
    /// L-09, L-10: die Etappen des Tages mit «In Disposition anzeigen» im Statusfenster, auf Wunsch nur
    /// mit Zuteilung; nach Datum absteigend, Depot-Zeit (ohne Zeit zuletzt), Auftragsnummer, Etappennummer.
    /// </summary>
    public static IQueryable<Row> OrderSlipRows(
        IQueryable<OrderTask> tasks,
        IQueryable<OrderEntry> orders,
        IQueryable<OrderTaskAssignment> assignments,
        OrderSlipTaskCriteria criteria,
        int take)
    {
        var date = criteria.Date;
        var statusFrom = criteria.StatusFrom;
        var statusTo = criteria.StatusTo;
        var query =
            from task in tasks
            join order in orders on task.OrderId equals order.Id
            where task.DateFrom == date && task.ShowInScheduling && task.Status >= statusFrom && task.Status <= statusTo
            select new Match { Task = task, Order = order };

        if (Id(criteria.SchedulingDepartmentId) is { } departmentId)
        {
            query = query.Where(match => match.Task.SchedulingDepartmentId == departmentId);
        }

        if (criteria.RequiresAssignment)
        {
            query = query.Where(match => assignments.Any(assignment => assignment.TaskId == match.Task.Id));
        }

        return Rows(
            query
                .OrderByDescending(match => match.Task.DateFrom)
                .ThenBy(match => match.Task.DepotTimeFrom == null)
                .ThenBy(match => match.Task.DepotTimeFrom)
                .ThenBy(match => match.Order.Number)
                .ThenBy(match => match.Task.Number)
                .ThenBy(match => match.Task.Id)
                .Take(take));
    }

    /// <summary>Die Spalten einer Zeile, ohne «gedruckt».</summary>
    private static IQueryable<Row> Rows(IQueryable<Match> matches) =>
        matches.Select(match => new Row
        {
            TaskId = match.Task.Id,
            OrderId = match.Order.Id,
            OrderNumber = match.Order.Number,
            TaskNumber = match.Task.Number,
            TaskName = match.Task.Name,
            TaskStatus = match.Task.Status,
            DateFrom = match.Task.DateFrom,
            DepotTimeFrom = match.Task.DepotTimeFrom,
            LocationId = match.Task.LocationId,
            CustomerId = match.Order.CustomerId,
            CustomerAddressId = match.Order.CustomerAddressId,
            DossierId = match.Order.DossierId,
            HasPrintedMaterial = false,
        });

    /// <summary>Überträgt die gelesenen Zeilen in den Datensatz der Lesesicht.</summary>
    public static List<PaperTaskRecord> ToRecords(IEnumerable<Row> rows) =>
        rows
            .Select(row => new PaperTaskRecord(
                row.TaskId.Value,
                row.OrderId.Value,
                row.OrderNumber,
                row.TaskNumber,
                row.TaskName,
                row.TaskStatus,
                row.DateFrom,
                row.DepotTimeFrom,
                row.LocationId,
                row.CustomerId,
                row.CustomerAddressId,
                row.DossierId,
                row.HasPrintedMaterial))
            .ToList();

    /// <summary>Etappe mit ihrem Auftrag.</summary>
    internal sealed class Match
    {
        public required OrderTask Task { get; init; }

        public required OrderEntry Order { get; init; }
    }

    /// <summary>Die gelesenen Spalten.</summary>
    internal sealed class Row
    {
        public OrderTaskId TaskId { get; init; }

        public OrderEntryId OrderId { get; init; }

        public int OrderNumber { get; init; }

        public int TaskNumber { get; init; }

        public string TaskName { get; init; } = string.Empty;

        public int TaskStatus { get; init; }

        public DateOnly DateFrom { get; init; }

        public TimeOnly? DepotTimeFrom { get; init; }

        public Guid? LocationId { get; init; }

        public Guid? CustomerId { get; init; }

        public Guid? CustomerAddressId { get; init; }

        public Guid? DossierId { get; init; }

        public bool HasPrintedMaterial { get; init; }
    }
}
