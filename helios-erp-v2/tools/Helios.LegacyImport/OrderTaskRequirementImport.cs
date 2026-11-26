using System.Text.Json;
using Helios.Modules.Employee.Infrastructure.Persistence;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblOrderTaskFunctionLicense</c>, wie sie <c>exports/order-task-requirements.tblOrderTaskFunctionLicense.sql</c> liefert.</summary>
public sealed class LegacyOrderTaskRequirementRow : IOrderLegacyRow
{
    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);
    public int OrderId { get; init; }
    public int TaskId { get; init; }
    public bool IsOrderDeleted { get; init; }
    public bool IsTaskDeleted { get; init; }
    public int ReferenceRequirementId { get; init; }
    public int FunctionId { get; init; }
    public int LicenseType { get; init; }
    public decimal Quantity { get; init; }

    public static LegacyOrderTaskRequirementRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, "intOrderTaskFuncLicID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        OrderId = OrderJson.Key(row, "intOrderID"),
        TaskId = OrderJson.Key(row, "intOrderTaskID"),
        IsOrderDeleted = OrderJson.Flag(row, "IsOrderDeleted"),
        IsTaskDeleted = OrderJson.Flag(row, "IsTaskDeleted"),
        ReferenceRequirementId = OrderJson.Key(row, "intReferenceOrderTaskFuncLicID"),
        FunctionId = OrderJson.Key(row, "intFunctionID"),
        LicenseType = OrderJson.Int(row, "intLicenseType"),
        Quantity = OrderJson.Decimal(row, "decQty"),
    };
}

/// <summary>
/// Übernimmt den Bedarf der Etappen an Fähigkeiten und Bewilligungen aus
/// <c>tblOrderTaskFunctionLicense</c> (Befehl <c>order-task-requirements</c>; Entwurf Auftrag 3.5, 7).
/// Vorher «order-tasks» und «resource-functions».
/// </summary>
/// <remarks>
/// Ein Bedarf braucht eine Fähigkeit oder eine Bewilligung; Zeilen ohne beides sind nicht darstellbar
/// (Bericht). Fehlt die Fähigkeit im neuen System und gibt es eine Bewilligung, wird der Bedarf ohne
/// Fähigkeit übernommen; sonst schlägt er fehl. <c>intStatus</c> entfällt (W-06).
/// </remarks>
public static class OrderTaskRequirementImport
{
    public const string Command = "order-task-requirements";

    public const string SourceFileName = "tblOrderTaskFunctionLicense.json";

    public const int BlockSize = 5000;

