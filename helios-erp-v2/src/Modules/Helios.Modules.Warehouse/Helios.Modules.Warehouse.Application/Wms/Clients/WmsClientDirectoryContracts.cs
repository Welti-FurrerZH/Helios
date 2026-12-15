namespace Helios.Modules.Warehouse.Application.Wms.Clients;

/// <summary>
/// Modulinterner Vertrag der Lagerkunden (Entwurf «WMS-Kern» 6.6; ersetzt Teil 4 B-1, Teil 2 <c>IWmsClientReader</c>,
/// Teil 5 <c>IWmsClientScope</c>, Teil 3 <c>IWmsDeviceCatalog.ListClientsAsync</c>). Liest ohne Verfolgung; Rechte prüft
/// der Aufrufer.
/// </summary>
public interface IWmsClientDirectory
{
    /// <summary>Ein Lagerkunde, auch gelöscht (<see cref="WmsClientInfo.IsDeleted"/>); <c>null</c>, wenn er fehlt.</summary>
    Task<WmsClientInfo?> GetAsync(Guid clientId, CancellationToken cancellationToken);

    /// <summary>Mehrere Lagerkunden, auch gelöschte; fehlende fehlen in der Liste.</summary>
    Task<IReadOnlyList<WmsClientInfo>> GetManyAsync(IReadOnlyCollection<Guid> clientIds, CancellationToken cancellationToken);

    /// <summary>Lagerkunde nach dem Altschlüssel <c>intCompDepID</c> (Übernahme).</summary>
    Task<WmsClientInfo?> FindByLegacyIdAsync(int legacyId, CancellationToken cancellationToken);

    /// <summary>Lagerkunden für die Auswahl am Gerät: aktiv, nicht gelöscht und mit Kürzel (WR-01), nach Kürzel.</summary>
    Task<IReadOnlyList<WmsClientOption>> ListForDevicesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Lagerkunden im Sichtbereich des angemeldeten Benutzers (<c>LE</c> R-L05 über den betreuenden Bereich):
    /// <c>null</c> = alle (Administrator, Benutzer ohne bekannten Bereich).
    /// </summary>
    Task<IReadOnlySet<Guid>?> GetVisibleClientIdsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Kopf und Fuss des Lieferscheins in der Sprache (WR-05: Sprache des Kunden, sonst Deutsch); <c>null</c>, wenn der
    /// Lagerkunde fehlt.
    /// </summary>
    Task<WmsClientPaperFacts?> GetPaperFactsAsync(Guid clientId, string language, CancellationToken cancellationToken);
}

/// <summary>Lagerkunde (Kern 6.6).</summary>
public sealed record WmsClientInfo(
    Guid Id,
    int Number,
    string Abbreviation,
    string Name,
    string Email,
    Guid CustomerId,
    Guid DepartmentId,
    Guid BranchId,
    string OrderGroup,
    bool IsActive,
    bool IsDeleted,
    int? LegacyId);

/// <summary>Lagerkunde zur Auswahl am Gerät (Teil 3 6.1).</summary>
public sealed record WmsClientOption(Guid Id, string Abbreviation, string Name);

/// <summary>
/// Texte des Lagerkunden für den Lieferschein (Teil 2 8.3, WR-M56): Kopf und Fuss in der verlangten Sprache, sonst
/// Deutsch (WR-05).
/// </summary>
public sealed record WmsClientPaperFacts(
    Guid ClientId,
    int Number,
    string Name,
    Guid? DepartmentId,
    string HeaderRichText,
    string FooterRichText);

/// <summary>
/// Modulinterner Vertrag der Benutzer-Einstellungen (Kern 6.6; ersetzt Teil 3 <c>ScannerProfile</c>): Standort
/// («Auftragsgruppe») der Scanner-Benutzer. Geändert über <see cref="SetWmsUserOrderGroup"/>.
/// </summary>
public interface IWmsUserSettings
{
    /// <summary>Einstellung des Benutzers; <c>null</c> ohne Einstellung.</summary>
    Task<WmsUserSettingInfo?> GetAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Alle Einstellungen (höchstens <see cref="WmsClientLimits.MaxUserSettings"/>), nach Benutzer.</summary>
    Task<IReadOnlyList<WmsUserSettingInfo>> ListAsync(CancellationToken cancellationToken);
}

/// <summary>Standort eines Scanner-Benutzers.</summary>
public sealed record WmsUserSettingInfo(Guid UserId, string OrderGroup);
