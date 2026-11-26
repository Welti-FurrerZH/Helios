using Helios.Modules.Project.Domain.Checklists;

namespace Helios.Modules.Project.Application.Checklists;

/// <summary>Punkt einer Projektcheckliste, wie die Maske ihn zeigt.</summary>
/// <param name="SortOrder">Reihenfolge innerhalb der Checkliste.</param>
/// <param name="Name">Bezeichnung.</param>
/// <param name="OrderStatus">Auftragsstatus als Nummer des Typs 1092; 0 = keiner.</param>
/// <param name="ContextType">Anwendung als Nummer; 0 = keine (10 = Offerte, 15 = Auftrag).</param>
/// <param name="ReferenceContextType">Referenz als Nummer; 0 = keine (10 = Offerte, 15 = Auftrag).</param>
/// <param name="TextDocumentLegacyId">Dokument als Schlüssel des Altsystems, nur für migrierte Zeilen; <c>null</c> = keiner.</param>
/// <param name="TextDocumentId">Dokument der Maske «Dokumente» (Modul Dokumente); <c>null</c> = keines.</param>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intChecklistDID</c>), nur für migrierte Zeilen.</param>
public sealed record ProjectChecklistStepDto(
    Guid Id,
    int SortOrder,
    string Name,
    int OrderStatus,
    int ContextType,
    int ReferenceContextType,
    int? TextDocumentLegacyId,
    Guid? TextDocumentId,
    bool IsUserInput,
    bool IsRequired,
    bool IsMultipleUse,
    int? LegacyId);

/// <summary>Projektcheckliste mit ihren nicht gelöschten Punkten.</summary>
/// <param name="DepartmentId">Bereich; <c>null</c> = kein Bereich.</param>
/// <param name="BranchId">Sparte des Bereichs; <c>null</c> = keine Sparte.</param>
/// <param name="IsProject">Checkliste des Dossiers selbst; sonst eine für Offerte oder Auftrag.</param>
/// <param name="Steps">Punkte nach Sortierung.</param>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intChecklistID</c>), nur für migrierte Zeilen.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record ProjectChecklistDto(
    Guid Id,
    string Name,
    Guid? DepartmentId,
    Guid? BranchId,
    bool IsProject,
    bool IsSerialInvoice,
    bool IsPreliminaryPayment,
    IReadOnlyList<ProjectChecklistStepDto> Steps,
    int? LegacyId,
    uint Version);

/// <summary>Punkt einer Checkliste für das Dossier.</summary>
/// <param name="IsDeleted">
/// Der Punkt ist aus der Checkliste entfernt: Für ihn entsteht kein neuer Schritt mehr, ein
/// bestehender Schritt wird aber weiterhin mit ihm beschriftet.
/// </param>
/// <param name="TextDocumentId">
/// Dokument der Maske «Dokumente»; das Dossier lädt dazu die Auswahlliste der Dokumente. Ein
/// dort fehlendes Dokument ist gelöscht.
/// </param>
public sealed record ProjectChecklistTemplateStepDto(
    Guid Id,
    int SortOrder,
    string Name,
    int OrderStatus,
    int ContextType,
    int ReferenceContextType,
    int? TextDocumentLegacyId,
    Guid? TextDocumentId,
    bool IsUserInput,
    bool IsRequired,
    bool IsMultipleUse,
    int? LegacyId,
    bool IsDeleted);

/// <summary>
/// Checkliste für andere Masken (Dossier, Offerte, Auftrag, Serienrechnung): Kopf und Punkte.
/// </summary>
/// <param name="Steps">
/// Punkte nach Sortierung. Gelöschte Punkte sind nur enthalten, wenn die Abfrage sie verlangt.
/// </param>
/// <param name="IsDeleted">Gelöschte Checkliste; erscheint nur, wenn die Abfrage sie verlangt.</param>
public sealed record ProjectChecklistTemplateDto(
    Guid Id,
    string Name,
    Guid? DepartmentId,
    Guid? BranchId,
    bool IsProject,
    bool IsSerialInvoice,
    bool IsPreliminaryPayment,
    IReadOnlyList<ProjectChecklistTemplateStepDto> Steps,
    int? LegacyId,
    bool IsDeleted);

internal static class ProjectChecklistMapping
{
    public static ProjectChecklistDto ToDto(this ProjectChecklist checklist) =>
        new(
            checklist.Id.Value,
            checklist.Name,
            checklist.DepartmentId,
            checklist.BranchId,
            checklist.IsProject,
            checklist.IsSerialInvoice,
            checklist.IsPreliminaryPayment,
            checklist.ActiveSteps.Select(step => step.ToDto()).ToList(),
            checklist.LegacyId,
            checklist.Version);

    public static ProjectChecklistStepDto ToDto(this ProjectChecklistStep step) =>
        new(
            step.Id.Value,
            step.SortOrder,
            step.Name,
            step.OrderStatus,
            step.ContextType,
            step.ReferenceContextType,
            step.TextDocumentLegacyId,
            step.TextDocumentId,
            step.IsUserInput,
            step.IsRequired,
            step.IsMultipleUse,
            step.LegacyId);

    public static ProjectChecklistTemplateDto ToTemplate(this ProjectChecklist checklist, bool includeDeletedSteps) =>
        new(
            checklist.Id.Value,
            checklist.Name,
            checklist.DepartmentId,
            checklist.BranchId,
            checklist.IsProject,
            checklist.IsSerialInvoice,
            checklist.IsPreliminaryPayment,
            (includeDeletedSteps ? checklist.AllStepsInOrder : checklist.ActiveSteps)
                .Select(step => step.ToTemplateStep())
                .ToList(),
            checklist.LegacyId,
            checklist.IsDeleted);

    public static ProjectChecklistTemplateStepDto ToTemplateStep(this ProjectChecklistStep step) =>
        new(
            step.Id.Value,
            step.SortOrder,
            step.Name,
            step.OrderStatus,
            step.ContextType,
            step.ReferenceContextType,
            step.TextDocumentLegacyId,
            step.TextDocumentId,
            step.IsUserInput,
            step.IsRequired,
            step.IsMultipleUse,
            step.LegacyId,
            step.IsDeleted);

    /// <summary>
    /// Reihenfolge der Listen: zuerst die Checklisten des Dossiers, dann nach Bezeichnung
    /// (Altsystem: <c>usp_PROJ_InitGetProjectChecklist</c> ordnet nach Bereich, «Projekt»
    /// absteigend, Sparte; der Bereich ist hier nur eine Id, nach ihm gruppiert die Oberfläche).
    /// </summary>
    public static IOrderedEnumerable<ProjectChecklist> InListOrder(this IEnumerable<ProjectChecklist> checklists) =>
        checklists
            .OrderByDescending(checklist => checklist.IsProject)
            .ThenBy(checklist => checklist.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(checklist => checklist.Id.Value);
}
