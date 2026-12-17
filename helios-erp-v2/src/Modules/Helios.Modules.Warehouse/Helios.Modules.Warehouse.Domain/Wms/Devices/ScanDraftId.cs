using System.Diagnostics.CodeAnalysis;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Wms.Devices;

/// <summary>Identität einer Scanliste (Tabelle <c>wms_scan_drafts</c>; Entwurf «Scanner-App» 3.2).</summary>
public readonly record struct ScanDraftId(Guid Value) : IGuidStronglyTypedId<ScanDraftId>
{
    public static ScanDraftId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    /// <summary>Erzeugt eine zeitlich sortierbare Id (UUID Version 7).</summary>
    public static ScanDraftId New() => new(Guid.CreateVersion7());

    public static ScanDraftId From(Guid value) => new(value);

    public static ScanDraftId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out ScanDraftId result)
    {
        var parsed = Guid.TryParse(value, out var guid);
        result = parsed ? new ScanDraftId(guid) : Empty;
        return parsed;
    }

    public override string ToString() => Value.ToString();
}
