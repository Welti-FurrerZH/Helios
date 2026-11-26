using Helios.Modules.Project.Domain.DossierSteps;

namespace Helios.Modules.Project.Application.DossierSteps;

/// <summary>Ein Schritt einer Dossier- oder Auftrags-Checkliste, ausgewertet für die Anzeige.</summary>
/// <param name="Id">Id des Schritts.</param>
/// <param name="ChecklistStepId">Punkt der Projektcheckliste.</param>
/// <param name="SortOrder">Sortierung des Punktes; die Liste ist danach geordnet (R-15).</param>
/// <param name="Name">Bezeichnung des Punktes, ohne <c>*</c>; die Oberfläche setzt es vor die zwingenden Schritte der Kette.</param>
/// <param name="IsRequired">Punkt «Zwingend».</param>
/// <param name="IsUserInput">Punkt «Benutzereingabe».</param>
/// <param name="IsDone">«erledigt».</param>
/// <param name="IsNotNeeded">«nicht benötigt» (Spalte «n.b.»).</param>
/// <param name="CanSetDone">
/// «erledigt» darf gesetzt werden (Entscheidungstabelle 4.2). <c>false</c> = gesperrter zwingender
/// Schritt: grau und nicht anklickbar. Gilt unabhängig von <see cref="DossierChecklistDto.IsReadOnly"/>.
/// </param>
/// <param name="IsActionEnabled">
/// Die Aktion lässt sich jetzt ausführen: von der Kette freigegeben, und ausführbar (Maske mit
/// Bezugsdatensatz der passenden Art). Papiere (<see cref="ChecklistStepActionKind.CreateDocument"/>,
/// <see cref="ChecklistStepActionKind.PrintWorkingPaper"/>, <see cref="ChecklistStepActionKind.CreateDocumentForTask"/>)
/// sind in dieser Ausbaustufe nie ausführbar; die Oberfläche zeigt sie gesperrt mit «folgt» (Register C-045).
/// </param>
/// <param name="ContextType">«Anwendung» des Punktes als Nummer.</param>
/// <param name="ReferenceContextType">«Referenz» des Punktes als Nummer.</param>
/// <param name="Action">Art der Aktion (R-18).</param>
/// <param name="ReferenceId">Bezugsdatensatz (R-17): die Offerte des Dossiers oder der Auftrag; <c>null</c> = keiner.</param>
/// <param name="ReferenceNumber">Nummer des Bezugsdatensatzes für die Spalte «Nr.» der Dossier-Checkliste (Offertennummer); <c>null</c> = keine.</param>
/// <param name="TextDocumentId">Dokument (Vorlage) des Punktes im Modul Dokumente; <c>null</c> = keines.</param>
/// <param name="MarkedBy">Wer zuletzt gekennzeichnet hat; nur bei «erledigt» oder «nicht benötigt» gesetzt.</param>
/// <param name="MarkedAt">Wann zuletzt gekennzeichnet wurde; nur bei «erledigt» oder «nicht benötigt» gesetzt.</param>
/// <param name="IsChecklistStepDeleted">Der Punkt ist inzwischen aus der Checkliste entfernt; der Schritt bleibt (R-14).</param>
/// <param name="Version">Versionsmarke des Schritts für die Befehle «erledigt» und «nicht benötigt».</param>
public sealed record DossierStepDto(
    Guid Id,
    Guid ChecklistStepId,
    int SortOrder,
    string Name,
    bool IsRequired,
    bool IsUserInput,
    bool IsDone,
    bool IsNotNeeded,
    bool CanSetDone,
    bool IsActionEnabled,
    int ContextType,
    int ReferenceContextType,
    ChecklistStepActionKind Action,
    Guid? ReferenceId,
    string? ReferenceNumber,
    Guid? TextDocumentId,
    string? MarkedBy,
    DateTimeOffset? MarkedAt,
    bool IsChecklistStepDeleted,
    uint Version);

/// <summary>Die Checkliste einer Ebene (Dossier oder ein Auftrag im Dossier) mit ihren Schritten.</summary>
/// <param name="DossierId">Das Dossier.</param>
/// <param name="DossierOrderId">Verknüpfung des Auftrags; <c>null</c> = Checkliste des Dossiers.</param>
/// <param name="ChecklistId">Zugewiesene Projektcheckliste; <c>null</c> = keine.</param>
/// <param name="ChecklistName">Bezeichnung der Checkliste; leer ohne Checkliste.</param>
/// <param name="IsChecklistDeleted">Die zugewiesene Checkliste ist inzwischen gelöscht; ihre Schritte bleiben lesbar.</param>
/// <param name="IsReadOnly">Ohne Änderungsrecht oder bei einem inaktiven Dossier: nichts lässt sich kennzeichnen oder zuweisen.</param>
/// <param name="Steps">Die Schritte in ihrer Reihenfolge (Sortierung, dann Id des Punktes).</param>
public sealed record DossierChecklistDto(
    Guid DossierId,
    Guid? DossierOrderId,
    Guid? ChecklistId,
    string ChecklistName,
    bool IsChecklistDeleted,
    bool IsReadOnly,
    IReadOnlyList<DossierStepDto> Steps);
