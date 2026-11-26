using System.Text.Json;
using Helios.Modules.Address.Infrastructure.Persistence;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblOrderAddress</c>, wie sie <c>exports/order-task-addresses.tblOrderAddress.sql</c> liefert.</summary>
public sealed class LegacyOrderTaskAddressRow : IOrderLegacyRow
{
    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);
    public int OrderId { get; init; }
    public int TaskId { get; init; }
    public bool IsOrderDeleted { get; init; }
    public bool IsTaskDeleted { get; init; }
    public int ReferenceAddressId { get; init; }
    public int Kind { get; init; }
    public int SortOrder { get; init; }
    public string? Company { get; init; }
    public string? Name { get; init; }
    public string? FirstName { get; init; }
    public string? Street { get; init; }
    public string? AddressLine2 { get; init; }
    public string? Zip { get; init; }
    public string? City { get; init; }
    public int CountryId { get; init; }
    public string? Phone1 { get; init; }
    public string? Phone2 { get; init; }
    public string? Mobile { get; init; }
    public string? Floor { get; init; }
    public string? Distance { get; init; }
    public string? Elevator { get; init; }
    public string? Remarks { get; init; }
    public bool IsOnDeliveryNote { get; init; }

    public static LegacyOrderTaskAddressRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, "intOrderAddressID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        OrderId = OrderJson.Key(row, "intOrderID"),
        TaskId = OrderJson.Key(row, "intOrderTaskID"),
        IsOrderDeleted = OrderJson.Flag(row, "IsOrderDeleted"),
        IsTaskDeleted = OrderJson.Flag(row, "IsTaskDeleted"),
        ReferenceAddressId = OrderJson.Key(row, "intReferenceOrderAddressID"),
        Kind = OrderJson.Int(row, "intType"),
        SortOrder = OrderJson.Int(row, "intSort"),
        Company = OrderJson.Text(row, "strCompanyName"),
        Name = OrderJson.Text(row, "strName"),
        FirstName = OrderJson.Text(row, "strFirstName"),
        Street = OrderJson.Text(row, "strAddress1"),
        AddressLine2 = OrderJson.Text(row, "strAddress2"),
        Zip = OrderJson.Text(row, "strZip"),
        City = OrderJson.Text(row, "strCity"),
        CountryId = OrderJson.Key(row, "intCountryID"),
        Phone1 = OrderJson.Text(row, "strPhone1"),
        Phone2 = OrderJson.Text(row, "strPhone2"),
        Mobile = OrderJson.Text(row, "strMobile"),
        Floor = OrderJson.Text(row, "strFloor"),
        Distance = OrderJson.Text(row, "strDistance"),
        Elevator = OrderJson.Text(row, "strElevator"),
        Remarks = OrderJson.Text(row, "strRemarks"),
        IsOnDeliveryNote = OrderJson.Flag(row, "IsOnDeliveryNote"),
    };
}

/// <summary>
/// Übernimmt die Lade- und Abladeadressen der Etappen aus <c>tblOrderAddress</c> (Befehl
/// <c>order-task-addresses</c>; Entwurf Auftrag 3.5, 7). Vorher «order-tasks» und «countries».
/// </summary>
/// <remarks>
/// Die Adresse ist eine Abschrift ohne Verweis auf den Adressstamm. Adressen ohne Etappe
/// (<c>intOrderTaskID</c> leer) sind im neuen System nicht darstellbar und stehen im Bericht. Die
/// Bemerkung ist reiner Text (RTF wird umgewandelt, Bericht). Unberührte Adressen werden nachgeführt.
/// </remarks>
public static class OrderTaskAddressImport
{
    public const string Command = "order-task-addresses";

    public const string SourceFileName = "tblOrderAddress.json";

    public const int BlockSize = 2000;

