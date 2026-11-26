namespace Helios.Modules.Project.Application.DossierOrders;

/// <summary>Bezeichnung einer Checkliste für die Auftragsliste.</summary>
/// <param name="Id">Id der Checkliste.</param>
/// <param name="Name">Bezeichnung.</param>
/// <param name="IsDeleted">Die Checkliste ist gelöscht; Aufträge verweisen weiterhin darauf.</param>
public sealed record DossierOrderChecklistInfo(Guid Id, string Name, bool IsDeleted);

/// <summary>
/// Liest die Bezeichnungen der Auftrags-Checklisten einer Liste in einer Abfrage, auch gelöschte
/// Checklisten (sie beschriften bestehende Verknüpfungen weiter).
/// </summary>
public interface IDossierOrderChecklistReader
{
    /// <summary>Die Checklisten mit diesen Ids des aktuellen Mandanten; unbekannte Ids fehlen.</summary>
    Task<IReadOnlyList<DossierOrderChecklistInfo>> FindAsync(
        IReadOnlyCollection<Guid> checklistIds,
        CancellationToken cancellationToken = default);
}
