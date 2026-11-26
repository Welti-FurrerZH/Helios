using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Project.Domain.Checklists;

/// <summary>Angaben einer Projektcheckliste ohne ihre Punkte.</summary>
/// <param name="Name">Bezeichnung (Feld «Bezeichnung»).</param>
/// <param name="DepartmentId">Bereich; <c>null</c> = kein Bereich.</param>
/// <param name="BranchId">Sparte des Bereichs; <c>null</c> = keine Sparte.</param>
/// <param name="IsProject">Feld «Projekt»: Checkliste des Dossiers selbst, sonst eine für Offerte oder Auftrag.</param>
/// <param name="IsSerialInvoice">Aufträge mit dieser Checkliste nehmen an der Serienrechnung teil.</param>
/// <param name="IsPreliminaryPayment">Serienrechnung mit Vorauszahlung (Altsystem <c>IsPreliminaryPayment</c>).</param>
public sealed record ProjectChecklistSettings(
    string? Name,
    Guid? DepartmentId = null,
    Guid? BranchId = null,
    bool IsProject = false,
    bool IsSerialInvoice = false,
    bool IsPreliminaryPayment = false);

/// <summary>
/// Projektcheckliste der Stammdaten (Altsystem: <c>tblProjectChecklist</c> mit
/// <c>tblProjectChecklistDetail</c>, Maske «Projektcheckliste»): eine Vorlage mit Punkten, die
/// im Dossier der Reihe nach erledigt werden.
/// </summary>
/// <remarks>
/// <para>
/// Wie das Dossier die Checkliste verwendet (Altsystem, Context «Project»):
/// </para>
/// <list type="bullet">
/// <item>
/// Das Dossier selbst trägt eine Checkliste (<c>tblProject.intChecklistID</c>); zur Auswahl
/// stehen nur Checklisten mit <see cref="IsProject"/>. Jede Offerte und jeder Auftrag des
/// Dossiers trägt eine eigene Checkliste (<c>tblProjectDetail.intChecklistID</c>); dort stehen
/// alle Checklisten zur Auswahl.
/// </item>
/// <item>
/// Die Punkte werden nicht kopiert. Beim Zuweisen legt <c>usp_PROJ_InitNewProjectDetailStep</c>
/// je nicht gelöschtem Punkt einen Schritt an (<c>tblProjectDetailStep</c>: erledigt, nicht
/// nötig), der auf den Punkt verweist; Punkte, zu denen es schon einen Schritt gibt, werden
/// ausgelassen. Bezeichnung und Verhalten eines Schritts kommen bei jeder Anzeige vom Punkt.
/// Eine spätere Änderung der Checkliste wirkt deshalb auf alle Dossiers, die sie verwenden.
/// </item>
/// <item>
/// Die Serienrechnung nimmt nur Aufträge, deren Checkliste <see cref="IsSerialInvoice"/> trägt,
/// getrennt nach <see cref="IsPreliminaryPayment"/> (<c>usp_INVOv4_InitNewInvoiceSeries</c>).
/// </item>
/// </list>
/// <para>
/// Jede Änderung, auch die eines Punktes, erhöht <see cref="Revision"/> und schreibt damit die
/// Zeile der Checkliste: So ändert sich ihre Versionsmarke auch dann, wenn nur ein Punkt
/// geändert wurde.
/// </para>
/// </remarks>
public sealed class ProjectChecklist : AuditableEntity<ProjectChecklistId>
{
    public const int NameMaxLength = 255;

    private readonly List<ProjectChecklistStep> _steps = [];

    private ProjectChecklist(ProjectChecklistId id)
        : base(id)
    {
    }

    private ProjectChecklist()
    {
    }

    /// <summary>Bezeichnung, einzeilig. Nur bei migrierten Altdaten leer.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Bereich (Modul Systemverwaltung), für den die Checkliste gilt; ohne Fremdschlüssel.</summary>
    public Guid? DepartmentId { get; private set; }

    /// <summary>Sparte des Bereichs (Modul Systemverwaltung); ohne Fremdschlüssel.</summary>
    public Guid? BranchId { get; private set; }

