using System.Globalization;
using System.Text.Json;
using Helios.Modules.Finance.Infrastructure.Persistence;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Pricing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblOrderDetail</c>, wie sie <c>exports/order-positions.tblOrderDetail.sql</c> liefert.</summary>
public sealed class LegacyOrderPositionRow : IOrderLegacyRow
{
    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);
    public int OrderId { get; init; }
    public int TaskId { get; init; }
    public bool IsOrderDeleted { get; init; }
    public bool IsTaskDeleted { get; init; }
    public int ReferencePositionId { get; init; }
    public int ItemId { get; init; }
    public decimal GrossFactor { get; init; }
    public decimal Factor { get; init; }
    public decimal Quantity { get; init; }
    public decimal DeliveredQuantity { get; init; }
    public decimal Price { get; init; }
    public decimal PriceForeign { get; init; }
    public decimal Discount { get; init; }
    public decimal Net { get; init; }
    public decimal Discount1Amount { get; init; }
    public decimal Discount2Amount { get; init; }
    public decimal Discount3Amount { get; init; }
    public decimal Discount4Amount { get; init; }
    public decimal Total { get; init; }
    public decimal NetForeign { get; init; }
    public decimal Discount1AmountForeign { get; init; }
    public decimal Discount2AmountForeign { get; init; }
    public decimal Discount3AmountForeign { get; init; }
    public decimal Discount4AmountForeign { get; init; }
    public decimal TotalForeign { get; init; }
    public int? Status { get; init; }
    public int InvoiceId { get; init; }
    public int OrderType { get; init; }
    public string? Room { get; init; }

    public static LegacyOrderPositionRow Parse(JsonElement row) => new()
    {
        Id = LegacyJson.ReadRequiredInt(row, "intOrderDID"),
        CompanyId = OrderJson.Key(row, "intCompanyID"),
        IsDeleted = OrderJson.IsDeleted(row),
        Stamp = OrderJson.Stamp(row),
        OrderId = OrderJson.Key(row, "intOrderID"),
        TaskId = OrderJson.Key(row, "intOrderTaskID"),
        IsOrderDeleted = OrderJson.Flag(row, "IsOrderDeleted"),
        IsTaskDeleted = OrderJson.Flag(row, "IsTaskDeleted"),
        ReferencePositionId = OrderJson.Key(row, "intReferenceOrderDID"),
        ItemId = OrderJson.Key(row, "intItemID"),
        GrossFactor = OrderJson.Decimal(row, "decGrossHRPeriod"),
        Factor = OrderJson.Decimal(row, "decHRPeriod"),
        Quantity = OrderJson.Decimal(row, "decQty"),
        DeliveredQuantity = OrderJson.Decimal(row, "decQtyDelivered"),
        Price = OrderJson.Decimal(row, "decPrice"),
        PriceForeign = OrderJson.Decimal(row, "decPriceFC"),
        Discount = OrderJson.Decimal(row, "decDiscount"),
        Net = OrderJson.Decimal(row, "decNetAmount"),
        Discount1Amount = OrderJson.Decimal(row, "decDiscAmount"),
        Discount2Amount = OrderJson.Decimal(row, "decDiscAmount2"),
        Discount3Amount = OrderJson.Decimal(row, "decDiscAmount3"),
        Discount4Amount = OrderJson.Decimal(row, "decDiscAmount4"),
        Total = OrderJson.Decimal(row, "decGrossAmount"),
        NetForeign = OrderJson.Decimal(row, "decNetAmountFC"),
        Discount1AmountForeign = OrderJson.Decimal(row, "decDiscAmountFC"),
        Discount2AmountForeign = OrderJson.Decimal(row, "decDiscAmountFC2"),
        Discount3AmountForeign = OrderJson.Decimal(row, "decDiscAmountFC3"),
        Discount4AmountForeign = OrderJson.Decimal(row, "decDiscAmountFC4"),
        TotalForeign = OrderJson.Decimal(row, "decGrossAmountFC"),
        Status = OrderJson.NullableInt(row, "intStatus"),
        InvoiceId = OrderJson.Key(row, "intInvoiceID"),
        OrderType = OrderJson.Int(row, "intOrderTyp"),
        Room = OrderJson.Text(row, "strRoom"),
    };
}

