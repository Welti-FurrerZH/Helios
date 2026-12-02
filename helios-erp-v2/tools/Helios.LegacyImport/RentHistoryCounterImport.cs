using System.Globalization;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Counters;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Stock;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Setzt den Zähler der Projektbuchungen «rent-export-key» (Befehl <c>rent-history-counter</c>; Entwurf
/// Mietkonto 7.2, 7.4, R-54; Gesamtplan 3.3, G-W23). Damit bleibt der Schlüssel <c>xsdId</c> in der
/// Abacus-Zwischendatenbank eindeutig: die erste Projektbuchung des Nachbaus liegt über der letzten des
/// Altsystems.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// Neuer Stand = das Grösste aus dem Zähler <c>xst_trtCustRentHistoryDetail</c> des Altsystems
/// (<c>xst_AutoId.json</c>), dem höchsten Schlüssel im Mietverlauf des neuen Systems und dem bisherigen
/// Stand. Eine Anweisung, die nie senkt (Muster <c>InvoiceNumberCounterImport</c>); beliebig wiederholbar.
/// </item>
/// <item>
/// Reihenfolge (R-54): Der Befehl läuft vor dem ersten Nachtlauf «Mietverlauf». Tragen schon Einträge
/// Schlüssel bis zum alten Stand, meldet der Bericht sie als Fehler (Rückgabewert 2).
/// </item>
/// <item>Der Bericht nennt nur Zählerstände und Anzahlen.</item>
/// </list>
/// </remarks>
public static class RentHistoryCounterImport
{
    public const string Command = "rent-history-counter";

    public const string CounterFile = "xst_AutoId.json";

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

    /// <summary>Stand des Zählers <see cref="RentLegacyValues.HistoryCounterKey"/> im Export; <c>null</c>, wenn er fehlt.</summary>
    internal static async Task<long?> ReadLegacyCounterAsync(string path, CancellationToken cancellationToken)
    {
        var rows = await OrderRowReader.ReadAllAsync(path, LegacyRentCounterRow.Parse, cancellationToken);
        return rows.FirstOrDefault(row => string.Equals(row.TableName, RentLegacyValues.HistoryCounterKey, StringComparison.OrdinalIgnoreCase))?.Value;
    }

    /// <summary>
    /// Die Anweisung, die den Zähler hebt und nie senkt. Platzhalter: {0} Mandant, {1} Schlüssel, {2} Stand.
    /// </summary>
    /// <param name="table">Tabelle mit Schema aus dem Modell, z. B. <c>warehouse.warehouse_counters</c>.</param>
    internal static string UpsertSql(string table, string tenantColumn, string keyColumn, string valueColumn) =>
        $$"""
        INSERT INTO {{table}} ({{tenantColumn}}, {{keyColumn}}, {{valueColumn}})
        VALUES ({0}, {1}, {2})
        ON CONFLICT ({{tenantColumn}}, {{keyColumn}}) DO UPDATE
        SET {{valueColumn}} = GREATEST({{table}}.{{valueColumn}}, EXCLUDED.{{valueColumn}})
        """;

    /// <summary>Die Anweisung mit Tabelle und Spalten aus dem Modell des Lagers.</summary>
    internal static string UpsertSqlFor(WarehouseDbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var entity = context.Model.FindEntityType(typeof(WarehouseCounter))
            ?? throw new InvalidOperationException("Der Zähler des Lagers fehlt im Modell.");
        var table = entity.GetSchemaQualifiedTableName()
            ?? throw new InvalidOperationException("Die Tabelle der Zähler des Lagers fehlt im Modell.");
        var store = Microsoft.EntityFrameworkCore.Metadata.StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
        string Column(string property) => entity.FindProperty(property)?.GetColumnName(store)
            ?? throw new InvalidOperationException($"Die Spalte {property} der Zähler des Lagers fehlt im Modell.");

        return UpsertSql(table, Column(nameof(WarehouseCounter.TenantId)), Column(nameof(WarehouseCounter.Key)), Column(nameof(WarehouseCounter.Value)));
    }

    private static async Task<OrderImportReport> ImportAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var counterPath = OrderImportRunner.RequireFile(exportDirectory, CounterFile);
        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "xst_AutoId (" + RentLegacyValues.HistoryCounterKey + ")",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
            SourceRows = 1,
        };

        var context = services.GetRequiredService<WarehouseDbContext>();
        var entries = context.Set<RentHistoryEntry>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(entry => entry.TenantId == tenantId);
        var flow = new RentHistoryCounterFlow
        {
            Report = report,
            DryRun = dryRun,
            LegacyCounter = await ReadLegacyCounterAsync(counterPath, cancellationToken),

            // Beide über den eindeutigen Index (tenant_id, export_key).
            LoadHighest = async ct => await entries.MaxAsync(entry => (long?)entry.ExportKey, ct) ?? 0L,
            CountKeysUpTo = (last, ct) => entries.CountAsync(entry => entry.ExportKey <= last, ct),
            LoadCurrent = ct => context.Set<WarehouseCounter>()
                .AsNoTracking()
                .Where(counter => counter.TenantId == tenantId && counter.Key == WarehouseCounterKeys.RentExportKey)
                .Select(counter => (long?)counter.Value)
                .FirstOrDefaultAsync(ct),

            // Eine Anweisung, die nie senkt: auch wenn der Lauf zur selben Zeit Schlüssel vergibt.
            Raise = (target, ct) => context.Database.ExecuteSqlRawAsync(
                UpsertSqlFor(context),
                [tenantId, WarehouseCounterKeys.RentExportKey, target],
                ct),
        };

        await flow.RunAsync(cancellationToken);
        return report;
    }
}

