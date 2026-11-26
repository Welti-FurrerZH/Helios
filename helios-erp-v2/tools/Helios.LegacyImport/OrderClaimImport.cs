using System.Globalization;
using System.Text.Json;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblOrderClaim</c>, wie sie <c>exports/order-claims.tblOrderClaim.sql</c> liefert.</summary>
public sealed class LegacyOrderClaimRow : IOrderLegacyRow
{
    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);
    public int OrderId { get; init; }
    public bool IsOrderDeleted { get; init; }
    public decimal InsuranceSum { get; init; }
    public int ClaimType { get; init; }
    public int InsuranceType { get; init; }
    public int Originator { get; init; }
    public decimal ClaimAmount { get; init; }
    public DateTime? PaymentDate { get; init; }
    public decimal ClaimPayment { get; init; }
    public DateTime? ClaimDate { get; init; }
    public DateTime? StatusDate { get; init; }
    public int Status { get; init; }
    public string? Description { get; init; }
    public int FranchiseType { get; init; }
    public int CoverageType { get; init; }
    public decimal Compensation { get; init; }
    public string? InsuranceReferenceNo { get; init; }

    public static LegacyOrderClaimRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, "intOrderClaimID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        OrderId = OrderJson.Key(row, "intOrderID"),
        IsOrderDeleted = OrderJson.Flag(row, "IsOrderDeleted"),
        InsuranceSum = OrderJson.Decimal(row, "decInsuranceSum"),
        ClaimType = OrderJson.Int(row, "intClaimType"),
        InsuranceType = OrderJson.Int(row, "intInsuranceType"),
        Originator = OrderJson.Int(row, "intClaimOriginator"),
        ClaimAmount = OrderJson.Decimal(row, "decClaimAmount"),
        PaymentDate = OrderJson.Moment(row, "dtmPaymentDate"),
        ClaimPayment = OrderJson.Decimal(row, "decClaimPayment"),
        ClaimDate = OrderJson.Moment(row, "dtmClaimDate"),
        StatusDate = OrderJson.Moment(row, "dtmStatusDate"),
        Status = OrderJson.Int(row, "intStatus"),
        Description = OrderJson.Text(row, "strClaimDescr"),
        FranchiseType = OrderJson.Int(row, "intFranchiseType"),
        CoverageType = OrderJson.Int(row, "intCoverageType"),
        Compensation = OrderJson.Decimal(row, "decCompensation"),
        InsuranceReferenceNo = OrderJson.Text(row, "strInsuranceReferenceNo"),
    };
}

/// <summary>Eine Zeile aus <c>tblOrderClaimJournal</c>, wie sie <c>exports/order-claims.tblOrderClaimJournal.sql</c> liefert.</summary>
public sealed class LegacyOrderClaimJournalRow : IOrderLegacyRow
{
    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);
    public int ClaimId { get; init; }
    public DateTime? StatusDate { get; init; }
    public int Status { get; init; }
    public DateTime? PaymentDate { get; init; }
    public decimal ClaimPayment { get; init; }

    public static LegacyOrderClaimJournalRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, "intOrderClaimJournalID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        ClaimId = OrderJson.Key(row, "intOrderClaimID"),
        StatusDate = OrderJson.Moment(row, "dtmStatusDate"),
        Status = OrderJson.Int(row, "intStatus"),
        PaymentDate = OrderJson.Moment(row, "dtmPaymentDate"),
        ClaimPayment = OrderJson.Decimal(row, "decClaimPayment"),
    };
}

/// <summary>
/// Übernimmt die Schadenfälle aus <c>tblOrderClaim</c> mit ihrem Journal aus
/// <c>tblOrderClaimJournal</c> (Befehl <c>order-claims</c>; Entwurf Auftrag 3.6, 7). Vorher «orders».
/// </summary>
/// <remarks>
/// Das Journal wird mit <see cref="OrderClaim.Restore"/> unverändert übernommen; R-40 schreibt dabei
/// keinen Eintrag. Die Beschreibung ist reiner Text (RTF wird umgewandelt, Bericht). Bei einem
/// unberührten Schadenfall werden die Angaben nachgeführt (R-40 führt dann das Journal); im
/// Altsystem später hinzugekommene Journaleinträge nennt der Bericht.
/// </remarks>
public static class OrderClaimImport
{
    public const string Command = "order-claims";