    private const string Column = "intOrderTaskFuncLicID";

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
            Tables = "tblOrderTaskFunctionLicense",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };
        var run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report);
        var context = services.GetRequiredService<OrderDbContext>();
        var tasks = await OrderTaskRows.RequireTasksAsync(context, tenantId, cancellationToken);
        var functions = await OrderImportLookups.FunctionsAsync(services.GetRequiredService<EmployeeDbContext>(), tenantId, cancellationToken);

        var known = (await context.Set<OrderTaskRequirement>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(requirement => requirement.TenantId == tenantId && requirement.LegacyId != null)
                .Select(requirement => new { requirement.Id, LegacyId = requirement.LegacyId!.Value })
                .ToListAsync(cancellationToken))
            .ToDictionary(requirement => requirement.LegacyId, requirement => requirement.Id.Value);

        // null: nicht darstellbar oder fehlgeschlagen (vermerkt).
        OrderTaskRequirementData? Build(LegacyOrderTaskRequirementRow row, bool record, out bool isFailure)
        {
            isFailure = false;
            var license = run.NotNegative(row.LicenseType, "Bewilligung (intLicenseType)", Column, row.Id, record);
            Guid? functionId = null;
            if (row.FunctionId > 0)
            {
                functionId = run.Reference(
                    functions,
                    row.FunctionId,
                    "intFunctionID",
                    "Fähigkeit",
                    Column,
                    row.Id,
                    record,
                    license > 0 ? OrderImportRun.TakenWithout : OrderImportRun.NotTaken);
                if (functionId is null && license == 0)
                {
                    isFailure = true;
                    return null;
                }
            }
            else if (license == 0)
            {
                if (record)
                {
                    run.Findings.Add("weder Fähigkeit noch Bewilligung; im neuen System nicht darstellbar", Column, row.Id);
                }

                return null;
            }

            var quantity = row.Quantity;
            if (quantity < 0m)
            {
                quantity = 0m;
                if (record)
                {
                    run.Findings.Add("Anzahl (decQty) negativ; übernommen als 0", Column, row.Id);
                }
            }

            return new OrderTaskRequirementData { FunctionId = functionId, LicenseTypeNumber = license, Quantity = quantity };
        }

        OrderCreateResult<OrderTaskRequirement> Create(LegacyOrderTaskRequirementRow row, Func<int, Guid?> sameTable)
        {
            var task = OrderTaskRows.Find(run, tasks, row.TaskId, Column, row.Id, out var failed);
            if (task is null)
            {
                return failed ? OrderCreate.Failed<OrderTaskRequirement>() : OrderCreate.NotImported<OrderTaskRequirement>();
            }

            var data = Build(row, record: true, out var dataFailed);
            if (data is null)
            {
                return dataFailed ? OrderCreate.Failed<OrderTaskRequirement>() : OrderCreate.NotImported<OrderTaskRequirement>();
            }

            OrderTaskRequirementId? source = null;
            if (row.ReferenceRequirementId > 0)
            {
                if (row.ReferenceRequirementId != row.Id && sameTable(row.ReferenceRequirementId) is { } sourceId)
                {
                    source = OrderTaskRequirementId.From(sourceId);
                }
                else
                {
                    run.Findings.Missing(
                        "intReferenceOrderTaskFuncLicID", "Bedarf des Referenzauftrags", OrderImportRun.TakenWithout, row.ReferenceRequirementId, Column, row.Id);
                }
            }

            return OrderCreate.Done(OrderTaskRequirement.Create(
                OrderTaskRequirementId.New(),
                OrderTaskId.From(task.Id),
                data,
                source,
                row.Id));
        }

        bool Update(OrderTaskRequirement requirement, LegacyOrderTaskRequirementRow row)
        {
            var data = Build(row, record: false, out _);
            if (data is null)
            {
                run.Report.Count("Bedarf nicht nachgeführt (weder Fähigkeit noch Bewilligung im neuen System)");
                return false;
            }

            requirement.Update(data);
            return true;
        }

        var table = new OrderTableImport<LegacyOrderTaskRequirementRow, OrderTaskRequirement>
        {
            Run = run,
            Context = context,
            IdColumn = Column,
            FilePath = path,
            Parse = LegacyOrderTaskRequirementRow.Parse,
            Known = known,
            BlockSize = BlockSize,
            LoadExisting = (ids, token) =>
            {
                var wanted = ids.ToList();
                return context.Set<OrderTaskRequirement>()
                    .IgnoreQueryFilters()
                    .AsTracking()
                    .Where(requirement => requirement.TenantId == tenantId && requirement.LegacyId != null && wanted.Contains(requirement.LegacyId!.Value))
                    .ToListAsync(token);
            },
            LegacyIdOf = requirement => requirement.LegacyId!.Value,
            IdOf = requirement => requirement.Id.Value,
            SkipReason = row => OrderTaskRows.SkipReason(row.IsOrderDeleted, row.IsTaskDeleted),
            SameTableReferences = row => [row.ReferenceRequirementId],
            Create = Create,
            Update = Update,
        };

        var scan = await table.ScanAsync(cancellationToken);
        await table.RunAsync(scan, cancellationToken);
        run.Finish();
        return report;
    }
}
