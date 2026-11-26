using FluentResults;
using FluentValidation;
using Helios.Modules.Document.Domain.TextBlocks;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Document.Application.TextBlocks;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb höchstens die Id zurück;
// der Aufrufer lädt die Gruppe danach neu (GetTextBlockGroup) und erhält die gültige Marke.
//
// Das Altsystem speichert Gruppen und Textblöcke gemeinsam (Aktion «Save» mit beiden
// Tabellen). Hier wird je Eintrag gespeichert: eine Gruppe oder ein Textblock. So trägt jede
// Zeile ihre eigene Versionsmarke, und zwei Benutzer, die verschiedene Textblöcke derselben
// Gruppe bearbeiten, behindern sich nicht.

// ---------------------------------------------------------------------------
// Gruppe anlegen (Altsystem: Menü Neu > Gruppe)
// ---------------------------------------------------------------------------

/// <param name="DepartmentId">Bereich der Gruppe; <c>null</c>, wenn sie für alle Bereiche gilt.</param>
/// <param name="Name">Name der Gruppe je Sprache; Deutsch ist Pflicht.</param>
public sealed record CreateTextBlockGroup(Guid? DepartmentId, int SortOrder, TextBlockTextsDto Name) : ICommand<Guid>;

public sealed class CreateTextBlockGroupValidator : AbstractValidator<CreateTextBlockGroup>
{
    public CreateTextBlockGroupValidator()
    {
        RuleFor(command => command.DepartmentId)
            .Must(id => id != Guid.Empty).WithMessage(TextBlockRules.DepartmentMessage);
        RuleFor(command => command.SortOrder)
            .InclusiveBetween(0, TextBlockGroup.SortOrderMax).WithMessage(TextBlockRules.SortOrderMessage);
        RuleFor(command => command.Name)
            .NotNull().WithMessage(TextBlockRules.GroupNameRequiredMessage)
            .ChildRules(texts => TextBlockValidation.Texts(texts, TextBlockGroup.NameMaxLength, TextBlockRules.GroupNameRequiredMessage));
    }
}

