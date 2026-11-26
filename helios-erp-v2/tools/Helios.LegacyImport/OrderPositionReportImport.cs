using System.Text.Json;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblPostOrderDetail</c>, wie sie <c>exports/order-position-reports.tblPostOrderDetail.sql</c> liefert.</summary>
public sealed class LegacyOrderPositionReportRow : IOrderLegacyRow
{
    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    /// <summary><c>intOrderDID</c>: die Position; 0 = Zusatzposition aus «Hinzufügen».</summary>
    public int PositionId { get; init; }

    /// <summary><c>intOrderID</c> der Zeile; massgebend ist der Auftrag der Etappe.</summary>
    public int OrderId { get; init; }

    /// <summary><c>intOrderTaskID</c>: die Etappe; 0 ohne.</summary>
    public int TaskId { get; init; }

    public bool IsOrderDeleted { get; init; }
    public bool IsTaskDeleted { get; init; }

    /// <summary>Die Position ist im Altsystem gelöscht (<c>tblOrderDetail.dbStatus = 'D'</c>).</summary>
    public bool IsPositionDeleted { get; init; }

    /// <summary><c>intItemID</c>: der Artikel; 0 = Scheinzeile (F-Rm-12).</summary>
    public int ItemId { get; init; }

    /// <summary><c>decQtyPost</c>: «Menge Amort.».</summary>
    public decimal AmortizedQuantity { get; init; }

    /// <summary><c>decPrice</c>: interner Preis.</summary>
    public decimal UnitPrice { get; init; }

    /// <summary><c>decGrossAmount</c>: Betrag des Altsystems; nur zum Vergleich (der Nachbau rechnet ihn).</summary>
    public decimal GrossAmount { get; init; }

    public static LegacyOrderPositionReportRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, "intPostOrderDID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        PositionId = OrderJson.Key(row, "intOrderDID"),
        OrderId = OrderJson.Key(row, "intOrderID"),
        TaskId = OrderJson.Key(row, "intOrderTaskID"),
        IsOrderDeleted = OrderJson.Flag(row, "IsOrderDeleted"),
        IsTaskDeleted = OrderJson.Flag(row, "IsTaskDeleted"),
        IsPositionDeleted = OrderJson.Flag(row, "IsPositionDeleted"),
        ItemId = OrderJson.Key(row, "intItemID"),
        AmortizedQuantity = OrderJson.Decimal(row, "decQtyPost"),
        UnitPrice = OrderJson.Decimal(row, "decPrice"),
        GrossAmount = OrderJson.Decimal(row, "decGrossAmount"),
    };
}

/// <summary>
/// Übernimmt die Amortisationszeilen aus <c>tblPostOrderDetail</c> (Befehl
/// <c>order-position-reports</c>; Entwurf Rückmeldung 3.5 und 7). Vorher «items», «orders»,
/// «order-tasks» und «order-positions»; nach «order-task-reports».
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Wiederholbar über den alten Schlüssel (<c>LegacyId</c>); unberührte Zeilen werden nachgeführt.</item>
/// <item>
/// Massgebend ist die Etappe der Zeile und deren Auftrag, wie im Druck «Amortisation Packmaterial»
/// des Originals (<c>usp_ORDE_LL_GetPostOrderDetail.sql:95-98</c>). Ist die Position im neuen
/// System nicht (mehr) vorhanden, bleibt die Zeile als Zusatzposition; der Bericht nennt sie.
/// </item>
/// <item>Je Position gilt die Zeile mit dem höchsten Schlüssel (Entwurf 3.6).</item>
/// <item>
/// Nummer, Bezeichnung und Art des Artikels kommen aus dem heutigen Artikelstamm. Der Betrag wird
/// gerechnet (RF-10); der Bericht zählt, wie oft der Betrag des Altsystems abweicht (F-Rm-14).
/// </item>
/// <item>
/// Nicht übernommen und im Bericht je Grund gezählt: gelöschte Zeilen, Zeilen gelöschter oder nicht
/// übernommener Etappen und Aufträge, Zeilen ohne Artikel (Scheinzeilen, F-Rm-12) oder mit
/// unbekanntem Artikel. Der Bericht nennt nur alte Schlüssel.
/// </item>
/// </list>
/// </remarks>
public static class OrderPositionReportImport
{
    public const string Command = "order-position-reports";

