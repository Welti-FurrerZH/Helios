namespace Helios.Modules.Project.Domain.Checklists;

/// <summary>
/// Nummern der Spalten «Anwendung» (<see cref="ProjectChecklistStep.ContextType"/>) und «Referenz»
/// (<see cref="ProjectChecklistStep.ReferenceContextType"/>) eines Checklistenpunktes (Altsystem:
/// <c>xst_ContextTypeMapping</c>; Bedeutung geklärt im Entwurf «Dossier», Abschnitt 4.3, Register C-027).
/// </summary>
/// <remarks>
/// <para>
/// «Anwendung» sagt, was die Aktion eines Schritts tut: unter 1000 öffnet sie eine Maske mit dem
/// Bezugsdatensatz, ab 1000 erzeugt sie ein Papier des Auftrags. «Referenz» sagt, auf welchen
/// Datensatz sich die Aktion bezieht: <see cref="Quotation"/> = die Offerte des Dossiers (nur in
/// einer Dossier-Checkliste), <see cref="Order"/> = der Auftrag, zu dem die Checkliste gehört
/// (nur in einer Auftrags-Checkliste).
/// </para>
/// <para>
/// Die Nummern 1, 10, 15 und 35 sind dieselben wie die Werte von
/// <c>Helios.Shared.Application.Business.BusinessDocumentKind</c> (Geschäftskern-Vertrag,
/// Abschnitt 3); sie stehen in gespeicherten Daten und dürfen sich nicht ändern. Die Konstanten
/// <see cref="ProjectChecklistStep.QuotationContext"/> und <see cref="ProjectChecklistStep.OrderContext"/>
/// bleiben daneben bestehen.
/// </para>
/// </remarks>
public static class ChecklistStepContexts
{
    /// <summary>Keine Aktion bzw. kein Bezug: der Schritt wird nur abgehakt.</summary>
    public const int None = 0;

    /// <summary>Maske «Dossier».</summary>
    public const int Dossier = 1;

    /// <summary>Maske «Offerte»; als Referenz: die Offerte des Dossiers.</summary>
    public const int Quotation = 10;

    /// <summary>Maske «Auftrag»; als Referenz: der Auftrag, zu dem die Checkliste gehört.</summary>
    public const int Order = 15;

    /// <summary>Maske «Rechnung».</summary>
    public const int Invoice = 35;

    /// <summary>
    /// Dokument aus der Vorlage des Punktes zum Auftrag erzeugen (Altsystem: Befehl
    /// <c>PrintWordTemplate</c>, <c>xsProjectManager.cs:1187-1191</c>).
    /// </summary>
    public const int CreateDocument = 1000;

    /// <summary>
    /// Arbeitspapier des Auftrags drucken; welches, entscheidet die Vorlage am Punkt (Altsystem:
    /// Befehl <c>PrintWorkingPaper</c>, <c>xsProjectManager.cs:1192-1194</c>).
    /// </summary>
    public const int PrintWorkingPaper = 1001;

    /// <summary>
    /// Dokument aus der Vorlage des Punktes für eine Etappe des Auftrags erzeugen (Altsystem: Befehl
    /// <c>PrintWordTemplateOrderTask</c>, <c>xsProjectManager.cs:1195-1197</c>).
    /// </summary>
    public const int CreateDocumentForTask = 1002;

    /// <summary>Ab dieser Nummer erzeugt die Aktion ein Papier, statt eine Maske zu öffnen.</summary>
    public const int FirstPrintAction = 1000;
}
