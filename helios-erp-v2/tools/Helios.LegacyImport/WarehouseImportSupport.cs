using System.Globalization;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;

namespace Helios.LegacyImport;

// Reine Regeln der Übernahme des Lagers (Paket LU; Entwurf Lager 7): Umsetzung der Altwerte, Vorgänge
// der Bewegungen, Status der Inventur und der Index der übernommenen Orte. Ohne Datenzugriff.

/// <summary>Wo eine Zuordnung im Baum steht (Entwurf Lager 7: <c>intParentID</c> −1, −9, sonst Zuordnung).</summary>
public enum WarehouseParentPlacement
{
    /// <summary>Zuoberst (Lagerhaus).</summary>
    Root,

    /// <summary>Ohne Ort: Container oder Liftvan «nicht im Lager».</summary>
    NotInWarehouse,

    /// <summary>Unter der Zuordnung <see cref="WarehouseParentRule.ParentMappingId"/>.</summary>
    UnderParent,

    /// <summary>Nicht darstellbar; der Grund steht in <see cref="WarehouseParentRule.Reason"/>.</summary>
    Rejected,
}

/// <summary>Ergebnis von <see cref="WarehouseLegacyValues.Parent"/>.</summary>
/// <param name="Placement">Wo der Ort steht.</param>
/// <param name="ParentMappingId">Zuordnung des übergeordneten Orts (nur <see cref="WarehouseParentPlacement.UnderParent"/>).</param>
/// <param name="Reason">Grund der Ablehnung bzw. Vermerk für den Bericht; leer ohne.</param>
public readonly record struct WarehouseParentRule(WarehouseParentPlacement Placement, int ParentMappingId, string Reason);

/// <summary>Umsetzungen der Altwerte des Lagers (Entwurf Lager 7).</summary>
public static class WarehouseLegacyValues
{
    /// <summary><c>intParentID</c> eines Lagerhauses.</summary>
    public const int RootParent = -1;

    /// <summary><c>intParentID</c> eines Containers oder Liftvans «nicht im Lager».</summary>
    public const int NotInWarehouseParent = -9;

    /// <summary>Text des Originals bei einer Rücknahme auf Auftrag (<c>SP/usp_WARE_SaveSimpleStorage.sql:171</c>).</summary>
    public const string ReturnOnOrderText = "Rücknahme auf Auftrag";

    /// <summary>Vorgabe des Stichjahrs der Bewegungen (Entwurf Lager 7, Annahme A-L09).</summary>
    public const int DefaultFromYear = 2020;

    /// <summary>
    /// Fester Namensraum der Vorgänge übernommener Bewegungen (nie ändern: sonst erhielte ein wiederholter
    /// Lauf andere Vorgänge als die schon übernommenen Zeilen desselben <c>intQueueID</c>).
    /// </summary>
    public static readonly Guid BookingNamespace = new("4b8d2f6e-91c3-4a57-b0e2-7c5f13d9a846");

    /// <summary>Art des Orts aus <c>tblWarehouseMapping.intType</c>; <c>null</c> ausserhalb 1 bis 6.</summary>
    public static StorageLocationKind? LocationKind(int mappingType) =>
        mappingType is >= 1 and <= 6 ? (StorageLocationKind)mappingType : null;

    /// <summary>Art aus <c>tblContainerLiftvan.intType</c>: 1 = Container, 2 = Liftvan, sonst <c>null</c>.</summary>
    public static StorageLocationKind? ContainerKind(int containerType) => containerType switch
    {
        1 => StorageLocationKind.Container,
        2 => StorageLocationKind.Liftvan,
        _ => null,
    };

    /// <summary>Stammtabelle der Art.</summary>
    public static string MasterTable(StorageLocationKind kind) => kind switch
    {
        StorageLocationKind.Warehouse => LegacyLocationMasterRow.WarehouseTable,
        StorageLocationKind.Floor => LegacyLocationMasterRow.FloorTable,
        StorageLocationKind.Rack => LegacyLocationMasterRow.RackTable,
        StorageLocationKind.Bin => LegacyLocationMasterRow.BinTable,
        _ => LegacyLocationMasterRow.ContainerTable,
    };

