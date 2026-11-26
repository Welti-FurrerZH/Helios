using FluentResults;

namespace Helios.Modules.Tablet.Application.Common.Ports;

// Port Tablet -> Artikel (Entwurf 6.1, 6.2). Der Adapter ruft ListTabletItems und FindTabletItems
// (Paket X2).

/// <summary>Artikel für die Artikelliste bzw. die Suche nach altem Schlüssel oder Nummer.</summary>
/// <param name="Id">Der Artikel.</param>
/// <param name="LegacyId">Alter Schlüssel <c>intItemID</c>; leer bei neuen (XR-15).</param>
/// <param name="Number">Artikelnummer.</param>
/// <param name="Text">Bezeichnung Deutsch (ohne Zusatz «(V)»/«(M)»).</param>
/// <param name="Unit">Einheit als Text.</param>
/// <param name="GroupTypeNumber">Gruppentyp (1 Verkauf, 3 Miete).</param>
/// <param name="GroupName">Gruppe (<c>Gruppe</c> der Liste; Annahme bis zum Vergleich V2).</param>
/// <param name="IsActive">Aktiv.</param>
public sealed record TabletItemSource(
    Guid Id,
    int? LegacyId,
    string Number,
    string Text,
    string Unit,
    int GroupTypeNumber,
    string GroupName,
    bool IsActive);

/// <summary>Liest Artikel für die Schnittstelle.</summary>
public interface ITabletItemSource
{
    /// <summary><c>true</c>, wenn ein Adapter angeschlossen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Artikel der Liste (2.5): aktiv, ohne Hilfsartikel-Nummer 4, Gruppe nicht «Lagermiete»,
    /// Gruppentyp 1 oder 3.
    /// </summary>
    Task<Result<IReadOnlyList<TabletItemSource>>> ListItemsAsync(CancellationToken cancellationToken);

    /// <summary>Artikel zu alten Schlüsseln oder Artikelnummern (XR-17, XR-28); auch nicht aktive.</summary>
    Task<Result<IReadOnlyList<TabletItemSource>>> FindAsync(IReadOnlyList<int> legacyIds, IReadOnlyList<string> numbers, CancellationToken cancellationToken);
}

/// <summary>Ersatz-Umsetzung: leere Listen.</summary>
public sealed class UnavailableTabletItemSource : ITabletItemSource
{
    /// <summary>Kurzname des Ports im Regelnamen des Fehlers.</summary>
    public const string PortName = "tablet_item_source";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<TabletItemSource>>> ListItemsAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<TabletItemSource>>([]));

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<TabletItemSource>>> FindAsync(IReadOnlyList<int> legacyIds, IReadOnlyList<string> numbers, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<TabletItemSource>>([]));
}
