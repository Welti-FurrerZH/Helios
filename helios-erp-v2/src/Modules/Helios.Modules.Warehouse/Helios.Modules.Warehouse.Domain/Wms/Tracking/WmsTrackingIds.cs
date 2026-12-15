using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Wms.Tracking;

/// <summary>
/// Identität eines Eintrags des Trackings (Tabelle <c>wms_tracking_entries</c>; Altsystem
/// <c>tblItemSerialTrackingJournal.intItemSerialTrackingJournalID</c>; Entwurf «WMS-Tracking» 3.3). Neue Ids sind
/// zeitlich sortierbar (UUID Version 7).
/// </summary>
public readonly record struct WmsTrackingEntryId(Guid Value) : IGuidStronglyTypedId<WmsTrackingEntryId>
{
    public static WmsTrackingEntryId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static WmsTrackingEntryId New() => new(Guid.CreateVersion7());

    public static WmsTrackingEntryId From(Guid value) => new(value);

    public static WmsTrackingEntryId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out WmsTrackingEntryId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new WmsTrackingEntryId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}
