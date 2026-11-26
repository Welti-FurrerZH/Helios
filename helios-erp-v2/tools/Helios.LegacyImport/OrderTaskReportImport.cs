using System.Globalization;
using System.Text.Json;
using Helios.Modules.Employee.Infrastructure.Persistence;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblPostOrderTask</c>, wie sie <c>exports/order-task-reports.tblPostOrderTask.sql</c> liefert.</summary>
public sealed class LegacyOrderTaskReportRow : IOrderLegacyRow
{
    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    /// <summary><c>intOrderTaskID</c>: die Etappe; 0 ohne.</summary>
    public int TaskId { get; init; }

    /// <summary><c>intOrderID</c> der Rückmeldung; nur zum Vergleich mit <see cref="TaskOrderId"/>.</summary>
    public int OrderId { get; init; }

    /// <summary><c>intOrderID</c> der Etappe (massgebend); 0, wenn die Etappe fehlt.</summary>
    public int TaskOrderId { get; init; }

    public bool IsOrderDeleted { get; init; }
    public bool IsTaskDeleted { get; init; }

    /// <summary>«Datum von» der Etappe; Ersatz, wenn die Rückmeldung kein Datum trägt.</summary>
    public DateTime? TaskDateFrom { get; init; }

    /// <summary><c>intStatus</c>; leer bleibt leer.</summary>
    public int? Status { get; init; }

    public string? Description { get; init; }
    public DateTime? DateFrom { get; init; }
    public DateTime? DateTo { get; init; }
    public DateTime? TimeFrom { get; init; }
    public DateTime? TimeTo { get; init; }

    public static LegacyOrderTaskReportRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, "intPostOrderTaskID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        TaskId = OrderJson.Key(row, "intOrderTaskID"),
        OrderId = OrderJson.Key(row, "intOrderID"),
        TaskOrderId = OrderJson.Key(row, "intTaskOrderID"),
        IsOrderDeleted = OrderJson.Flag(row, "IsOrderDeleted"),
        IsTaskDeleted = OrderJson.Flag(row, "IsTaskDeleted"),
        TaskDateFrom = OrderJson.Moment(row, "dtmTaskDateFrom"),
        Status = OrderJson.NullableInt(row, "intStatus"),
        Description = OrderJson.Text(row, "strDescription"),
        DateFrom = OrderJson.Moment(row, "dtmDateFrom"),
        DateTo = OrderJson.Moment(row, "dtmDateTo"),
        TimeFrom = OrderJson.Moment(row, "dtmTimeFrom"),
        TimeTo = OrderJson.Moment(row, "dtmTimeTo"),
    };
}

/// <summary>Eine Zeile aus <c>tblPostOrderTaskResource</c>, wie sie <c>exports/order-task-reports.tblPostOrderTaskResource.sql</c> liefert.</summary>
public sealed class LegacyOrderTaskReportResourceRow : IOrderLegacyRow
{
    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    /// <summary><c>intPostOrderTaskID</c>: die Rückmeldung der Zeile im Altsystem; 0 ohne.</summary>
    public int ReportId { get; init; }

    /// <summary><c>intOrderTaskID</c> der Rückmeldung: die Etappe; 0, wenn die Rückmeldung fehlt.</summary>
    public int TaskId { get; init; }

    public bool IsReportDeleted { get; init; }
    public bool IsOrderDeleted { get; init; }
    public bool IsTaskDeleted { get; init; }

    /// <summary>«Datum von» der Etappe; Ersatz, wenn die Zeile kein Datum trägt.</summary>
    public DateTime? TaskDateFrom { get; init; }

    /// <summary><c>intTaskResourceID</c>: die Zuteilung, aus der die Zeile vorgeschlagen wurde; 0 ohne.</summary>
    public int AssignmentId { get; init; }

    /// <summary><c>intInvoiceID</c>, unverändert (0 und 999'999 heissen «keine»).</summary>
    public int InvoiceId { get; init; }

    public int ResourceType { get; init; }
    public int ResourceId { get; init; }
    public int FunctionId { get; init; }
    public DateTime? DateFrom { get; init; }
    public DateTime? DateTo { get; init; }
    public DateTime? TimeFrom { get; init; }
    public DateTime? TimeTo { get; init; }
    public decimal HoursWorked { get; init; }
    public decimal Kilometres { get; init; }
    public decimal BreakHours { get; init; }

    /// <summary><c>decExpenses</c>: Spesen; nicht übernommen (Reg. C-060), nur gezählt.</summary>
    public decimal Expenses { get; init; }

    /// <summary><c>decAmount</c>: Betrag; nicht übernommen (Reg. C-060), nur gezählt.</summary>
    public decimal Amount { get; init; }

    public DateTime? PayrollTransferredAt { get; init; }
    public bool IsPayrollTransferred { get; init; }

    public static LegacyOrderTaskReportResourceRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, "intPostTaskResourceID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        ReportId = OrderJson.Key(row, "intPostOrderTaskID"),
        TaskId = OrderJson.Key(row, "intOrderTaskID"),
        IsReportDeleted = OrderJson.Flag(row, "IsReportDeleted"),
        IsOrderDeleted = OrderJson.Flag(row, "IsOrderDeleted"),
        IsTaskDeleted = OrderJson.Flag(row, "IsTaskDeleted"),
        TaskDateFrom = OrderJson.Moment(row, "dtmTaskDateFrom"),
        AssignmentId = OrderJson.Key(row, "intTaskResourceID"),
        InvoiceId = OrderJson.Int(row, "intInvoiceID"),
        ResourceType = OrderJson.Int(row, "intResourceType"),
        ResourceId = OrderJson.Int(row, "intResourceID"),
        FunctionId = OrderJson.Key(row, "intFunctionID"),
        DateFrom = OrderJson.Moment(row, "dtmDateFrom"),
        DateTo = OrderJson.Moment(row, "dtmDateTo"),
        TimeFrom = OrderJson.Moment(row, "dtmTimeFrom"),
        TimeTo = OrderJson.Moment(row, "dtmTimeTo"),
        HoursWorked = OrderJson.Decimal(row, "decHoursWorked"),
        Kilometres = OrderJson.Decimal(row, "decKm"),
        BreakHours = OrderJson.Decimal(row, "decBreak"),
        Expenses = OrderJson.Decimal(row, "decExpenses"),
        Amount = OrderJson.Decimal(row, "decAmount"),
        PayrollTransferredAt = OrderJson.Moment(row, "dtmAbacusTransferDate"),
        IsPayrollTransferred = OrderJson.Flag(row, "IsTransferred"),
    };
}

