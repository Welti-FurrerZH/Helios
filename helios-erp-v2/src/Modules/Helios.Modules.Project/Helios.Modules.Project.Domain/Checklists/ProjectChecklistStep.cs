using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Project.Domain.Checklists;

/// <summary>Angaben eines Punktes beim Anlegen oder Ändern einer Projektcheckliste.</summary>
/// <param name="Id">Bestehender Punkt, der geändert wird; <c>null</c> für einen neuen.</param>
/// <param name="SortOrder">Reihenfolge innerhalb der Checkliste (Spalte «Sortierung»).</param>
/// <param name="Name">Bezeichnung des Punktes (Spalte «Bezeichnung»).</param>
/// <param name="OrderStatus">Auftragsstatus als Nummer des Typs 1092; 0 = keiner.</param>
/// <param name="ContextType">Anwendung als Nummer (Altsystem <c>intContextType</c>); 0 = keine.</param>
/// <param name="ReferenceContextType">Referenz als Nummer (Altsystem <c>intContextType2</c>); 0 = keine.</param>
/// <param name="TextDocumentLegacyId">Dokument als Schlüssel des Altsystems (<c>tblTextDocument.intTextDocumentID</c>).</param>
/// <param name="IsUserInput">Spalte «Benutzereingabe».</param>
/// <param name="IsRequired">Spalte «Zwingend».</param>
/// <param name="IsMultipleUse">Altsystem <c>IsMultipleUse</c>; in keiner Maske sichtbar, wird aufbewahrt.</param>
/// <param name="LegacyId">Schlüssel im Altsystem, nur bei der Datenübernahme.</param>
/// <param name="TextDocumentId">Dokument der Maske «Dokumente» (Modul Dokumente); <c>null</c> = keines.</param>
public sealed record ProjectChecklistStepData(
    ProjectChecklistStepId? Id,
    int SortOrder,
    string? Name,
    int OrderStatus = 0,
    int ContextType = 0,
    int ReferenceContextType = 0,
    int? TextDocumentLegacyId = null,
    bool IsUserInput = false,
    bool IsRequired = false,
    bool IsMultipleUse = false,
    int? LegacyId = null,
    Guid? TextDocumentId = null);

/// <summary>
/// Punkt einer Projektcheckliste (Altsystem: <c>tblProjectChecklistDetail</c>, Liste «Details»
/// der Maske «Projektcheckliste»).
/// </summary>
/// <remarks>
/// <para>
/// Das Dossier kopiert die Punkte nicht: Seine Schritte (<c>tblProjectDetailStep</c>) verweisen
/// auf den Punkt (<c>intChecklistDID</c>) und lesen Bezeichnung, Anwendung, Referenz und Dokument
/// bei jeder Anzeige von hier (<c>usp_PROJ_GetProjectDetailStep</c>, <c>usp_PROJ_GetStepInfo</c>).
/// Ein entfernter Punkt bleibt deshalb als gelöschte Zeile erhalten; seine Id ändert sich nie.
/// </para>
/// <para>
/// Anwendung und Referenz sind Nummern aus <c>xst_ContextTypeMapping</c>. Die Anwendung nennt
/// die Maske, die der Schritt im Dossier öffnet; die Referenz nennt, wessen Datensatz dabei
/// übergeben wird: <see cref="QuotationContext"/> = die Offerte, <see cref="OrderContext"/> = der
/// Auftrag des Dossiers (<c>usp_PROJ_InitNewProjectDetailStep</c>).
/// </para>
/// </remarks>
public sealed class ProjectChecklistStep : Entity<ProjectChecklistStepId>
{
    public const int NameMaxLength = 500;

    /// <summary>Nummer der Offerte in Anwendung und Referenz (Altsystem: <c>intContextType = 10</c>).</summary>
    public const int QuotationContext = 10;

    /// <summary>Nummer des Auftrags in Anwendung und Referenz (Altsystem: <c>intContextType = 15</c>).</summary>
    public const int OrderContext = 15;

    internal ProjectChecklistStep(ProjectChecklistStepId id, Values values, int? legacyId)
        : base(id)
    {
        LegacyId = legacyId;
        Apply(values);
    }

    private ProjectChecklistStep()
    {
    }

    /// <summary>Reihenfolge innerhalb der Checkliste.</summary>
    public int SortOrder { get; private set; }

    /// <summary>Bezeichnung, einzeilig. Nur bei migrierten Altdaten leer.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>
    /// Auftragsstatus als Nummer eines Werts des Typs 1092 (Maske «Typen»); 0 = keiner.
    /// </summary>
    public int OrderStatus { get; private set; }

