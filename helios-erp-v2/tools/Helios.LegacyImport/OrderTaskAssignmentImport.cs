using System.Globalization;
using System.Text.Json;
using Helios.Modules.Employee.Infrastructure.Persistence;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblOrderTaskResource</c>, wie sie <c>exports/order-task-assignments.tblOrderTaskResource.sql</c> liefert.</summary>
public sealed class LegacyOrderTaskAssignmentRow : IOrderLegacyRow
{
    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);
    public int OrderId { get; init; }
    public int TaskId { get; init; }
    public bool IsOrderDeleted { get; init; }
    public bool IsTaskDeleted { get; init; }

    /// <summary>«Datum von» der Etappe; Ersatz, wenn die Zuteilung kein Datum trägt.</summary>
    public DateTime? TaskDateFrom { get; init; }
    public int ResourceType { get; init; }
    public int ResourceId { get; init; }
    public int FunctionId { get; init; }
    public DateTime? DateFrom { get; init; }
    public DateTime? DateTo { get; init; }
    public DateTime? TimeFrom { get; init; }
    public DateTime? TimeTo { get; init; }
    public DateTime? GrossTimeFrom { get; init; }
    public DateTime? GrossTimeTo { get; init; }
    public bool IsBroken { get; init; }
    public int ScheduleState { get; init; }
    public bool IsWish { get; init; }
    public bool IsLeader { get; init; }
    public int AlternateId { get; init; }
    public int SmsStatus { get; init; }
    public int LocationId { get; init; }
    public string? SmsRemarks { get; init; }
    public string? Mobile { get; init; }

    /// <summary><c>intOrderTaskResourceGroupID</c>: Agentur-Bestellung (Verweis folgt mit «order-links»).</summary>
    public int AgencyOrderId { get; init; }

    public static LegacyOrderTaskAssignmentRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, "intTaskResourceID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        OrderId = OrderJson.Key(row, "intOrderID"),
        TaskId = OrderJson.Key(row, "intOrderTaskID"),
        IsOrderDeleted = OrderJson.Flag(row, "IsOrderDeleted"),
        IsTaskDeleted = OrderJson.Flag(row, "IsTaskDeleted"),
        TaskDateFrom = OrderJson.Moment(row, "dtmTaskDateFrom"),
        ResourceType = OrderJson.Int(row, "intResourceType"),
        ResourceId = OrderJson.Int(row, "intResourceID"),
        FunctionId = OrderJson.Key(row, "intFunctionID"),
        DateFrom = OrderJson.Moment(row, "dtmDateFrom"),
        DateTo = OrderJson.Moment(row, "dtmDateTo"),
        TimeFrom = OrderJson.Moment(row, "dtmTimeFrom"),
        TimeTo = OrderJson.Moment(row, "dtmTimeTo"),
        GrossTimeFrom = OrderJson.Moment(row, "dtmGrossTimeFrom"),
        GrossTimeTo = OrderJson.Moment(row, "dtmGrossTimeTo"),
        IsBroken = OrderJson.Flag(row, "IsBroken"),
        ScheduleState = OrderJson.Int(row, "IsScheduled"),
        IsWish = OrderJson.Flag(row, "IsWish"),
        IsLeader = OrderJson.Flag(row, "IsLeader"),
        AlternateId = OrderJson.Key(row, "intTaskResourceAltID"),
        SmsStatus = OrderJson.Int(row, "intStatusSMS"),
        LocationId = OrderJson.Key(row, "intCompDepLocID"),
        SmsRemarks = OrderJson.Text(row, "strSMSremarks"),
        Mobile = OrderJson.Text(row, "strMobile"),
        AgencyOrderId = OrderJson.Key(row, "intOrderTaskResourceGroupID"),
    };
}

/// <summary>Die Ressourcen des Moduls Mitarbeiter nach Art und altem Schlüssel.</summary>
internal sealed record OrderResourceTargets(
    IReadOnlyDictionary<int, Guid> Employees,
    IReadOnlyDictionary<int, Guid> Vehicles,
    IReadOnlyDictionary<int, Guid> AgencyEmployees,
    IReadOnlyDictionary<int, Guid> AgencyVehicles)
{
    public (IReadOnlyDictionary<int, Guid> Map, string Label) Of(int kind) => kind switch
    {
        OrderResourceKinds.Employee => (Employees, "Mitarbeiter"),
        OrderResourceKinds.Vehicle => (Vehicles, "Fahrzeug"),
        OrderResourceKinds.AgencyEmployee => (AgencyEmployees, "Agenturmitarbeiter"),
        _ => (AgencyVehicles, "Agenturfahrzeug"),
    };
}

