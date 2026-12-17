using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Domain.Wms.Devices.Rules;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Common;

/// <summary>
/// Scanlisten (<c>wms_scan_drafts</c> mit Zeilen; Entwurf «Scanner-App» 3.2, 8.2). Geladene Listen sind verfolgt;
/// gespeichert wird einmal im Befehl (<c>GP</c> 1.1).
/// </summary>
public interface IScanDraftRepository
{
    /// <summary>Die Liste mit allen Zeilen.</summary>
    Task<ScanDraft?> GetAsync(ScanDraftId id, CancellationToken ct = default);

    /// <summary>Die offene Liste des Benutzers für eine freie Funktion (1 bis 5), mit Zeilen.</summary>
    Task<ScanDraft?> FindOpenAsync(Guid userId, ScanFunction function, CancellationToken ct = default);

    /// <summary>Die Liste der Etappe für eine Richtung (6, 7), mit Zeilen.</summary>
    Task<ScanDraft?> FindForTaskAsync(Guid taskId, ScanFunction function, CancellationToken ct = default);

    /// <summary>
    /// Offene Listen, zuletzt geänderte zuerst, ohne Verfolgung und <b>ohne Zeilen</b> (<see cref="ScanDraft.LineCount"/>
    /// gilt); <paramref name="take"/> höchstens 500.
    /// </summary>
    Task<(IReadOnlyList<ScanDraft> Items, int Total)> SearchOpenAsync(
        ScanFunction? function,
        Guid? userId,
        int skip,
        int take,
        CancellationToken ct = default);

    void Add(ScanDraft draft);

    /// <summary>Löscht die Liste hart, mit allen Zeilen.</summary>
    void Remove(ScanDraft draft);
}

/// <summary>Artikelnummer-Regeln (<c>wms_barcode_rules</c>; 3.3, 8.2).</summary>
public interface IBarcodeRuleRepository
{
    /// <summary>
    /// Aktive Regeln für die Erkennung nach Reihenfolge: die allgemeinen (ohne Lagerkunde) und, mit
    /// <paramref name="clientId"/>, die des Lagerkunden (F-S5).
    /// </summary>
    Task<IReadOnlyList<BarcodeRuleData>> ListActiveAsync(Guid? clientId, CancellationToken ct = default);

    /// <summary>Alle nicht gelöschten Regeln nach Reihenfolge (Verwaltung, höchstens 1'000).</summary>
    Task<IReadOnlyList<BarcodeRule>> ListAllAsync(CancellationToken ct = default);

    /// <summary>Die Regel (verfolgt), <c>null</c> = fehlt oder gelöscht.</summary>
    Task<BarcodeRule?> GetAsync(Guid id, CancellationToken ct = default);

    void Add(BarcodeRule rule);

    /// <summary>Löscht weich (Prüfspalten).</summary>
    void Remove(BarcodeRule rule);
}
