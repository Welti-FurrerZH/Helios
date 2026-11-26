using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;

namespace Helios.Modules.Order.Tests.Feedback.Domain;

/// <summary>Gültige Vorgaben für die Tests des Fundaments der Rückmeldung.</summary>
internal static class FeedbackTestData
{
    public static readonly DateOnly Day = new(2026, 12, 1);
    public static readonly Guid Anna = Guid.Parse("0193a5c0-0000-7000-8000-000000000101");
    public static readonly Guid Beat = Guid.Parse("0193a5c0-0000-7000-8000-000000000102");
    public static readonly Guid Truck = Guid.Parse("0193a5c0-0000-7000-8000-000000000201");
    public static readonly Guid Function = Guid.Parse("0193a5c0-0000-7000-8000-000000000301");

    /// <summary>
    /// Derselbe Schlüssel für einen Mitarbeiter und ein Fahrzeug: im Altsystem die Nummer 12 in zwei
    /// Tabellen (F-Rm-07).
    /// </summary>
    public static readonly Guid Twelve = Guid.Parse("0193a5c0-0000-7000-8000-000000000012");

    public static OrderTask Task(OrderEntryId? orderId = null, int number = 1) =>
        OrderTask.Create(
            OrderTaskId.New(),
            orderId ?? OrderEntryId.New(),
            number,
            new OrderTaskData
            {
                Name = "Umzug Muster",
                DateFrom = Day,
                DateTo = Day.AddDays(1),
                DepotTimeFrom = new TimeOnly(6, 30),
                DepotTimeTo = new TimeOnly(17, 0),
                CustomerTimeFrom = new TimeOnly(7, 30),
                CustomerTimeTo = new TimeOnly(16, 0),
            });

    public static OrderTaskReport Report(OrderTask? task = null, bool isAutomatic = false) =>
        OrderTaskReport.Create(OrderTaskReportId.New(), task ?? Task(), null, isAutomatic);

    public static TaskReportResourceData Row(
        int kind,
        Guid resourceId,
        decimal hours = 0m,
        decimal kilometres = 0m,
        DateOnly? date = null,
        OrderTaskReportResourceId? id = null) => new()
    {
        Id = id,
        ResourceKind = kind,
        ResourceId = resourceId,
        FunctionId = Function,
        DateFrom = date ?? Day,
        DateTo = date ?? Day,
        TimeFrom = new TimeOnly(7, 30),
        TimeTo = new TimeOnly(16, 0),
        HoursWorked = hours,
        Kilometres = kilometres,
    };

    /// <summary>Zeile, wie Übernahme oder Schnittstelle sie hinterlassen: mit Pause, Rechnung, Lohn.</summary>
    public static OrderTaskReportResource Imported(
        OrderTaskReport report,
        TaskReportResourceData data,
        decimal breakHours = 0m,
        Guid? invoiceId = null,
        bool isPayrollTransferred = false,
        DateTime? payrollTransferredAt = null,
        int? legacyId = 4711,
        int origin = FeedbackOrigins.Import)
    {
        var row = OrderTaskReportResource.CreateImported(
            OrderTaskReportResourceId.New(),
            report.Id,
            report.TaskId,
            data,
            breakHours,
            invoiceId,
            isPayrollTransferred,
            payrollTransferredAt,
            legacyId,
            origin);
        report.AttachImported(row);
        return row;
    }

    public static OrderTaskAssignment Assignment(
        OrderTaskId taskId,
        int kind,
        Guid resourceId,
        DateOnly? date = null) =>
        OrderTaskAssignment.Create(OrderTaskAssignmentId.New(), taskId, new OrderTaskAssignmentData
        {
            ResourceKind = kind,
            ResourceId = resourceId,
            FunctionId = Function,
            DateFrom = date ?? Day,
            DateTo = date ?? Day,
            DepotTimeFrom = new TimeOnly(6, 30),
            DepotTimeTo = new TimeOnly(17, 0),
            CustomerTimeFrom = new TimeOnly(7, 30),
            CustomerTimeTo = new TimeOnly(16, 0),
            ScheduleState = OrderTaskAssignment.ScheduledState,
            IsWish = false,
        });

    public static OrderPositionItem SaleItem() =>
        new(Guid.Parse("0193a5c0-0000-7000-8000-000000000401"), "V-100", "Karton", 1, AmortizationRules.SaleGroupType, false, true, false, null);

    public static OrderPositionItem RentItem() =>
        new(Guid.Parse("0193a5c0-0000-7000-8000-000000000402"), "M-100", "Kleiderbox", 1, AmortizationRules.RentGroupType, false, true, false, null);

    public static OrderPositionItem ServiceItem() =>
        new(Guid.Parse("0193a5c0-0000-7000-8000-000000000403"), "D-100", "Mitarbeiter", 3, 2, false, true, false, null);
}