public sealed class CreateTextBlockGroupHandler(
    ITextBlockGroupRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<CreateTextBlockGroup, Guid>
{
    public async Task<Result<Guid>> Handle(CreateTextBlockGroup command, CancellationToken cancellationToken)
    {
        var permission = TextBlockSupport.EnsurePermission(currentUser, TextBlockPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        try
        {
            var group = TextBlockGroup.Create(
                TextBlockGroupId.New(),
                command.DepartmentId,
                command.SortOrder,
                command.Name.ToDomain());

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

/// <param name="ExpectedVersion">Versionsmarke des Stands, auf dem die Änderung beruht.</param>
public sealed record UpdateTextBlockGroup(
    Guid Id,
    uint ExpectedVersion,
    Guid? DepartmentId,
    int SortOrder,
    TextBlockTextsDto Name) : ICommand;

public sealed class UpdateTextBlockGroupValidator : AbstractValidator<UpdateTextBlockGroup>
{
    public UpdateTextBlockGroupValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.DepartmentId)
            .Must(id => id != Guid.Empty).WithMessage(TextBlockRules.DepartmentMessage);
        RuleFor(command => command.SortOrder)
            .InclusiveBetween(0, TextBlockGroup.SortOrderMax).WithMessage(TextBlockRules.SortOrderMessage);
        RuleFor(command => command.Name)
            .NotNull().WithMessage(TextBlockRules.GroupNameRequiredMessage)
            .ChildRules(texts => TextBlockValidation.Texts(texts, TextBlockGroup.NameMaxLength, TextBlockRules.GroupNameRequiredMessage));
    }
}

public sealed class UpdateTextBlockGroupHandler(
    ITextBlockGroupRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateTextBlockGroup>
{
    public async Task<Result> Handle(UpdateTextBlockGroup command, CancellationToken cancellationToken)
    {
        var permission = TextBlockSupport.EnsurePermission(currentUser, TextBlockPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(TextBlockGroupId.From(command.Id), cancellationToken);
        if (group is null)
        {
            return Result.Fail(TextBlockSupport.GroupNotFound(command.Id));
        }

        if (group.Version != command.ExpectedVersion)
        {
            return Result.Fail(TextBlockSupport.ChangedByAnotherUser("Die Gruppe"));
        }

        try
        {
            group.Change(command.DepartmentId, command.SortOrder, command.Name.ToDomain());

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
// Gruppe löschen (Soft Delete; ihre Textblöcke stehen danach nicht mehr zur Auswahl)
// ---------------------------------------------------------------------------

public sealed record DeleteTextBlockGroup(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteTextBlockGroupValidator : AbstractValidator<DeleteTextBlockGroup>
{
    public DeleteTextBlockGroupValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteTextBlockGroupHandler(
    ITextBlockGroupRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteTextBlockGroup>
{
    public async Task<Result> Handle(DeleteTextBlockGroup command, CancellationToken cancellationToken)
    {
        var permission = TextBlockSupport.EnsurePermission(currentUser, TextBlockPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(TextBlockGroupId.From(command.Id), cancellationToken);
        if (group is null)
        {
            return Result.Fail(TextBlockSupport.GroupNotFound(command.Id));
        }

        if (group.Version != command.ExpectedVersion)
        {
            return Result.Fail(TextBlockSupport.ChangedByAnotherUser("Die Gruppe"));
        }

        // Wie im Altsystem ohne weitere Prüfung: Textblöcke werden beim Einfügen in ein Dokument
        // kopiert, kein Dokument verweist auf eine Gruppe oder einen Textblock. Die Textblöcke
        // bleiben mit der gelöschten Gruppe als Historie erhalten.
        repository.Remove(group);
        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Textblock hinzufügen (Altsystem: Menü Neu > Textblock)
// ---------------------------------------------------------------------------

/// <param name="Title">Titel je Sprache, reiner Text; Deutsch ist Pflicht.</param>
/// <param name="Text">
/// Text je Sprache als formatierter Text; darf leer sein. Die Domäne prüft jede Eingabe: Fremdes
/// HTML wird auf den erlaubten Vorrat zurückgeführt, reiner Text wird zu einem Absatz.
/// </param>
public sealed record AddTextBlock(Guid GroupId, int SortOrder, TextBlockTextsDto Title, TextBlockTextsDto Text) : ICommand<Guid>;

public sealed class AddTextBlockValidator : AbstractValidator<AddTextBlock>
{
    public AddTextBlockValidator()
    {
        RuleFor(command => command.GroupId).NotEmpty();
        RuleFor(command => command.SortOrder)
            .InclusiveBetween(0, TextBlockGroup.SortOrderMax).WithMessage(TextBlockRules.SortOrderMessage);
        RuleFor(command => command.Title)
            .NotNull().WithMessage(TextBlockRules.BlockTitleRequiredMessage)
            .ChildRules(texts => TextBlockValidation.Texts(texts, TextBlock.TitleMaxLength, TextBlockRules.BlockTitleRequiredMessage));
        RuleFor(command => command.Text)
            .NotNull()
            .ChildRules(texts => TextBlockValidation.RichTexts(texts));
    }
}

public sealed class AddTextBlockHandler(
    ITextBlockGroupRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<AddTextBlock, Guid>
{
    public async Task<Result<Guid>> Handle(AddTextBlock command, CancellationToken cancellationToken)
    {
        var permission = TextBlockSupport.EnsurePermission(currentUser, TextBlockPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(TextBlockGroupId.From(command.GroupId), cancellationToken);
        if (group is null)
        {
            return Result.Fail<Guid>(TextBlockSupport.GroupNotFound(command.GroupId));
        }

        try
        {
            var block = group.AddBlock(TextBlockId.New(), command.SortOrder, command.Title.ToDomain(), command.Text.ToDomain());

            repository.Update(group);
            return Result.Ok(block.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Textblock ändern (Sortierung, Titel, Text)
// ---------------------------------------------------------------------------

/// <param name="ExpectedVersion">Versionsmarke des Textblocks, auf der die Änderung beruht.</param>
/// <param name="Title">Titel je Sprache, reiner Text; Deutsch ist Pflicht.</param>
/// <param name="Text">Text je Sprache als formatierter Text; darf leer sein (siehe <see cref="AddTextBlock"/>).</param>
public sealed record UpdateTextBlock(
    Guid GroupId,
    Guid BlockId,
    uint ExpectedVersion,
    int SortOrder,
    TextBlockTextsDto Title,
    TextBlockTextsDto Text) : ICommand;

public sealed class UpdateTextBlockValidator : AbstractValidator<UpdateTextBlock>
{
    public UpdateTextBlockValidator()
    {
        RuleFor(command => command.GroupId).NotEmpty();
        RuleFor(command => command.BlockId).NotEmpty();
        RuleFor(command => command.SortOrder)
            .InclusiveBetween(0, TextBlockGroup.SortOrderMax).WithMessage(TextBlockRules.SortOrderMessage);
        RuleFor(command => command.Title)
            .NotNull().WithMessage(TextBlockRules.BlockTitleRequiredMessage)
            .ChildRules(texts => TextBlockValidation.Texts(texts, TextBlock.TitleMaxLength, TextBlockRules.BlockTitleRequiredMessage));
        RuleFor(command => command.Text)
            .NotNull()
            .ChildRules(texts => TextBlockValidation.RichTexts(texts));
    }
}

public sealed class UpdateTextBlockHandler(
    ITextBlockGroupRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateTextBlock>
{
    public async Task<Result> Handle(UpdateTextBlock command, CancellationToken cancellationToken)
    {
        var permission = TextBlockSupport.EnsurePermission(currentUser, TextBlockPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(TextBlockGroupId.From(command.GroupId), cancellationToken);
        if (group is null)
        {
            return Result.Fail(TextBlockSupport.GroupNotFound(command.GroupId));
        }

        var blockId = TextBlockId.From(command.BlockId);
        var existing = group.ActiveBlocks.FirstOrDefault(block => block.Id == blockId);
        if (existing is null)
        {
            return Result.Fail(TextBlockSupport.BlockNotFound(command.BlockId));
        }

        if (existing.Version != command.ExpectedVersion)
        {
            return Result.Fail(TextBlockSupport.ChangedByAnotherUser("Der Textblock"));
        }

        try
        {
            group.ChangeBlock(blockId, command.SortOrder, command.Title.ToDomain(), command.Text.ToDomain());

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
// Textblock löschen (bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteTextBlock(Guid GroupId, Guid BlockId, uint ExpectedVersion) : ICommand;

public sealed class DeleteTextBlockValidator : AbstractValidator<DeleteTextBlock>
{
    public DeleteTextBlockValidator()
    {
        RuleFor(command => command.GroupId).NotEmpty();
        RuleFor(command => command.BlockId).NotEmpty();
    }
}

public sealed class DeleteTextBlockHandler(
    ITextBlockGroupRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<DeleteTextBlock>
{
    public async Task<Result> Handle(DeleteTextBlock command, CancellationToken cancellationToken)
    {
        var permission = TextBlockSupport.EnsurePermission(currentUser, TextBlockPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(TextBlockGroupId.From(command.GroupId), cancellationToken);
        if (group is null)
        {
            return Result.Fail(TextBlockSupport.GroupNotFound(command.GroupId));
        }

        var blockId = TextBlockId.From(command.BlockId);
        var existing = group.ActiveBlocks.FirstOrDefault(block => block.Id == blockId);
        if (existing is null)
        {
            return Result.Fail(TextBlockSupport.BlockNotFound(command.BlockId));
        }

        if (existing.Version != command.ExpectedVersion)
        {
            return Result.Fail(TextBlockSupport.ChangedByAnotherUser("Der Textblock"));
        }

        group.RemoveBlock(blockId, clock.UtcNow, TextBlockSupport.ActorName(currentUser));
        repository.Update(group);
        return Result.Ok();
    }
}
