using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Reports;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Reports;

/// <summary>Ganze Tabelle einer Auswertung vor dem Blättern.</summary>
/// <param name="Columns">Spalten.</param>
/// <param name="Rows">Alle Zeilen.</param>
/// <param name="Totals">Summenzeile; <c>null</c> = keine.</param>
/// <param name="Notes">Hinweise.</param>
internal sealed record WmsReportTable(
    IReadOnlyList<WmsReportColumnDto> Columns,
    IReadOnlyList<IReadOnlyList<object?>> Rows,
    IReadOnlyList<object?>? Totals,
    IReadOnlyList<string> Notes);

/// <summary>
/// Grundlage der Listen: prüft den Filter auf die Pflichtfelder, rechnet die Tabelle mit höchstens
/// <see cref="WmsReportSettings.MaxExportRows"/> Zeilen (jede Abfrage liest höchstens eine Zeile mehr), bricht darüber
/// mit «Bitte Filter einschränken» ab und gibt die verlangte Seite zurück. Die Abfragen verdichten auf dem Server; die
/// Seite schneidet der Speicher aus der begrenzten Tabelle, weil die Summen ohnehin über alle Zeilen gehen.
/// </summary>
internal abstract class WmsReportBase(WmsReportSettings settings) : IWmsReport
{
    /// <inheritdoc />
    public abstract WmsReportKind Kind { get; }

    /// <inheritdoc />
    public WmsReportDefinitionDto Definition => WmsReportCatalog.Get(Kind);

    /// <summary>Grenze der Zeilen.</summary>
    protected int MaxRows => Math.Clamp(settings.MaxExportRows, 1, WmsReportSettings.MaxExportRowsLimit);

    /// <inheritdoc />
    public async Task<Result<WmsReportData>> RunAsync(WmsReportFilter filter, int skip, int take, CancellationToken cancellationToken)
    {
        // Der Aufrufer prüft den Stichtag gegen heute; hier zählen nur die Pflichtfelder.
        var valid = WmsReportRules.ValidateFilter(Definition, filter, DateOnly.MaxValue);
        if (valid.IsFailed)
        {
            return valid.ToResult<WmsReportData>();
        }

        var table = await BuildAsync(valid.Value, MaxRows, cancellationToken).ConfigureAwait(false);
        if (table.IsFailed)
        {
            return table.ToResult<WmsReportData>();
        }

        if (table.Value.Rows.Count > MaxRows)
        {
            return Result.Fail<WmsReportData>(WmsReportRules.TooManyRows(MaxRows));
        }

        var page = table.Value.Rows.Skip(Math.Max(skip, 0)).Take(Math.Max(take, 0)).ToList();
        return Result.Ok(new WmsReportData(table.Value.Columns, page, table.Value.Rows.Count, table.Value.Totals, table.Value.Notes));
    }

    /// <summary>Rechnet die ganze Tabelle; mehr als <paramref name="maxRows"/> Zeilen heisst «zu viele».</summary>
    protected abstract Task<Result<WmsReportTable>> BuildAsync(WmsReportFilter filter, int maxRows, CancellationToken cancellationToken);

    /// <summary>Tabelle mit den Spalten der Definition.</summary>
    protected WmsReportTable Table(IReadOnlyList<IReadOnlyList<object?>> rows, IReadOnlyList<object?>? totals = null, params string[] notes) =>
        new(Definition.Columns, rows, totals, notes);

    /// <summary>Fehler «zu viele Zeilen».</summary>
    protected Result<WmsReportTable> TooMany() => Result.Fail<WmsReportTable>(WmsReportRules.TooManyRows(MaxRows));

    /// <summary>Lagerkunde des geprüften Filters.</summary>
    protected static Guid ClientOf(WmsReportFilter filter) => filter.ClientId.GetValueOrDefault();
}

/// <summary>Kundenartikel des Lagerkunden für die Listen nach Artikel.</summary>
internal static class WmsReportItems
{
    /// <summary>Artikel mit Seriennummern ohne Zubehör (Original: <c>bitHasSerialNo = 1 AND bitIsAccessories = 0</c>).</summary>
    public static bool IsPalletItem(WmsReportItemRow item) => item.HasSerialNumbers && !item.IsAccessories;

    /// <summary>Zeilen nach Artikelnummer, dann Bezeichnung.</summary>
    public static IEnumerable<WmsReportItemRow> Ordered(IEnumerable<WmsReportItemRow> items) =>
        items.OrderBy(item => item.Number, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.Id);
}

/// <summary>
/// Pfade der Fächer für die Listen (WR-M98): über <see cref="IWmsLocationCodes"/> in Blöcken; ein Ort ausserhalb des
/// Sichtbereichs des Benutzers erscheint als «–».
/// </summary>
internal sealed class WmsReportLocations(
    IWmsLocationCodes codes,
    IWarehouseTreeReader trees,
    IWarehouseNames names,
    ICurrentUser currentUser)
{
    /// <summary>Anzeige eines Orts ausserhalb des Sichtbereichs oder ohne Ort.</summary>
    public const string Hidden = "–";

    /// <summary>Pfad je Ort (ohne Eintrag: Ort unbekannt).</summary>
    public async Task<IReadOnlyDictionary<Guid, string>> PathsAsync(IReadOnlyCollection<Guid> locationIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(locationIds);
        var result = new Dictionary<Guid, string>();
        var ids = locationIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0)
        {
            return result;
        }

        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var tree = scope.SeesAll ? null : await trees.LoadAsync(cancellationToken).ConfigureAwait(false);
        foreach (var chunk in ids.Chunk(WmsReportStore.ChunkSize))
        {
            var infos = await codes.GetAsync(chunk, cancellationToken).ConfigureAwait(false);
            foreach (var (id, info) in infos)
            {
                result[id] = tree is not null && !scope.CanSee(tree, StorageLocationId.From(id)) ? Hidden : info.Path;
            }
        }

        return result;
    }

    /// <summary>Anzeige eines Orts.</summary>
    public static string Of(IReadOnlyDictionary<Guid, string> paths, Guid? locationId) =>
        locationId is { } id && paths.TryGetValue(id, out var path) ? path : Hidden;
}

/// <summary>Etappen der Listen über <see cref="IWmsTaskDirectory"/> (in Blöcken, auch gelöschte).</summary>
internal static class WmsReportTasks
{
    /// <summary>Etappen nach Id.</summary>
    public static async Task<IReadOnlyDictionary<Guid, WmsTaskView>> GetAsync(IWmsTaskDirectory tasks, IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, WmsTaskView>();
        foreach (var chunk in taskIds.Where(id => id != Guid.Empty).Distinct().Chunk(WmsReportStore.ChunkSize))
        {
            foreach (var task in await tasks.GetTasksAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                result[task.TaskId] = task;
            }
        }

        return result;
    }
}