    /// <summary>Anwendung: Nummer der Maske, die der Schritt öffnet; 0 = keine.</summary>
    public int ContextType { get; private set; }

    /// <summary>Referenz: wessen Datensatz der Anwendung übergeben wird; 0 = keine.</summary>
    public int ReferenceContextType { get; private set; }

    /// <summary>
    /// Dokument (Word-Vorlage) der Maske «Dokumente»; ohne Angabe gehört kein Dokument zum
    /// Punkt. Das Dokument liegt im Modul Dokumente: nur die Id, ohne Fremdschlüssel. Ein später
    /// gelöschtes Dokument bleibt hier stehen und gilt als nicht mehr verfügbar.
    /// </summary>
    public Guid? TextDocumentId { get; private set; }

    /// <summary>
    /// Dokument als Schlüssel des Altsystems (<c>tblTextDocument.intTextDocumentID</c>), nur für
    /// migrierte Zeilen. Über ihn trägt die Datenübernahme <see cref="TextDocumentId"/> nach,
    /// sobald die Dokumente übernommen sind.
    /// </summary>
    public int? TextDocumentLegacyId { get; private set; }

    public bool IsUserInput { get; private set; }

    public bool IsRequired { get; private set; }

    public bool IsMultipleUse { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public string? DeletedBy { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblProjectChecklistDetail.intChecklistDID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    internal void Apply(Values values)
    {
        SortOrder = values.SortOrder;
        Name = values.Name;
        OrderStatus = values.OrderStatus;
        ContextType = values.ContextType;
        ReferenceContextType = values.ReferenceContextType;
        TextDocumentLegacyId = values.TextDocumentLegacyId;
        TextDocumentId = values.TextDocumentId;
        IsUserInput = values.IsUserInput;
        IsRequired = values.IsRequired;
        IsMultipleUse = values.IsMultipleUse;
    }

    /// <summary>Nur für die Datenübernahme: trägt das Dokument nach, auf das die alte Nummer zeigt.</summary>
    internal void LinkTextDocument(Guid textDocumentId)
    {
        TextDocumentId = textDocumentId;
    }

    internal void MarkDeleted(DateTimeOffset deletedAt, string deletedBy)
    {
        IsDeleted = true;
        DeletedAt = deletedAt;
        DeletedBy = deletedBy;
    }

    /// <summary>Geprüfte Angaben eines Punktes in gespeicherter Form.</summary>
    internal readonly record struct Values(
        int SortOrder,
        string Name,
        int OrderStatus,
        int ContextType,
        int ReferenceContextType,
        int? TextDocumentLegacyId,
        Guid? TextDocumentId,
        bool IsUserInput,
        bool IsRequired,
        bool IsMultipleUse);

    /// <summary>Prüft die Angaben eines Punktes und bringt sie in die gespeicherte Form.</summary>
    internal static Values Validate(ProjectChecklistStepData data)
    {
        if (data.SortOrder < 0)
        {
            throw new BusinessRuleViolationException(
                "project.checklist.step_sort_order_negative",
                "Die Sortierung eines Punktes darf nicht negativ sein.");
        }

        var name = ProjectChecklist.NormalizeName(data.Name);
        if (name.Length > NameMaxLength)
        {
            throw new BusinessRuleViolationException(
                "project.checklist.step_name_too_long",
                $"Die Bezeichnung eines Punktes darf höchstens {NameMaxLength} Zeichen lang sein.");
        }

        if (data.OrderStatus < 0)
        {
            throw new BusinessRuleViolationException(
                "project.checklist.step_order_status_negative",
                "Der Auftragsstatus eines Punktes darf nicht negativ sein.");
        }

        if (data.ContextType < 0 || data.ReferenceContextType < 0)
        {
            throw new BusinessRuleViolationException(
                "project.checklist.step_context_negative",
                "Anwendung und Referenz eines Punktes dürfen nicht negativ sein.");
        }

        if (data.TextDocumentLegacyId is <= 0 || data.TextDocumentId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(
                "project.checklist.step_document_invalid",
                "Das Dokument eines Punktes ist ungültig.");
        }

        return new Values(
            data.SortOrder,
            name,
            data.OrderStatus,
            data.ContextType,
            data.ReferenceContextType,
            data.TextDocumentLegacyId,
            data.TextDocumentId,
            data.IsUserInput,
            data.IsRequired,
            data.IsMultipleUse);
    }
}