    /// <summary>
    /// <c>intParentID</c> → Ort im Baum (Entwurf Lager 7): −1 zuoberst nur beim Lagerhaus; −9 «nicht im Lager»
    /// nur bei Container und Liftvan, bei den Arten 1 bis 4 abgelehnt. Container und Liftvan ohne gültigen
    /// übergeordneten Ort stehen «nicht im Lager»; Stockwerk, Gestell und Fach brauchen einen.
    /// </summary>
    public static WarehouseParentRule Parent(StorageLocationKind kind, int parentId)
    {
        switch (kind)
        {
            case StorageLocationKind.Warehouse:
                if (parentId == NotInWarehouseParent)
                {
                    return new WarehouseParentRule(WarehouseParentPlacement.Rejected, 0, "Lagerhaus mit intParentID −9");
                }

                return new WarehouseParentRule(
                    WarehouseParentPlacement.Root,
                    0,
                    parentId == RootParent ? string.Empty : "Lagerhaus mit übergeordnetem Ort; zuoberst übernommen");

            case StorageLocationKind.Container or StorageLocationKind.Liftvan:
                if (parentId > 0)
                {
                    return new WarehouseParentRule(WarehouseParentPlacement.UnderParent, parentId, string.Empty);
                }

                return new WarehouseParentRule(
                    WarehouseParentPlacement.NotInWarehouse,
                    0,
                    parentId == NotInWarehouseParent ? string.Empty : "Container oder Liftvan ohne intParentID −9 und ohne Ort; «nicht im Lager» übernommen");

            default:
                if (parentId > 0)
                {
                    return new WarehouseParentRule(WarehouseParentPlacement.UnderParent, parentId, string.Empty);
                }

                return new WarehouseParentRule(
                    WarehouseParentPlacement.Rejected,
                    0,
                    parentId == NotInWarehouseParent
                        ? "Stockwerk, Gestell oder Fach mit intParentID −9"
                        : "Stockwerk, Gestell oder Fach ohne übergeordneten Ort");
        }
    }

    /// <summary>Abmessung oder Volumen: negativ wird 0, mehr als zwei Nachkommastellen werden gerundet (Bericht beim Aufrufer).</summary>
    public static decimal Measure(decimal value)
    {
        if (value <= 0m)
        {
            return 0m;
        }

        var rounded = decimal.Round(value, WarehouseValues.Scale, MidpointRounding.AwayFromZero);
        return Math.Min(rounded, WarehouseValues.MaxMeasure);
    }

    /// <summary>Art der Bewegung aus <c>intMoveType</c>; <c>null</c> ausserhalb 1 bis 3.</summary>
    public static StockMovementKind? MovementKind(int moveType) => moveType switch
    {
        1 => StockMovementKind.Inbound,
        2 => StockMovementKind.Outbound,
        3 => StockMovementKind.Transfer,
        _ => null,
    };

