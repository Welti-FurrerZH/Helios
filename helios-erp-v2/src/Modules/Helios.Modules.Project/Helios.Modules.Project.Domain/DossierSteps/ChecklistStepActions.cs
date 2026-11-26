using Helios.Modules.Project.Domain.Checklists;

namespace Helios.Modules.Project.Domain.DossierSteps;

/// <summary>Was die Aktion eines Schritts tut (aus «Anwendung» des Checklistenpunktes, Regel R-18).</summary>
/// <remarks>Die API sendet die Zahlenwerte, die Oberfläche (Paket 6) liest sie: Sie dürfen sich nicht ändern.</remarks>
public enum ChecklistStepActionKind
{
    /// <summary>Keine Aktion; der Schritt wird nur abgehakt (Anwendung 0).</summary>
    None = 0,

    /// <summary>Maske «Dossier» öffnen (Anwendung 1).</summary>
    OpenDossier = 1,

    /// <summary>Maske «Offerte» mit der Offerte des Dossiers öffnen (Anwendung 10).</summary>
    OpenQuotation = 2,

    /// <summary>Maske «Auftrag» mit dem Auftrag öffnen (Anwendung 15).</summary>
    OpenOrder = 3,

    /// <summary>Maske «Rechnung» öffnen (Anwendung 35).</summary>
    OpenInvoice = 4,

    /// <summary>Dokument aus der Vorlage des Punktes zum Auftrag erzeugen (Anwendung 1000).</summary>
    CreateDocument = 5,

    /// <summary>Arbeitspapier des Auftrags drucken (Anwendung 1001).</summary>
    PrintWorkingPaper = 6,

    /// <summary>Dokument aus der Vorlage des Punktes für eine Etappe des Auftrags erzeugen (Anwendung 1002).</summary>
    CreateDocumentForTask = 7,

    /// <summary>Jede andere Nummer: Aktion wird nicht unterstützt (wie im Original, <c>xsProjectManager.cs:1207-1210</c>).</summary>
    Unsupported = 8,
}

/// <summary>
/// Art und Bezug der Aktion eines Schritts (Regeln R-17 und R-18 des Entwurfs «Dossier»). Reine
/// Funktionen ohne Datenzugriff.
/// </summary>
public static class ChecklistStepActions
{
    /// <summary>Die Art der Aktion zur «Anwendung» eines Punktes (R-18).</summary>
    /// <param name="contextType">«Anwendung» des Checklistenpunktes; 0 oder weniger = keine Aktion.</param>
    public static ChecklistStepActionKind FromContextType(int contextType) =>
        contextType switch
        {
            <= ChecklistStepContexts.None => ChecklistStepActionKind.None,
            ChecklistStepContexts.Dossier => ChecklistStepActionKind.OpenDossier,
            ChecklistStepContexts.Quotation => ChecklistStepActionKind.OpenQuotation,
            ChecklistStepContexts.Order => ChecklistStepActionKind.OpenOrder,
            ChecklistStepContexts.Invoice => ChecklistStepActionKind.OpenInvoice,
            ChecklistStepContexts.CreateDocument => ChecklistStepActionKind.CreateDocument,
            ChecklistStepContexts.PrintWorkingPaper => ChecklistStepActionKind.PrintWorkingPaper,
            ChecklistStepContexts.CreateDocumentForTask => ChecklistStepActionKind.CreateDocumentForTask,
            _ => ChecklistStepActionKind.Unsupported,
        };

    /// <summary>
    /// Der Bezugsdatensatz eines Schritts (R-17; ersetzt das gespeicherte Feld <c>intProjectDID2</c>
    /// des Altsystems, <c>usp_PROJ_InitNewProjectDetailStep.sql:233-238</c>): Referenz 10 in einem
    /// Schritt des Dossiers ist die Offerte des Dossiers, Referenz 15 in einem Schritt eines Auftrags
    /// ist dieser Auftrag; sonst gibt es keinen.
    /// </summary>
    /// <param name="referenceContextType">«Referenz» des Checklistenpunktes.</param>
    /// <param name="isOrderStep"><c>true</c> für einen Schritt der Auftrags-Checkliste.</param>
    /// <param name="quotationId">Offerte des Dossiers; <c>null</c> = keine.</param>
    /// <param name="orderId">Auftrag der Verknüpfung; <c>null</c> = keiner.</param>
    public static Guid? ResolveReference(int referenceContextType, bool isOrderStep, Guid? quotationId, Guid? orderId) =>
        referenceContextType switch
        {
            ChecklistStepContexts.Quotation when !isOrderStep => NotEmpty(quotationId),
            ChecklistStepContexts.Order when isOrderStep => NotEmpty(orderId),
            _ => null,
        };

    /// <summary>
    /// <c>true</c> für die Aktionen, die ein Papier des Auftrags erzeugen (1000 bis 1002). Sie sind in
    /// dieser Ausbaustufe nicht ausführbar: Welche Vorlage welches Papier ergibt, ist offen
    /// (Register C-045); der Schritt zeigt die Aktion gesperrt mit dem Hinweis «folgt».
    /// </summary>
    public static bool IsPrintAction(ChecklistStepActionKind kind) =>
        kind is ChecklistStepActionKind.CreateDocument
            or ChecklistStepActionKind.PrintWorkingPaper
            or ChecklistStepActionKind.CreateDocumentForTask;

    /// <summary>
    /// Ob die Aktion eines Schritts überhaupt ausführbar ist, unabhängig von der Kette der zwingenden
    /// Schritte: Eine Maske lässt sich nur mit einem Bezugsdatensatz der passenden Art öffnen (R-18;
    /// das Original öffnete die Maske der Anwendung mit dem Datensatz der Referenz, gleich welcher Art),
    /// Papiere folgen erst mit C-045, eine unbekannte Anwendung wird nicht unterstützt.
    /// </summary>
    /// <param name="kind">Art der Aktion.</param>
    /// <param name="referenceContextType">«Referenz» des Checklistenpunktes.</param>
    /// <param name="referenceId">Bezugsdatensatz nach <see cref="ResolveReference"/>.</param>
    public static bool IsRunnable(ChecklistStepActionKind kind, int referenceContextType, Guid? referenceId) =>
        kind switch
        {
            ChecklistStepActionKind.OpenQuotation =>
                referenceId is not null && referenceContextType == ChecklistStepContexts.Quotation,
            ChecklistStepActionKind.OpenOrder =>
                referenceId is not null && referenceContextType == ChecklistStepContexts.Order,

            // Dossier und Rechnung haben keinen Bezugsdatensatz nach R-17; Papiere folgen (C-045).
            _ => false,
        };

    private static Guid? NotEmpty(Guid? id) => id is { } value && value != Guid.Empty ? value : null;
}