    /// <summary>Checkliste des Dossiers selbst (Feld «Projekt»); sonst eine für Offerte oder Auftrag.</summary>
    public bool IsProject { get; private set; }

    /// <summary>Aufträge mit dieser Checkliste nehmen an der Serienrechnung teil.</summary>
    public bool IsSerialInvoice { get; private set; }

    /// <summary>
    /// Vorauszahlung (Altsystem <c>IsPreliminaryPayment</c>): Die Serienrechnung läuft getrennt
    /// für Aufträge mit und ohne Vorauszahlung und nimmt je Lauf nur die Aufträge, deren
    /// Checkliste dazu passt (<c>usp_INVOv4_InitNewInvoiceSeries</c>).
    /// </summary>
    public bool IsPreliminaryPayment { get; private set; }

    /// <summary>Zähler der Änderungen an der Checkliste und an ihren Punkten.</summary>
    public int Revision { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblProjectChecklist.intChecklistID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Alle Punkte, auch die gelöschten.</summary>
    public IReadOnlyCollection<ProjectChecklistStep> Steps => _steps.AsReadOnly();

    /// <summary>Die nicht gelöschten Punkte in ihrer Reihenfolge.</summary>
    public IReadOnlyList<ProjectChecklistStep> ActiveSteps => InOrder(_steps.Where(step => !step.IsDeleted));

    /// <summary>Alle Punkte in ihrer Reihenfolge, auch die gelöschten (für die Beschriftung alter Schritte im Dossier).</summary>
    public IReadOnlyList<ProjectChecklistStep> AllStepsInOrder => InOrder(_steps);

    /// <summary>
    /// Legt eine Checkliste an. Eine leere Bezeichnung ist hier zulässig, damit Altdaten
    /// unverändert übernommen werden können; die Anwendungsfälle verlangen sie.
    /// </summary>
    public static ProjectChecklist Create(
        ProjectChecklistId id,
        ProjectChecklistSettings settings,
        IEnumerable<ProjectChecklistStepData>? steps = null,
        int? legacyId = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Projektcheckliste darf nicht leer sein.", nameof(id));
        }

        var checkedSettings = Validate(settings);
        var checklist = new ProjectChecklist(id) { LegacyId = legacyId };

        var seen = new HashSet<ProjectChecklistStepId>();
        var created = new List<ProjectChecklistStep>();
        foreach (var step in steps ?? [])
        {
            var stepId = step.Id ?? ProjectChecklistStepId.New();
            if (stepId.IsEmpty || !seen.Add(stepId))
            {
                throw new BusinessRuleViolationException(
                    "project.checklist.step_duplicate",
                    "Ein Punkt ist mehrfach oder ohne gültige Id angegeben.");
            }

            created.Add(new ProjectChecklistStep(stepId, ProjectChecklistStep.Validate(step), step.LegacyId));
        }

        checklist.Apply(checkedSettings);
        checklist._steps.AddRange(created);
        return checklist;
    }

    /// <summary>
    /// Ändert die Checkliste und ihre Punkte als Ganzes: Genannte Punkte mit Id werden geändert,
    /// solche ohne Id kommen neu dazu, nicht genannte werden gelöscht (sie bleiben als gelöschte
    /// Zeile erhalten, weil Schritte bestehender Dossiers darauf verweisen).
    /// </summary>
    public void Change(
        ProjectChecklistSettings settings,
        IEnumerable<ProjectChecklistStepData>? steps,
        DateTimeOffset changedAt,
        string changedBy)
    {
        ArgumentNullException.ThrowIfNull(settings);

        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt die Checkliste unberührt.
        var checkedSettings = Validate(settings);

        var active = _steps.Where(entry => !entry.IsDeleted).ToDictionary(entry => entry.Id);
        var changes = new List<(ProjectChecklistStep Step, ProjectChecklistStep.Values Values)>();
        var additions = new List<ProjectChecklistStep>();
        var mentioned = new HashSet<ProjectChecklistStepId>();

        foreach (var step in steps ?? [])
        {
            var values = ProjectChecklistStep.Validate(step);
            if (step.Id is not { } stepId)
            {
                additions.Add(new ProjectChecklistStep(ProjectChecklistStepId.New(), values, step.LegacyId));
                continue;
            }

            if (!active.TryGetValue(stepId, out var existing))
            {
                throw new BusinessRuleViolationException(
                    "project.checklist.step_unknown",
                    "Ein Punkt gehört nicht zu dieser Checkliste oder wurde inzwischen gelöscht.");
            }

            if (!mentioned.Add(stepId))
            {
                throw new BusinessRuleViolationException(
                    "project.checklist.step_duplicate",
                    "Ein Punkt ist mehrfach oder ohne gültige Id angegeben.");
            }

            changes.Add((existing, values));
        }

        Apply(checkedSettings);
        foreach (var (step, values) in changes)
        {
            step.Apply(values);
        }

        foreach (var step in active.Values.Where(entry => !mentioned.Contains(entry.Id)))
        {
            step.MarkDeleted(changedAt, changedBy);
        }

        _steps.AddRange(additions);
        Revision++;
    }