/// <summary>
/// Übernimmt die Positionen aus <c>tblOrderDetail</c> (Befehl <c>order-positions</c>; Entwurf Auftrag,
/// Abschnitt 7). Vorher «orders», «order-tasks» und «items».
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>1.39 Mio. Zeilen: gelesen und gespeichert in Blöcken je ganzen Aufträgen (Export nach <c>intOrderID</c> sortiert).</item>
/// <item>
/// Momentaufnahme des Artikels (Nummer, Bezeichnung, Art und Lagermiete der Gruppe, Rabatt,
/// Pauschalpreis, Inland-MwSt.) aus dem heutigen Artikelstamm. Beträge werden <b>unverändert</b>
/// übernommen (über <see cref="OrderPosition.ApplyCalculation"/>), nicht neu gerechnet.
/// </item>
/// <item>
/// Je Auftrag zählt der Bericht, ob die Neuberechnung nach Abschnitt 4 um mehr als 0.05 von der
/// übernommenen Auftragssumme abweicht. Im Pauschal-Modus bildet der Befehl die Summen des Auftrags
/// aus den Positionen (<see cref="PriceCalculator.Summarize"/>).
/// </item>
/// <item>
/// Rechnung (<c>intInvoiceID</c>): der Verweis folgt mit «order-links», sobald die Rechnungen übernommen
/// sind; der Status der Position wird übernommen. Gelöschte Positionen und Positionen gelöschter
/// Etappen mit Rechnungsbezug nennt der Bericht.
/// </item>
/// </list>
/// </remarks>
public static class OrderPositionImport
{
    public const string Command = "order-positions";

    public const string SourceFileName = "tblOrderDetail.json";

    /// <summary>Zeilen je Block; ein Block endet erst mit dem letzten Auftrag.</summary>
    public const int BlockSize = 5000;

    /// <summary>Abweichung der Neuberechnung, ab der der Bericht einen Auftrag nennt (Entwurf 7).</summary>
    public const decimal RecalculationTolerance = 0.05m;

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
            Tables = "tblOrderDetail",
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

        var currencies = await OrderCurrencies.LoadAsync(services.GetRequiredService<FinanceDbContext>(), tenantId, cancellationToken);
        var orders = await OrderImportLookups.OrdersAsync(context, tenantId, cancellationToken);
        var known = await KnownAsync(context, tenantId, cancellationToken);
        var positions = new OrderPositionImporter(run, context, tasks, orders, items, known, currencies.RoundTotalsToFiveCentimes);

        var table = new OrderTableImport<LegacyOrderPositionRow, OrderPosition>
        {
            Run = run,
            Context = context,
            IdColumn = OrderPositionImporter.Column,
            FilePath = path,
            Parse = LegacyOrderPositionRow.Parse,
            Known = known,
            BlockSize = BlockSize,
            GroupKey = row => row.OrderId,
            LoadExisting = (ids, token) =>
            {
                var wanted = ids.ToList();
                return context.Set<OrderPosition>()
                    .IgnoreQueryFilters()
                    .AsTracking()
                    .Where(position => position.TenantId == tenantId && position.LegacyId != null && wanted.Contains(position.LegacyId!.Value))
                    .ToListAsync(token);
            },
            LegacyIdOf = position => position.LegacyId!.Value,
            IdOf = position => position.Id.Value,
            SkipReason = row => OrderTaskRows.SkipReason(row.IsOrderDeleted, row.IsTaskDeleted),
            SameTableReferences = row => [row.ReferencePositionId],
            Inspect = positions.Inspect,
            BeforeBlock = positions.PrepareBlockAsync,
            AfterBlock = positions.CompleteBlockAsync,
            Create = positions.Create,
            Update = positions.Update,
        };

