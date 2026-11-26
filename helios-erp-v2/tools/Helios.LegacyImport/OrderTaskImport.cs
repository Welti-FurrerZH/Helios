using System.Text.Json;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblOrderTask</c> mit ihren Texten, wie sie <c>exports/order-tasks.tblOrderTask.sql</c> liefert.</summary>
public sealed class LegacyOrderTaskRow : IOrderLegacyRow
{
    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);
    public int OrderId { get; init; }

    /// <summary>Der Auftrag ist im Altsystem gelöscht.</summary>
    public bool IsOrderDeleted { get; init; }

    /// <summary>Auftragsdatum; Ersatz, wenn die Etappe kein Datum trägt.</summary>
    public DateTime? OrderDate { get; init; }
    public int ReferenceTaskId { get; init; }
    public int? Status { get; init; }
    public int Number { get; init; }

    /// <summary>Text 1 (Bezeichnung), 2 (Beschreibung), 3 (Transportgut): deutsch, sonst der erste nicht leere.</summary>
    public string? Text1 { get; init; }
    public string? Text2 { get; init; }
    public string? Text3 { get; init; }
    public int TextsNotGerman { get; init; }
    public string? Volume { get; init; }
    public DateTime? DateFrom { get; init; }
    public DateTime? DateTo { get; init; }
    public DateTime? TimeFrom { get; init; }
    public DateTime? TimeTo { get; init; }
    public DateTime? GrossTimeFrom { get; init; }
    public DateTime? GrossTimeTo { get; init; }
    public string? DateTimeText { get; init; }
    public DateTime? PlannedDate { get; init; }
    public bool IsOption { get; init; }
    public string? AuxiliaryMaterial { get; init; }
    public string? Instructions { get; init; }
    public string? HeavyItems { get; init; }
    public string? Assembly { get; init; }
    public string? Packing { get; init; }
    public string? Remarks { get; init; }
    public bool IsShowInScheduling { get; init; }
    public bool IsLocked { get; init; }
    public bool IsTemporaryScheduled { get; init; }

    /// <summary><c>IsReadyForScheduling</c>: im Nachbau «Rücknahme».</summary>
    public bool IsReturn { get; init; }
    public decimal Break { get; init; }
    public int SchedulingDepartmentId { get; init; }
    public int TransferStatus { get; init; }
    public int LocationId { get; init; }
    public int DispoLocationId { get; init; }
    public int Insurance { get; init; }
    public bool IsOpportunitySlip { get; init; }

    public static LegacyOrderTaskRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, "intOrderTaskID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        OrderId = OrderJson.Key(row, "intOrderID"),
        IsOrderDeleted = OrderJson.Flag(row, "IsOrderDeleted"),
        OrderDate = OrderJson.Moment(row, "dtmOrderDate"),
        ReferenceTaskId = OrderJson.Key(row, "intReferenceOrderTaskID"),
        Status = OrderJson.NullableInt(row, "intStatus"),
        Number = OrderJson.Int(row, "intTaskNumber"),
        Text1 = OrderJson.Text(row, "strText1"),
        Text2 = OrderJson.Text(row, "strText2"),
        Text3 = OrderJson.Text(row, "strText3"),
        TextsNotGerman = OrderJson.Int(row, "intTextsNotGerman"),
        Volume = OrderJson.Text(row, "strVolume"),
        DateFrom = OrderJson.Moment(row, "dtmDateFrom"),
        DateTo = OrderJson.Moment(row, "dtmDateTo"),
        TimeFrom = OrderJson.Moment(row, "dtmTimeFrom"),
        TimeTo = OrderJson.Moment(row, "dtmTimeTo"),
        GrossTimeFrom = OrderJson.Moment(row, "dtmGrossTimeFrom"),
        GrossTimeTo = OrderJson.Moment(row, "dtmGrossTimeTo"),
        DateTimeText = OrderJson.Text(row, "strDateTimeDesc"),
        PlannedDate = OrderJson.Moment(row, "dtmPlannedDate"),
        IsOption = OrderJson.Flag(row, "IsOption"),
        AuxiliaryMaterial = OrderJson.Text(row, "strAuxMaterial"),
        Instructions = OrderJson.Text(row, "strInstruction"),
        HeavyItems = OrderJson.Text(row, "strColis"),
        Assembly = OrderJson.Text(row, "strAssemble"),
        Packing = OrderJson.Text(row, "strPacking"),
        Remarks = OrderJson.Text(row, "strRemarks"),
        IsShowInScheduling = OrderJson.Flag(row, "IsShowInScheduling"),
        IsLocked = OrderJson.Flag(row, "IsLocked"),
        IsTemporaryScheduled = OrderJson.Flag(row, "IsTemporaryScheduled"),
        IsReturn = OrderJson.Flag(row, "IsReadyForScheduling"),
        Break = OrderJson.Decimal(row, "decBreak"),
        SchedulingDepartmentId = OrderJson.Key(row, "intSchedulingCompDepID"),
        TransferStatus = OrderJson.Int(row, "intStatusTransfer"),
        LocationId = OrderJson.Key(row, "intCompDepLocID"),
        DispoLocationId = OrderJson.Key(row, "intDispoCompDepLocID"),
        Insurance = OrderJson.Int(row, "intInsurance"),
        IsOpportunitySlip = OrderJson.Flag(row, "IsOpportunitySlip"),
    };
}

