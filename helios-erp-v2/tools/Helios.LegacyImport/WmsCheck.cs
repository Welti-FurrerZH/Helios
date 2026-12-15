using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Prüfungen nach der WMS-Übernahme (Befehl <c>wms-check</c>; Entwurf 7.6); schreibt nichts. Liest die Exporte im
/// Ordner (fehlende Dateien entfallen mit Hinweis) und die Altschlüssel. Ergebnis nur im Bericht.
/// </summary>
public static class WmsCheck
{
    public const string Command = "wms-check";

    public const string DocumentFile = "WMS_tblDocument.json";

    public const string ShareFile = "WMS_tblWarehouseShare.json";

    public static Task<int> RunAsync(IServiceProvider services, string exportDirectory, Guid tenantId, bool dryRun, string? reportPath, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        return OrderImportRunner.RunAsync(reportPath, () => CheckAsync(services, exportDirectory, tenantId, cancellationToken), cancellationToken);
    }

    private static async Task<OrderImportReport> CheckAsync(IServiceProvider services, string exportDirectory, Guid tenantId, CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(services.GetRequiredService<SystemAdminDbContext>(), tenantId, cancellationToken);
        var report = new OrderImportReport { Command = Command, Tables = "Exporte der WMS-Übernahme (nur Prüfung)", DryRun = true, LegacyCompanyId = legacyCompanyId };
        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var check = new WmsCheckFlow
        {
            Run = new OrderImportRun(tenantId, true, legacyCompanyId, report),
            Directory = Path.GetFullPath(exportDirectory),
            LocationKeys = await WmsImportLookups.LegacyKeysAsync(warehouse, tenantId, WmsLegacyEntities.Location, cancellationToken),
            UserKeys = await WmsImportLookups.LegacyKeysAsync(warehouse, tenantId, WmsLegacyEntities.User, cancellationToken),
            Targets = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["wms_clients"] = await warehouse.Set<WmsClient>().IgnoreQueryFilters().CountAsync(client => client.TenantId == tenantId && client.LegacyId != null, cancellationToken),
                ["wms_items"] = await warehouse.Set<WmsItem>().IgnoreQueryFilters().CountAsync(item => item.TenantId == tenantId && item.LegacyId != null, cancellationToken),
                ["serial_numbers (WMS)"] = await warehouse.Set<SerialNumber>().IgnoreQueryFilters().CountAsync(serial => serial.TenantId == tenantId && serial.Origin == DataOrigin.Wms, cancellationToken),
                ["serial_numbers (ERP)"] = await warehouse.Set<SerialNumber>().IgnoreQueryFilters().CountAsync(serial => serial.TenantId == tenantId && serial.Origin == DataOrigin.Erp, cancellationToken),
                ["wms_orders"] = await warehouse.Set<WmsOrder>().IgnoreQueryFilters().CountAsync(order => order.TenantId == tenantId && order.LegacyId != null, cancellationToken),
                ["wms_stock_history_runs"] = await warehouse.Set<WmsStockHistoryRun>().IgnoreQueryFilters().CountAsync(run => run.TenantId == tenantId, cancellationToken),
            },
        };

        await check.RunAsync(cancellationToken);
        return report;
    }
}

/// <summary>Prüfungen von <c>wms-check</c> ohne Datenbank (Exporte und Altschlüssel kommen von aussen).</summary>
internal sealed class WmsCheckFlow
{
    public required OrderImportRun Run { get; init; }

    public required string Directory { get; init; }

    public required IReadOnlyDictionary<int, Guid> LocationKeys { get; init; }

    public required IReadOnlyDictionary<int, Guid> UserKeys { get; init; }

    /// <summary>Zeilen je Zieltabelle (übernommen).</summary>
    public required IReadOnlyDictionary<string, int> Targets { get; init; }

    private OrderImportReport Report => Run.Report;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        foreach (var (table, count) in Targets)
        {
            Report.Count("Ziel " + table, count);
        }