    /// <summary>Löscht einen Punkt; er bleibt als gelöschte Zeile erhalten.</summary>
    public void RemoveStep(ProjectChecklistStepId stepId, DateTimeOffset removedAt, string removedBy)
    {
        var step = _steps.FirstOrDefault(entry => entry.Id == stepId && !entry.IsDeleted)
            ?? throw new BusinessRuleViolationException(
                "project.checklist.step_unknown",
                "Ein Punkt gehört nicht zu dieser Checkliste oder wurde inzwischen gelöscht.");

        step.MarkDeleted(removedAt, removedBy);
        Revision++;
    }

    /// <summary>
    /// Nur für die Datenübernahme: trägt an einem Punkt (auch einem gelöschten) das Dokument nach,
    /// auf das seine alte Nummer zeigt. Ein Punkt, der schon ein Dokument hat, bleibt unberührt.
    /// </summary>
    /// <returns><c>true</c>, wenn das Dokument eingetragen wurde.</returns>
    public bool LinkStepTextDocument(ProjectChecklistStepId stepId, Guid textDocumentId)
    {
        if (textDocumentId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(
                "project.checklist.step_document_invalid",
                "Das Dokument eines Punktes ist ungültig.");
        }

        var step = _steps.FirstOrDefault(entry => entry.Id == stepId)
            ?? throw new BusinessRuleViolationException(
                "project.checklist.step_unknown",
                "Ein Punkt gehört nicht zu dieser Checkliste oder wurde inzwischen gelöscht.");

        if (step.TextDocumentId is not null)
        {
            return false;
        }

        step.LinkTextDocument(textDocumentId);

        // Wie bei jeder Änderung eines Punktes: Die Versionsmarke der Checkliste wechselt.
        Revision++;
        return true;
    }

    /// <summary>Bezeichnung in gespeicherter Form: einzeilig, ohne Leerraum am Rand.</summary>
    public static string NormalizeName(string? name) =>
        string.Join(' ', (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static List<ProjectChecklistStep> InOrder(IEnumerable<ProjectChecklistStep> steps) =>
        steps.OrderBy(step => step.SortOrder)
            .ThenBy(step => step.Id.Value)
            .ToList();

    private void Apply(ProjectChecklistSettings settings)
    {
        Name = settings.Name ?? string.Empty;
        DepartmentId = settings.DepartmentId;
        BranchId = settings.BranchId;
        IsProject = settings.IsProject;
        IsSerialInvoice = settings.IsSerialInvoice;
        IsPreliminaryPayment = settings.IsPreliminaryPayment;
    }

    /// <summary>Prüft die Angaben und liefert sie in gespeicherter Form.</summary>
    private static ProjectChecklistSettings Validate(ProjectChecklistSettings settings)
    {
        if (settings.DepartmentId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(
                "project.checklist.department_invalid",
                "Der Bereich ist ungültig.");
        }

        if (settings.BranchId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(
                "project.checklist.branch_invalid",
                "Die Sparte ist ungültig.");
        }

        var name = NormalizeName(settings.Name);
        if (name.Length > NameMaxLength)
        {
            throw new BusinessRuleViolationException(
                "project.checklist.name_too_long",
                $"Die Bezeichnung darf höchstens {NameMaxLength} Zeichen lang sein.");
        }

        return settings with { Name = name };
    }
}