    public const string SourceFileName = "tblPostOrderDetail.json";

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
        var path = OrderImportRunner.RequireFile(exportDirectory, SourceFileName);

        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblPostOrderDetail",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };
        var run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report);
        var context = services.GetRequiredService<OrderDbContext>();
        var tasks = await OrderTaskRows.RequireTasksAsync(context, tenantId, cancellationToken);
        var items = await OrderImportLookups.ItemsAsync(services.GetRequiredService<ItemDbContext>(), tenantId, cancellationToken);
        if (items.Count == 0)
        {
            throw new InvalidDataException("Im neuen System gibt es keine übernommenen Artikel. Zuerst den Befehl «items» ausführen.");
        }

        var known = (await context.Set<OrderPositionReport>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(entry => entry.TenantId == tenantId && entry.LegacyId != null)
                .Select(entry => new { entry.Id, LegacyId = entry.LegacyId!.Value })
                .ToListAsync(cancellationToken))
            .ToDictionary(entry => entry.LegacyId, entry => entry.Id.Value);

        var table = new OrderPositionReportTable
        {
            Run = run,
            Context = context,
            Tasks = tasks,
            Items = items,
            Known = known,
            LoadExisting = (ids, token) =>
            {
                var wanted = ids.ToList();
                return context.Set<OrderPositionReport>()
                    .IgnoreQueryFilters()
                    .AsTracking()
                    .Where(entry => entry.TenantId == tenantId && entry.LegacyId != null && wanted.Contains(entry.LegacyId!.Value))
                    .ToListAsync(token);
            },
            LoadPositions = (ids, token) => OrderReportLookups.PositionsAsync(context, tenantId, ids, token),
            LoadPositionReports = (ids, token) => OrderReportLookups.PositionReportsAsync(context, tenantId, ids, token),
        };

        await table.RunAsync(path, cancellationToken);
        return report;
    }
}

/// <summary>
/// Der Ablauf des Befehls «order-position-reports». Die Nachschlagetabellen und das Laden bereits
/// übernommener Zeilen kommen von aussen, damit sich Zuordnung, Zählung und Wiederholbarkeit ohne
/// Datenbank prüfen lassen.
/// </summary>
internal sealed class OrderPositionReportTable
{
    public const string Column = "intPostOrderDID";

    /// <summary>Grund: eine weitere Amortisationszeile derselben Position.</summary>
    public const string OtherRowOfPosition = "weitere Amortisationszeile derselben Position (die mit dem höchsten Schlüssel gilt)";

    private readonly LegacyKeyWinners<int> _winners = new();
    private Dictionary<int, OrderReportPositionTarget> _blockPositions = [];
    private Dictionary<Guid, int?> _blockTaken = [];

    public required OrderImportRun Run { get; init; }

    public required DbContext Context { get; init; }

    /// <summary>Übernommene Etappen nach <c>intOrderTaskID</c> (auch gelöschte).</summary>
    public required IReadOnlyDictionary<int, OrderTaskTarget> Tasks { get; init; }

    /// <summary>Momentaufnahme je Artikel nach <c>intItemID</c>.</summary>
    public required IReadOnlyDictionary<int, OrderPositionItem> Items { get; init; }

    /// <summary>Bereits übernommene Amortisationszeilen: alter Schlüssel → Id.</summary>
    public required Dictionary<int, Guid> Known { get; init; }

    public required Func<IReadOnlyList<int>, CancellationToken, Task<List<OrderPositionReport>>> LoadExisting { get; init; }

    /// <summary>Positionen zu alten Schlüsseln (<c>intOrderDID</c>), je Block.</summary>
    public required Func<IReadOnlyCollection<int>, CancellationToken, Task<Dictionary<int, OrderReportPositionTarget>>> LoadPositions { get; init; }

    /// <summary>Nicht gelöschte Amortisationszeilen zu Positionen (Position → alter Schlüssel der Zeile), je Block.</summary>
    public required Func<IReadOnlyCollection<Guid>, CancellationToken, Task<Dictionary<Guid, int?>>> LoadPositionReports { get; init; }

    public int BlockSize { get; init; } = OrderPositionReportImport.BlockSize;