    /// <summary>
    /// Rücknahme (Entwurf Lager 7): eine Einlagerung mit Positionsbezug oder mit «Rücknahme auf Auftrag» im Text.
    /// Eine Rücknahme ohne Auftrag ist im Journal nicht erkennbar (Annahme des Entwurfs).
    /// </summary>
    public static bool IsReturn(StockMovementKind kind, int positionId, string? text) =>
        kind == StockMovementKind.Inbound
        && (positionId > 0 || (text ?? string.Empty).Contains(ReturnOnOrderText, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Vorgang einer übernommenen Bewegung (Entwurf Lager 7): je <c>intQueueID</c> &gt; 0 einer, sonst je Zeile.
    /// Als Namens-UUID aus Mandant und altem Schlüssel, damit ein wiederholter Lauf denselben Vorgang ergibt.
    /// </summary>
    public static Guid BookingId(Guid tenantId, int queueId, int journalId) => queueId > 0
        ? RentDeterministicIds.Create(BookingNamespace, string.Create(CultureInfo.InvariantCulture, $"warehouse-queue:{tenantId:D}:{queueId}"))
        : RentDeterministicIds.Create(BookingNamespace, string.Create(CultureInfo.InvariantCulture, $"warehouse-journal:{tenantId:D}:{journalId}"));

    /// <summary>Valuta: Tag von <c>dtmMoveDate</c>; leer (NULL, 1.1.1900) → Tag der Anlage; ohne beides <c>null</c>.</summary>
    public static DateOnly? ValueDate(DateTime? moveDate, DateTime? createdAt) =>
        OrderLegacyValues.Date(moveDate) ?? OrderLegacyValues.Date(createdAt);

    /// <summary>Status des Laufs (Entwurf Lager 7): 0 → 1, 1 bis 4 unverändert; <c>null</c> bei anderen Werten.</summary>
    public static InventoryStatus? RunStatus(int status) => status switch
    {
        0 => InventoryStatus.Captured,
        >= 1 and <= 4 => (InventoryStatus)status,
        _ => null,
    };

    /// <summary>Status einer Zählung: 1 bis 3 unverändert; <c>null</c> bei anderen Werten (0 eingeschlossen).</summary>
    public static int? CountStatus(int status) => status is >= 1 and <= 3 ? status : null;

    /// <summary>Datum des Laufs: leer (NULL, 1.1.1900) → Tag der Anlage, ohne beides der Tag von <paramref name="fallback"/>.</summary>
    public static DateOnly InventoryDate(DateTime? date, DateTime? createdAt, DateOnly fallback) =>
        OrderLegacyValues.Date(date) ?? OrderLegacyValues.Date(createdAt) ?? fallback;

    /// <summary>Neuer Stand des Zählers <c>inventory-number</c>: das Grösste aus höchster Nummer und bisherigem Stand; nie gesenkt.</summary>
    public static long CounterValue(long highestNumber, long current) => Math.Max(Math.Max(highestNumber, current), 0L);

    /// <summary>Menge im Bericht (zwei Stellen, invariante Schreibweise).</summary>
    public static string Amount(decimal value) =>
        decimal.Round(value, WarehouseValues.Scale, MidpointRounding.AwayFromZero).ToString("0.00", CultureInfo.InvariantCulture);
}

/// <summary>Ein übernommener Ort, wie die Befehle nach <c>warehouse-locations</c> ihn nachschlagen.</summary>
/// <param name="Id">Id des Orts.</param>
/// <param name="ParentId">Übergeordneter Ort.</param>
/// <param name="Kind">Art.</param>
/// <param name="Name">Name (Container und Liftvan: Text).</param>
/// <param name="Number">Nummer (Container und Liftvan).</param>
/// <param name="IsBonded">OZL.</param>
/// <param name="IsFreeZone">ZFL.</param>
/// <param name="IsCheckedIn">«im Lager».</param>
/// <param name="IsDeleted">Im neuen System gelöscht.</param>
/// <param name="LegacyMappingId"><c>intMappingID</c>; leer bei Container und Liftvan ohne Zuordnung.</param>
/// <param name="LegacyElementId">Schlüssel der Stammtabelle.</param>
public sealed record WarehouseLocationEntry(
    StorageLocationId Id,
    StorageLocationId? ParentId,
    StorageLocationKind Kind,
    string Name,
    string Number,
    bool IsBonded,
    bool IsFreeZone,
    bool IsCheckedIn,
    bool IsDeleted,
    int? LegacyMappingId,
    int? LegacyElementId);

/// <summary>
/// Die übernommenen Orte nach Zuordnung und nach Stammzeile, mit Pfaden aus den heutigen Bezeichnungen
/// (Entwurf Lager 7: «<c>FromPath</c>/<c>ToPath</c> aus den heutigen Bezeichnungen»).
/// </summary>
public sealed class WarehouseLocationIndex
{
    private readonly Dictionary<int, WarehouseLocationEntry> _byMapping = [];
    private readonly Dictionary<(StorageLocationKind Kind, int ElementId), WarehouseLocationEntry> _byElement = [];
    private readonly Dictionary<StorageLocationId, WarehouseLocationEntry> _byId = [];
    private readonly Dictionary<StorageLocationId, string> _paths = [];
    private readonly LocationTree _tree;

    public WarehouseLocationIndex(IReadOnlyList<WarehouseLocationEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        // Bei Doppeln gilt der Ort mit der kleinsten Zuordnung; ein Ort ohne Zuordnung zuletzt.
        foreach (var entry in entries.OrderBy(entry => entry.LegacyMappingId ?? int.MaxValue))
        {
            _byId.TryAdd(entry.Id, entry);
            if (entry.LegacyMappingId is { } mapping)
            {
                _byMapping.TryAdd(mapping, entry);
            }

            if (entry.LegacyElementId is { } element)
            {
                _byElement.TryAdd((entry.Kind, element), entry);
            }
        }

        _tree = new LocationTree([.. entries.Select(entry => new LocationNode(
            entry.Id,
            entry.ParentId,
            entry.Kind,
            entry.Name,
            entry.Number,
            entry.IsBonded,
            entry.IsFreeZone,
            entry.IsCheckedIn,
            null,
            [],
            0))]);
    }

    /// <summary>Anzahl Orte.</summary>
    public int Count => _tree.Nodes.Count;

    /// <summary>Der Ort einer Zuordnung (<c>intMappingID</c>).</summary>
    public WarehouseLocationEntry? ByMapping(int mappingId) => mappingId > 0 ? _byMapping.GetValueOrDefault(mappingId) : null;

    /// <summary>Der Ort einer Stammzeile (z. B. <c>intWBinID</c> bei Art 4).</summary>
    public WarehouseLocationEntry? ByElement(StorageLocationKind kind, int elementId) =>
        elementId > 0 ? _byElement.GetValueOrDefault((kind, elementId)) : null;

    /// <summary>
    /// Ein übergeordneter Ort (auf irgendeiner Stufe) ist gelöscht: Der Ort ist dann im neuen System mitgelöscht,
    /// auch wenn seine eigene Zuordnung und Stammzeile im Altsystem nicht gelöscht sind.
    /// </summary>
    public bool IsUnderDeletedLocation(StorageLocationId id)
    {
        var current = _byId.GetValueOrDefault(id);
        for (var depth = 0; current?.ParentId is { } parentId && depth < _byId.Count; depth++)
        {
            current = _byId.GetValueOrDefault(parentId);
            if (current is { IsDeleted: true })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Pfad vom Lagerhaus bis zum Ort (R-L10).</summary>
    public string PathOf(StorageLocationId id)
    {
        if (!_paths.TryGetValue(id, out var path))
        {
            path = _tree.PathOf(id);
            _paths[id] = path;
        }

        return path;
    }
}

/// <summary>Schalter des Befehls <c>warehouse-movements</c>.</summary>
/// <param name="FromYear">Stichjahr: Bewegungen mit früherem <c>dtmMoveDate</c> bleiben im Altsystem.</param>
public sealed record WarehouseMovementOptions(int FromYear)
{
    public const string FromYearOption = "--from-year";

    public const int MinimumYear = 1900;

    public const int MaximumYear = 9999;

    /// <summary>Ab 2020.</summary>
    public static WarehouseMovementOptions Default { get; } = new(WarehouseLegacyValues.DefaultFromYear);

    /// <summary>Das Jahr liegt im Stichjahr oder danach.</summary>
    public bool Includes(int year) => year >= FromYear;

    /// <summary>Liest <c>--from-year</c>; andere Angaben werden übergangen.</summary>
    /// <exception cref="ArgumentException">Der Schalter ohne gültiges Jahr.</exception>
    public static WarehouseMovementOptions Parse(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var fromYear = WarehouseLegacyValues.DefaultFromYear;
        for (var position = 0; position < arguments.Count; position++)
        {
            if (!string.Equals(arguments[position], FromYearOption, StringComparison.Ordinal))
            {
                continue;
            }

            var text = position + 1 < arguments.Count ? arguments[position + 1] : null;
            if (text is null
                || !int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out fromYear)
                || fromYear is < MinimumYear or > MaximumYear)
            {
                throw new ArgumentException($"{FromYearOption} erwartet ein vierstelliges Jahr, z. B. «{FromYearOption} 2020».", nameof(arguments));
            }
        }

        return new WarehouseMovementOptions(fromYear);
    }
}
