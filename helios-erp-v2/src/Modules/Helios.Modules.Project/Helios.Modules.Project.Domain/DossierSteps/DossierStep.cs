using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Project.Domain.DossierSteps;

/// <summary>Ein Schritt, wie die Datenübernahme ihn aus <c>tblProjectDetailStep</c> liest (Entwurf 7).</summary>
/// <param name="DossierOrderId">Verknüpfung des Auftrags; <c>null</c> für einen Schritt des Dossiers (<c>intProjectDID = 0</c>).</param>
/// <param name="MarkedAt">Änderungszeit, wenn erledigt oder nicht benötigt.</param>
/// <param name="MarkedBy">Änderer, wenn erledigt oder nicht benötigt.</param>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intProjectStepID</c>).</param>
public sealed record DossierStepImportData(
    DossierId DossierId,
    DossierOrderId? DossierOrderId,
    ProjectChecklistStepId ChecklistStepId,
    bool IsDone,
    bool IsNotNeeded,
    DateTimeOffset? MarkedAt,
    string? MarkedBy,
    int LegacyId);

/// <summary>
/// Schritt einer Dossier- oder Auftrags-Checkliste (Altsystem: <c>tblProjectDetailStep</c>; Entwurf
/// «Dossier», 3.4): je Punkt der zugewiesenen Checkliste ein Schritt, den der Benutzer als
/// «erledigt» oder «nicht benötigt» kennzeichnet.
/// </summary>
/// <remarks>
/// <para>
/// Der Schritt kopiert den Punkt nicht: Bezeichnung, Sortierung, «Zwingend», «Benutzereingabe»,
/// Anwendung, Referenz und Dokument kommen bei jeder Anzeige vom Punkt (R-14), auch von einem
/// inzwischen gelöschten. Der Bezugsdatensatz (<c>intProjectDID2</c> im Altsystem) wird nicht
/// gespeichert, sondern berechnet (R-17, <see cref="ChecklistStepActions.ResolveReference"/>).
/// </para>
/// <para>
/// Ein Schritt ohne <see cref="DossierOrderId"/> gehört zur Checkliste des Dossiers, einer mit
/// <see cref="DossierOrderId"/> zur Checkliste eines Auftrags im Dossier. Nur der Benutzer hakt
/// ab (R-16); Freigabe und Folgen regelt <see cref="DossierChecklistRules"/>.
/// </para>
/// </remarks>
public sealed class DossierStep : AuditableEntity<DossierStepId>
{
    /// <summary>Höchstlänge des Benutzernamens in <see cref="MarkedBy"/> (wie <c>CreatedBy</c>).</summary>
    public const int MarkedByMaxLength = 100;

    private DossierStep(DossierStepId id)
        : base(id)
    {
    }

    private DossierStep()
    {
    }

    /// <summary>Das Dossier, zu dem der Schritt gehört.</summary>
    public DossierId DossierId { get; private set; }

    /// <summary>Verknüpfung des Auftrags; <c>null</c> = Schritt der Dossier-Checkliste.</summary>
    public DossierOrderId? DossierOrderId { get; private set; }

    /// <summary>Punkt der Projektcheckliste, auf den der Schritt verweist.</summary>
    public ProjectChecklistStepId ChecklistStepId { get; private set; }

    /// <summary>«erledigt».</summary>
    public bool IsDone { get; private set; }

    /// <summary>«nicht benötigt» (Spalte «n.b.»): der Schritt verlässt die Kette der zwingenden Schritte.</summary>
    public bool IsNotNeeded { get; private set; }

    /// <summary>Wann der Schritt zuletzt gekennzeichnet oder zurückgenommen wurde.</summary>
    public DateTimeOffset? MarkedAt { get; private set; }