/// <summary>
/// Übernimmt die Zuteilungen von Ressourcen an Etappen aus <c>tblOrderTaskResource</c> (Befehl
/// <c>order-task-assignments</c>; Entwurf Auftrag 3.5, 7). Vorher «order-tasks», «employees»,
/// «vehicles», «agency-employees», «agency-vehicles» und «resource-functions».
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// Der alte Schlüssel der Ressource wird mit <see cref="LegacyResourceKey.Map"/> zugeordnet
/// (Agentur-Ressourcen mit <c>intResourceID = intTempResourceID + 100000</c>); genau 100'000, leere
/// Schlüssel und unbekannte Arten sind nicht zuordenbar und stehen im Bericht.
/// </item>
/// <item>«Datum bis» nie vor «Datum von» (R-41); ohne «Datum von» gilt das Datum der Etappe (Bericht).</item>
/// <item>
/// Ersatz-Zuteilung (<c>intTaskResourceAltID</c>) im selben Lauf; die Agentur-Bestellung
/// (<c>intOrderTaskResourceGroupID</c>) trägt «order-links» nach, sobald die Maske sie führt.
/// </item>
/// </list>
/// </remarks>
public static class OrderTaskAssignmentImport
{
    public const string Command = "order-task-assignments";

    public const string SourceFileName = "tblOrderTaskResource.json";

    public const int BlockSize = 5000;

