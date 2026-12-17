using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.History;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.LegacyImport;

/// <summary>
/// Prüflauf der Listen (Befehl <c>xslager-desk-check</c>; Entwurf «WMS-Masken» 7.3, Paket OL). Schreibt nie: liest die
/// WMS-Exporte von Teil 1 im Ordner (keine eigenen Exporte) und rechnet je Lagerkunde die Werte aus den Exporten gegen
/// das, was Helios liefert (Seriennummern je Zustand, «Paletten (Seriennummern)», Bestand je Kundenartikel, letzter
/// Historien-Tag, «Paletten (Lagerjournal)» nach Original und mit Berichtigung, Fächer ohne Platzcode). «Paletten
/// (Lagerjournal)» vergleicht die Zahl der Liste L05 mit der Rechnung des Originals nach derselben Einstellung wie der Host
/// (C-097: <c>JournalPalletsRelocationAtBothBins</c> = <c>true</c>, die Berichtigung von FW-25). Der Bericht nennt nur
/// Lagerkunden-Nummern, alte Schlüssel und Zahlen.
/// </summary>
public static class XsLagerDeskCheck
{
    /// <summary>Name des Befehls.</summary>
    public const string Command = "xslager-desk-check";

    /// <summary>Schlüssel der Einstellung für Umlagerungen in «Paletten (Lagerjournal)» (wie der Host, WR-81).</summary>
    public const string RelocationSettingKey = WmsSettings.SectionName + ":" + nameof(WmsSettings.JournalPalletsRelocationAtBothBins);

    /// <summary>
    /// Die Einstellung des Hosts aus der Konfiguration (<c>--settings</c>); ohne Eintrag <c>true</c>, wie
    /// <c>appsettings.json</c> des Hosts nach C-097 (die Code-Vorgabe <c>false</c> gilt nur für Vergleiche).
    /// </summary>
    /// <exception cref="InvalidDataException">Der Wert ist weder <c>true</c> noch <c>false</c>.</exception>
    public static bool HostRelocationAtBothBins(IConfiguration? configuration)
    {
        var text = (configuration?[RelocationSettingKey] ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return true;
        }

        return bool.TryParse(text, out var value) ? value : throw new InvalidDataException($"{RelocationSettingKey} muss true oder false sein.");
    }

    /// <summary>
    /// Trägt die Einstellungen des WMS mit der Einstellung des Hosts für «Paletten (Lagerjournal)» ein
    /// (<see cref="HostRelocationAtBothBins"/>), damit «neu» im Prüflauf die Zahl der Liste L05 ist. Die übrigen Werte
    /// bleiben die Vorgaben; ein zweiter Aufruf ersetzt den ersten.
    /// </summary>
    public static IServiceCollection UseHostWmsSettings(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        var settings = WmsSettings.Default with { JournalPalletsRelocationAtBothBins = HostRelocationAtBothBins(configuration) };
        return services.Replace(ServiceDescriptor.Singleton(settings));
    }

    /// <summary>Liest die Exporte und Helios, schreibt den Bericht. 0 = in Ordnung, 1 = Abbruch.</summary>
    /// <param name="dryRun">Ohne Wirkung: der Befehl schreibt nie in die Datenbank.</param>
    public static Task<int> RunAsync(IServiceProvider services, string exportDirectory, Guid tenantId, bool dryRun, string? reportPath, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        _ = dryRun;
        return OrderImportRunner.RunAsync(reportPath, () => CheckAsync(services, exportDirectory, tenantId, ct), ct);
    }

    private static async Task<OrderImportReport> CheckAsync(IServiceProvider services, string exportDirectory, Guid tenantId, CancellationToken ct)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(services.GetRequiredService<SystemAdminDbContext>(), tenantId, ct);
        var report = new OrderImportReport { Command = Command, Tables = "WMS-Exporte gegen die Listen (nur Prüfung)", DryRun = true, LegacyCompanyId = legacyCompanyId };
        var flow = new XsLagerDeskCheckFlow
        {
            Run = new OrderImportRun(tenantId, true, legacyCompanyId, report),
            Directory = Path.GetFullPath(exportDirectory),
            Targets = new XsLagerDeskTargets(services, tenantId),
            HostRelocationAtBothBins = HostRelocationAtBothBins(services.GetService<IConfiguration>()),
        };
        await flow.RunAsync(ct);
        return report;
    }
}