/// <summary>
/// Übernimmt die Etappen aus <c>tblOrderTask</c> samt ihrer Texte (Befehl <c>order-tasks</c>;
/// Entwurf Auftrag, Abschnitt 7). Vorher «orders».
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// Die Etappen eines Auftrags werden zusammen verarbeitet (Export nach <c>intOrderID</c> sortiert).
/// Die Nummer der Etappe ist je Auftrag eindeutig; fehlt sie oder ist sie doppelt, erhält die Etappe
/// die höchste Nummer des Auftrags + 1 (Bericht).
/// </item>
/// <item>
/// Zustand der Disposition (Status, gesperrt, vorläufig disponiert, Übertragung, Opportunity-Slip)
/// wird über <see cref="OrderTaskState"/> mitgegeben. Etappen gelöschter Aufträge entfallen.
/// </item>
/// <item>
/// Zeiten: 00:00:00 ist leer; sind beide Depot-Zeiten leer, sind alle vier leer; Zeiten ausserhalb
/// der Folge Depot von ≤ Kunde von ≤ Kunde bis ≤ Depot bis (R-30) werden weggelassen (Bericht).
/// </item>
/// <item>
/// Nachführen unberührter Etappen: Angaben nur bei bearbeitbarem Status (15 bis 24, R-36), der Zustand
/// der Disposition immer (Status steigt nur; Rücksetzung auf 15 wie die Disposition).
/// </item>
/// </list>
/// </remarks>
public static class OrderTaskImport
{
    public const string Command = "order-tasks";

    public const string SourceFileName = "tblOrderTask.json";

    public const int BlockSize = 2000;

    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        return OrderImportRunner.RunAsync(
            reportPath,
            () => ImportAsync(services, exportDirectory, tenantId, dryRun, cancellationToken),
            cancellationToken);
    }

    private static async Task<OrderImportReport> ImportAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var path = OrderImportRunner.RequireFile(exportDirectory, SourceFileName);

        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblOrderTask mit Texten aus tblTextDetail",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };
        var run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report);
        var context = services.GetRequiredService<OrderDbContext>();

        var orders = await OrderImportLookups.OrdersAsync(context, tenantId, cancellationToken);
        if (orders.Count == 0)
        {
            throw new InvalidDataException("Im neuen System gibt es keine übernommenen Aufträge. Zuerst den Befehl «orders» ausführen.");
        }

        var departments = await OrderImportLookups.DepartmentsAsync(systemAdmin, tenantId, cancellationToken);
        var known = (await OrderImportLookups.TasksAsync(context, tenantId, cancellationToken))
            .ToDictionary(entry => entry.Key, entry => entry.Value.Id);
        var tasks = new OrderTaskImporter(run, context, orders, departments);

        var table = new OrderTableImport<LegacyOrderTaskRow, OrderTask>
        {
            Run = run,
            Context = context,
            IdColumn = OrderTaskImporter.Column,
            FilePath = path,
            Parse = LegacyOrderTaskRow.Parse,
            Known = known,
            BlockSize = BlockSize,
            GroupKey = row => row.OrderId,
            LoadExisting = (ids, token) =>
            {
                var wanted = ids.ToList();
                return context.Set<OrderTask>()
                    .IgnoreQueryFilters()
                    .AsTracking()
                    .Where(task => task.TenantId == tenantId && task.LegacyId != null && wanted.Contains(task.LegacyId!.Value))
                    .ToListAsync(token);
            },
            LegacyIdOf = task => task.LegacyId!.Value,
            IdOf = task => task.Id.Value,
            SkipReason = row => row.IsOrderDeleted ? "Auftrag im Altsystem gelöscht" : null,
            SameTableReferences = row => [row.ReferenceTaskId],
            BeforeBlock = (rows, token) => tasks.LoadNumbersAsync(rows, tenantId, token),
            Create = tasks.Create,
            Update = tasks.Update,
        };

        var scan = await table.ScanAsync(cancellationToken);
        await table.RunAsync(scan, cancellationToken);
        run.Finish();
        return report;
    }
}