/// <summary>
/// Übernimmt die Rückmeldungen der Etappen aus <c>tblPostOrderTask</c> und, im zweiten Durchgang,
/// ihre Ist-Zeilen je Ressource aus <c>tblPostOrderTaskResource</c> (Befehl
/// <c>order-task-reports</c>; Entwurf Rückmeldung 3.3, 3.4 und 7). Vorher «orders», «order-tasks»,
/// «order-task-assignments», «employees», «vehicles», «agency-employees», «agency-vehicles» und
/// «resource-functions»; danach «order-position-reports» und, sobald die Rechnungen übernommen
/// sind, «order-report-links».
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Wiederholbar über den alten Schlüssel (<c>LegacyId</c>); unberührte Zeilen werden nachgeführt.</item>
/// <item>
/// Beide Exporte werden als Strom gelesen und in Blöcken gespeichert; vor dem ersten Speichern sind
/// beide einmal ganz geprüft. Im Speicher liegen nur Zuordnungen alter Schlüssel, nie die Zeilen.
/// </item>
/// <item>
/// Je Etappe gilt die Rückmeldung mit dem höchsten Schlüssel; die Ist-Zeilen der übrigen hängen an
/// ihr. Je Etappe, Ressource und «Datum von» gilt die Ist-Zeile mit dem höchsten Schlüssel (RF-36).
/// </item>
/// <item>
/// Nicht übernommen und im Bericht je Grund gezählt: gelöschte Zeilen, Zeilen gelöschter oder nicht
/// übernommener Etappen und Aufträge, Zeilen ohne zuordenbare Ressource (mit ihren Stunden),
/// Spesen und Beträge (<c>decExpenses</c>, <c>decAmount</c>) und Zuschläge
/// (<c>tblPostOrderTaskExtra</c>) nach Reg. C-060.
/// </item>
/// <item>Der Bericht nennt Zeilen nur mit ihren alten Schlüsseln, nie Inhalte oder Namen.</item>
/// </list>
/// </remarks>
public static class OrderTaskReportImport
{
    public const string Command = "order-task-reports";

    public const string ReportFileName = "tblPostOrderTask.json";

    public const string ResourceFileName = "tblPostOrderTaskResource.json";

    /// <summary>Freiwillige Datei: Zuschläge, nur zum Zählen (Reg. C-060).</summary>
    public const string ExtraFileName = "tblPostOrderTaskExtra.json";

    public const int BlockSize = 5000;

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
        var reportFile = OrderImportRunner.RequireFile(exportDirectory, ReportFileName);
        var resourceFile = OrderImportRunner.RequireFile(exportDirectory, ResourceFileName);
        var extraFile = Path.Combine(Path.GetFullPath(exportDirectory), ExtraFileName);

        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblPostOrderTask/tblPostOrderTaskResource",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };
        var run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report);
        var context = services.GetRequiredService<OrderDbContext>();
        var tasks = await OrderTaskRows.RequireTasksAsync(context, tenantId, cancellationToken);
        var employee = services.GetRequiredService<EmployeeDbContext>();
        var (reportsByTask, tasksReportedHere) = await OrderReportLookups.ReportsByTaskAsync(context, tenantId, cancellationToken);

        var knownReports = (await context.Set<OrderTaskReport>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(entry => entry.TenantId == tenantId && entry.LegacyId != null)
                .Select(entry => new { entry.Id, LegacyId = entry.LegacyId!.Value })
                .ToListAsync(cancellationToken))
            .ToDictionary(entry => entry.LegacyId, entry => entry.Id.Value);
        var knownResources = (await context.Set<OrderTaskReportResource>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(entry => entry.TenantId == tenantId && entry.LegacyId != null)
                .Select(entry => new { entry.Id, LegacyId = entry.LegacyId!.Value })
                .ToListAsync(cancellationToken))
            .ToDictionary(entry => entry.LegacyId, entry => entry.Id.Value);

        var tables = new OrderTaskReportTables
        {
            Run = run,
            Context = context,
            Tasks = tasks,
            Functions = await OrderImportLookups.FunctionsAsync(employee, tenantId, cancellationToken),
            Resources = new OrderResourceTargets(
                await OrderImportLookups.EmployeesAsync(employee, tenantId, cancellationToken),
                await OrderImportLookups.VehiclesAsync(employee, tenantId, cancellationToken),
                await OrderImportLookups.AgencyEmployeesAsync(employee, tenantId, cancellationToken),
                await OrderImportLookups.AgencyVehiclesAsync(employee, tenantId, cancellationToken)),
            KnownReports = knownReports,
            KnownResources = knownResources,
            ReportsByTask = reportsByTask,
            TasksReportedHere = tasksReportedHere,
            LoadReports = (ids, token) =>
            {
                var wanted = ids.ToList();
                return context.Set<OrderTaskReport>()
                    .IgnoreQueryFilters()
                    .AsTracking()
                    .Where(entry => entry.TenantId == tenantId && entry.LegacyId != null && wanted.Contains(entry.LegacyId!.Value))
                    .ToListAsync(token);
            },
            LoadResources = (ids, token) =>
            {
                var wanted = ids.ToList();
                return context.Set<OrderTaskReportResource>()
                    .IgnoreQueryFilters()
                    .AsTracking()
                    .Where(entry => entry.TenantId == tenantId && entry.LegacyId != null && wanted.Contains(entry.LegacyId!.Value))
                    .ToListAsync(token);
            },
            LoadAssignments = (ids, token) => OrderReportLookups.AssignmentsAsync(context, tenantId, ids, token),
            LoadResourceKeys = (ids, token) => OrderReportLookups.ResourceKeysAsync(context, tenantId, ids, token),
        };

        await tables.RunAsync(reportFile, resourceFile, File.Exists(extraFile) ? extraFile : null, cancellationToken);
        return report;
    }
}

