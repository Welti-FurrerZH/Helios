using System.Globalization;
using System.Text.Json;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Order.Infrastructure.Persistence.Orders;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>xst_AutoId</c>, wie sie <c>exports/order-number-counters.xst_AutoId.sql</c> liefert.</summary>
/// <param name="TableName"><c>strTableName</c>: Schlüssel des Zählers, für Aufträge <c>ORDER_NO_&lt;Bereichsnummer&gt;</c>.</param>
/// <param name="Counter"><c>intTableId</c>: zuletzt vergebener Zählerstand.</param>
public sealed record LegacyAutoIdRow(string? TableName, int Counter)
{
    public static LegacyAutoIdRow Parse(JsonElement row) =>
        new(OrderJson.Text(row, "strTableName"), OrderJson.Int(row, "intTableId"));
}

/// <summary>
/// Übernimmt die Zähler der Auftragsnummern aus <c>xst_AutoId</c> (Schlüssel <c>ORDER_NO_%</c>) in
/// <c>orders.order_number_counters</c> (Befehl <c>order-number-counters</c>; Entwurf Auftrag 3.10, 7).
/// Nach «orders».
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// Der Stand des Altsystems wird mit <see cref="OrderLegacyValues.Counter"/> in die zuletzt vergebene
/// volle Nummer umgerechnet (<see cref="OrderNumbering.Compose"/>) und mit der höchsten übernommenen
/// Auftragsnummer des Blocks verglichen; der Zähler erhält das Grössere. Ein vorhandener Zähler wird
/// nur angehoben (<see cref="OrderNumberCounter.RaiseTo"/>), nie gesenkt.
/// </item>
/// <item>
/// F-11: Ist ein Zähler im Altsystem über seinen Block hinausgelaufen, steht er auf der letzten Nummer
/// des Blocks; neue Aufträge dieses Bereichs lehnt der Server dann mit Meldung ab.
/// </item>
/// <item>
/// Der Bericht nennt je Bereichsnummer Stand, höchste Auftragsnummer und den freien Rest des Blocks,
/// dazu Blöcke mit Aufträgen ohne Zähler.
/// </item>
/// </list>
/// </remarks>
public static class OrderNumberCounterImport
{
    public const string Command = "order-number-counters";

    public const string SourceFileName = "xst_AutoId.json";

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
            Tables = "xst_AutoId (ORDER_NO_%)",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };

        var rows = await OrderRowReader.ReadAllAsync(path, LegacyAutoIdRow.Parse, cancellationToken);
        report.SourceRows = rows.Count;

        // Je Bereichsnummer ein Zähler; kommt ein Schlüssel mehrfach vor (Gross-/Kleinschreibung), gilt der höchste Stand.
        var counters = new SortedDictionary<int, int>();
        foreach (var row in rows)
        {
            if (!OrderLegacyValues.TryParseCounterKey(row.TableName, out var departmentNumber))
            {
                continue;
            }

            if (counters.TryGetValue(departmentNumber, out var previous))
            {
                report.Issues.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Zähler der Bereichsnummer {departmentNumber} mehrfach in xst_AutoId; übernommen ist der höhere Stand."));
                counters[departmentNumber] = Math.Max(previous, row.Counter);
            }
            else
            {
                counters[departmentNumber] = row.Counter;
            }
        }

        report.Count("Zeilen anderer Zähler in xst_AutoId (nicht Aufträge)", rows.Count - counters.Count);

        var context = services.GetRequiredService<OrderDbContext>();
        var numbers = await context.Set<OrderEntry>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(order => order.TenantId == tenantId)
            .Select(order => order.Number)
            .ToListAsync(cancellationToken);
        var highestByBlock = numbers
            .Where(number => number > 0)
            .GroupBy(number => number / OrderNumbering.BlockSize)
            .ToDictionary(group => group.Key, group => (Highest: group.Max(), Count: group.Count()));

        var existing = (await context.Set<OrderNumberCounter>()
                .AsTracking()
                .Where(counter => counter.TenantId == tenantId)
                .ToListAsync(cancellationToken))
            .ToDictionary(counter => counter.DepartmentNumber);

        foreach (var (departmentNumber, counterValue) in counters)
        {
            var legacy = OrderLegacyValues.Counter(departmentNumber, counterValue);
            if (departmentNumber > OrderNumbering.MaxDepartmentNumber)
            {
                report.NotImported++;
                report.Issues.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Zähler ORDER_NO_{departmentNumber}: die Bereichsnummer ergibt keinen Nummernblock (höchstens {OrderNumbering.MaxDepartmentNumber}); nicht übernommen."));
                continue;
            }

            var (first, last) = OrderNumbering.Block(departmentNumber);
            var highest = highestByBlock.TryGetValue(departmentNumber, out var block) ? block.Highest : 0;
            var target = Math.Max(legacy.IsInBlock ? legacy.LastNumber : last, highest);
            if (!legacy.IsInBlock)
            {
                report.Issues.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Zähler ORDER_NO_{departmentNumber}: Stand {counterValue} ergibt die Nummer {legacy.LastNumber} ausserhalb des Blocks {first} bis {last} " +
                    $"(F-11, im Altsystem in den nächsten Block gelaufen). Der Zähler steht auf dem Ende des Blocks; neue Aufträge dieses Bereichs lehnt der Server ab."));
            }

            if (existing.TryGetValue(departmentNumber, out var counter))
            {
                var before = counter.LastNumber;
                counter.RaiseTo(target);
                if (counter.LastNumber != before)
                {
                    report.Updated++;
                }
                else
                {
                    report.Unchanged++;
                }
            }
            else
            {
                context.Add(OrderNumberCounter.Create(tenantId, departmentNumber, target));
                report.Imported++;
            }

            var used = Math.Max(target, first - 1);
            report.Issues.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"Bereichsnummer {departmentNumber}: Zählerstand alt {counterValue}, letzte Nummer {target} ({OrderNumbering.Format(target)}), " +
                $"höchste übernommene Auftragsnummer {highest}, frei im Block {Math.Max(0, last - used)} von {OrderNumbering.MaxSerial}."));
        }

        foreach (var (blockNumber, block) in highestByBlock.OrderBy(entry => entry.Key))
        {
            if (!counters.ContainsKey(blockNumber))
            {
                report.Issues.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Block {blockNumber}: {block.Count} Aufträge (höchste Nummer {block.Highest}), aber kein Zähler ORDER_NO_{blockNumber} im Altsystem; " +
                    $"die Nummernvergabe beginnt nach der höchsten vorhandenen Nummer."));
            }
        }

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        report.Batches = 1;
        return report;
    }
}