/// <summary>Anlegen und Nachführen der Etappen; hält die vergebenen Nummern je Auftrag.</summary>
internal sealed class OrderTaskImporter(
    OrderImportRun run,
    OrderDbContext context,
    IReadOnlyDictionary<int, OrderTarget> orders,
    OrderDepartmentTargets departments)
{
    public const string Column = "intOrderTaskID";

    private readonly OrderTextConverter _texts = new(run, Column);
    private readonly Dictionary<Guid, HashSet<int>> _numbers = new();

    /// <summary>Vor jedem Block: die Nummern der nicht gelöschten Etappen der Aufträge des Blocks.</summary>
    public async Task LoadNumbersAsync(IReadOnlyList<LegacyOrderTaskRow> rows, Guid tenantId, CancellationToken cancellationToken)
    {
        var orderIds = rows
            .Select(row => orders.TryGetValue(row.OrderId, out var order) ? order.Id : Guid.Empty)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .Select(OrderEntryId.From)
            .ToList();
        if (orderIds.Count == 0)
        {
            return;
        }

        var existing = await context.Set<OrderTask>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(task => task.TenantId == tenantId && !task.IsDeleted && orderIds.Contains(task.OrderId))
            .Select(task => new { task.OrderId, task.Number })
            .ToListAsync(cancellationToken);
        foreach (var entry in existing)
        {
            NumbersOf(entry.OrderId.Value).Add(entry.Number);
        }
    }

    public OrderCreateResult<OrderTask> Create(LegacyOrderTaskRow row, Func<int, Guid?> sameTable)
    {
        if (row.OrderId <= 0)
        {
            run.Findings.Add("ohne Auftrag (intOrderID leer oder 0); im neuen System nicht darstellbar", Column, row.Id);
            return OrderCreate.NotImported<OrderTask>();
        }

        if (!orders.TryGetValue(row.OrderId, out var order))
        {
            run.Findings.Missing("intOrderID", "Auftrag", OrderImportRun.NotTaken, row.OrderId, Column, row.Id);
            return OrderCreate.Failed<OrderTask>();
        }

        if (order.IsDeleted)
        {
            run.Findings.Add("Auftrag im neuen System gelöscht; Etappe nicht übernommen", Column, row.Id);
            return OrderCreate.NotImported<OrderTask>();
        }

        var numbers = NumbersOf(order.Id);
        var number = row.Number;
        if (number <= 0 || numbers.Contains(number))
        {
            run.Findings.Add(
                number <= 0
                    ? "ohne Nummer der Etappe (intTaskNumber leer oder 0); übernommen mit der höchsten Nummer des Auftrags + 1"
                    : "Nummer der Etappe im Auftrag doppelt; übernommen mit der höchsten Nummer des Auftrags + 1",
                Column,
                row.Id);
            number = numbers.Count == 0 ? 1 : numbers.Max() + 1;
        }

        var data = Build(row, record: true);
        var state = new OrderTaskState(
            Status(row, record: true),
            row.IsLocked,
            row.IsTemporaryScheduled,
            run.NotNegative(row.TransferStatus, "Übertragungsstatus (intStatusTransfer)", Column, row.Id, record: true),
            row.IsOpportunitySlip);
        var task = OrderTask.Create(
            OrderTaskId.New(),
            OrderEntryId.From(order.Id),
            number,
            data,
            state,
            SameTable(row, sameTable),
            row.Id);

        numbers.Add(number);
        if (row.TextsNotGerman > 0)
        {
            run.Findings.Add("mit Texten ohne deutsche Fassung; übernommen ist die erste nicht leere Sprache", Column, row.Id);
        }

        if (!task.IsEditable)
        {
            run.Report.Count("Etappen mit Status ausserhalb 15 bis 24 (nicht mehr bearbeitbar)");
        }

        return OrderCreate.Done(task);
    }

    public bool Update(OrderTask task, LegacyOrderTaskRow row)
    {
        var data = Build(row, record: false);
        var status = Status(row, record: false);
        if (task.IsEditable)
        {
            task.Update(data);
        }
        else
        {
            run.Report.Count("nachgeführt nur im Zustand (Status ausserhalb 15 bis 24: Angaben gesperrt)");
        }

        if (status > task.Status)
        {
            task.RaiseStatus(status);
        }
        else if (status < task.Status
            && status == OrderStatusRules.Captured
            && !row.IsLocked
            && OrderStatusRules.CanResetToCaptured(task.Status))
        {
            // Die Disposition hat die Sperre im Altsystem aufgehoben (Entwurf 3.9).
            task.ResetToCaptured();
        }

        if (row.IsLocked && !task.IsLocked && task.Status >= OrderStatusRules.Dispatched)
        {
            task.MarkScheduled();
        }

        task.SetTemporarilyScheduled(row.IsTemporaryScheduled);
        task.SetOpportunitySlip(row.IsOpportunitySlip);
        task.SetTransferStatus(Math.Max(0, row.TransferStatus));
        task.SetDispoLocation(data.DispoLocationId);
        return true;
    }

    private OrderTaskData Build(LegacyOrderTaskRow row, bool record)
    {
        string Line(string? value, int maxLength, string field) => _texts.Line(value, maxLength, field, row.Id, record);
        string Plain(string? value, string field) => _texts.Plain(value, OrderTask.TextMaxLength, field, row.Id, record);
        string Rich(string? value, string field) => _texts.Rich(value, field, row.Id, record);
        Guid? Location(int legacyId, string column) =>
            run.Reference(departments.Locations, legacyId, column, "Standort", Column, row.Id, record);

        var dateFrom = OrderLegacyValues.Date(row.DateFrom);
        if (dateFrom is null)
        {
            dateFrom = OrderLegacyValues.Date(row.DateTo)
                ?? OrderLegacyValues.Date(row.OrderDate)
                ?? OrderLegacyValues.Date(row.Stamp.CreatedAt)
                ?? DateOnly.FromDateTime(run.Now.UtcDateTime);
            if (record)
            {
                run.Findings.Add("ohne «Datum von» (dtmDateFrom leer oder 01.01.1900); ersetzt durch «Datum bis», Auftrags- oder Erstelldatum", Column, row.Id);
            }
        }

        var dateTo = OrderLegacyValues.Date(row.DateTo);
        if (dateTo is { } until && until < dateFrom.Value)
        {
            dateTo = null;
            if (record)
            {
                run.Findings.Add("«Datum bis» vor «Datum von»; übernommen ohne «Datum bis»", Column, row.Id);
            }
        }

        var times = OrderLegacyValues.Times(row.GrossTimeFrom, row.GrossTimeTo, row.TimeFrom, row.TimeTo);
        if (record)
        {
            NoteTimes(times.Correction, row.Id);
        }

        var breakHours = row.Break;
        if (breakHours < 0m)
        {
            breakHours = 0m;
            if (record)
            {
                run.Findings.Add("Pause (decBreak) negativ; übernommen als 0", Column, row.Id);
            }
        }

        return new OrderTaskData
        {
            Name = Line(row.Text1, OrderTask.NameMaxLength, "Bezeichnung (Text 1)"),
            IsOption = row.IsOption,
            DateFrom = dateFrom.Value,
            DateTo = dateTo,
            DateTimeText = Line(row.DateTimeText, OrderTask.DateTimeTextMaxLength, "Datum/Zeit (strDateTimeDesc)"),
            DepotTimeFrom = times.DepotFrom,
            DepotTimeTo = times.DepotTo,
            CustomerTimeFrom = times.CustomerFrom,
            CustomerTimeTo = times.CustomerTo,
            BreakHours = breakHours,
            InsuranceNumber = run.NotNegative(row.Insurance, "Versicherung (intInsurance)", Column, row.Id, record),
            ShowInScheduling = row.IsShowInScheduling,
            SchedulingDepartmentId = run.Reference(
                departments.Departments, row.SchedulingDepartmentId, "intSchedulingCompDepID", "Bereich", Column, row.Id, record),
            IsReturn = row.IsReturn,
            LocationId = Location(row.LocationId, "intCompDepLocID"),
            DispoLocationId = Location(row.DispoLocationId, "intDispoCompDepLocID"),
            PlannedDate = OrderLegacyValues.Date(row.PlannedDate),
            Description = Rich(row.Text2, "Beschreibung der Etappe (Text 2)"),
            Freight = Rich(row.Text3, "Transportgut der Etappe (Text 3)"),
            Volume = Plain(row.Volume, "Volumen der Etappe (strVolume)"),
            DispoRemarks = Plain(row.Remarks, "Bemerkungen Disposition (strRemarks)"),
            HeavyItems = Plain(row.HeavyItems, "schwere Gegenstände (strColis)"),
            AuxiliaryMaterial = Plain(row.AuxiliaryMaterial, "Hilfsmaterial (strAuxMaterial)"),
            Assembly = Plain(row.Assembly, "Montage (strAssemble)"),
            Packing = Plain(row.Packing, "Verpackung (strPacking)"),
            Instructions = Plain(row.Instructions, "Anweisungen (strInstruction)"),
        };
    }

    private void NoteTimes(OrderTimeCorrection correction, int rowId)
    {
        switch (correction)
        {
            case OrderTimeCorrection.WithoutDepotTimes:
                run.Report.Count("Etappen ohne Depot-Zeiten: auch die Kunden-Zeiten leer (Entwurf 7)");
                break;
            case OrderTimeCorrection.CustomerTimesDropped:
                run.Findings.Add("Kunden-Zeiten ausserhalb der Depot-Zeiten (R-30); nur die Depot-Zeiten übernommen", Column, rowId);
                break;
            case OrderTimeCorrection.AllDropped:
                run.Findings.Add("Depot-Zeiten verkehrt (von nach bis, R-30); keine Zeiten übernommen", Column, rowId);
                break;
        }
    }

    private OrderTaskId? SameTable(LegacyOrderTaskRow row, Func<int, Guid?> sameTable)
    {
        if (row.ReferenceTaskId <= 0)
        {
            return null;
        }

        if (row.ReferenceTaskId != row.Id && sameTable(row.ReferenceTaskId) is { } id)
        {
            return OrderTaskId.From(id);
        }

        run.Findings.Missing("intReferenceOrderTaskID", "Etappe des Referenzauftrags", OrderImportRun.TakenWithout, row.ReferenceTaskId, Column, row.Id);
        return null;
    }

    private int Status(LegacyOrderTaskRow row, bool record)
    {
        if (row.Status is { } status && status >= 0)
        {
            return status;
        }

        if (record)
        {
            run.Findings.Add("ohne Status (intStatus leer oder negativ); übernommen mit 15 «Auftrag erfasst»", Column, row.Id);
        }

        return OrderStatusRules.Captured;
    }

    private HashSet<int> NumbersOf(Guid orderId)
    {
        if (!_numbers.TryGetValue(orderId, out var numbers))
        {
            numbers = [];
            _numbers[orderId] = numbers;
        }

        return numbers;
    }
}

