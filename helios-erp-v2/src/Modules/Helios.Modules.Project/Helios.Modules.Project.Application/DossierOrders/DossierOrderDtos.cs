namespace Helios.Modules.Project.Application.DossierOrders;

/// <summary>
/// Eine Zeile der Auftragsliste eines Dossiers (Altsystem: Baum «Aufträge» aus
/// <c>usp_PROJ_GetProjectDetail</c>; Spalten Auftr.-Nr., öffnen, Checkliste, Kunde, Titel).
/// </summary>
/// <param name="DossierOrderId">
/// Verknüpfung mit Checkliste und Schritten; leer = Auftrag ohne Verknüpfung («ohne Checkliste»,
/// Vertrag 1.2 S-6), die «Checkliste nachtragen» anlegt.
/// </param>
/// <param name="OrderId">Der Auftrag; leer nur bei einer übernommenen Verknüpfung, deren Auftrag fehlt.</param>
/// <param name="OrderNumber">Auftragsnummer; leer, wenn der Auftrag fehlt.</param>
/// <param name="Title">Titel des Auftrags.</param>
/// <param name="CustomerId">Debitor des Auftrags.</param>
/// <param name="CustomerName">Name des Debitors, gebündelt aufgelöst (Vertrag K-2); leer, wenn unbekannt.</param>
/// <param name="Status">Status des Auftrags.</param>
/// <param name="ParentOrderId">Übergeordneter Auftrag eines Unterauftrags.</param>
/// <param name="Level">Tiefe im Baum: 0 = oberste Ebene.</param>
/// <param name="ChecklistId">Auftrags-Checkliste; leer = keine.</param>
/// <param name="ChecklistName">Bezeichnung der Checkliste, auch einer gelöschten; leer ohne Checkliste.</param>
/// <param name="OrderVersion">Versionsmarke des Auftrags für «Löschen»; leer, wenn der Auftrag fehlt.</param>
/// <param name="IsOrderMissing">Übernommene Verknüpfung, deren Auftrag noch nicht übernommen ist.</param>
public sealed record DossierOrderRowDto(
    Guid? DossierOrderId,
    Guid? OrderId,
    int? OrderNumber,
    string Title,
    Guid? CustomerId,
    string CustomerName,
    int Status,
    Guid? ParentOrderId,
    int Level,
    Guid? ChecklistId,
    string ChecklistName,
    uint? OrderVersion,
    bool IsOrderMissing);