        var scan = await table.ScanAsync(cancellationToken);
        await table.RunAsync(scan, cancellationToken);
        positions.Finish();
        run.Finish();
        return report;
    }

    private static async Task<Dictionary<int, Guid>> KnownAsync(OrderDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var positions = await context.Set<OrderPosition>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(position => position.TenantId == tenantId && position.LegacyId != null)
            .Select(position => new { position.Id, LegacyId = position.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        var map = new Dictionary<int, Guid>(positions.Count);
        foreach (var position in positions)
        {
            map.TryAdd(position.LegacyId, position.Id.Value);
        }

        return map;
    }
}

/// <summary>Kopfwerte eines Auftrags, die die Rechnung der Positionen braucht.</summary>
internal sealed record OrderPricingHead(
    int LegacyId,
    decimal DiscountPercent,
    decimal Discount2Percent,
    decimal Discount3Percent,
    decimal Discount4Percent,
    decimal ExchangeRate,
    bool IsFlatRate,
    decimal FlatTotal,
    decimal FlatTotalForeign);

/// <summary>Anlegen und Nachführen der Positionen; je Block Reihenfolge, Summen und Neuberechnung.</summary>
internal sealed class OrderPositionImporter(
    OrderImportRun run,
    OrderDbContext context,
    IReadOnlyDictionary<int, OrderTaskTarget> tasks,
    IReadOnlyDictionary<int, OrderTarget> orders,
    IReadOnlyDictionary<int, OrderPositionItem> items,
    IReadOnlyDictionary<int, Guid> known,
    bool roundTotalsToFiveCentimes)
{
    public const string Column = "intOrderDID";

    private const string Deviation =
        "Neuberechnung nach Abschnitt 4 weicht um mehr als 0.05 von der übernommenen Auftragssumme ab (Beträge unverändert übernommen)";

    private static readonly PricingOptions Options = new();

    private readonly OrderTextConverter _texts = new(run, Column);
    private readonly Dictionary<int, int> _sequences = new();
    private readonly Dictionary<Guid, OrderPricingHead> _heads = new();
    private readonly Dictionary<Guid, OrderTotals> _totals = new();
    private int _compared;
    private int _flatTotalsApplied;
    private int _withInvoice;

    /// <summary>Erster Durchgang: gelöschte Zeilen mit Rechnungsbezug vormerken.</summary>
    public void Inspect(LegacyOrderPositionRow row)
    {
        if (row.InvoiceId <= 0)
        {
            return;
        }

        if (row.IsOrderDeleted)
        {
            run.Findings.Add("gelöschter Auftrag mit verrechneten Positionen (nicht übernommen)", "intOrderID", row.OrderId);
        }
        else if (row.IsTaskDeleted)
        {
            run.Findings.Add("gelöschte Etappe mit verrechneten Positionen (nicht übernommen)", "intOrderTaskID", row.TaskId);
        }
        else if (row.IsDeleted)
        {
            run.Findings.Add("gelöschte Position mit Rechnungsbezug (nicht übernommen)", Column, row.Id);
        }
    }

    /// <summary>Vor jedem Block: Reihenfolge je Etappe, Kopfwerte und Summen der Aufträge.</summary>
    public async Task PrepareBlockAsync(IReadOnlyList<LegacyOrderPositionRow> rows, CancellationToken cancellationToken)
    {
        // Reihenfolge der Erfassung: Rang der Position in ihrer Etappe nach altem Schlüssel. Zurückgestellte
        // Zeilen behalten den Rang aus ihrem Block (TryAdd).
        var counters = new Dictionary<int, int>();
        foreach (var row in rows.Where(Counts).OrderBy(row => row.TaskId).ThenBy(row => row.Id))
        {
            var next = counters.GetValueOrDefault(row.TaskId) + 1;
            counters[row.TaskId] = next;
            _sequences.TryAdd(row.Id, next);
        }

        _heads.Clear();
        _totals.Clear();
        var orderIds = rows
            .Select(row => tasks.TryGetValue(row.TaskId, out var task) ? task.OrderId : Guid.Empty)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .Select(OrderEntryId.From)
            .ToList();
        if (orderIds.Count == 0)
        {
            return;
        }

        var heads = await context.Set<OrderEntry>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(order => orderIds.Contains(order.Id))
            .Select(order => new
            {
                order.Id,
                order.LegacyId,
                order.DiscountPercent,
                order.Discount2Percent,
                order.Discount3Percent,
                order.Discount4Percent,
                order.ExchangeRate,
                order.IsFlatRate,
                order.FlatTotal,
                order.FlatTotalForeign,
            })
            .ToListAsync(cancellationToken);
        foreach (var head in heads)
        {
            _heads[head.Id.Value] = new OrderPricingHead(
                head.LegacyId ?? 0,
                head.DiscountPercent,
                head.Discount2Percent,
                head.Discount3Percent,
                head.Discount4Percent,
                head.ExchangeRate,
                head.IsFlatRate,
                head.FlatTotal,
                head.FlatTotalForeign);
        }

        var totals = await context.Set<OrderTotals>()
            .IgnoreQueryFilters()
            .AsTracking()
            .Where(entry => orderIds.Contains(entry.Id))
            .ToListAsync(cancellationToken);
        foreach (var entry in totals)
        {
            _totals[entry.Id.Value] = entry;
        }
    }

    public OrderCreateResult<OrderPosition> Create(LegacyOrderPositionRow row, Func<int, Guid?> sameTable)
    {
        var task = OrderTaskRows.Find(run, tasks, row.TaskId, Column, row.Id, out var failed);
        if (task is null)
        {
            return failed ? OrderCreate.Failed<OrderPosition>() : OrderCreate.NotImported<OrderPosition>();
        }

        if (row.OrderId > 0 && orders.TryGetValue(row.OrderId, out var order) && order.Id != task.OrderId)
        {
            run.Findings.Add("intOrderID weicht vom Auftrag der Etappe ab; massgebend ist die Etappe", Column, row.Id);
        }

        if (row.ItemId <= 0)
        {
            run.Findings.Add("ohne Artikel (intItemID leer oder 0); im neuen System nicht darstellbar", Column, row.Id);
            return OrderCreate.NotImported<OrderPosition>();
        }

        if (!items.TryGetValue(row.ItemId, out var item))
        {
            run.Findings.Missing("intItemID", "Artikel", OrderImportRun.NotTaken, row.ItemId, Column, row.Id);
            return OrderCreate.Failed<OrderPosition>();
        }

        var data = Build(row, record: true);
        var id = OrderPositionId.New();
        var position = OrderPosition.Create(
            id,
            OrderEntryId.From(task.OrderId),
            OrderTaskId.From(task.Id),
            _sequences.GetValueOrDefault(row.Id),
            item,
            data,
            SameTable(row, sameTable),
            row.Id);
        position.ApplyCalculation(LegacyResult(id.Value, data.DiscountPercent, row));
        position.SetInvoice(null, Status(row, record: true));
        position.SetDeliveredQuantity(row.DeliveredQuantity);

        if (row.InvoiceId > 0)
        {
            _withInvoice++;
        }

        return OrderCreate.Done(position);
    }

    public bool Update(OrderPosition position, LegacyOrderPositionRow row)
    {
        var data = Build(row, record: false);
        position.Update(data);
        position.ApplyCalculation(LegacyResult(position.Id.Value, data.DiscountPercent, row));
        position.SetInvoice(position.InvoiceId, Status(row, record: false));
        position.SetDeliveredQuantity(row.DeliveredQuantity);
        return true;
    }

    /// <summary>
    /// Nach jedem Block: je Auftrag die Summen im Pauschal-Modus aus den Positionen und der Vergleich
    /// mit der Neuberechnung nach Abschnitt 4 (nur Bericht).
    /// </summary>
    public Task CompleteBlockAsync(IReadOnlyList<LegacyOrderPositionRow> rows, CancellationToken cancellationToken)
    {
        // Der Rang ist vergeben; nur zurückgestellte Zeilen (noch ohne Id) brauchen ihn noch.
        foreach (var row in rows)
        {
            if (known.ContainsKey(row.Id) || !Counts(row))
            {
                _sequences.Remove(row.Id);
            }
        }

        var byOrder = rows
            .Where(Counts)
            .Where(row => tasks.ContainsKey(row.TaskId) && items.ContainsKey(row.ItemId) && known.ContainsKey(row.Id))
            .GroupBy(row => tasks[row.TaskId].OrderId);

        foreach (var group in byOrder)
        {
            if (!_heads.TryGetValue(group.Key, out var head))
            {
                continue;
            }

            var lines = new List<(PriceLine Line, PriceLineResult Result)>();
            foreach (var row in group)
            {
                var key = known[row.Id];
                var item = items[row.ItemId];
                var discount = OrderLegacyValues.Percent(row.Discount);
                var line = new PriceLine(
                    key,
                    PriceLineKinds.FromItemGroup(item.GroupTypeNumber, item.IsWarehouseRent),
                    tasks[row.TaskId].IsOption,
                    row.Quantity,
                    row.Factor,
                    row.Price,
                    row.PriceForeign,
                    discount,
                    item.IsDiscountAllowed,
                    item.IsFlatPrice,
                    item.VatCodeId);
                lines.Add((line, LegacyResult(key, discount, row)));
            }

            var header = new PriceHeader(
                head.DiscountPercent,
                head.Discount2Percent,
                head.Discount3Percent,
                head.Discount4Percent,
                head.ExchangeRate,
                roundTotalsToFiveCentimes,
                head.IsFlatRate,
                head.FlatTotal,
                head.FlatTotalForeign);
            _totals.TryGetValue(group.Key, out var totals);

            if (head.IsFlatRate)
            {
                // Pauschal-Modus: Das Altsystem führt die Summen der Zeilen nicht am Kopf (R-21).
                if (totals is not null && IsUntouchedTotals(totals))
                {
                    try
                    {
                        totals.Apply(PriceCalculator.Summarize(header, lines, Options).LineTotals, run.Now);
                        _flatTotalsApplied++;
                    }
                    catch (DomainException exception)
                    {
                        run.Findings.Add($"Summen im Pauschal-Modus nicht gebildet: {exception.Message}", "intOrderID", head.LegacyId);
                    }
                }

                continue;
            }

            if (totals is null)
            {
                continue;
            }

            var recalculated = PriceCalculator.Calculate(header, lines.Select(entry => entry.Line).ToList(), Options).Totals.Home.Total;
            _compared++;
            if (Math.Abs(recalculated - totals.TotalAmount) > OrderPositionImport.RecalculationTolerance)
            {
                run.Findings.Add(Deviation, "intOrderID", head.LegacyId);
            }
        }

        return Task.CompletedTask;
    }

    public void Finish()
    {
        run.Report.Count("Aufträge mit Neuberechnung verglichen (ohne Pauschal-Modus)", _compared);
        run.Report.Count("Summen im Pauschal-Modus aus den Positionen gebildet", _flatTotalsApplied);
        if (_withInvoice > 0)
        {
            run.Report.Issues.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"{_withInvoice} übernommene Positionen tragen eine Rechnung (intInvoiceID); der Verweis folgt mit dem Befehl «order-links», " +
                $"sobald die Rechnungen übernommen sind. Der Status der Positionen ist übernommen."));
        }
    }

    /// <summary>Die Summen sind seit der Übernahme nie gerechnet oder nur von der Übernahme geschrieben.</summary>
    private static bool IsUntouchedTotals(OrderTotals totals) =>
        totals.CalculatedAt is null || LegacyPriceLists.IsImportStamp(totals.ModifiedBy);

    /// <summary>Die Zeile wird übernommen (nicht gelöscht, Auftrag und Etappe nicht gelöscht).</summary>
    private static bool Counts(LegacyOrderPositionRow row) => !row.IsDeleted && !row.IsOrderDeleted && !row.IsTaskDeleted;

    private OrderPositionData Build(LegacyOrderPositionRow row, bool record) => new()
    {
        Quantity = row.Quantity,
        Factor = row.Factor,
        UnitPrice = row.Price,
        UnitPriceForeign = row.PriceForeign,
        DiscountPercent = run.Percent(row.Discount, "Rabatt der Position (decDiscount)", Column, row.Id, record),
        GrossFactor = row.GrossFactor,
        OrderTypeNumber = run.NotNegative(row.OrderType, "Auftragsart der Position (intOrderTyp)", Column, row.Id, record),
        Room = _texts.Line(row.Room, OrderPosition.RoomMaxLength, "Raum (strRoom)", row.Id, record),
    };

    /// <summary>Die Beträge des Altsystems unverändert als Ergebnis der Zeile (Entwurf 7).</summary>
    private static PriceLineResult LegacyResult(Guid key, decimal discountPercent, LegacyOrderPositionRow row) => new(
        key,
        discountPercent,
        new PriceAmounts(row.Net, row.Discount1Amount, row.Discount2Amount, row.Discount3Amount, row.Discount4Amount, row.Total),
        new PriceAmounts(
            row.NetForeign,
            row.Discount1AmountForeign,
            row.Discount2AmountForeign,
            row.Discount3AmountForeign,
            row.Discount4AmountForeign,
            row.TotalForeign));

    private OrderPositionId? SameTable(LegacyOrderPositionRow row, Func<int, Guid?> sameTable)
    {
        if (row.ReferencePositionId <= 0)
        {
            return null;
        }

        if (row.ReferencePositionId != row.Id && sameTable(row.ReferencePositionId) is { } id)
        {
            return OrderPositionId.From(id);
        }

        run.Findings.Missing("intReferenceOrderDID", "Position des Referenzauftrags", OrderImportRun.TakenWithout, row.ReferencePositionId, Column, row.Id);
        return null;
    }

    private int Status(LegacyOrderPositionRow row, bool record)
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
}