/// <summary>
/// Ablauf von <c>rent-history-counter</c> ohne Datenbank: Lesen und Heben kommen von aussen, damit Zählung,
/// Probelauf und die Prüfung der Reihenfolge (R-54) ohne Datenbank prüfbar sind.
/// </summary>
internal sealed class RentHistoryCounterFlow
{
    public required OrderImportReport Report { get; init; }

    public required bool DryRun { get; init; }

    /// <summary>Stand <c>xst_trtCustRentHistoryDetail</c> aus <c>xst_AutoId.json</c>; <c>null</c>, wenn er fehlt.</summary>
    public required long? LegacyCounter { get; init; }

    /// <summary>Höchster Schlüssel im Mietverlauf des Mandanten (auch gelöschter Einträge), sonst 0.</summary>
    public required Func<CancellationToken, Task<long>> LoadHighest { get; init; }

    /// <summary>Anzahl Einträge des Mandanten (auch gelöschte) mit Schlüssel bis zur Grenze.</summary>
    public required Func<long, CancellationToken, Task<int>> CountKeysUpTo { get; init; }

    /// <summary>Bisheriger Stand des Zählers, <c>null</c> = keiner.</summary>
    public required Func<CancellationToken, Task<long?>> LoadCurrent { get; init; }

    /// <summary>Hebt den Zähler auf den Stand (nie im Probelauf).</summary>
    public required Func<long, CancellationToken, Task<int>> Raise { get; init; }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (LegacyCounter is null)
        {
            Report.Issues.Add($"xst_AutoId.json nennt keinen Zähler {RentLegacyValues.HistoryCounterKey}; es zählen der höchste Schlüssel und der Stand im neuen System.");
        }

        var highestHere = await LoadHighest(cancellationToken);
        var current = await LoadCurrent(cancellationToken);
        var target = RentLegacyValues.CounterValue(LegacyCounter, highestHere, current ?? 0L);
        if (current is null)
        {
            Report.Imported = 1;
        }
        else if (target > current)
        {
            Report.Updated = 1;
        }
        else
        {
            Report.Unchanged = 1;
        }

        await CheckOrderAsync(highestHere, cancellationToken);
        if (!DryRun && (current is null || target > current))
        {
            await Raise(target, cancellationToken);
            Report.Batches = 1;
        }

        Report.Issues.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"Zähler {WarehouseCounterKeys.RentExportKey}: Altsystem {(LegacyCounter is { } value ? value.ToString(CultureInfo.InvariantCulture) : "fehlt")}, " +
            $"höchster Schlüssel im neuen System {highestHere}, bisheriger Stand {(current is { } before ? before.ToString(CultureInfo.InvariantCulture) : "keiner")}; " +
            $"neuer Stand {target} (nächste Projektbuchung {target + 1})."));
    }

    /// <summary>
    /// R-54: Lief der Nachtlauf «Mietverlauf» vor diesem Befehl, begannen seine Schlüssel bei 1 und stimmen mit
    /// <c>xsdId</c> des Altsystems in <c>trtProjektBuchung</c> überein. Der Zähler wird trotzdem gehoben (alle
    /// späteren Schlüssel sind sicher); die betroffenen Einträge meldet der Bericht als Fehler (Rückgabewert 2).
    /// </summary>
    private async Task CheckOrderAsync(long highestHere, CancellationToken cancellationToken)
    {
        if (LegacyCounter is not { } legacy || legacy <= 0 || highestHere <= 0)
        {
            return;
        }

        var colliding = await CountKeysUpTo(legacy, cancellationToken);
        if (colliding <= 0)
        {
            return;
        }

        Report.Failed += colliding;
        Report.Issues.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"R-54: {colliding} Einträge des Mietverlaufs tragen Schlüssel bis {legacy} (Stand des Altsystems): der Nachtlauf «Mietverlauf» " +
            $"lief vor rent-history-counter. Diese Schlüssel sind im Altsystem schon als xsdId in trtProjektBuchung vergeben; die Einträge " +
            $"nicht an Abacus übergeben, bevor das geklärt ist (die Liste der Projektbuchungen mit AfterKey = höchste xsdId überspringt sie)."));
    }
}
