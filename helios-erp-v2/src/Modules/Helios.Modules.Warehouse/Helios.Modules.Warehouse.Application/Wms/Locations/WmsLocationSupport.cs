using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Locations;

/// <summary>Regelnamen des Pakets WL, die der Kern (<c>WmsRuleNames</c>) nicht führt.</summary>
public static class WmsLocationRuleNames
{
    /// <summary>Fachgenerator und «Fächer löschen» brauchen ein Regal (Art 3).</summary>
    public const string NotRack = "wms.location.not_rack";

    /// <summary>Ein Fach mit Seriennummern wird nicht gelöscht (WR-35).</summary>
    public const string HasSerials = "wms.location.has_serials";

    /// <summary>Das Regal hat mehr Fächer, als ein Aufruf von «Fächer löschen» prüft.</summary>
    public const string TooManyBins = "wms.location.too_many_bins";

    /// <summary>Der Fachgenerator überspringt einen Namen, den das Regal schon hat (WR-34).</summary>
    public const string BinNameExists = "wms.location.bin_name_exists";
}

/// <summary>Grenzen der Befehle und Abfragen an Lagerorten des WMS.</summary>
public static class WmsLocationLimits
{
    /// <summary>Höchstens so viele Fächer eines Regals prüft und löscht «Fächer löschen» in einem Aufruf.</summary>
    public const int MaxBinsPerRack = 5_000;

    /// <summary>Höchstens so viele Lagerplatz-Etiketten liefert eine Abfrage.</summary>
    public const int MaxLabels = 10_000;

    /// <summary>Höchstens so viele Ids je Abfrage (Blöcke).</summary>
    public const int ChunkSize = 500;
}

/// <summary>Gemeinsamer Anfang der Befehle und Abfragen an einem Ort ohne Versionsmarke.</summary>
internal static class WmsLocationSupport
{
    /// <summary>
    /// Recht, Ort laden (verfolgt), Sichtbereich prüfen (R-L05). Für Befehle ohne Versionsmarke (Fachgenerator,
    /// Fächer löschen): Sie ändern das Regal selbst nicht.
    /// </summary>
    public static async Task<Result<(StorageLocation Location, LocationTree Tree, WarehouseScope Scope)>> LoadVisibleAsync(
        IStorageLocationRepository locations,
        IWarehouseTreeReader trees,
        IWarehouseNames names,
        ICurrentUser currentUser,
        Guid id,
        CancellationToken cancellationToken)
    {
        var location = await locations.GetAsync(StorageLocationId.From(id), cancellationToken).ConfigureAwait(false);
        if (location is null)
        {
            return Result.Fail(WarehouseErrors.LocationNotFound(id));
        }

        var tree = await trees.LoadAsync(cancellationToken).ConfigureAwait(false);
        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        return scope.CanSee(tree, location.Id)
            ? Result.Ok((location, tree, scope))
            : Result.Fail(WarehouseErrors.NotVisible());
    }

    /// <summary>
    /// Ebene eines Fachs aus dem Kürzel «NN-EE» (Teil 2 WR-M71): die zwei Zeichen nach dem ersten «-»; <c>null</c>
    /// ohne «-» oder ohne Zeichen danach.
    /// </summary>
    public static string? LevelOf(string? abbreviation)
    {
        var text = (abbreviation ?? string.Empty).Trim();
        var dash = text.IndexOf('-', StringComparison.Ordinal);
        if (dash < 0 || dash == text.Length - 1)
        {
            return null;
        }

        var rest = text[(dash + 1)..];
        return rest.Length <= 2 ? rest : rest[..2];
    }
}

/// <summary>Ein Ort mit den Angaben für Platzcode und Pfad (auch gelöschte; Momentaufnahme der Infrastruktur).</summary>
public sealed record WmsLocationRow(
    StorageLocationId Id,
    StorageLocationId? ParentId,
    StorageLocationKind Kind,
    string Name,
    string Number,
    string Abbreviation,
    bool IsWmsWarehouse,
    bool IsDeleted);

/// <summary>
/// Platzcode und Pfad eines Orts aus seiner Kette (WR-33): Nur ein Fach unter Regal, Geschoss und Lagerhaus mit je
/// einem Kürzel hat einen Platzcode «Lager-Geschoss-Regal-Fach»; sonst ist der Code leer (FW-14).
/// </summary>
public static class WmsLocationCodeBuilder
{
    /// <summary>Höchstens so viele Ebenen über einem Ort werden gelesen (Fach in Regal in Geschoss in Lagerhaus, Container).</summary>
    public const int MaxDepth = 8;

    private static readonly StorageLocationKind[] _codeChain =
        [StorageLocationKind.Bin, StorageLocationKind.Rack, StorageLocationKind.Floor, StorageLocationKind.Warehouse];

    /// <summary>Baut die Angaben des Orts; <c>null</c>, wenn er in <paramref name="rows"/> fehlt.</summary>
    public static WmsLocationCodeInfo? Build(IReadOnlyDictionary<StorageLocationId, WmsLocationRow> rows, StorageLocationId id)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (!rows.TryGetValue(id, out var self))
        {
            return null;
        }

        var chain = new List<WmsLocationRow>();
        var seen = new HashSet<StorageLocationId>();
        for (var current = self; current is not null && seen.Add(current.Id) && chain.Count < MaxDepth;)
        {
            chain.Add(current);
            current = current.ParentId is { } parent && rows.TryGetValue(parent, out var next) ? next : null;
        }

        var warehouse = chain.FirstOrDefault(row => row.Kind == StorageLocationKind.Warehouse);
        var path = LocationRules.Path(chain.AsEnumerable().Reverse().Select(row => LocationRules.PathElement(row.Kind, row.Name, row.Number)).ToList());
        var code = chain.Count == _codeChain.Length
                   && chain.Select(row => row.Kind).SequenceEqual(_codeChain)
                   && chain.All(row => row.Abbreviation.Trim().Length > 0)
            ? WmsLocationCode.Format(chain[3].Abbreviation, chain[2].Abbreviation, chain[1].Abbreviation, chain[0].Abbreviation)
            : string.Empty;
        return new WmsLocationCodeInfo(
            self.Id.Value,
            self.Kind,
            self.Name,
            self.Abbreviation,
            code,
            path,
            warehouse?.Id.Value,
            warehouse?.IsWmsWarehouse ?? false,
            self.IsDeleted);
    }
}
