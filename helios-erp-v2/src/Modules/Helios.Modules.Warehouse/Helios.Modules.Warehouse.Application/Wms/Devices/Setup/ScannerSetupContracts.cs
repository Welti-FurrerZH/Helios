using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Setup;

// Maske «Handscanner» am Arbeitsplatz (Entwurf «Scanner-App» 8.6, Paket S5): Barcode-Regeln, offene Scanlisten und
// gesperrte Etappen ohne Scanliste (F-S9, Entwurf 6.1 «Sperre aufheben in der Desktop-Maske»). Den Reiter
// «Scanner-Benutzer» bedienen ListWmsUserSettings und SetWmsUserOrderGroup von Teil 1 (WK 3.12). Rechte
// warehouse.wms.scannersetup.view/.edit/.delete (WmsScannerPermissions.Setup*).

/// <summary>Grenzen der Verwaltung.</summary>
public static class ScannerSetupLimits
{
    /// <summary>Vorgabe der Seitengrösse der offenen Scanlisten.</summary>
    public const int DefaultPageSize = 50;

    /// <summary>Höchste Seitengrösse der offenen Scanlisten.</summary>
    public const int MaxPageSize = 200;

    /// <summary>Höchste Seite (schützt vor Überlauf beim Überspringen).</summary>
    public const int MaxPage = 10_000;

    /// <summary>Höchstens so viele Ids je Anfrage an die Namen der Benutzer und Lagerkunden.</summary>
    public const int MaxChunk = 200;

    /// <summary>
    /// «Keine Versionsmarke» beim Ändern und Löschen einer Barcode-Regel. Die Marke ist die Systemspalte <c>xmin</c>;
    /// 0 ist keine gültige Transaktionsnummer und steht an keiner gespeicherten Zeile.
    /// </summary>
    public const uint NoVersion = 0;
}

/// <summary>Barcode-Regel in der Liste.</summary>
/// <param name="ClientName">Kürzel und Name des Lagerkunden; leer, wenn die Regel für alle gilt.</param>
/// <param name="Version">Versionsmarke des gelesenen Stands; Ändern und Löschen nennen sie (Abgleich T3, S5 P5).</param>
public sealed record BarcodeRuleDto(
    Guid Id,
    Guid? ClientId,
    string ClientName,
    int SortOrder,
    BarcodeMatchKind MatchKind,
    string Pattern,
    BarcodeTransform Transform,
    bool IsActive,
    string Note,
    uint Version);

/// <summary>Offene Scanliste eines Benutzers.</summary>
/// <param name="OrderNumber">«Auftragsnummer-M‹Etappe›» bei Aufträgen, sonst <c>null</c>.</param>
/// <param name="UpdatedAt">Letzte Änderung.</param>
/// <param name="IsStale">
/// Seit mindestens <c>WmsScannerSettings.OpenDraftNoticeDays</c> Tagen nicht geändert: die Maske hebt die Liste hervor
/// (Entwurf 8.2).
/// </param>
public sealed record OpenScanDraftDto(
    Guid Id,
    ScanFunction Function,
    string UserName,
    string? OrderNumber,
    int LineCount,
    DateTimeOffset UpdatedAt,
    bool IsStale);

/// <summary>
/// Gesperrte Etappe ohne Scanliste der gesperrten Richtung (F-S9), etwa aus der Übernahme laufender Etappen (WU) oder
/// nach einer verlorenen Liste. Ohne diese Liste könnte niemand ausser dem Sperrenden die Etappe freigeben.
/// </summary>
/// <param name="OrderNumber">«Auftragsnummer-M‹Etappe›»; leer, wenn die Etappe nicht mehr gefunden wird.</param>
/// <param name="UserName">Wer die Etappe angenommen hat; leer, wenn unbekannt.</param>
/// <param name="LockedAt">Seit wann gesperrt.</param>
/// <param name="IsStale">Seit mindestens <c>WmsScannerSettings.OpenDraftNoticeDays</c> Tagen gesperrt.</param>
public sealed record LockedScanTaskDto(
    Guid TaskId,
    WmsDirection Direction,
    string OrderNumber,
    string UserName,
    DateTimeOffset? LockedAt,
    bool IsStale);

/// <summary>Gesperrte Etappe ohne Scanliste aus dem Leser (<see cref="IScannerSetupReader"/>).</summary>
public sealed record LockedScanTaskRow(Guid TaskId, WmsDirection Direction, Guid UserId, DateTimeOffset? LockedAt);

/// <summary>
/// Leser der Verwaltung (Paket S5): gesperrte Etappen ohne Scanliste der gesperrten Richtung. Begrenzt und über die Indizes
/// <c>wms_tasks (locked_by_user_id) WHERE locked_by_user_id IS NOT NULL</c> und
/// <c>wms_scan_drafts (tenant_id, task_id, function)</c>.
/// </summary>
public interface IScannerSetupReader
{
    /// <summary>Älteste Sperre zuerst; <paramref name="take"/> höchstens <see cref="ScannerSetupLimits.MaxPageSize"/>.</summary>
    Task<(IReadOnlyList<LockedScanTaskRow> Items, int Total)> SearchLockedWithoutDraftAsync(int skip, int take, CancellationToken cancellationToken);
}