    public const string ClaimFileName = "tblOrderClaim.json";

    public const string JournalFileName = "tblOrderClaimJournal.json";

    public const int BlockSize = 500;

    private const string Column = "intOrderClaimID";

    private const string JournalColumn = "intOrderClaimJournalID";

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
        var claimPath = OrderImportRunner.RequireFile(exportDirectory, ClaimFileName);
        var journalPath = OrderImportRunner.RequireFile(exportDirectory, JournalFileName);

        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblOrderClaim/tblOrderClaimJournal",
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

        var texts = new OrderTextConverter(run, Column);
        var journalRows = await OrderRowReader.ReadAllAsync(journalPath, LegacyOrderClaimJournalRow.Parse, cancellationToken);
        var duplicates = journalRows.GroupBy(row => row.Id).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
        if (duplicates.Count > 0)
        {
            throw new InvalidDataException($"Der Export '{JournalFileName}' enthält {JournalColumn} mehrfach: {OrderFindings.JoinIds(duplicates)}.");
        }

        report.SourceRows += journalRows.Count;
        var journalById = journalRows.ToDictionary(row => row.Id);
        var journalByClaim = journalRows
            .Where(row => run.BelongsToCompany(row) && !row.IsDeleted)
            .GroupBy(row => row.ClaimId)
            .ToDictionary(group => group.Key, group => group.OrderBy(row => row.Id).ToList());

        var known = (await context.Set<OrderClaim>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(claim => claim.TenantId == tenantId && claim.LegacyId != null)
                .Select(claim => new { claim.Id, LegacyId = claim.LegacyId!.Value })
                .ToListAsync(cancellationToken))
            .ToDictionary(claim => claim.LegacyId, claim => claim.Id.Value);
        var claimsInExport = new HashSet<int>();
        var journalNotAdded = 0;

        OrderClaimData Build(LegacyOrderClaimRow row, bool record)
        {
            int Number(int value, string field) => run.NotNegative(value, field, Column, row.Id, record);
            return new OrderClaimData
            {
                InsuranceReferenceNo = texts.Line(row.InsuranceReferenceNo, OrderClaim.ReferenceMaxLength, "Referenz der Versicherung (strInsuranceReferenceNo)", row.Id, record),
                ClaimTypeNumber = Number(row.ClaimType, "Art (intClaimType)"),
                OriginatorNumber = Number(row.Originator, "Verursacher (intClaimOriginator)"),
                InsuranceTypeNumber = Number(row.InsuranceType, "Versicherungsart (intInsuranceType)"),
                FranchiseTypeNumber = Number(row.FranchiseType, "Franchise (intFranchiseType)"),
                CoverageTypeNumber = Number(row.CoverageType, "Deckung (intCoverageType)"),
                ClaimDate = OrderLegacyValues.Date(row.ClaimDate),
                InsuranceSum = row.InsuranceSum,
                ClaimAmount = row.ClaimAmount,
                Compensation = row.Compensation,
                PaymentDate = OrderLegacyValues.Date(row.PaymentDate),
                ClaimPayment = row.ClaimPayment,
                StatusDate = OrderLegacyValues.Date(row.StatusDate),
                StatusNumber = Number(row.Status, "Status (intStatus)"),
                Description = texts.Plain(row.Description, OrderClaim.DescriptionMaxLength, "Beschreibung des Schadenfalls (strClaimDescr)", row.Id, record),
            };
        }