    /// <summary>Prüft den Export, übernimmt die Zeilen und schreibt die Befunde in den Bericht.</summary>
    public async Task RunAsync(string path, CancellationToken cancellationToken)
    {
        var table = new OrderTableImport<LegacyOrderPositionReportRow, OrderPositionReport>
        {
            Run = Run,
            Context = Context,
            IdColumn = Column,
            FilePath = path,
            Parse = LegacyOrderPositionReportRow.Parse,
            Known = Known,
            BlockSize = BlockSize,
            LoadExisting = LoadExisting,
            LegacyIdOf = report => report.LegacyId!.Value,
            IdOf = report => report.Id.Value,
            Inspect = Inspect,
            SkipReason = row => SkipReasonOf(row) ?? (Competes(row) && _winners.IsSuperseded(row.PositionId, row.Id) ? OtherRowOfPosition : null),
            BeforeBlock = LoadBlockAsync,
            Create = (row, _) => Create(row),
            Update = Update,
        };

        var scan = await table.ScanAsync(cancellationToken);
        await table.RunAsync(scan, cancellationToken);
        Run.Finish();
    }

    /// <summary>
    /// Baut die Amortisationszeile aus einer Zeile des Altsystems; den Betrag rechnet die Domäne
    /// (RF-10). Vermerkt, wenn der Betrag des Altsystems abweicht (F-Rm-14).
    /// </summary>
    /// <param name="row">Die Zeile.</param>
    /// <param name="task">Die Etappe im neuen System; ihr Auftrag ist massgebend.</param>
    /// <param name="positionId">Die Position im neuen System; leer = Zusatzposition.</param>
    /// <param name="item">Momentaufnahme des Artikels.</param>
    /// <param name="record">Befunde vermerken.</param>
    public OrderPositionReport Build(LegacyOrderPositionReportRow row, OrderTaskTarget task, Guid? positionId, OrderPositionItem item, bool record)
    {
        var report = OrderPositionReport.Create(
            OrderPositionReportId.New(),
            OrderEntryId.From(task.OrderId),
            OrderTaskId.From(task.Id),
            positionId is { } id ? OrderPositionId.From(id) : null,
            item,
            row.AmortizedQuantity,
            row.UnitPrice,
            row.Id);

        if (record)
        {
            if (OrderReportLegacyValues.AmountDiffers(report.AmortizedQuantity, report.UnitPrice, row.GrossAmount))
            {
                Run.Findings.Add("Betrag des Altsystems (decGrossAmount) weicht von Menge × Preis ab; neu gerechnet (RF-10, F-Rm-14)", Column, row.Id);
            }

            if (!AmortizationRules.IsSelectableItem(item.GroupTypeNumber))
            {
                Run.Report.Count("Artikel heute weder Verkauf (1) noch Miete (3); übernommen (fehlt wie im Original im Druck)");
            }
        }

        return report;
    }

    private static string? SkipReasonOf(LegacyOrderPositionReportRow row) =>
        OrderTaskRows.SkipReason(row.IsOrderDeleted, row.IsTaskDeleted);

    /// <summary>
    /// Die Zeile steht für ihre Position zur Wahl: nicht gelöscht, mit Position, Etappe und Auftrag
    /// nicht gelöscht, Artikel bekannt. Eine Zeile, die ohnehin nicht übernommen wird, verdrängt so
    /// keine andere.
    /// </summary>
    private bool Competes(LegacyOrderPositionReportRow row) =>
        !row.IsDeleted
        && row.PositionId > 0
        && SkipReasonOf(row) is null
        && row.ItemId > 0
        && Items.ContainsKey(row.ItemId);

    private void Inspect(LegacyOrderPositionReportRow row)
    {
        OrderReportSkips.Record(Run, Column, row.Id, row.IsDeleted, SkipReasonOf(row));
        if (!Competes(row))
        {
            return;
        }

        if (_winners.Offer(row.PositionId, row.Id) is { } loser)
        {
            Run.Findings.Add("weitere Amortisationszeile derselben Position; nicht übernommen (die mit dem höchsten Schlüssel gilt)", Column, loser);
        }
    }