/// <summary>Alle nicht gelöschten Barcode-Regeln nach Reihenfolge. Recht <c>warehouse.wms.scannersetup.view</c>.</summary>
public sealed record ListBarcodeRules : IQuery<IReadOnlyList<BarcodeRuleDto>>;

/// <summary>
/// Legt eine Barcode-Regel an (<paramref name="Id"/> leer; neu immer aktiv wie <c>BarcodeRule.Create</c>, ausser
/// <paramref name="IsActive"/> ist <c>false</c>) oder ändert sie. Recht <c>warehouse.wms.scannersetup.edit</c>.
/// </summary>
/// <param name="ClientId">Lagerkunde; leer = gilt für alle (F-S5).</param>
/// <param name="ExpectedVersion">
/// Versionsmarke des gelesenen Stands, beim Ändern Pflicht (<see cref="SaveBarcodeRuleValidator"/>); beim Anlegen ohne
/// Bedeutung. Der Handler vergleicht streng: weicht sie ab, meldet er einen Konflikt
/// (<see cref="ScannerSetupRuleNames.RuleChanged"/>). <see cref="ScannerSetupLimits.NoVersion"/> heisst «keine Marke»;
/// diese Marke trägt keine gespeicherte Regel, ohne Marke gewinnt also nie der letzte Schreiber.
/// </param>
public sealed record SaveBarcodeRule(
    Guid? Id,
    Guid? ClientId,
    int SortOrder,
    BarcodeMatchKind MatchKind,
    string Pattern,
    BarcodeTransform Transform,
    bool IsActive,
    string Note,
    uint ExpectedVersion = ScannerSetupLimits.NoVersion) : ICommand<Guid>;

/// <summary>Löscht eine Barcode-Regel weich. Recht <c>warehouse.wms.scannersetup.delete</c>.</summary>
/// <param name="ExpectedVersion">
/// Versionsmarke des gelesenen Stands, Pflicht (<see cref="DeleteBarcodeRuleValidator"/>). Der Handler vergleicht
/// streng: weicht sie ab oder fehlt sie (<see cref="ScannerSetupLimits.NoVersion"/>), meldet er einen Konflikt
/// (<see cref="ScannerSetupRuleNames.RuleChanged"/>).
/// </param>
public sealed record DeleteBarcodeRule(Guid Id, uint ExpectedVersion) : ICommand;

/// <summary>
/// Probe: wendet die aktiven Regeln (allgemeine und die des Lagerkunden) auf einen Code an, wie «Hinzufügen» am Gerät
/// (WR-S10, WR-S12); Ergebnis ist die gesuchte Artikelnummer, <c>null</c> = keine Regel trifft. Recht
/// <c>warehouse.wms.scannersetup.view</c>.
/// </summary>
public sealed record TestBarcodeRules(string Code, Guid? ClientId) : IQuery<string?>;

/// <summary>
/// Lagerkunden zur Auswahl in der Regel (aktiv, nicht gelöscht, mit Kürzel; wie am Gerät). Recht
/// <c>warehouse.wms.scannersetup.view</c>.
/// </summary>
public sealed record ListScannerSetupClients : IQuery<IReadOnlyList<WmsClientOption>>;

/// <summary>
/// Offene Scanlisten aller Benutzer, zuletzt geänderte zuerst, geblättert. Recht
/// <c>warehouse.wms.scannersetup.view</c>.
/// </summary>
/// <param name="Function">Nur diese Funktion; leer = alle.</param>
public sealed record ListOpenScanDrafts(ScanFunction? Function, int Page, int PageSize) : IQuery<PagedResult<OpenScanDraftDto>>;

/// <summary>
/// Verwirft eine offene Scanliste; bei einem Auftrag gibt die Lagerleitung zugleich die Etappe frei (F-S9, Teil 1
/// <c>IWmsDeviceOrders.ReleaseAsync</c> als Administrator). Recht <c>warehouse.wms.scannersetup.delete</c>.
/// </summary>
public sealed record DiscardOpenScanDraft(Guid Id) : ICommand;

/// <summary>
/// Gesperrte Etappen ohne Scanliste, älteste Sperre zuerst, geblättert (F-S9). Recht
/// <c>warehouse.wms.scannersetup.view</c>.
/// </summary>
public sealed record ListLockedScanTasks(int Page, int PageSize) : IQuery<PagedResult<LockedScanTaskDto>>;

/// <summary>
/// Gibt eine gesperrte Etappe in der Richtung frei, als Lagerleitung (F-S9; Teil 1 <c>IWmsDeviceOrders.ReleaseAsync</c>
/// als Administrator: Zeilen der Richtung auf 15, Haken von Teil 3 verwirft eine Liste der Richtung). Recht
/// <c>warehouse.wms.scannersetup.delete</c>.
/// </summary>
public sealed record ReleaseScanTaskLock(Guid TaskId, WmsDirection Direction) : ICommand;