        OrderCreateResult<OrderClaim> Create(LegacyOrderClaimRow row, Func<int, Guid?> sameTable)
        {
            if (row.OrderId <= 0)
            {
                run.Findings.Add("ohne Auftrag (intOrderID leer oder 0); im neuen System nicht darstellbar", Column, row.Id);
                return OrderCreate.NotImported<OrderClaim>();
            }

            if (!orders.TryGetValue(row.OrderId, out var order))
            {
                run.Findings.Missing("intOrderID", "Auftrag", OrderImportRun.NotTaken, row.OrderId, Column, row.Id);
                return OrderCreate.Failed<OrderClaim>();
            }

            if (order.IsDeleted)
            {
                run.Findings.Add("Auftrag im neuen System gelöscht; Schadenfall nicht übernommen", Column, row.Id);
                return OrderCreate.NotImported<OrderClaim>();
            }

            var journal = journalByClaim.TryGetValue(row.Id, out var entries)
                ? entries.Select(entry => new OrderClaimJournalData(
                        OrderLegacyValues.Date(entry.StatusDate),
                        Math.Max(0, entry.Status),
                        OrderLegacyValues.Date(entry.PaymentDate),
                        entry.ClaimPayment,
                        entry.Id))
                    .ToList()
                : new List<OrderClaimJournalData>();
            var claim = OrderClaim.Restore(OrderClaimId.New(), OrderEntryId.From(order.Id), Build(row, record: true), journal, row.Id);
            foreach (var entry in claim.Journal)
            {
                var stamp = entry.LegacyId is { } legacyId && journalById.TryGetValue(legacyId, out var source) ? source.Stamp : row.Stamp;
                run.Stamp(entry, stamp);
            }

            report.Count("Journaleinträge übernommen", claim.Journal.Count);
            return OrderCreate.Done(claim);
        }

        bool Update(OrderClaim claim, LegacyOrderClaimRow row)
        {
            claim.Update(Build(row, record: false));
            if (journalByClaim.TryGetValue(row.Id, out var entries))
            {
                var present = claim.Journal.Select(entry => entry.LegacyId).OfType<int>().ToHashSet();
                var missing = entries.Count(entry => !present.Contains(entry.Id));
                if (missing > 0)
                {
                    journalNotAdded += missing;
                    run.Findings.Add("im Altsystem später hinzugekommene Journaleinträge; nicht übernommen (das Journal führt R-40)", Column, row.Id);
                }
            }

            return true;
        }

        var table = new OrderTableImport<LegacyOrderClaimRow, OrderClaim>
        {
            Run = run,
            Context = context,
            IdColumn = Column,
            FilePath = claimPath,
            Parse = LegacyOrderClaimRow.Parse,
            Known = known,
            BlockSize = BlockSize,
            LoadExisting = (ids, token) =>
            {
                var wanted = ids.ToList();
                return context.Set<OrderClaim>()
                    .IgnoreQueryFilters()
                    .AsTracking()
                    .Where(claim => claim.TenantId == tenantId && claim.LegacyId != null && wanted.Contains(claim.LegacyId!.Value))
                    .ToListAsync(token);
            },
            LegacyIdOf = claim => claim.LegacyId!.Value,
            IdOf = claim => claim.Id.Value,
            SkipReason = row => row.IsOrderDeleted ? "Auftrag im Altsystem gelöscht" : null,
            Inspect = row => claimsInExport.Add(row.Id),
            Create = Create,
            Update = Update,
        };

        var scan = await table.ScanAsync(cancellationToken);
        await table.RunAsync(scan, cancellationToken);

        foreach (var entry in journalByClaim.Where(entry => !claimsInExport.Contains(entry.Key)))
        {
            foreach (var line in entry.Value)
            {
                run.Findings.Missing("intOrderClaimID", "Schadenfall im Export", "nicht übernommen (Journaleinträge)", entry.Key, JournalColumn, line.Id);
            }
        }

        if (journalNotAdded > 0)
        {
            report.Issues.Add(string.Create(CultureInfo.InvariantCulture, $"{journalNotAdded} Journaleinträge bereits übernommener Schadenfälle sind im Altsystem später hinzugekommen."));
        }

        run.Finish();
        return report;
    }
}