        if (await ReadAsync(WmsClientImport.ClientFile, WmsClientRow.Parse, cancellationToken) is { } clients)
        {
            Report.Count("Export tblCompanyDepartment", clients.Count);
            foreach (var client in clients.Where(client => !client.IsDeleted && client.CustomerId <= 0))
            {
                Run.Findings.Add("Lagerkunde ohne Kunde (intCustomerID)", WmsClientRow.IdColumn, client.Id);
            }
        }

        var items = await ReadAsync(WmsItemImport.ItemFile, WmsItemRow.Parse, cancellationToken);
        if (items is not null)
        {
            Report.Count("Export tblItem", items.Count);
            foreach (var group in items.Where(item => !item.IsDeleted && WmsItemImportFlow.IsClientItem(item, _ => true))
                .GroupBy(item => (item.ClientId, (item.Number ?? string.Empty).Trim().ToUpperInvariant())).Where(group => group.Count() > 1))
            {
                group.OrderBy(item => item.Id).Skip(1).ToList().ForEach(item => Run.Findings.Add("Kundenartikel mit doppelter Nummer je Lagerkunde (WR-11)", WmsItemRow.IdColumn, item.Id));
            }
        }

        if (await ReadAsync(WmsSerialImport.SerialFile, WmsSerialRow.Parse, cancellationToken) is { } serials)
        {
            Report.Count("Export tblItemSerialNo (WMS)", serials.Count);
            var clientOf = items?.ToDictionary(item => item.Id, item => item.ClientId) ?? [];
            foreach (var serial in serials.Where(serial => !serial.IsDeleted && serial.Status is 1 or 2))
            {
                var (_, cause) = WmsLegacyValues.WmsBin(serial.MappingId, serial.MappingType, serial.MappingParentId, serial.IsMappingDeleted, parent => LocationKeys.ContainsKey(parent) ? parent : (int?)null);
                if (cause != WmsSerialBinCause.Resolved)
                {
                    Report.Count($"an Lager ohne Fach: Lagerkunde {clientOf.GetValueOrDefault(serial.ItemId)}, Zustand {serial.Status}, {WmsLegacyValues.CauseText(cause)}");
                }
            }

            if (await ReadAsync(WmsStockImport.DetailFile, json => WmsDetail.Parse(json), cancellationToken) is { } exported)
            {
                // Eine Bestandszeile mit zwei Zuordnungen steht zweimal im Export; es zählt eine (wie wms-stock).
                var details = WmsLegacyValues.OneMappingPerDetail(exported, detail => detail.Id, detail => detail.MappingId, detail => detail.IsMappingDeleted);
                var stock = details.Where(detail => !detail.IsDeleted && !detail.IsMappingDeleted && detail.Quantity > 0)
                    .GroupBy(detail => (detail.ParentMappingId, detail.ItemId)).ToDictionary(group => group.Key, group => group.Sum(detail => detail.Quantity));
                var counted = serials.Where(serial => !serial.IsDeleted && serial.Status is 1 or 2 && serial.MappingType == WmsLegacyValues.StockLineMappingType && serial.MappingParentId is not null)
                    .GroupBy(serial => (serial.MappingParentId!.Value, serial.ItemId)).ToDictionary(group => group.Key, group => (decimal)group.Count());
                var withSerials = items?.Where(item => item.HasSerialNumbers).Select(item => item.Id).ToHashSet() ?? [];
                var deviations = stock.Keys.Union(counted.Keys).Count(key => stock.GetValueOrDefault(key) != counted.GetValueOrDefault(key) && withSerials.Contains(key.Item2));
                Report.Count("Bestand ≠ Zahl der Seriennummern je Artikel und Fach (WR-23; nur Artikel mit Seriennummern)", deviations);
            }
        }