    private const string Column = "intTaskResourceID";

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
            Tables = "tblOrderTaskResource",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };
        var run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report);
        var context = services.GetRequiredService<OrderDbContext>();
        var tasks = await OrderTaskRows.RequireTasksAsync(context, tenantId, cancellationToken);
        var employee = services.GetRequiredService<EmployeeDbContext>();
        var functions = await OrderImportLookups.FunctionsAsync(employee, tenantId, cancellationToken);
        var resources = new OrderResourceTargets(
            await OrderImportLookups.EmployeesAsync(employee, tenantId, cancellationToken),
            await OrderImportLookups.VehiclesAsync(employee, tenantId, cancellationToken),
            await OrderImportLookups.AgencyEmployeesAsync(employee, tenantId, cancellationToken),
            await OrderImportLookups.AgencyVehiclesAsync(employee, tenantId, cancellationToken));
        var locations = (await OrderImportLookups.DepartmentsAsync(systemAdmin, tenantId, cancellationToken)).Locations;
        var texts = new OrderTextConverter(run, Column);
        var withAgencyOrder = 0;

        var known = (await context.Set<OrderTaskAssignment>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(assignment => assignment.TenantId == tenantId && assignment.LegacyId != null)
                .Select(assignment => new { assignment.Id, LegacyId = assignment.LegacyId!.Value })
                .ToListAsync(cancellationToken))
            .ToDictionary(assignment => assignment.LegacyId, assignment => assignment.Id.Value);

        // null: Ressource nicht zuordenbar oder fehlt (vermerkt).
        OrderTaskAssignmentData? Build(LegacyOrderTaskAssignmentRow row, Func<int, Guid?> sameTable, Guid? agencyOrderId, bool record, out bool isFailure)
        {
            isFailure = false;
            if (LegacyResourceKey.Map(row.ResourceType, row.ResourceId) is not { } mapped)
            {
                if (record)
                {
                    run.Findings.Add(
                        "Ressource nicht zuordenbar (intResourceType/intResourceID: Schlüssel leer, genau 100'000 oder unbekannte Art); im neuen System nicht darstellbar",
                        Column,
                        row.Id);
                }

                return null;
            }

            var (map, label) = resources.Of(mapped.Kind);
            if (!map.TryGetValue(mapped.LegacyId, out var resourceId))
            {
                if (record)
                {
                    run.Findings.Missing(
                        string.Create(CultureInfo.InvariantCulture, $"intResourceID ({label})"),
                        label,
                        OrderImportRun.NotTaken,
                        mapped.LegacyId,
                        Column,
                        row.Id);
                }

                isFailure = true;
                return null;
            }

            var dateFrom = OrderLegacyValues.Date(row.DateFrom);
            if (dateFrom is null)
            {
                dateFrom = OrderLegacyValues.Date(row.TaskDateFrom)
                    ?? OrderLegacyValues.Date(row.Stamp.CreatedAt)
                    ?? DateOnly.FromDateTime(run.Now.UtcDateTime);
                if (record)
                {
                    run.Findings.Add("ohne «Datum von» (dtmDateFrom leer oder 01.01.1900); ersetzt durch das Datum der Etappe", Column, row.Id);
                }
            }

            var times = OrderLegacyValues.Times(row.GrossTimeFrom, row.GrossTimeTo, row.TimeFrom, row.TimeTo);
            if (record && times.Correction is OrderTimeCorrection.CustomerTimesDropped or OrderTimeCorrection.AllDropped)
            {
                run.Findings.Add("Zeiten nicht in der Folge Depot von, Kunde von, Kunde bis, Depot bis; nur die stimmigen übernommen", Column, row.Id);
            }

            OrderTaskAssignmentId? alternate = null;
            if (row.AlternateId > 0)
            {
                if (row.AlternateId != row.Id && sameTable(row.AlternateId) is { } alternateId)
                {
                    alternate = OrderTaskAssignmentId.From(alternateId);
                }
                else if (record)
                {
                    run.Findings.Missing("intTaskResourceAltID", "Ersatz-Zuteilung", OrderImportRun.TakenWithout, row.AlternateId, Column, row.Id);
                }
            }

            return new OrderTaskAssignmentData
            {
                ResourceKind = mapped.Kind,
                ResourceId = resourceId,
                FunctionId = run.Reference(functions, row.FunctionId, "intFunctionID", "Fähigkeit", Column, row.Id, record),
                DateFrom = dateFrom.Value,

                // R-41: «Datum bis» nie vor «Datum von»; leer heisst «wie Datum von».
                DateTo = OrderLegacyValues.Date(row.DateTo) ?? dateFrom.Value,
                DepotTimeFrom = times.DepotFrom,
                DepotTimeTo = times.DepotTo,
                CustomerTimeFrom = times.CustomerFrom,
                CustomerTimeTo = times.CustomerTo,
                IsWish = row.IsWish,
                IsLeader = row.IsLeader,
                IsBroken = row.IsBroken,
                ScheduleState = run.NotNegative(row.ScheduleState, "Stand der Disposition (IsScheduled)", Column, row.Id, record),
                SmsStatus = run.NotNegative(row.SmsStatus, "Status der SMS (intStatusSMS)", Column, row.Id, record),
                SmsRemarks = texts.Plain(row.SmsRemarks, OrderTaskAssignment.SmsRemarksMaxLength, "Bemerkung zur SMS (strSMSremarks)", row.Id, record),
                Mobile = texts.Line(row.Mobile, OrderTaskAssignment.MobileMaxLength, "Mobile (strMobile)", row.Id, record),
                LocationId = run.Reference(locations, row.LocationId, "intCompDepLocID", "Standort", Column, row.Id, record),
                AlternateAssignmentId = alternate,
                AgencyOrderId = agencyOrderId,
            };
        }

        OrderCreateResult<OrderTaskAssignment> Create(LegacyOrderTaskAssignmentRow row, Func<int, Guid?> sameTable)
        {
            var task = OrderTaskRows.Find(run, tasks, row.TaskId, Column, row.Id, out var failed);
            if (task is null)
            {
                return failed ? OrderCreate.Failed<OrderTaskAssignment>() : OrderCreate.NotImported<OrderTaskAssignment>();
            }

            var data = Build(row, sameTable, agencyOrderId: null, record: true, out var dataFailed);
            if (data is null)
            {
                return dataFailed ? OrderCreate.Failed<OrderTaskAssignment>() : OrderCreate.NotImported<OrderTaskAssignment>();
            }

            if (row.AgencyOrderId > 0)
            {
                withAgencyOrder++;
            }

            return OrderCreate.Done(OrderTaskAssignment.Create(OrderTaskAssignmentId.New(), OrderTaskId.From(task.Id), data, row.Id));
        }

        bool Update(OrderTaskAssignment assignment, LegacyOrderTaskAssignmentRow row)
        {
            // Die Agentur-Bestellung trägt nur «order-links» ein; sie bleibt.
            Guid? Resolve(int legacyId) => legacyId > 0 && known.TryGetValue(legacyId, out var id) ? id : null;
            var data = Build(row, Resolve, assignment.AgencyOrderId, record: false, out _);
            if (data is null)
            {
                run.Report.Count("Zuteilung nicht nachgeführt (Ressource im neuen System nicht zuordenbar)");
                return false;
            }

            assignment.Update(data);
            return true;
        }

        var table = new OrderTableImport<LegacyOrderTaskAssignmentRow, OrderTaskAssignment>
        {
            Run = run,
            Context = context,
            IdColumn = Column,
            FilePath = path,
            Parse = LegacyOrderTaskAssignmentRow.Parse,
            Known = known,
            BlockSize = BlockSize,
            LoadExisting = (ids, token) =>
            {
                var wanted = ids.ToList();
                return context.Set<OrderTaskAssignment>()
                    .IgnoreQueryFilters()
                    .AsTracking()
                    .Where(assignment => assignment.TenantId == tenantId && assignment.LegacyId != null && wanted.Contains(assignment.LegacyId!.Value))
                    .ToListAsync(token);
            },
            LegacyIdOf = assignment => assignment.LegacyId!.Value,
            IdOf = assignment => assignment.Id.Value,
            SkipReason = row => OrderTaskRows.SkipReason(row.IsOrderDeleted, row.IsTaskDeleted),
            SameTableReferences = row => [row.AlternateId],
            Create = Create,
            Update = Update,
        };

        var scan = await table.ScanAsync(cancellationToken);
        await table.RunAsync(scan, cancellationToken);
        if (withAgencyOrder > 0)
        {
            report.Issues.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"{withAgencyOrder} übernommene Zuteilungen gehören zu einer Agentur-Bestellung (intOrderTaskResourceGroupID); der Verweis folgt mit " +
                $"dem Befehl «order-links», sobald die Maske «Agentur Bestellung» ihre Bestellungen übernimmt."));
        }

        run.Finish();
        return report;
    }
}
