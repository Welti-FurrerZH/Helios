using FluentResults;
using FluentValidation;
using Helios.Modules.Document.Domain.TextDocuments;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Document.Application.TextDocuments;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb höchstens die Id zurück;
// der Aufrufer lädt die Gruppe danach neu (GetTextDocumentGroup) und erhält die gültige Marke.
//
// Das Altsystem speichert Gruppen und Dokumente gemeinsam (Aktion «Save» mit beiden
// Tabellen). Hier wird je Eintrag gespeichert: eine Gruppe oder ein Dokument. So trägt jede
// Zeile ihre eigene Versionsmarke, und zwei Benutzer, die verschiedene Dokumente derselben
// Gruppe bearbeiten, behindern sich nicht.

// ---------------------------------------------------------------------------
// Gruppe anlegen (Altsystem: Menü Neu > Gruppe)
// ---------------------------------------------------------------------------

/// <param name="DepartmentId">Bereich der Gruppe; <c>null</c>, wenn sie für alle Bereiche gilt.</param>
/// <param name="SortOrder">Reihenfolge der Gruppe.</param>
/// <param name="Name">Name der Gruppe; Pflicht.</param>
public sealed record CreateTextDocumentGroup(Guid? DepartmentId, int SortOrder, string? Name) : ICommand<Guid>;

public sealed class CreateTextDocumentGroupValidator : AbstractValidator<CreateTextDocumentGroup>
{
    public CreateTextDocumentGroupValidator()
    {
        RuleFor(command => command.DepartmentId)
            .Must(id => id != Guid.Empty).WithMessage(TextDocumentRules.DepartmentMessage);
        RuleFor(command => command.SortOrder)
            .InclusiveBetween(0, TextDocumentGroup.SortOrderMax).WithMessage(TextDocumentRules.SortOrderMessage);
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage(TextDocumentRules.GroupNameRequiredMessage)
            .MaximumLength(TextDocumentGroup.NameMaxLength);
    }
}