/// <summary>
/// Der Ablauf des Befehls «order-task-reports» über beide Alttabellen. Die Nachschlagetabellen und
/// das Laden bereits übernommener Zeilen kommen von aussen, damit sich Zuordnung, Zählung und
/// Wiederholbarkeit ohne Datenbank prüfen lassen.
/// </summary>
internal sealed class OrderTaskReportTables
{
    public const string ReportColumn = "intPostOrderTaskID";

    public const string ResourceColumn = "intPostTaskResourceID";

    public const string ExtraColumn = "intPostExtraID";

    public const string ReportTableName = "tblPostOrderTask";

    public const string ResourceTableName = "tblPostOrderTaskResource";

    public const string ExtraTableName = "tblPostOrderTaskExtra";

    /// <summary>Grund: eine weitere Rückmeldung derselben Etappe.</summary>
    public const string OtherReportOfTask = "weitere Rückmeldung derselben Etappe (die mit dem höchsten Schlüssel gilt)";

    /// <summary>Grund: die Rückmeldung der Ist-Zeile ist im Altsystem gelöscht.</summary>
    public const string ReportDeleted = "Rückmeldung im Altsystem gelöscht";

    /// <summary>Grund: eine weitere Ist-Zeile derselben Ressource am selben «Datum von» in derselben Etappe.</summary>
    public const string OtherRowOfResourceDay = "weitere Ist-Zeile derselben Ressource am selben Datum in derselben Etappe (die mit dem höchsten Schlüssel gilt)";

    /// <summary>Grund: die Ist-Zeile verweist auf keine Rückmeldung mit Etappe.</summary>
    public const string WithoutReport = "ohne Rückmeldung oder Etappe";

    /// <summary>Grund: die Etappe fehlt im neuen System oder ist dort gelöscht.</summary>
    public const string TaskMissing = "Etappe im neuen System nicht vorhanden oder gelöscht";

    /// <summary>Grund: zur Etappe gibt es im neuen System keine übernommene Rückmeldung.</summary>
    public const string ReportMissing = "Rückmeldung der Etappe im neuen System nicht vorhanden";

    /// <summary>Grund: im neuen System besteht für Rückmeldung, Ressource und «Datum von» schon eine andere Ist-Zeile.</summary>
    public const string ResourceDayTaken = "im neuen System besteht bereits eine andere Ist-Zeile derselben Ressource am selben Datum";

    /// <summary>Grund: Schlüssel der Ressource leer, genau 100'000 oder unbekannte Art.</summary>
    public const string ResourceNotMappable = "Ressource nicht zuordenbar (Schlüssel leer, genau 100'000 oder unbekannte Art)";

    /// <summary>Grund: die Ressource fehlt im neuen System.</summary>
    public const string ResourceMissing = "Ressource im neuen System nicht vorhanden";

    private readonly LegacyKeyWinners<int> _reportWinners = new();
    private readonly LegacyKeyWinners<LegacyResourceDay> _resourceWinners = new();
    private readonly HashSet<int> _tasksWithRows = [];
    private Dictionary<int, OrderReportAssignmentTarget> _blockAssignments = [];
    private Dictionary<OrderReportResourceKey, int?> _blockResourceKeys = [];
    private OrderTextConverter? _texts;
    private OrderImportRun? _resourceRun;
    private int _withInvoice;

    public required OrderImportRun Run { get; init; }

    public required DbContext Context { get; init; }

    /// <summary>Übernommene Etappen nach <c>intOrderTaskID</c> (auch gelöschte).</summary>
    public required IReadOnlyDictionary<int, OrderTaskTarget> Tasks { get; init; }

    /// <summary>Funktionen nach <c>intFunctionID</c>.</summary>
    public required IReadOnlyDictionary<int, Guid> Functions { get; init; }

    /// <summary>Ressourcen des Moduls Mitarbeiter nach Art und altem Schlüssel.</summary>
    public required OrderResourceTargets Resources { get; init; }

    /// <summary>Bereits übernommene Rückmeldungen: alter Schlüssel → Id.</summary>
    public required Dictionary<int, Guid> KnownReports { get; init; }

    /// <summary>Bereits übernommene Ist-Zeilen: alter Schlüssel → Id.</summary>
    public required Dictionary<int, Guid> KnownResources { get; init; }

    /// <summary>Etappe → übernommene, nicht gelöschte Rückmeldung; wächst mit dem ersten Durchgang.</summary>
    public required Dictionary<Guid, Guid> ReportsByTask { get; init; }

    /// <summary>Etappen mit einer im neuen System erfassten Rückmeldung (ohne alten Schlüssel).</summary>
    public required HashSet<Guid> TasksReportedHere { get; init; }

    public required Func<IReadOnlyList<int>, CancellationToken, Task<List<OrderTaskReport>>> LoadReports { get; init; }