    private const string Column = "intOrderAddressID";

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
            Tables = "tblOrderAddress",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };
        var run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report);
        var context = services.GetRequiredService<OrderDbContext>();
        var tasks = await OrderTaskRows.RequireTasksAsync(context, tenantId, cancellationToken);
        var countries = await OrderImportLookups.CountriesAsync(services.GetRequiredService<AddressDbContext>(), tenantId, cancellationToken);
        var texts = new OrderTextConverter(run, Column);

        var known = (await context.Set<OrderTaskAddress>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(address => address.TenantId == tenantId && address.LegacyId != null)
                .Select(address => new { address.Id, LegacyId = address.LegacyId!.Value })
                .ToListAsync(cancellationToken))
            .ToDictionary(address => address.LegacyId, address => address.Id.Value);

        OrderTaskAddressData Build(LegacyOrderTaskAddressRow row, bool record)
        {
            string Line(string? value, int maxLength, string field) => texts.Line(value, maxLength, field, row.Id, record);
            return new OrderTaskAddressData
            {
                Kind = run.NotNegative(row.Kind, "Art der Adresse (intType)", Column, row.Id, record),
                Company = Line(row.Company, OrderTaskAddress.TextMaxLength, "Firma (strCompanyName)"),
                Name = Line(row.Name, OrderTaskAddress.TextMaxLength, "Name (strName)"),
                FirstName = Line(row.FirstName, OrderTaskAddress.TextMaxLength, "Vorname (strFirstName)"),
                Street = Line(row.Street, OrderTaskAddress.TextMaxLength, "Strasse (strAddress1)"),
                AddressLine2 = Line(row.AddressLine2, OrderTaskAddress.TextMaxLength, "Adresszeile 2 (strAddress2)"),
                Zip = Line(row.Zip, OrderTaskAddress.TextMaxLength, "PLZ (strZip)"),
                City = Line(row.City, OrderTaskAddress.TextMaxLength, "Ort (strCity)"),
                CountryId = run.Reference(countries, row.CountryId, "intCountryID", "Land", Column, row.Id, record),
                Phone1 = Line(row.Phone1, OrderTaskAddress.PhoneMaxLength, "Telefon 1 (strPhone1)"),
                Phone2 = Line(row.Phone2, OrderTaskAddress.PhoneMaxLength, "Telefon 2 (strPhone2)"),
                Mobile = Line(row.Mobile, OrderTaskAddress.PhoneMaxLength, "Mobile (strMobile)"),
                Floor = Line(row.Floor, OrderTaskAddress.TextMaxLength, "Stockwerk (strFloor)"),
                Distance = Line(row.Distance, OrderTaskAddress.TextMaxLength, "Distanz (strDistance)"),
                Elevator = Line(row.Elevator, OrderTaskAddress.TextMaxLength, "Lift (strElevator)"),
                Remarks = texts.Plain(row.Remarks, OrderTaskAddress.RemarksMaxLength, "Bemerkung der Adresse (strRemarks)", row.Id, record),
                PrintOnMaterialSlip = row.IsOnDeliveryNote,
            };
        }

        OrderCreateResult<OrderTaskAddress> Create(LegacyOrderTaskAddressRow row, Func<int, Guid?> sameTable)
        {
            var task = OrderTaskRows.Find(run, tasks, row.TaskId, Column, row.Id, out var failed);
            if (task is null)
            {
                return failed ? OrderCreate.Failed<OrderTaskAddress>() : OrderCreate.NotImported<OrderTaskAddress>();
            }

            OrderTaskAddressId? source = null;
            if (row.ReferenceAddressId > 0)
            {
                if (row.ReferenceAddressId != row.Id && sameTable(row.ReferenceAddressId) is { } sourceId)
                {
                    source = OrderTaskAddressId.From(sourceId);
                }
                else
                {
                    run.Findings.Missing(
                        "intReferenceOrderAddressID", "Adresse des Referenzauftrags", OrderImportRun.TakenWithout, row.ReferenceAddressId, Column, row.Id);
                }
            }

            var address = OrderTaskAddress.Create(
                OrderTaskAddressId.New(),
                OrderTaskId.From(task.Id),
                run.NotNegative(row.SortOrder, "Reihenfolge (intSort)", Column, row.Id, record: true),
                Build(row, record: true),
                source,
                row.Id);
            return OrderCreate.Done(address);
        }

        bool Update(OrderTaskAddress address, LegacyOrderTaskAddressRow row)
        {
            address.Update(Build(row, record: false));
            address.ChangeSortOrder(Math.Max(0, row.SortOrder));
            return true;
        }

        var table = new OrderTableImport<LegacyOrderTaskAddressRow, OrderTaskAddress>
        {
            Run = run,
            Context = context,
            IdColumn = Column,
            FilePath = path,
            Parse = LegacyOrderTaskAddressRow.Parse,
            Known = known,
            BlockSize = BlockSize,
            LoadExisting = (ids, token) =>
            {
                var wanted = ids.ToList();
                return context.Set<OrderTaskAddress>()
                    .IgnoreQueryFilters()
                    .AsTracking()
                    .Where(address => address.TenantId == tenantId && address.LegacyId != null && wanted.Contains(address.LegacyId!.Value))
                    .ToListAsync(token);
            },
            LegacyIdOf = address => address.LegacyId!.Value,
            IdOf = address => address.Id.Value,
            SkipReason = row => OrderTaskRows.SkipReason(row.IsOrderDeleted, row.IsTaskDeleted),
            SameTableReferences = row => [row.ReferenceAddressId],
            Create = Create,
            Update = Update,
        };

        var scan = await table.ScanAsync(cancellationToken);
        await table.RunAsync(scan, cancellationToken);
        run.Finish();
        return report;
    }
}
