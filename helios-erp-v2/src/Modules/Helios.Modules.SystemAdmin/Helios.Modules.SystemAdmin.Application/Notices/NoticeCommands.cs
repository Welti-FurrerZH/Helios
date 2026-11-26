using FluentResults;
using FluentValidation;
using Helios.Modules.SystemAdmin.Domain.Notices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.SystemAdmin.Application.Notices;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt die Mitteilung danach neu (GetNotice) und erhält die gültige Marke.

// ---------------------------------------------------------------------------
// Mitteilung anlegen (Altsystem: Menü Neu, Speichern)
// ---------------------------------------------------------------------------

/// <summary>Legt eine Mitteilung an. Der Text ist reiner Text.</summary>
public sealed record CreateNotice(
    DateOnly IssueDate,
    string Title,
    string? Text,
    int SortOrder,
    bool IsActive) : ICommand<Guid>;

public sealed class CreateNoticeValidator : AbstractValidator<CreateNotice>
{
    public CreateNoticeValidator()
    {
        RuleFor(command => command.IssueDate).NotEmpty().WithMessage(NoticeRules.IssueDateRequiredMessage);
        RuleFor(command => command.Title)
            .NotEmpty().WithMessage(NoticeRules.TitleRequiredMessage)
            .MaximumLength(Notice.TitleMaxLength);
        RuleFor(command => command.Text).MaximumLength(Notice.TextMaxLength);
    }
}

public sealed class CreateNoticeHandler(
    INoticeRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<CreateNotice, Guid>
{
    public async Task<Result<Guid>> Handle(CreateNotice command, CancellationToken cancellationToken)
    {
        var permission = NoticeSupport.EnsurePermission(currentUser, NoticePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        try
        {
            var notice = Notice.Create(
                NoticeId.New(),
                command.IssueDate,
                command.Title,
                command.Text,
                command.SortOrder,
                command.IsActive);

            await repository.AddAsync(notice, cancellationToken);
            return Result.Ok(notice.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Mitteilung ändern
// ---------------------------------------------------------------------------

public sealed record UpdateNotice(
    Guid Id,
    uint ExpectedVersion,
    DateOnly IssueDate,
    string Title,
    string? Text,
    int SortOrder,
    bool IsActive) : ICommand;

public sealed class UpdateNoticeValidator : AbstractValidator<UpdateNotice>
{
    public UpdateNoticeValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.IssueDate).NotEmpty().WithMessage(NoticeRules.IssueDateRequiredMessage);
        RuleFor(command => command.Title)
            .NotEmpty().WithMessage(NoticeRules.TitleRequiredMessage)
            .MaximumLength(Notice.TitleMaxLength);
        RuleFor(command => command.Text).MaximumLength(Notice.TextMaxLength);
    }
}

public sealed class UpdateNoticeHandler(
    INoticeRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateNotice>
{
    public async Task<Result> Handle(UpdateNotice command, CancellationToken cancellationToken)
    {
        var permission = NoticeSupport.EnsurePermission(currentUser, NoticePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var notice = await repository.GetByIdAsync(NoticeId.From(command.Id), cancellationToken);
        if (notice is null)
        {
            return Result.Fail(NoticeSupport.NoticeNotFound(command.Id));
        }

        if (notice.Version != command.ExpectedVersion)
        {
            return Result.Fail(NoticeSupport.ChangedByAnotherUser());
        }

        try
        {
            notice.Change(command.IssueDate, command.Title, command.Text, command.SortOrder, command.IsActive);

            repository.Update(notice);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Mitteilung löschen (bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteNotice(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteNoticeValidator : AbstractValidator<DeleteNotice>
{
    public DeleteNoticeValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteNoticeHandler(
    INoticeRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteNotice>
{
    public async Task<Result> Handle(DeleteNotice command, CancellationToken cancellationToken)
    {
        var permission = NoticeSupport.EnsurePermission(currentUser, NoticePermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var notice = await repository.GetByIdAsync(NoticeId.From(command.Id), cancellationToken);
        if (notice is null)
        {
            return Result.Fail(NoticeSupport.NoticeNotFound(command.Id));
        }

        if (notice.Version != command.ExpectedVersion)
        {
            return Result.Fail(NoticeSupport.ChangedByAnotherUser());
        }

        repository.Remove(notice);
        return Result.Ok();
    }
}