    public required Func<IReadOnlyList<int>, CancellationToken, Task<List<OrderTaskReportResource>>> LoadResources { get; init; }

    /// <summary>Zuteilungen zu alten Schlüsseln (<c>intTaskResourceID</c>), je Block.</summary>
    public required Func<IReadOnlyCollection<int>, CancellationToken, Task<Dictionary<int, OrderReportAssignmentTarget>>> LoadAssignments { get; init; }

    /// <summary>
    /// Nicht gelöschte Ist-Zeilen der genannten Rückmeldungen nach ihrem eindeutigen Schlüssel
    /// (Schlüssel → alter Schlüssel der Zeile, <c>null</c> = im neuen System erfasst), je Block.
    /// </summary>
    public required Func<IReadOnlyCollection<Guid>, CancellationToken, Task<Dictionary<OrderReportResourceKey, int?>>> LoadResourceKeys { get; init; }

    public int BlockSize { get; init; } = OrderTaskReportImport.BlockSize;

    /// <summary>Nicht übernommene Ist-Zeilen mit ihren Stunden, je Grund.</summary>
    public OrderReportDroppedHours Dropped { get; } = new();

    /// <summary>
    /// Der Lauf der Ist-Zeilen: derselbe Bericht, aber eigene Befunde. Gleichlautende Befunde beider
    /// Tabellen (z. B. «Etappe fehlt») stünden sonst unter der Schlüsselspalte der falschen Tabelle.
    /// </summary>
    public OrderImportRun ResourceRun => _resourceRun ??= new OrderImportRun(Run.TenantId, Run.DryRun, Run.LegacyCompanyId, Run.Report);

    private OrderTextConverter Texts => _texts ??= new OrderTextConverter(Run, ReportColumn);