/// <summary>Was Helios zu einem Lagerkunden liefert (für den Prüflauf; in den Tests ein Ersatz).</summary>
internal interface IXsLagerDeskTargets
{
    /// <summary>Helios-Lagerkunden nach altem Schlüssel (<c>intCompDepID</c>).</summary>
    Task<IReadOnlyDictionary<int, Guid>> ClientsByLegacyIdAsync(CancellationToken ct);

    /// <summary>Seriennummern (WMS, Art Seriennummer, nicht gelöscht) je Zustand = L14 gruppiert.</summary>
    Task<IReadOnlyDictionary<int, int>> SerialStatesAsync(Guid clientId, CancellationToken ct);

    /// <summary>«Paletten (Seriennummern)» heute (L03, Vertrag von Teil 1).</summary>
    Task<int> SerialPalletsNowAsync(Guid clientId, CancellationToken ct);

    /// <summary>Einstellung, mit der <see cref="JournalPalletsAsync"/> Umlagerungen rechnet (<c>WmsSettings</c> des Werkzeugs).</summary>
    bool JournalPalletsRelocationAtBothBins { get; }

    /// <summary>«Paletten (Lagerjournal)» am Ende des Tages (L05, Vertrag von Teil 1).</summary>
    Task<int> JournalPalletsAsync(Guid clientId, DateOnly date, CancellationToken ct);

    /// <summary>Lauf der Bestandshistorie am Tag (L04); <c>null</c> = keiner.</summary>
    Task<WmsStockHistoryTotal?> HistoryAsync(Guid clientId, DateOnly date, CancellationToken ct);

    /// <summary>Bestand je Kundenartikel des Lagerkunden nach altem Schlüssel (<c>intItemID</c>).</summary>
    Task<IReadOnlyDictionary<int, decimal>> StockByLegacyItemAsync(Guid clientId, CancellationToken ct);

    /// <summary>Übernommene Fächer ohne vollständigen Platzcode (WR-M62).</summary>
    Task<int> BinsWithoutCodeAsync(CancellationToken ct);
}

/// <summary>Ablauf von <c>xslager-desk-check</c> ohne Datenbank (Helios kommt über <see cref="IXsLagerDeskTargets"/>).</summary>
internal sealed class XsLagerDeskCheckFlow
{
    /// <summary>Text eines Befunds im Bestand.</summary>
    public const string StockDiffers = "Bestand je Kundenartikel: Export ≠ Helios (stock_balances)";

    /// <summary>Text eines Befunds bei Mengenartikeln in «Paletten (Seriennummern)».</summary>
    public const string QuantityItemPallet = "«Paletten (Seriennummern)»: Mengenartikel zählt im Original über die Artikelcode-Zeile, in Helios über den Bestand (A-WK-06)";

    /// <summary>Rechnung des Originals mit der Berichtigung (− an der Quelle, + am Ziel; C-097, FW-25).</summary>
    public const string BasisCorrected = "alt mit Berichtigung (C-097)";

    /// <summary>Rechnung des Originals (Umlagerung nur am Ziel).</summary>
    public const string BasisOriginal = "alt wie Original";

    public required OrderImportRun Run { get; init; }

    public required string Directory { get; init; }

    public required IXsLagerDeskTargets Targets { get; init; }

    /// <summary>Einstellung des Hosts für Umlagerungen in «Paletten (Lagerjournal)» (Vorgabe nach C-097 <c>true</c>).</summary>
    public bool HostRelocationAtBothBins { get; init; } = true;

    private OrderImportReport Report => Run.Report;

    /// <summary>Führt alle Prüfungen aus.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        var clients = await ReadAsync(WmsClientImport.ClientFile, WmsClientRow.Parse, ct);
        var items = await ReadAsync(WmsItemImport.ItemFile, WmsItemRow.Parse, ct);
        var groups = await ReadAsync(WmsItemImport.GroupFile, WmsItemGroupRow.Parse, ct);
        if (clients is null || items is null)
        {
            Report.Issues.Add("Ohne Lagerkunden und Kundenartikel entfallen alle Prüfungen.");
            Run.Finish();
            return;
        }

