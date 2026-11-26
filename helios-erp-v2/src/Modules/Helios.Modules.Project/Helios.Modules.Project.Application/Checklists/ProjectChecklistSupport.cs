using FluentResults;
using FluentValidation;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Project.Application.Checklists;

/// <summary>Punkt, wie ihn die Maske sendet.</summary>
/// <param name="Id">Bestehender Punkt; <c>null</c> für einen neuen.</param>
/// <param name="OrderStatus">Auftragsstatus als Nummer des Typs 1092; 0 = keiner.</param>
/// <param name="ContextType">Anwendung als Nummer; 0 = keine.</param>
/// <param name="ReferenceContextType">Referenz als Nummer; 0 = keine.</param>
/// <param name="TextDocumentLegacyId">
/// Dokument als Schlüssel des Altsystems, nur für migrierte Zeilen; die Maske sendet ihn
/// unverändert zurück und leert ihn, wenn der Benutzer das Dokument ändert.
/// </param>
/// <param name="TextDocumentId">Dokument der Maske «Dokumente» (Modul Dokumente); <c>null</c> = keines.</param>
public sealed record ProjectChecklistStepInput(
    Guid? Id,
    int SortOrder,
    string? Name,
    int OrderStatus = 0,
    int ContextType = 0,
    int ReferenceContextType = 0,
    int? TextDocumentLegacyId = null,
    bool IsUserInput = false,
    bool IsRequired = false,
    bool IsMultipleUse = false,
    Guid? TextDocumentId = null);

/// <summary>Die Angaben, die Anlegen und Ändern gemeinsam haben.</summary>
internal interface IProjectChecklistInput
{
    string Name { get; }

    Guid? DepartmentId { get; }

    Guid? BranchId { get; }

    bool IsProject { get; }

    bool IsSerialInvoice { get; }

    bool IsPreliminaryPayment { get; }

    IReadOnlyList<ProjectChecklistStepInput> Steps { get; }
}

internal static class ProjectChecklistSupport
{
    public const string NameRequiredMessage = "Die Bezeichnung ist erforderlich.";
    public const string DepartmentInvalidMessage = "Der Bereich ist ungültig.";
    public const string BranchInvalidMessage = "Die Sparte ist ungültig.";
    public const string BranchNeedsDepartmentMessage = "Eine Sparte setzt einen Bereich voraus.";
    public const string StepNameRequiredMessage = "Jeder Punkt braucht eine Bezeichnung.";
    public const string StepSortOrderMessage = "Die Sortierung eines Punktes darf nicht negativ sein.";
    public const string StepNumberMessage = "Auftragsstatus, Anwendung und Referenz eines Punktes dürfen nicht negativ sein.";
    public const string StepDocumentMessage = "Das Dokument eines Punktes ist ungültig.";

    /// <summary>Name für Änderungen ohne angemeldeten Benutzer (wie beim Speichern durch die Infrastruktur).</summary>
    private const string SystemUser = "system";

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    /// <summary>Abfragen für andere Masken verlangen nur eine Anmeldung.</summary>
    public static Result EnsureSignedIn(ICurrentUser currentUser) =>
        currentUser.IsAuthenticated ? Result.Ok() : Result.Fail(new UnauthorizedError());