    private async Task LoadBlockAsync(IReadOnlyList<LegacyOrderPositionReportRow> rows, CancellationToken cancellationToken)
    {
        _blockPositions = await LoadPositions(rows.Select(row => row.PositionId).Where(id => id > 0).Distinct().ToList(), cancellationToken);
        _blockTaken = await LoadPositionReports(_blockPositions.Values.Select(position => position.Id).Distinct().ToList(), cancellationToken);
    }

    private OrderCreateResult<OrderPositionReport> Create(LegacyOrderPositionReportRow row)
    {
        if (row.ItemId <= 0)
        {
            Run.Findings.Add("ohne Artikel (intItemID leer oder 0; Scheinzeile, F-Rm-12); nicht übernommen", Column, row.Id);
            return OrderCreate.NotImported<OrderPositionReport>();
        }

        if (!Items.TryGetValue(row.ItemId, out var item))
        {
            Run.Findings.Missing("intItemID", "Artikel", OrderImportRun.NotTaken, row.ItemId, Column, row.Id);
            return OrderCreate.Failed<OrderPositionReport>();
        }

        var task = OrderTaskRows.Find(Run, Tasks, row.TaskId, Column, row.Id, out var failed);
        if (task is null)
        {
            return failed ? OrderCreate.Failed<OrderPositionReport>() : OrderCreate.NotImported<OrderPositionReport>();
        }

        Guid? positionId = null;
        if (row.PositionId > 0)
        {
            if (_blockPositions.TryGetValue(row.PositionId, out var position) && !position.IsDeleted)
            {
                if (_blockTaken.TryGetValue(position.Id, out var takenBy) && takenBy != row.Id)
                {
                    // Je Position ist die Amortisationszeile eindeutig (Entwurf 3.6).
                    Run.Findings.Add(
                        "für die Position besteht im neuen System bereits eine andere Amortisationszeile; nicht übernommen (ein späterer Lauf versucht es wieder)",
                        Column,
                        row.Id);
                    return OrderCreate.Failed<OrderPositionReport>();
                }

                if (position.TaskId != task.Id)
                {
                    Run.Findings.Add("Etappe der Position weicht von der Etappe der Zeile ab; massgebend ist die Zeile", Column, row.Id);
                }

                positionId = position.Id;
                _blockTaken[position.Id] = row.Id;
            }
            else
            {
                // Der Druck des Originals zählt die Zeile über ihre Etappe, auch ohne Position.
                Run.Findings.Missing(
                    "intOrderDID",
                    "Position",
                    row.IsPositionDeleted
                        ? "übernommen ohne Position (Position im Altsystem gelöscht; als Zusatzposition)"
                        : "übernommen ohne Position (als Zusatzposition)",
                    row.PositionId,
                    Column,
                    row.Id);
            }
        }

        return OrderCreate.Done(Build(row, task, positionId, item, record: true));
    }

    private bool Update(OrderPositionReport report, LegacyOrderPositionReportRow row)
    {
        if (!Items.TryGetValue(row.ItemId, out var item))
        {
            Run.Report.Count("Amortisationszeile nicht nachgeführt (Artikel im neuen System nicht mehr zuordenbar)");
            return false;
        }

        // Menge, Preis und Betrag samt der Momentaufnahme des Artikels; Auftrag, Etappe und Position
        // bleiben. Die Werte baut die Fabrik der Übernahme (Grenzen der Altdaten), nicht der Weg der Maske.
        var task = new OrderTaskTarget(report.TaskId.Value, report.OrderId.Value, IsOption: false, IsDeleted: false);
        var desired = Build(row, task, report.PositionId?.Value, item, record: false);
        var entry = Context.Entry(report);
        OrderReportSync.Set(entry.Property(entity => entity.ItemId), desired.ItemId);
        OrderReportSync.Set(entry.Property(entity => entity.ItemNumber), desired.ItemNumber);
        OrderReportSync.Set(entry.Property(entity => entity.ItemName), desired.ItemName);
        OrderReportSync.Set(entry.Property(entity => entity.GroupTypeNumber), desired.GroupTypeNumber);
        OrderReportSync.Set(entry.Property(entity => entity.AmortizedQuantity), desired.AmortizedQuantity);
        OrderReportSync.Set(entry.Property(entity => entity.UnitPrice), desired.UnitPrice);
        OrderReportSync.Set(entry.Property(entity => entity.Amount), desired.Amount);
        return true;
    }
}