        var serials = await ReadAsync(WmsSerialImport.SerialFile, WmsSerialRow.Parse, ct);
        var details = await ReadAsync(WmsStockImport.DetailFile, XsLagerDetailRow.Parse, ct);
        var journal = await ReadAsync(WmsStockImport.JournalFile, XsLagerJournalRow.Parse, ct);
        var runs = await ReadAsync(WmsHistoryImport.RunFile, WmsHistoryRunRow.Parse, ct);
        var exportDate = journal is null ? (DateOnly?)null : DateOnly.FromDateTime(File.GetLastWriteTime(Path.Combine(Directory, WmsStockImport.JournalFile)));

        if (journal is not null && Targets.JournalPalletsRelocationAtBothBins != HostRelocationAtBothBins)
        {
            Report.Issues.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"«Paletten (Lagerjournal)»: das Werkzeug rechnet mit {XsLagerDeskCheck.RelocationSettingKey} = {Flag(Targets.JournalPalletsRelocationAtBothBins)}, der Host mit {Flag(HostRelocationAtBothBins)}; «neu» ist nicht die Zahl der Liste L05 (Einstellungen mit UseHostWmsSettings eintragen)."));
        }

        var accessories = (groups ?? []).Where(group => !group.IsDeleted && group.IsAccessories).Select(group => group.Id).ToHashSet();
        var heliosClients = await Targets.ClientsByLegacyIdAsync(ct);
        Report.SourceRows = clients.Count;
        foreach (var client in clients.Where(client => !client.IsDeleted).OrderBy(client => client.Number))
        {
            if (!heliosClients.TryGetValue(client.Id, out var clientId))
            {
                Run.Findings.Add("Lagerkunde des Exports fehlt in Helios (wms-clients)", WmsClientRow.IdColumn, client.Id);
                continue;
            }

            var label = string.Create(CultureInfo.InvariantCulture, $"Lagerkunde {client.Number}");
            var clientItems = items.Where(item => !item.IsDeleted && item.ClientId == client.Id).ToDictionary(item => item.Id);
            if (serials is not null)
            {
                var clientSerials = serials.Where(serial => !serial.IsDeleted && clientItems.ContainsKey(serial.ItemId)).ToList();
                await CheckSerialStatesAsync(label, clientId, clientItems, clientSerials, ct);
                await CheckSerialPalletsAsync(label, client.Id, clientId, clientItems, accessories, clientSerials, ct);
            }

            if (details is not null)
            {
                await CheckStockAsync(label, clientId, clientItems, details, ct);
            }

            if (runs is not null)
            {
                await CheckHistoryAsync(label, clientId, runs.Where(run => !run.IsDeleted && run.ClientId == client.Id && run.Date is not null).ToList(), ct);
            }

            if (journal is not null && exportDate is { } date)
            {
                await CheckJournalPalletsAsync(label, clientId, clientItems, accessories, journal, date, ct);
            }
        }

        Report.Count("Fächer ohne vollständigen Platzcode (WR-M62; vor dem Stichtag bereinigen)", await Targets.BinsWithoutCodeAsync(ct));
        Run.Finish();
    }

    /// <summary>
    /// Bestand des Originals je Kundenartikel: Summe der Bestandszeilen (eine Zuordnung je Zeile, wie <c>wms-stock</c>),
    /// ohne gelöschte Zeilen und Zuordnungen.
    /// </summary>
    internal static Dictionary<int, decimal> LegacyStock(IReadOnlyList<XsLagerDetailRow> details) =>
        WmsLegacyValues.OneMappingPerDetail(details, detail => detail.Id, detail => detail.MappingId, detail => detail.IsMappingDeleted)
            .Where(detail => !detail.IsDeleted && !detail.IsMappingDeleted)
            .GroupBy(detail => detail.ItemId)
            .ToDictionary(group => group.Key, group => group.Sum(detail => detail.Quantity));

    /// <summary>
    /// «Paletten (Seriennummern)» des Originals (<c>usp_WMS_WARE_GetPalettePerCustomer.sql:71-95</c>): Gruppen Artikel ×
    /// Bestandszeile (deren Fach) unter den Seriennummern im Zustand 1, ohne Zubehör; ohne Fachbezug keine Palette.
    /// </summary>
    internal static (int Pallets, int QuantityItemPallets) LegacySerialPallets(
        IReadOnlyDictionary<int, WmsItemRow> items,
        IReadOnlySet<int> accessoryGroups,
        IEnumerable<WmsSerialRow> serials)
    {
        var keys = serials
            .Where(serial => serial.Status == (int)SerialState.InStock
                && items.TryGetValue(serial.ItemId, out var item)
                && !accessoryGroups.Contains(item.GroupId)
                && serial.MappingId is > 0
                && serial.MappingType == WmsLegacyValues.StockLineMappingType
                && !serial.IsMappingDeleted
                && serial.MappingParentId is > 0)
            .Select(serial => (serial.ItemId, Bin: serial.MappingParentId.GetValueOrDefault()))
            .Distinct()
            .ToList();
        return (keys.Count, keys.Count(key => !items[key.ItemId].HasSerialNumbers));
    }

    /// <summary>
    /// «Paletten (Lagerjournal)» aus dem Lagerjournal des Exports über die Regel von Teil 1 (<see cref="PalletCount.OfJournal"/>):
    /// einmal wie das Original, einmal mit der Berichtigung von FW-25 (− an der Quelle und + am Ziel; ab dem Stichtag nach
    /// C-097).
    /// </summary>
    internal static (int Original, int Corrected) LegacyJournalPallets(
        IReadOnlyDictionary<int, WmsItemRow> items,
        IReadOnlySet<int> accessoryGroups,
        IEnumerable<XsLagerJournalRow> journal,
        DateOnly date)
    {
        var facts = new List<JournalPalletFact>();
        foreach (var row in journal.Where(row => !row.IsDeleted && row.MoveDate is not null && items.ContainsKey(row.ItemId)))
        {
            if (WmsLegacyValues.JournalMovement(row.MoveType, row.BinFrom > 0, row.BinTo > 0, row.Text) is not { } movement)
            {
                continue;
            }

            facts.Add(new JournalPalletFact(
                LegacyGuid("item", row.ItemId),
                accessoryGroups.Contains(items[row.ItemId].GroupId),
                movement.Kind,
                row.BinFrom > 0 ? LegacyGuid("bin", row.BinFrom) : null,
                row.BinTo > 0 ? LegacyGuid("bin", row.BinTo) : null,
                row.Quantity,
                DateOnly.FromDateTime(row.MoveDate.GetValueOrDefault())));
        }

        return (PalletCount.OfJournal(facts, date), PalletCount.OfJournal(facts, date, relocationAtBothBins: true));
    }

    /// <summary>Feste Guid eines alten Schlüssels (nur als Schlüssel der Rechnung, nie gespeichert).</summary>
    internal static Guid LegacyGuid(string kind, int id)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"xslager-desk-check/{kind}/{id}")));
        return new Guid(hash.AsSpan(0, 16));
    }

    private async Task CheckSerialStatesAsync(string label, Guid clientId, Dictionary<int, WmsItemRow> items, List<WmsSerialRow> serials, CancellationToken ct)
    {
        var legacy = serials.Where(serial => items[serial.ItemId].HasSerialNumbers)
            .GroupBy(serial => serial.Status)
            .ToDictionary(group => group.Key, group => group.Count());
        var helios = await Targets.SerialStatesAsync(clientId, ct);
        var differs = false;
        foreach (var state in legacy.Keys.Union(helios.Keys).Order())
        {
            var (old, now) = (legacy.GetValueOrDefault(state), helios.GetValueOrDefault(state));
            if (old != now)
            {
                differs = true;
                Report.Count($"1 Seriennummern je Zustand: {label}, Zustand {state}, alt", old);
                Report.Count($"1 Seriennummern je Zustand: {label}, Zustand {state}, neu", now);
            }
        }

        Report.Count(differs ? "1 Seriennummern je Zustand: Lagerkunden mit Abweichung" : "1 Seriennummern je Zustand: Lagerkunden gleich");
    }

    private async Task CheckSerialPalletsAsync(
        string label,
        int legacyClientId,
        Guid clientId,
        Dictionary<int, WmsItemRow> items,
        IReadOnlySet<int> accessories,
        List<WmsSerialRow> serials,
        CancellationToken ct)
    {
        var (old, quantityItems) = LegacySerialPallets(items, accessories, serials);
        var now = await Targets.SerialPalletsNowAsync(clientId, ct);
        Report.Count($"2 «Paletten (Seriennummern)» heute: {label}, alt", old);
        Report.Count($"2 «Paletten (Seriennummern)» heute: {label}, neu", now);
        if (quantityItems > 0)
        {
            Report.Count($"2 «Paletten (Seriennummern)» heute: {label}, davon Mengenartikel alt", quantityItems);
        }

        Report.Count(old == now ? "2 «Paletten (Seriennummern)»: Lagerkunden gleich" : "2 «Paletten (Seriennummern)»: Lagerkunden mit Abweichung");
        if (old != now && quantityItems > 0)
        {
            Run.Findings.Add(QuantityItemPallet, WmsClientRow.IdColumn, legacyClientId);
        }
    }

    private async Task CheckStockAsync(string label, Guid clientId, Dictionary<int, WmsItemRow> items, List<XsLagerDetailRow> details, CancellationToken ct)
    {
        var legacy = LegacyStock(details.Where(detail => items.ContainsKey(detail.ItemId)).ToList());
        var helios = await Targets.StockByLegacyItemAsync(clientId, ct);
        var differing = legacy.Keys.Union(helios.Keys).Where(item => legacy.GetValueOrDefault(item) != helios.GetValueOrDefault(item)).Order().ToList();
        differing.ForEach(item => Run.Findings.Add(StockDiffers, WmsItemRow.IdColumn, item));
        Report.Count($"3 Bestand je Kundenartikel: {label}, Artikel mit Abweichung", differing.Count);
    }

    private async Task CheckHistoryAsync(string label, Guid clientId, List<WmsHistoryRunRow> runs, CancellationToken ct)
    {
        var last = runs.OrderByDescending(run => run.Date).ThenByDescending(run => run.Id).FirstOrDefault();
        if (last is null)
        {
            Report.Count("4 letzter Historien-Tag: Lagerkunden ohne Lauf");
            return;
        }

        var date = DateOnly.FromDateTime(last.Date.GetValueOrDefault());
        var helios = await Targets.HistoryAsync(clientId, date, ct);
        var same = helios is not null
            && helios.Pallets == last.Pallets
            && helios.TotalQuantity == last.TotalQuantity
            && (last.LocationCount is null || helios.LocationCount == last.LocationCount);
        Report.Count(same ? "4 letzter Historien-Tag: Lagerkunden gleich" : "4 letzter Historien-Tag: Lagerkunden mit Abweichung");
        if (!same)
        {
            Report.Count($"4 letzter Historien-Tag {date:yyyy-MM-dd}: {label}, Paletten alt", Round(last.Pallets));
            Report.Count($"4 letzter Historien-Tag {date:yyyy-MM-dd}: {label}, Paletten neu", Round(helios?.Pallets ?? 0m));
            Report.Count($"4 letzter Historien-Tag {date:yyyy-MM-dd}: {label}, Anzahl Artikel alt", Round(last.TotalQuantity));
            Report.Count($"4 letzter Historien-Tag {date:yyyy-MM-dd}: {label}, Anzahl Artikel neu", Round(helios?.TotalQuantity ?? 0m));
            Report.Count($"4 letzter Historien-Tag {date:yyyy-MM-dd}: {label}, Anzahl Lagerorte alt", last.LocationCount ?? -1);
            Report.Count($"4 letzter Historien-Tag {date:yyyy-MM-dd}: {label}, Anzahl Lagerorte neu", helios?.LocationCount ?? -1);
        }
    }

    private async Task CheckJournalPalletsAsync(
        string label,
        Guid clientId,
        Dictionary<int, WmsItemRow> items,
        IReadOnlySet<int> accessories,
        List<XsLagerJournalRow> journal,
        DateOnly date,
        CancellationToken ct)
    {
        var (original, corrected) = LegacyJournalPallets(items, accessories, journal, date);
        var now = await Targets.JournalPalletsAsync(clientId, date, ct);
        var serialPallets = await Targets.SerialPalletsNowAsync(clientId, ct);
        var (expected, basis) = Targets.JournalPalletsRelocationAtBothBins ? (corrected, BasisCorrected) : (original, BasisOriginal);
        var prefix = $"5 «Paletten (Lagerjournal)» am {date:yyyy-MM-dd}: {label}";
        Report.Count(prefix + ", " + BasisOriginal, original);
        Report.Count(prefix + ", " + BasisCorrected, corrected);
        Report.Count(prefix + ", neu (L05)", now);
        Report.Count(prefix + ", Wirkung der Berichtigung (Berichtigung − Original)", corrected - original);
        Report.Count(now == expected
            ? $"5 «Paletten (Lagerjournal)»: Lagerkunden gleich, verglichen mit «{basis}»"
            : $"5 «Paletten (Lagerjournal)»: Lagerkunden mit Abweichung, verglichen mit «{basis}»");
        Report.Count($"6 beide Palettenzahlen: {label}, «Paletten (Seriennummern)»", serialPallets);
        Report.Count($"6 beide Palettenzahlen: {label}, «Paletten (Lagerjournal)»", now);
    }

    private static int Round(decimal value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);

    private static string Flag(bool value) => value ? "true" : "false";

    private async Task<List<TRow>?> ReadAsync<TRow>(string file, Func<JsonElement, TRow> parse, CancellationToken ct)
        where TRow : WmsLegacyRow
    {
        var path = Path.Combine(Directory, file);
        if (!File.Exists(path))
        {
            Report.Issues.Add(file + " fehlt: die Prüfungen darauf entfallen.");
            return null;
        }

        return await WmsImportSource.ReadAllAsync(path, parse, WmsImportSource.WmsDatabase, true, ct);
    }
}