    /// <summary>
    /// Prüft beide Exporte, übernimmt dann die Rückmeldungen und danach die Ist-Zeilen und schreibt
    /// die Befunde in den Bericht.
    /// </summary>
    public async Task RunAsync(string reportPath, string resourcePath, string? extraPath, CancellationToken cancellationToken)
    {
        var reports = ReportImport(reportPath);
        var resources = ResourceImport(resourcePath);

        // Zuerst beide Dateien prüfen: Bricht eine ab, ist noch nichts gespeichert. Die Ist-Zeilen
        // zuerst, weil «automatisch rückgemeldet» nur gilt, wenn die Etappe keine Ist-Zeile hat.
        var resourceScan = await resources.ScanAsync(cancellationToken);
        var reportScan = await reports.ScanAsync(cancellationToken);
        await CountExtrasAsync(extraPath, cancellationToken);

        var before = OrderReportCounters.Of(Run.Report);
        await reports.RunAsync(reportScan, cancellationToken);
        before.WriteDifference(Run.Report, ReportTableName);

        before = OrderReportCounters.Of(Run.Report);
        await resources.RunAsync(resourceScan, cancellationToken);
        before.WriteDifference(Run.Report, ResourceTableName);

        if (_withInvoice > 0)
        {
            Run.Report.Issues.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"{_withInvoice} übernommene Ist-Zeilen tragen im Altsystem einen Rechnungsbezug (intInvoiceID); der Verweis folgt mit dem " +
                $"Befehl «{OrderReportLinkImport.Command}», sobald die Rechnungen übernommen sind. Der Status der Rückmeldungen ist übernommen."));
        }

        Run.Finish();
        ResourceRun.Finish();
        Run.Report.Issues.AddRange(Dropped.ToIssues(ResourceColumn));
    }

    /// <summary>Baut die Rückmeldung aus einer Zeile des Altsystems (Entwurf 7, Umsetzungen).</summary>
    /// <param name="row">Die Zeile.</param>
    /// <param name="task">Die Etappe im neuen System.</param>
    /// <param name="record">Befunde vermerken (bei der Anlage; beim Nachführen stehen sie schon im Bericht).</param>
    public OrderTaskReport BuildReport(LegacyOrderTaskReportRow row, OrderTaskTarget task, bool record)
    {
        var (status, isKnown) = OrderReportLegacyValues.Status(row.Status);
        if (!isKnown && record)
        {
            Run.Findings.Add("Status weder 30, 35, 40 noch 45 (intStatus); übernommen als 30 «rückgemeldet»", ReportColumn, row.Id);
            Run.Report.Count(string.Create(
                CultureInfo.InvariantCulture,
                $"Status {(row.Status is { } value ? value.ToString(CultureInfo.InvariantCulture) : "leer")} der Rückmeldung übernommen als 30"));
        }

        var fallback = OrderLegacyValues.Date(row.TaskDateFrom)
            ?? OrderLegacyValues.Date(row.Stamp.CreatedAt)
            ?? DateOnly.FromDateTime(Run.Now.UtcDateTime);
        var period = OrderReportLegacyValues.ReportPeriod(row.DateFrom, row.DateTo, fallback);
        if (period.FromReplaced && record)
        {
            Run.Findings.Add("ohne «Datum von» (dtmDateFrom leer oder 01.01.1900); ersetzt durch das Datum der Etappe", ReportColumn, row.Id);
        }

        var (timeFrom, timeTo) = OrderReportLegacyValues.Times(row.TimeFrom, row.TimeTo);
        var description = Texts.Plain(row.Description, OrderTaskReport.DescriptionMaxLength, "Beschreibung (strDescription)", row.Id, record);
        var isAutomatic = OrderReportLegacyValues.IsAutomatic(row.Description, _tasksWithRows.Contains(row.TaskId));
        if (record)
        {
            if (isAutomatic)
            {
                Run.Report.Count("Rückmeldungen ohne Eingabe («automatisch rückgemeldet», keine Ist-Zeile): IsAutomatic gesetzt");
            }

            if (row.OrderId > 0 && row.TaskOrderId > 0 && row.OrderId != row.TaskOrderId)
            {
                Run.Findings.Add("intOrderID der Rückmeldung weicht vom Auftrag der Etappe ab; massgebend ist die Etappe", ReportColumn, row.Id);
            }
        }

        return OrderTaskReport.CreateImported(
            OrderTaskReportId.New(),
            OrderTaskId.From(task.Id),
            OrderEntryId.From(task.OrderId),
            status,
            isAutomatic,
            description,
            period.From,
            period.To,
            timeFrom,
            timeTo,
            row.Id);
    }

    /// <summary>
    /// Baut die Ist-Zeile aus einer Zeile des Altsystems; <c>null</c>, wenn die Ressource nicht
    /// zuordenbar ist oder im neuen System fehlt (<paramref name="isFailure"/>).
    /// </summary>
    /// <param name="row">Die Zeile.</param>
    /// <param name="taskId">Die Etappe im neuen System.</param>
    /// <param name="reportId">Die Rückmeldung der Etappe im neuen System.</param>
    /// <param name="invoiceId">Rechnung; bei der Anlage leer (folgt mit «order-report-links»), beim Nachführen die bestehende.</param>
    /// <param name="assignments">Zuteilungen des Blocks nach <c>intTaskResourceID</c>.</param>
    /// <param name="record">Befunde vermerken.</param>
    /// <param name="isFailure">Die Ressource fehlt im neuen System; ein späterer Lauf versucht es wieder.</param>
    public OrderTaskReportResource? BuildResource(
        LegacyOrderTaskReportResourceRow row,
        Guid taskId,
        Guid reportId,
        Guid? invoiceId,
        IReadOnlyDictionary<int, OrderReportAssignmentTarget> assignments,
        bool record,
        out bool isFailure)
    {
        isFailure = false;
        if (LegacyResourceKey.Map(row.ResourceType, row.ResourceId) is not { } mapped)
        {
            if (record)
            {
                ResourceRun.Findings.Add(
                    "Ressource nicht zuordenbar (intResourceType/intResourceID: Schlüssel leer, genau 100'000 oder unbekannte Art); im neuen System nicht darstellbar",
                    ResourceColumn,
                    row.Id);
                Dropped.Add(ResourceNotMappable, row.Id, row.HoursWorked, row.Kilometres);
            }

            return null;
        }

        var (map, label) = Resources.Of(mapped.Kind);
        if (!map.TryGetValue(mapped.LegacyId, out var resourceId))
        {
            if (record)
            {
                ResourceRun.Findings.Missing(
                    string.Create(CultureInfo.InvariantCulture, $"intResourceID ({label})"),
                    label,
                    OrderImportRun.NotTaken,
                    mapped.LegacyId,
                    ResourceColumn,
                    row.Id);
                Dropped.Add(ResourceMissing, row.Id, row.HoursWorked, row.Kilometres);
            }

            isFailure = true;
            return null;
        }

        var period = OrderReportLegacyValues.ResourcePeriod(row.DateFrom, row.DateTo, DateFallback(row));
        var (timeFrom, timeTo) = OrderReportLegacyValues.Times(row.TimeFrom, row.TimeTo);
        var (breakHours, wasBreakNegative) = OrderReportLegacyValues.Break(row.BreakHours);
        if (record)
        {
            if (period.FromReplaced)
            {
                ResourceRun.Findings.Add("ohne «Datum von» (dtmDateFrom leer oder 01.01.1900); ersetzt durch das Datum der Etappe", ResourceColumn, row.Id);
            }

            if (period.ToCorrected)
            {
                ResourceRun.Findings.Add("«Datum bis» vor «Datum von»; «Datum bis» = «Datum von»", ResourceColumn, row.Id);
            }

            if (row.HoursWorked < 0m || row.Kilometres < 0m)
            {
                ResourceRun.Findings.Add("Stunden oder Kilometer negativ; unverändert übernommen", ResourceColumn, row.Id);
            }

            if (wasBreakNegative)
            {
                ResourceRun.Findings.Add("Pause negativ (decBreak); übernommen als 0", ResourceColumn, row.Id);
            }
        }

        var data = new TaskReportResourceData
        {
            AssignmentId = Assignment(row, taskId, assignments, record),
            ResourceKind = mapped.Kind,
            ResourceId = resourceId,
            FunctionId = ResourceRun.Reference(Functions, row.FunctionId, "intFunctionID", "Funktion", ResourceColumn, row.Id, record),
            DateFrom = period.From,
            DateTo = period.To,
            TimeFrom = timeFrom,
            TimeTo = timeTo,
            HoursWorked = row.HoursWorked,
            Kilometres = row.Kilometres,
        };

        return OrderTaskReportResource.CreateImported(
            OrderTaskReportResourceId.New(),
            OrderTaskReportId.From(reportId),
            OrderTaskId.From(taskId),
            data,
            breakHours,
            invoiceId,
            row.IsPayrollTransferred,
            OrderReportLegacyValues.PayrollTransferredAt(row.PayrollTransferredAt),
            row.Id);
    }

    private static string? ReportSkipReason(LegacyOrderTaskReportRow row) =>
        OrderTaskRows.SkipReason(row.IsOrderDeleted, row.IsTaskDeleted);

    private OrderTableImport<LegacyOrderTaskReportRow, OrderTaskReport> ReportImport(string path) => new()
    {
        Run = Run,
        Context = Context,
        IdColumn = ReportColumn,
        FilePath = path,
        Parse = LegacyOrderTaskReportRow.Parse,
        Known = KnownReports,
        BlockSize = BlockSize,
        LoadExisting = LoadReports,
        LegacyIdOf = report => report.LegacyId!.Value,
        IdOf = report => report.Id.Value,
        Inspect = InspectReport,
        SkipReason = row => ReportSkipReason(row) ?? (CompetesForTask(row) && _reportWinners.IsSuperseded(row.TaskId, row.Id) ? OtherReportOfTask : null),
        Create = (row, _) => CreateReport(row),
        Update = UpdateReport,
    };

    private OrderTableImport<LegacyOrderTaskReportResourceRow, OrderTaskReportResource> ResourceImport(string path) => new()
    {
        Run = ResourceRun,
        Context = Context,
        IdColumn = ResourceColumn,
        FilePath = path,
        Parse = LegacyOrderTaskReportResourceRow.Parse,
        Known = KnownResources,
        BlockSize = BlockSize,
        LoadExisting = LoadResources,
        LegacyIdOf = resource => resource.LegacyId!.Value,
        IdOf = resource => resource.Id.Value,
        Inspect = InspectResource,
        SkipReason = ResourceSkipReason,
        BeforeBlock = LoadResourceBlockAsync,
        Create = (row, _) => CreateResource(row),
        Update = UpdateResource,
    };

    /// <summary>Die Zeile steht für ihre Etappe zur Wahl: nicht gelöscht, mit Etappe, Etappe und Auftrag nicht gelöscht.</summary>
    private static bool CompetesForTask(LegacyOrderTaskReportRow row) =>
        !row.IsDeleted && row.TaskId > 0 && ReportSkipReason(row) is null;

    private void InspectReport(LegacyOrderTaskReportRow row)
    {
        OrderReportSkips.Record(Run, ReportColumn, row.Id, row.IsDeleted, ReportSkipReason(row));
        if (!CompetesForTask(row))
        {
            return;
        }

        if (_reportWinners.Offer(row.TaskId, row.Id) is { } loser)
        {
            Run.Findings.Add(
                "weitere Rückmeldung derselben Etappe; nicht übernommen (die mit dem höchsten Schlüssel gilt, die Ist-Zeilen hängen an dieser)",
                ReportColumn,
                loser);
        }
    }

    private OrderCreateResult<OrderTaskReport> CreateReport(LegacyOrderTaskReportRow row)
    {
        var task = OrderTaskRows.Find(Run, Tasks, row.TaskId, ReportColumn, row.Id, out var failed);
        if (task is null)
        {
            return failed ? OrderCreate.Failed<OrderTaskReport>() : OrderCreate.NotImported<OrderTaskReport>();
        }

        if (TasksReportedHere.Contains(task.Id))
        {
            Run.Findings.Add("für die Etappe besteht im neuen System bereits eine dort erfasste Rückmeldung; nicht übernommen", ReportColumn, row.Id);
            return OrderCreate.NotImported<OrderTaskReport>();
        }

        if (ReportsByTask.ContainsKey(task.Id))
        {
            // Je Etappe ist die Rückmeldung eindeutig (Entwurf 3.6). Trifft nur zu, wenn eine früher
            // übernommene Rückmeldung derselben Etappe noch besteht (z. B. im neuen System geändert).
            Run.Findings.Add(
                "für die Etappe besteht im neuen System bereits eine andere übernommene Rückmeldung; nicht übernommen (ein späterer Lauf versucht es wieder)",
                ReportColumn,
                row.Id);
            return OrderCreate.Failed<OrderTaskReport>();
        }

        var report = BuildReport(row, task, record: true);
        ReportsByTask[task.Id] = report.Id.Value;
        return OrderCreate.Done(report);
    }

    private bool UpdateReport(OrderTaskReport report, LegacyOrderTaskReportRow row)
    {
        // Die Domäne kennt nach der Anlage nur den Weg der Maske; die Werte des Altsystems baut die
        // Fabrik der Übernahme, geschrieben werden sie Feld für Feld. Etappe und Auftrag bleiben.
        var task = new OrderTaskTarget(report.TaskId.Value, report.OrderId.Value, IsOption: false, IsDeleted: false);
        var desired = BuildReport(row, task, record: false);
        var entry = Context.Entry(report);
        OrderReportSync.Set(entry.Property(entity => entity.Status), desired.Status);
        OrderReportSync.Set(entry.Property(entity => entity.IsAutomatic), desired.IsAutomatic);
        OrderReportSync.Set(entry.Property(entity => entity.Description), desired.Description);
        OrderReportSync.Set(entry.Property(entity => entity.DateFrom), desired.DateFrom);
        OrderReportSync.Set(entry.Property(entity => entity.DateTo), desired.DateTo);
        OrderReportSync.Set(entry.Property(entity => entity.TimeFrom), desired.TimeFrom);
        OrderReportSync.Set(entry.Property(entity => entity.TimeTo), desired.TimeTo);
        return true;
    }

    private async Task LoadResourceBlockAsync(IReadOnlyList<LegacyOrderTaskReportResourceRow> rows, CancellationToken cancellationToken)
    {
        _blockAssignments = await LoadAssignments(rows.Select(row => row.AssignmentId).Where(id => id > 0).Distinct().ToList(), cancellationToken);

        // Nur für Zeilen, die neu entstehen könnten: die Rückmeldungen ihrer Etappen.
        var reportIds = new HashSet<Guid>();
        foreach (var row in rows)
        {
            if (!KnownResources.ContainsKey(row.Id)
                && Tasks.TryGetValue(row.TaskId, out var task)
                && ReportsByTask.TryGetValue(task.Id, out var reportId))
            {
                reportIds.Add(reportId);
            }
        }

        _blockResourceKeys = await LoadResourceKeys(reportIds, cancellationToken);
    }

    private DateOnly DateFallback(LegacyOrderTaskReportResourceRow row) =>
        OrderLegacyValues.Date(row.TaskDateFrom)
        ?? OrderLegacyValues.Date(row.Stamp.CreatedAt)
        ?? DateOnly.FromDateTime(Run.Now.UtcDateTime);

    /// <summary>
    /// Der Schlüssel der Eindeutigkeit, wenn die Zeile zur Wahl steht: nicht gelöscht, Rückmeldung,
    /// Etappe und Auftrag nicht gelöscht, Ressource zuordenbar und im neuen System vorhanden. Eine
    /// Zeile, die ohnehin nicht übernommen wird, verdrängt so keine andere.
    /// </summary>
    private LegacyResourceDay? ResourceDayOf(LegacyOrderTaskReportResourceRow row)
    {
        if (row.IsDeleted || row.IsReportDeleted || row.TaskId <= 0 || OrderTaskRows.SkipReason(row.IsOrderDeleted, row.IsTaskDeleted) is not null)
        {
            return null;
        }

        var dateFrom = OrderReportLegacyValues.ResourcePeriod(row.DateFrom, row.DateTo, DateFallback(row)).From;
        if (OrderReportLegacyValues.ResourceDay(row.TaskId, row.ResourceType, row.ResourceId, dateFrom) is not { } day)
        {
            return null;
        }

        return Resources.Of(day.ResourceKind).Map.ContainsKey(day.ResourceLegacyId) ? day : null;
    }

    private void InspectResource(LegacyOrderTaskReportResourceRow row)
    {
        OrderReportSkips.Record(
            ResourceRun,
            ResourceColumn,
            row.Id,
            row.IsDeleted,
            row.IsReportDeleted ? ReportDeleted : OrderTaskRows.SkipReason(row.IsOrderDeleted, row.IsTaskDeleted));
        if (row.IsDeleted)
        {
            return;
        }

        // Reg. C-060: Spesen und Beträge werden nicht geführt; Zeilen mit einem Wert stehen im Bericht.
        if (row.Expenses != 0m)
        {
            ResourceRun.Findings.Add("Spesen ungleich 0 (decExpenses); nicht übernommen (Reg. C-060)", ResourceColumn, row.Id);
        }

        if (row.Amount != 0m)
        {
            ResourceRun.Findings.Add("Betrag ungleich 0 (decAmount); nicht übernommen (Reg. C-060)", ResourceColumn, row.Id);
        }

        if (!row.IsReportDeleted && row.TaskId > 0)
        {
            _tasksWithRows.Add(row.TaskId);
        }

        if (ResourceDayOf(row) is { } day)
        {
            _resourceWinners.Offer(day, row.Id);
        }
    }

    /// <summary>
    /// Grund, eine Ist-Zeile nicht zu übernehmen. Für eine verdrängte Zeile werden hier auch ihre
    /// Stunden vermerkt (der Ablauf fragt jede Zeile genau einmal).
    /// </summary>
    private string? ResourceSkipReason(LegacyOrderTaskReportResourceRow row)
    {
        if (row.IsReportDeleted)
        {
            return ReportDeleted;
        }

        if (OrderTaskRows.SkipReason(row.IsOrderDeleted, row.IsTaskDeleted) is { } reason)
        {
            return reason;
        }

        if (ResourceDayOf(row) is { } day && _resourceWinners.IsSuperseded(day, row.Id))
        {
            ResourceRun.Findings.Add(
                "weitere Ist-Zeile derselben Ressource am selben «Datum von» in derselben Etappe; nicht übernommen (die mit dem höchsten Schlüssel gilt)",
                ResourceColumn,
                row.Id);
            Dropped.Add(OtherRowOfResourceDay, row.Id, row.HoursWorked, row.Kilometres);
            return OtherRowOfResourceDay;
        }

        return null;
    }

    private OrderCreateResult<OrderTaskReportResource> CreateResource(LegacyOrderTaskReportResourceRow row)
    {
        if (row.TaskId <= 0)
        {
            ResourceRun.Findings.Add(
                "ohne Rückmeldung oder Etappe (intPostOrderTaskID verweist auf keine Rückmeldung mit Etappe); im neuen System nicht darstellbar",
                ResourceColumn,
                row.Id);
            Dropped.Add(WithoutReport, row.Id, row.HoursWorked, row.Kilometres);
            return OrderCreate.NotImported<OrderTaskReportResource>();
        }

        var task = OrderTaskRows.Find(ResourceRun, Tasks, row.TaskId, ResourceColumn, row.Id, out var failed);
        if (task is null)
        {
            Dropped.Add(TaskMissing, row.Id, row.HoursWorked, row.Kilometres);
            return failed ? OrderCreate.Failed<OrderTaskReportResource>() : OrderCreate.NotImported<OrderTaskReportResource>();
        }

        if (!ReportsByTask.TryGetValue(task.Id, out var reportId))
        {
            ResourceRun.Findings.Missing(ReportColumn, "Rückmeldung", OrderImportRun.NotTaken, row.ReportId, ResourceColumn, row.Id);
            Dropped.Add(ReportMissing, row.Id, row.HoursWorked, row.Kilometres);
            return OrderCreate.Failed<OrderTaskReportResource>();
        }

        var resource = BuildResource(row, task.Id, reportId, invoiceId: null, _blockAssignments, record: true, out var resourceFailed);
        if (resource is null)
        {
            return resourceFailed ? OrderCreate.Failed<OrderTaskReportResource>() : OrderCreate.NotImported<OrderTaskReportResource>();
        }

        // Je Rückmeldung, Ressource und «Datum von» ist die Ist-Zeile eindeutig (Entwurf 3.6). Trifft
        // nur zu, wenn im neuen System schon eine andere Zeile besteht (dort erfasst oder geändert).
        var key = new OrderReportResourceKey(reportId, resource.ResourceKind, resource.ResourceId, resource.DateFrom);
        if (_blockResourceKeys.TryGetValue(key, out var takenBy) && takenBy != row.Id)
        {
            ResourceRun.Findings.Add(
                "im neuen System besteht bereits eine andere Ist-Zeile derselben Ressource am selben «Datum von»; nicht übernommen (ein späterer Lauf versucht es wieder)",
                ResourceColumn,
                row.Id);
            Dropped.Add(ResourceDayTaken, row.Id, row.HoursWorked, row.Kilometres);
            return OrderCreate.Failed<OrderTaskReportResource>();
        }

        _blockResourceKeys[key] = row.Id;

        if (_reportWinners.WinnerOf(row.TaskId) is { } winner && winner != row.ReportId)
        {
            Run.Report.Count("Ist-Zeilen einer weiteren Rückmeldung an die geltende Rückmeldung der Etappe gehängt");
        }

        if (OrderReportLegacyValues.InvoiceKey(row.InvoiceId) > 0)
        {
            _withInvoice++;
        }

        return OrderCreate.Done(resource);
    }

    private bool UpdateResource(OrderTaskReportResource resource, LegacyOrderTaskReportResourceRow row)
    {
        // Rückmeldung, Etappe, Rechnungsbezug und Herkunft bleiben; den Rechnungsbezug trägt nur «order-report-links» ein.
        var desired = BuildResource(row, resource.TaskId.Value, resource.ReportId.Value, resource.InvoiceId, _blockAssignments, record: false, out _);
        if (desired is null)
        {
            Run.Report.Count("Ist-Zeile nicht nachgeführt (Ressource im neuen System nicht zuordenbar)");
            return false;
        }

        var entry = Context.Entry(resource);
        OrderReportSync.Set(entry.Property(entity => entity.AssignmentId), desired.AssignmentId);
        OrderReportSync.Set(entry.Property(entity => entity.ResourceKind), desired.ResourceKind);
        OrderReportSync.Set(entry.Property(entity => entity.ResourceId), desired.ResourceId);
        OrderReportSync.Set(entry.Property(entity => entity.FunctionId), desired.FunctionId);
        OrderReportSync.Set(entry.Property(entity => entity.DateFrom), desired.DateFrom);
        OrderReportSync.Set(entry.Property(entity => entity.DateTo), desired.DateTo);
        OrderReportSync.Set(entry.Property(entity => entity.TimeFrom), desired.TimeFrom);
        OrderReportSync.Set(entry.Property(entity => entity.TimeTo), desired.TimeTo);
        OrderReportSync.Set(entry.Property(entity => entity.HoursWorked), desired.HoursWorked);
        OrderReportSync.Set(entry.Property(entity => entity.Kilometres), desired.Kilometres);
        OrderReportSync.Set(entry.Property(entity => entity.BreakHours), desired.BreakHours);
        OrderReportSync.Set(entry.Property(entity => entity.IsPayrollTransferred), desired.IsPayrollTransferred);
        OrderReportSync.Set(entry.Property(entity => entity.PayrollTransferredAt), desired.PayrollTransferredAt);
        return true;
    }

    /// <summary>Die Zuteilung der Zeile: 0 oder unbekannt → leer; eine Zuteilung einer anderen Etappe gilt nicht.</summary>
    private OrderTaskAssignmentId? Assignment(
        LegacyOrderTaskReportResourceRow row,
        Guid taskId,
        IReadOnlyDictionary<int, OrderReportAssignmentTarget> assignments,
        bool record)
    {
        if (row.AssignmentId <= 0)
        {
            return null;
        }

        if (!assignments.TryGetValue(row.AssignmentId, out var assignment))
        {
            if (record)
            {
                Run.Report.Count("Zuteilung (intTaskResourceID) im neuen System nicht vorhanden; Ist-Zeile ohne diesen Verweis übernommen");
            }

            return null;
        }

        if (assignment.TaskId != taskId)
        {
            if (record)
            {
                ResourceRun.Findings.Add("Zuteilung (intTaskResourceID) gehört zu einer anderen Etappe; ohne diesen Verweis übernommen", ResourceColumn, row.Id);
            }

            return null;
        }

        return OrderTaskAssignmentId.From(assignment.Id);
    }

    /// <summary>Zuschläge werden nicht übernommen (Reg. C-060); die freiwillige Datei dient nur dem Nachweis.</summary>
    private async Task CountExtrasAsync(string? extraPath, CancellationToken cancellationToken)
    {
        if (extraPath is null)
        {
            Run.Report.Issues.Add(
                $"Die Datei '{OrderTaskReportImport.ExtraFileName}' fehlt; Zuschläge ({ExtraTableName}, Reg. C-060) sind in diesem Lauf nicht gezählt " +
                "(bei der Analyse enthielt die Tabelle 0 Zeilen).");
            return;
        }

        var rows = 0;
        await foreach (var block in OrderRowReader.ReadBlocksAsync(extraPath, ParseExtra, BlockSize, null, cancellationToken))
        {
            rows += block.Count;
            foreach (var row in block)
            {
                if (row.CompanyId > 0 && row.CompanyId != Run.LegacyCompanyId)
                {
                    continue;
                }

                if (!row.IsDeleted)
                {
                    ResourceRun.Findings.Add($"Zuschlag ({ExtraTableName}); nicht übernommen (Reg. C-060)", ExtraColumn, row.Id);
                }
            }
        }

        Run.Report.Counts[$"{ExtraTableName}: Quellzeilen"] = rows;
    }

    private static LegacyOrderLinkRow ParseExtra(JsonElement row) => new(
        LegacyJson.ReadRequiredInt(row, ExtraColumn),
        OrderJson.Key(row, "intCompanyID"),
        OrderJson.IsDeleted(row),
        OrderJson.Key(row, "intPostTaskResourceID"),
        0);
}