public sealed class CreateTextDocumentGroupHandler(
    ITextDocumentGroupRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<CreateTextDocumentGroup, Guid>
{
    public async Task<Result<Guid>> Handle(CreateTextDocumentGroup command, CancellationToken cancellationToken)
    {
        var permission = TextDocumentSupport.EnsurePermission(currentUser, TextDocumentPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        try
        {
            var group = TextDocumentGroup.Create(
                TextDocumentGroupId.New(),
                command.DepartmentId,
                command.SortOrder,
                command.Name);

            await repository.AddAsync(group, cancellationToken);
            return Result.Ok(group.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Gruppe ändern (Bereich, Sortierung, Name)
// ---------------------------------------------------------------------------

/// <param name="Id">Die Gruppe.</param>
/// <param name="ExpectedVersion">Versionsmarke des Stands, auf dem die Änderung beruht.</param>
/// <param name="DepartmentId">Bereich der Gruppe; <c>null</c>, wenn sie für alle Bereiche gilt.</param>
/// <param name="SortOrder">Reihenfolge der Gruppe.</param>
/// <param name="Name">Name der Gruppe; Pflicht.</param>
public sealed record UpdateTextDocumentGroup(
    Guid Id,
    uint ExpectedVersion,
    Guid? DepartmentId,
    int SortOrder,
    string? Name) : ICommand;

public sealed class UpdateTextDocumentGroupValidator : AbstractValidator<UpdateTextDocumentGroup>
{
    public UpdateTextDocumentGroupValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.DepartmentId)
            .Must(id => id != Guid.Empty).WithMessage(TextDocumentRules.DepartmentMessage);
        RuleFor(command => command.SortOrder)
            .InclusiveBetween(0, TextDocumentGroup.SortOrderMax).WithMessage(TextDocumentRules.SortOrderMessage);
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage(TextDocumentRules.GroupNameRequiredMessage)
            .MaximumLength(TextDocumentGroup.NameMaxLength);
    }
}

public sealed class UpdateTextDocumentGroupHandler(
    ITextDocumentGroupRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateTextDocumentGroup>
{
    public async Task<Result> Handle(UpdateTextDocumentGroup command, CancellationToken cancellationToken)
    {
        var permission = TextDocumentSupport.EnsurePermission(currentUser, TextDocumentPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(TextDocumentGroupId.From(command.Id), cancellationToken);
        if (group is null)
        {
            return Result.Fail(TextDocumentSupport.GroupNotFound(command.Id));
        }

        if (group.Version != command.ExpectedVersion)
        {
            return Result.Fail(TextDocumentSupport.ChangedByAnotherUser("Die Gruppe"));
        }

        try
        {
            group.Change(command.DepartmentId, command.SortOrder, command.Name);

            repository.Update(group);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Gruppe löschen (Soft Delete; ihre Dokumente stehen danach nicht mehr zur Auswahl)
// ---------------------------------------------------------------------------

public sealed record DeleteTextDocumentGroup(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteTextDocumentGroupValidator : AbstractValidator<DeleteTextDocumentGroup>
{
    public DeleteTextDocumentGroupValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteTextDocumentGroupHandler(
    ITextDocumentGroupRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteTextDocumentGroup>
{
    public async Task<Result> Handle(DeleteTextDocumentGroup command, CancellationToken cancellationToken)
    {
        var permission = TextDocumentSupport.EnsurePermission(currentUser, TextDocumentPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(TextDocumentGroupId.From(command.Id), cancellationToken);
        if (group is null)
        {
            return Result.Fail(TextDocumentSupport.GroupNotFound(command.Id));
        }

        if (group.Version != command.ExpectedVersion)
        {
            return Result.Fail(TextDocumentSupport.ChangedByAnotherUser("Die Gruppe"));
        }

        // Wie im Altsystem ohne weitere Prüfung. Aufträge und Projekt-Checklisten verweisen auf
        // einzelne Dokumente; die Zeilen bleiben mit der gelöschten Gruppe als Historie erhalten,
        // sodass ein bestehender Verweis weiterhin aufgelöst werden kann.
        repository.Remove(group);
        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Dokument hinzufügen (Altsystem: Menü Neu > Dokument)
// ---------------------------------------------------------------------------

/// <param name="GroupId">Gruppe, zu der das Dokument gehört.</param>
/// <param name="Document">Die Angaben des Dokuments.</param>
public sealed record AddTextDocument(Guid GroupId, TextDocumentFieldsDto Document) : ICommand<Guid>;

public sealed class AddTextDocumentValidator : AbstractValidator<AddTextDocument>
{
    public AddTextDocumentValidator()
    {
        RuleFor(command => command.GroupId).NotEmpty();
        RuleFor(command => command.Document)
            .NotNull().WithMessage(TextDocumentRules.DocumentRequiredMessage)
            .ChildRules(TextDocumentValidation.Fields);
    }
}

public sealed class AddTextDocumentHandler(
    ITextDocumentGroupRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<AddTextDocument, Guid>
{
    public async Task<Result<Guid>> Handle(AddTextDocument command, CancellationToken cancellationToken)
    {
        var permission = TextDocumentSupport.EnsurePermission(currentUser, TextDocumentPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(TextDocumentGroupId.From(command.GroupId), cancellationToken);
        if (group is null)
        {
            return Result.Fail<Guid>(TextDocumentSupport.GroupNotFound(command.GroupId));
        }

        try
        {
            var document = group.AddDocument(TextDocumentId.New(), command.Document.ToDomain());

            repository.Update(group);
            return Result.Ok(document.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Dokument ändern
// ---------------------------------------------------------------------------

/// <param name="GroupId">Gruppe, zu der das Dokument gehört.</param>
/// <param name="DocumentId">Das Dokument.</param>
/// <param name="ExpectedVersion">Versionsmarke des Dokuments, auf der die Änderung beruht.</param>
/// <param name="Document">Die Angaben des Dokuments.</param>
public sealed record UpdateTextDocument(
    Guid GroupId,
    Guid DocumentId,
    uint ExpectedVersion,
    TextDocumentFieldsDto Document) : ICommand;

public sealed class UpdateTextDocumentValidator : AbstractValidator<UpdateTextDocument>
{
    public UpdateTextDocumentValidator()
    {
        RuleFor(command => command.GroupId).NotEmpty();
        RuleFor(command => command.DocumentId).NotEmpty();
        RuleFor(command => command.Document)
            .NotNull().WithMessage(TextDocumentRules.DocumentRequiredMessage)
            .ChildRules(TextDocumentValidation.Fields);
    }
}

public sealed class UpdateTextDocumentHandler(
    ITextDocumentGroupRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateTextDocument>
{
    public async Task<Result> Handle(UpdateTextDocument command, CancellationToken cancellationToken)
    {
        var permission = TextDocumentSupport.EnsurePermission(currentUser, TextDocumentPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(TextDocumentGroupId.From(command.GroupId), cancellationToken);
        if (group is null)
        {
            return Result.Fail(TextDocumentSupport.GroupNotFound(command.GroupId));
        }

        var documentId = TextDocumentId.From(command.DocumentId);
        var existing = group.ActiveDocuments.FirstOrDefault(document => document.Id == documentId);
        if (existing is null)
        {
            return Result.Fail(TextDocumentSupport.DocumentNotFound(command.DocumentId));
        }

        if (existing.Version != command.ExpectedVersion)
        {
            return Result.Fail(TextDocumentSupport.ChangedByAnotherUser("Das Dokument"));
        }

        try
        {
            group.ChangeDocument(documentId, command.Document.ToDomain());

            repository.Update(group);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Dokument löschen (bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteTextDocument(Guid GroupId, Guid DocumentId, uint ExpectedVersion) : ICommand;

public sealed class DeleteTextDocumentValidator : AbstractValidator<DeleteTextDocument>
{
    public DeleteTextDocumentValidator()
    {
        RuleFor(command => command.GroupId).NotEmpty();
        RuleFor(command => command.DocumentId).NotEmpty();
    }
}

public sealed class DeleteTextDocumentHandler(
    ITextDocumentGroupRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<DeleteTextDocument>
{
    public async Task<Result> Handle(DeleteTextDocument command, CancellationToken cancellationToken)
    {
        var permission = TextDocumentSupport.EnsurePermission(currentUser, TextDocumentPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(TextDocumentGroupId.From(command.GroupId), cancellationToken);
        if (group is null)
        {
            return Result.Fail(TextDocumentSupport.GroupNotFound(command.GroupId));
        }

        var documentId = TextDocumentId.From(command.DocumentId);
        var existing = group.ActiveDocuments.FirstOrDefault(document => document.Id == documentId);
        if (existing is null)
        {
            return Result.Fail(TextDocumentSupport.DocumentNotFound(command.DocumentId));
        }

        if (existing.Version != command.ExpectedVersion)
        {
            return Result.Fail(TextDocumentSupport.ChangedByAnotherUser("Das Dokument"));
        }

        group.RemoveDocument(documentId, clock.UtcNow, TextDocumentSupport.ActorName(currentUser));
        repository.Update(group);
        return Result.Ok();
    }
}