/// <summary>Bestandszeile des WMS mit Herkunft (Spalten wie <see cref="LegacyWarehouseDetailRow"/>).</summary>
internal sealed record XsLagerDetailRow : WmsLegacyRow
{
    public int ItemId { get; init; }

    public decimal Quantity { get; init; }

    public int? MappingId { get; init; }

    public bool IsMappingDeleted { get; init; }

    public static XsLagerDetailRow Parse(JsonElement json)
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
            IsMappingDeleted = row.IsMappingDeleted,
        };
    }
}

/// <summary>Zeile des WMS-Lagerjournals mit Herkunft (Spalten wie <see cref="LegacyWarehouseJournalRow"/>).</summary>
internal sealed record XsLagerJournalRow : WmsLegacyRow
{
    public int ItemId { get; init; }

    public int MoveType { get; init; }

    public decimal Quantity { get; init; }

    public int BinFrom { get; init; }

    public int BinTo { get; init; }

    public string? Text { get; init; }

    public DateTime? MoveDate { get; init; }

    public static XsLagerJournalRow Parse(JsonElement json)
    {
        var row = LegacyWarehouseJournalRow.Parse(json);
        return new()
        {
            Id = row.Id,
            CompanyId = row.CompanyId,
            IsDeleted = row.IsDeleted,
            Stamp = row.Stamp,
            SourceDb = Source(json),
            ItemId = row.ItemId,
            MoveType = row.MoveType,
            Quantity = row.Quantity,
            BinFrom = row.BinFrom,
            BinTo = row.BinTo,
            Text = row.Text,
            MoveDate = row.MoveDate,
        };
    }
}