/// <summary>Gemeinsame Teile der Unterzeilen einer Etappe (Positionen, Adressen, Bedarf, Zuteilungen).</summary>
internal static class OrderTaskRows
{
    /// <summary>Grund, eine Unterzeile nicht zu übernehmen: ihr Auftrag oder ihre Etappe ist gelöscht.</summary>
    public static string? SkipReason(bool isOrderDeleted, bool isTaskDeleted) =>
        isOrderDeleted ? "Auftrag im Altsystem gelöscht"
        : isTaskDeleted ? "Etappe im Altsystem gelöscht"
        : null;

    /// <summary>
    /// Die Etappe einer Unterzeile. Ohne Etappe ist die Zeile nicht darstellbar; fehlt die Etappe im
    /// neuen System, schlägt sie fehl (ein späterer Lauf nach «order-tasks» versucht es wieder).
    /// </summary>
    public static OrderTaskTarget? Find(
        OrderImportRun run,
        IReadOnlyDictionary<int, OrderTaskTarget> tasks,
        int taskLegacyId,
        string rowColumn,
        int rowId,
        out bool isFailure)
    {
        isFailure = false;
        if (taskLegacyId <= 0)
        {
            run.Findings.Add("ohne Etappe (intOrderTaskID leer oder 0); im neuen System nicht darstellbar", rowColumn, rowId);
            return null;
        }

        if (!tasks.TryGetValue(taskLegacyId, out var task))
        {
            run.Findings.Missing("intOrderTaskID", "Etappe", OrderImportRun.NotTaken, taskLegacyId, rowColumn, rowId);
            isFailure = true;
            return null;
        }

        if (task.IsDeleted)
        {
            run.Findings.Add("Etappe im neuen System gelöscht; nicht übernommen", rowColumn, rowId);
            return null;
        }

        return task;
    }

    /// <summary>Lädt die Etappen und bricht ab, wenn noch keine übernommen sind.</summary>
    public static async Task<Dictionary<int, OrderTaskTarget>> RequireTasksAsync(OrderDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var tasks = await OrderImportLookups.TasksAsync(context, tenantId, cancellationToken);
        return tasks.Count > 0
            ? tasks
            : throw new InvalidDataException("Im neuen System gibt es keine übernommenen Etappen. Zuerst die Befehle «orders» und «order-tasks» ausführen.");
    }
}