    /// <summary>Wer den Schritt zuletzt gekennzeichnet oder zurückgenommen hat (Anmeldename).</summary>
    public string? MarkedBy { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>intProjectStepID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary><c>true</c> für einen Schritt der Checkliste eines Auftrags.</summary>
    public bool IsOrderStep => DossierOrderId is not null;

    /// <summary>Legt einen Schritt an: nicht erledigt, nicht «nicht benötigt» (R-12).</summary>
    public static DossierStep Create(
        DossierStepId id,
        DossierId dossierId,
        DossierOrderId? dossierOrderId,
        ProjectChecklistStepId checklistStepId)
    {
        EnsureIds(id, dossierId, dossierOrderId, checklistStepId);
        return new DossierStep(id)
        {
            DossierId = dossierId,
            DossierOrderId = dossierOrderId,
            ChecklistStepId = checklistStepId,
        };
    }

    /// <summary>Nur für die Datenübernahme: ein Schritt mit seinen Kennzeichen aus den Altdaten.</summary>
    public static DossierStep Import(DossierStepId id, DossierStepImportData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        EnsureIds(id, data.DossierId, data.DossierOrderId, data.ChecklistStepId);
        if (data.LegacyId <= 0)
        {
            throw new BusinessRuleViolationException(
                "project.dossier_step.legacy_id_invalid",
                "Der Schlüssel des Altsystems ist ungültig.");
        }

        var marked = data.IsDone || data.IsNotNeeded;
        return new DossierStep(id)
        {
            DossierId = data.DossierId,
            DossierOrderId = data.DossierOrderId,
            ChecklistStepId = data.ChecklistStepId,
            IsDone = data.IsDone,
            IsNotNeeded = data.IsNotNeeded,
            MarkedAt = marked ? data.MarkedAt : null,
            MarkedBy = marked ? OptionalActor(data.MarkedBy) : null,
            LegacyId = data.LegacyId,
        };
    }

    /// <summary>
    /// Setzt oder nimmt «erledigt» zurück und hält Benutzer und Zeit fest. Ob das erlaubt ist und
    /// welche Schritte beim Zurücknehmen mitgehen, entscheidet <see cref="DossierChecklistRules"/>.
    /// Ein unveränderter Wert ändert nichts.
    /// </summary>
    public void SetDone(bool value, DateTimeOffset at, string by)
    {
        var actor = RequiredActor(by);
        if (IsDone == value)
        {
            return;
        }

        IsDone = value;
        Mark(at, actor);
    }

    /// <summary>
    /// Setzt oder nimmt «nicht benötigt» zurück und hält Benutzer und Zeit fest; «erledigt» bleibt
    /// unberührt. Ein unveränderter Wert ändert nichts.
    /// </summary>
    public void SetNotNeeded(bool value, DateTimeOffset at, string by)
    {
        var actor = RequiredActor(by);
        if (IsNotNeeded == value)
        {
            return;
        }

        IsNotNeeded = value;
        Mark(at, actor);
    }

    /// <summary>
    /// «Transfer»: Der Schritt eines Auftrags wechselt mit seiner Verknüpfung in ein anderes Dossier
    /// (R-23). Ein Schritt der Dossier-Checkliste gehört zu seinem Dossier und wechselt nie.
    /// </summary>
    public void MoveTo(DossierId dossierId)
    {
        if (dossierId.IsEmpty)
        {
            throw new BusinessRuleViolationException("project.dossier_step.dossier_invalid", "Das Dossier ist ungültig.");
        }

        if (DossierOrderId is null)
        {
            throw new BusinessRuleViolationException(
                "project.dossier_step.not_movable",
                "Ein Schritt der Dossier-Checkliste kann nicht in ein anderes Dossier wechseln.");
        }

        DossierId = dossierId;
    }

    private void Mark(DateTimeOffset at, string actor)
    {
        MarkedAt = at;
        MarkedBy = actor;
    }

    /// <summary>Der Benutzer in gespeicherter Form; leer ist nicht zulässig.</summary>
    private static string RequiredActor(string? by) =>
        OptionalActor(by)
        ?? throw new BusinessRuleViolationException("project.dossier_step.actor_required", "Der Benutzer ist erforderlich.");

    /// <summary>Der Benutzer in gespeicherter Form, ohne Leerraum am Rand und gekürzt auf die Spaltenlänge; leer = <c>null</c>.</summary>
    private static string? OptionalActor(string? by)
    {
        var actor = by?.Trim() ?? string.Empty;
        if (actor.Length == 0)
        {
            return null;
        }

        return actor.Length <= MarkedByMaxLength ? actor : actor[..MarkedByMaxLength];
    }

    private static void EnsureIds(
        DossierStepId id,
        DossierId dossierId,
        DossierOrderId? dossierOrderId,
        ProjectChecklistStepId checklistStepId)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Schritts darf nicht leer sein.", nameof(id));
        }

        if (dossierId.IsEmpty)
        {
            throw new BusinessRuleViolationException("project.dossier_step.dossier_invalid", "Das Dossier ist ungültig.");
        }

        if (dossierOrderId is { IsEmpty: true })
        {
            throw new BusinessRuleViolationException("project.dossier_step.order_link_invalid", "Der Auftrag im Dossier ist ungültig.");
        }

        if (checklistStepId.IsEmpty)
        {
            throw new BusinessRuleViolationException("project.dossier_step.checklist_step_invalid", "Der Punkt der Checkliste ist ungültig.");
        }
    }
}