/// <summary>Helios-Seite des Prüflaufs: liest ohne Verfolgung, jede Abfrage begrenzt; Paletten über die Verträge von Teil 1.</summary>
internal sealed class XsLagerDeskTargets(IServiceProvider services, Guid tenantId) : IXsLagerDeskTargets
{
    private const int MaxRows = WmsImportLookups.MaxKeys;

    private WarehouseDbContext Context => services.GetRequiredService<WarehouseDbContext>();

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<int, Guid>> ClientsByLegacyIdAsync(CancellationToken ct)
    {
        var rows = await Context.Set<WmsClient>().IgnoreQueryFilters().AsNoTracking()
            .Where(client => client.TenantId == tenantId && !client.IsDeleted && client.LegacyId != null)
            .Select(client => new { client.Id, client.LegacyId })
            .Take(WmsImportLookups.MaxMasterRows)
            .ToListAsync(ct);
        return rows.GroupBy(row => row.LegacyId.GetValueOrDefault()).ToDictionary(group => group.Key, group => group.First().Id.Value);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<int, int>> SerialStatesAsync(Guid clientId, CancellationToken ct)
    {
        var client = (WmsClientId?)WmsClientId.From(clientId);
        var rows = await Context.Set<SerialNumber>().IgnoreQueryFilters().AsNoTracking()
            .Where(serial => serial.TenantId == tenantId && !serial.IsDeleted && serial.ClientId == client && serial.Origin == DataOrigin.Wms && serial.Kind == SerialKind.Serial)
            .GroupBy(serial => serial.State)
            .Select(group => new { State = group.Key, Count = group.Count() })
            .ToListAsync(ct);
        return rows.ToDictionary(row => (int)row.State, row => row.Count);
    }

    /// <inheritdoc />
    public async Task<int> SerialPalletsNowAsync(Guid clientId, CancellationToken ct) =>
        (await services.GetRequiredService<IWmsStockHistoryReader>().CountSerialPalletsNowAsync(clientId, ct)).Pallets;

    /// <inheritdoc />
    public bool JournalPalletsRelocationAtBothBins => services.GetRequiredService<WmsSettings>().JournalPalletsRelocationAtBothBins;

    /// <inheritdoc />
    public Task<int> JournalPalletsAsync(Guid clientId, DateOnly date, CancellationToken ct) =>
        services.GetRequiredService<IWmsStockHistoryReader>().CountJournalPalletsAsync(clientId, date, ct);

    /// <inheritdoc />
    public async Task<WmsStockHistoryTotal?> HistoryAsync(Guid clientId, DateOnly date, CancellationToken ct) =>
        (await services.GetRequiredService<IWmsStockHistoryReader>().ListTotalsAsync(clientId, date, date, ct)).FirstOrDefault(total => total.RunDate == date);

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<int, decimal>> StockByLegacyItemAsync(Guid clientId, CancellationToken ct)
    {
        var client = WmsClientId.From(clientId);
        var items = await Context.Set<WmsItem>().IgnoreQueryFilters().AsNoTracking()
            .Where(item => item.TenantId == tenantId && item.ClientId == client && item.LegacyId != null)
            .Select(item => new { item.Id, item.LegacyId })
            .Take(MaxRows)
            .ToListAsync(ct);
        var legacyOf = items.ToDictionary(item => item.Id.Value, item => item.LegacyId.GetValueOrDefault());
        var result = new Dictionary<int, decimal>();
        foreach (var chunk in legacyOf.Keys.Chunk(WmsImportLookups.KeyBlock))
        {
            // Index stock_balances (tenant_id, item_id).
            var sums = await Context.Set<StockBalance>().AsNoTracking()
                .Where(balance => chunk.Contains(balance.ItemId))
                .GroupBy(balance => balance.ItemId)
                .Select(group => new { ItemId = group.Key, Quantity = group.Sum(balance => balance.Quantity) })
                .ToListAsync(ct);
            foreach (var sum in sums.Where(sum => sum.Quantity != 0m))
            {
                result[legacyOf[sum.ItemId]] = result.GetValueOrDefault(legacyOf[sum.ItemId]) + sum.Quantity;
            }
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<int> BinsWithoutCodeAsync(CancellationToken ct)
    {
        var keys = await WmsImportLookups.LegacyKeysAsync(Context, tenantId, WmsLegacyEntities.Location, ct);
        var codes = services.GetRequiredService<IWmsLocationCodes>();
        var count = 0;
        foreach (var chunk in keys.Values.Distinct().Chunk(500))
        {
            var infos = await codes.GetAsync(chunk, ct);
            count += infos.Values.Count(info => info.Kind == StorageLocationKind.Bin && !info.IsDeleted && !info.HasCode);
        }

        return count;
    }
}