        if (await ReadAsync(WmsStockImport.JournalFile, json => WmsJournal.Parse(json), cancellationToken) is { } journal)
        {
            var serialItems = items?.Where(item => item.HasSerialNumbers).ToDictionary(item => item.Id, item => item.ClientId) ?? [];
            foreach (var row in journal.Where(row => !row.IsDeleted && row.QueueId <= 0 && serialItems.ContainsKey(row.ItemId)))
            {
                Report.Count($"Lagerjournal ohne Scanner-Vorgang auf Artikeln mit Seriennummern: Lagerkunde {serialItems[row.ItemId]}, Jahr {row.Stamp.CreatedAt?.Year}");
            }

            foreach (var user in journal.Where(row => row.UserId > 0 && !UserKeys.ContainsKey(row.UserId)).Select(row => row.UserId).Distinct())
            {
                Run.Findings.Add("WMS-Benutzer mit Buchungen im Journal, aber ohne Helios-Konto (von Hand anlegen, Q-WK-6)", "intUserID", user);
            }
        }

        if (await ReadAsync(WmsCheck.DocumentFile, WmsDocumentRow.Parse, cancellationToken) is { } documents)
        {
            documents.Where(document => !document.IsDeleted && document.ReferenceDocumentId == 0).ToList()
                .ForEach(document => Run.Findings.Add("WMS-Dokument ohne ERP-Gegenstück (intReferenceDocID = 0); mit der Dokumentablage übernehmen", WmsDocumentRow.IdColumn, document.Id));
        }

        if (await ReadAsync(WmsCheck.ShareFile, WmsShareRow.Parse, cancellationToken) is { } shares)
        {
            Report.Count("Freigaben tblWarehouseShare (nicht übernommen)", shares.Count(share => !share.IsDeleted));
        }

        Report.Issues.Add("Nicht in diesem Befehl: verdächtige ERP-Positionen (F-WK-19), Paletten-Nachrechnung (WR-83), Vergleich Seriennummern gegen Journal-Zugänge; folgen mit den Lesern von WL.");
        Run.Finish();
    }

    private async Task<List<TRow>?> ReadAsync<TRow>(string file, Func<System.Text.Json.JsonElement, TRow> parse, CancellationToken cancellationToken)
        where TRow : WmsLegacyRow
    {
        var path = Path.Combine(Directory, file);
        if (!File.Exists(path))
        {
            Report.Issues.Add(file + " fehlt: diese Prüfung entfällt.");
            return null;
        }

        return await WmsImportSource.ReadAllAsync(path, parse, WmsImportSource.WmsDatabase, true, cancellationToken);
    }

    /// <summary>Bestandszeile mit Herkunft (Spalten wie <see cref="LegacyWarehouseDetailRow"/>).</summary>
    private sealed record WmsDetail : WmsLegacyRow
    {
        public int ItemId { get; init; }

        public decimal Quantity { get; init; }

        public int? MappingId { get; init; }

        public int ParentMappingId { get; init; }

        public bool IsMappingDeleted { get; init; }

        public static WmsDetail Parse(System.Text.Json.JsonElement json)
        {
            var row = LegacyWarehouseDetailRow.Parse(json);
            return new()
            {
                Id = row.Id,
                CompanyId = row.CompanyId,
                IsDeleted = row.IsDeleted,
                Stamp = row.Stamp,
                SourceDb = Source(json),
                ItemId = row.ItemId,
                Quantity = row.Quantity,
                MappingId = row.MappingId,
                ParentMappingId = row.ParentMappingId,
                IsMappingDeleted = row.IsMappingDeleted,
            };
        }
    }

    /// <summary>Journalzeile mit Herkunft (Spalten wie <see cref="LegacyWarehouseJournalRow"/>).</summary>
    private sealed record WmsJournal : WmsLegacyRow
    {
        public int ItemId { get; init; }

        public int QueueId { get; init; }

        public int UserId { get; init; }

        public static WmsJournal Parse(System.Text.Json.JsonElement json)
        {
            var row = LegacyWarehouseJournalRow.Parse(json);
            return new() { Id = row.Id, CompanyId = row.CompanyId, IsDeleted = row.IsDeleted, Stamp = row.Stamp, SourceDb = Source(json), ItemId = row.ItemId, QueueId = row.QueueId, UserId = row.UserId };
        }
    }
}