    public static ConflictError ChangedByAnotherUser() =>
        new("Die Projektcheckliste wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError ChecklistNotFound(Guid id) => new("Projektcheckliste", id);

    public static string Actor(ICurrentUser currentUser) =>
        string.IsNullOrWhiteSpace(currentUser.UserName) ? SystemUser : currentUser.UserName;

    /// <summary>Die Regeln, die sich ohne Datenzugriff prüfen lassen; sie gelten für Anlegen und Ändern.</summary>
    public static void AddRules<T>(AbstractValidator<T> validator)
        where T : IProjectChecklistInput
    {
        validator.RuleFor(command => command.Name)
            .NotEmpty().WithMessage(NameRequiredMessage)
            .MaximumLength(ProjectChecklist.NameMaxLength);
        validator.RuleFor(command => command.DepartmentId)
            .Must(id => id != Guid.Empty).WithMessage(DepartmentInvalidMessage);

        // Die Sparte gehört zu einem Bereich (im Altsystem bietet die Maske nur die Sparten des
        // gewählten Bereichs an). Ob die Sparte wirklich zu diesem Bereich gehört, kann das Modul
        // nicht prüfen: Bereiche und Sparten liegen in der Systemverwaltung.
        validator.RuleFor(command => command.BranchId)
            .Must(id => id != Guid.Empty).WithMessage(BranchInvalidMessage)
            .Must((command, id) => id is null || command.DepartmentId is not null).WithMessage(BranchNeedsDepartmentMessage);

        validator.RuleForEach(command => command.Steps).ChildRules(step =>
        {
            step.RuleFor(entry => entry.SortOrder).GreaterThanOrEqualTo(0).WithMessage(StepSortOrderMessage);
            step.RuleFor(entry => entry.Name)
                .NotEmpty().WithMessage(StepNameRequiredMessage)
                .MaximumLength(ProjectChecklistStep.NameMaxLength);
            step.RuleFor(entry => entry.OrderStatus).GreaterThanOrEqualTo(0).WithMessage(StepNumberMessage);
            step.RuleFor(entry => entry.ContextType).GreaterThanOrEqualTo(0).WithMessage(StepNumberMessage);
            step.RuleFor(entry => entry.ReferenceContextType).GreaterThanOrEqualTo(0).WithMessage(StepNumberMessage);
            step.RuleFor(entry => entry.TextDocumentLegacyId)
                .Must(id => id is null or > 0).WithMessage(StepDocumentMessage);

            // Das Dokument liegt im Modul Dokumente: Ob es das Dokument gibt, kann dieses Modul
            // nicht prüfen. Die Maske bietet nur vorhandene an.
            step.RuleFor(entry => entry.TextDocumentId)
                .Must(id => id != Guid.Empty).WithMessage(StepDocumentMessage);
        });
    }

    /// <summary>Die Angaben des Befehls für die Domäne.</summary>
    public static ProjectChecklistSettings ToSettings(IProjectChecklistInput input) =>
        new(input.Name, input.DepartmentId, input.BranchId, input.IsProject, input.IsSerialInvoice, input.IsPreliminaryPayment);

    /// <summary>Die Punkte des Befehls für die Domäne.</summary>
    public static IReadOnlyList<ProjectChecklistStepData> ToSteps(IProjectChecklistInput input) =>
        (input.Steps ?? [])
            .Select(step => new ProjectChecklistStepData(
                step.Id is { } id ? ProjectChecklistStepId.From(id) : (ProjectChecklistStepId?)null,
                step.SortOrder,
                step.Name,
                step.OrderStatus,
                step.ContextType,
                step.ReferenceContextType,
                step.TextDocumentLegacyId,
                step.IsUserInput,
                step.IsRequired,
                step.IsMultipleUse,
                TextDocumentId: step.TextDocumentId))
            .ToList();

    /// <summary>
    /// Verhindert zwei aktive Checklisten gleicher Art (Dossier oder Offerte/Auftrag) mit derselben
    /// Bezeichnung in demselben Bereich und derselben Sparte. Das Altsystem prüfte das nicht; in
    /// der Auswahl des Dossiers wären zwei gleich benannte Checklisten aber nicht zu unterscheiden.
    /// </summary>
    public static async Task<ConflictError?> FindConflictAsync(
        IProjectChecklistRepository repository,
        IProjectChecklistInput input,
        ProjectChecklistId? except,
        CancellationToken cancellationToken)
    {
        var name = ProjectChecklist.NormalizeName(input.Name);
        if (name.Length == 0)
        {
            return null;
        }

        var exists = (await repository.ListAsync(false, cancellationToken))
            .Where(other => except is null || other.Id != except.Value)
            .Where(other => other.DepartmentId == input.DepartmentId
                && other.BranchId == input.BranchId
                && other.IsProject == input.IsProject)
            .Any(other => string.Equals(other.Name, name, StringComparison.OrdinalIgnoreCase));

        return exists ? ConflictError.AlreadyExists("Projektcheckliste", name) : null;
    }
}
