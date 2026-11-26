using FluentResults;
using FluentValidation;
using Helios.Modules.Quotation.Domain.MailTexts;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Quotation.Application.MailTexts;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt den Mailtext danach neu (GetMailText) und erhält die gültige Marke.

// ---------------------------------------------------------------------------
// Mailtext anlegen (Altsystem: Menü Neu > Gruppe, Neu > Textblock, Speichern)
// ---------------------------------------------------------------------------

/// <param name="Usage">Verwendung: <c>general</c> oder <c>quotationFollowUp</c>.</param>
/// <param name="Blocks">Die Textblöcke des Mailtextes.</param>
public sealed record CreateMailText(
    Guid? DepartmentId,
    int SortOrder,
    string Name,
    string Usage,
    int DaysBack,
    decimal DiscountPercent,
    IReadOnlyList<MailTextBlockInput> Blocks) : ICommand<Guid>, IMailTextInput;

public sealed class CreateMailTextValidator : AbstractValidator<CreateMailText>
{
    public CreateMailTextValidator()
    {
        MailTextSupport.AddRules(this);
    }
}

public sealed class CreateMailTextHandler(
    IMailTextRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<CreateMailText, Guid>
{
    public async Task<Result<Guid>> Handle(CreateMailText command, CancellationToken cancellationToken)
    {
        var permission = MailTextSupport.EnsurePermission(currentUser, MailTextPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var conflict = await MailTextSupport.FindConflictAsync(repository, command, null, cancellationToken);
        if (conflict is not null)
        {
            return Result.Fail<Guid>(conflict);
        }

        try
        {
            var mailText = MailText.Create(
                MailTextId.New(),
                MailTextSupport.ToSettings(command),
                MailTextSupport.ToBlocks(command));

            await repository.AddAsync(mailText, cancellationToken);
            return Result.Ok(mailText.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Mailtext ändern, samt seinen Textblöcken
// ---------------------------------------------------------------------------

/// <param name="ExpectedVersion">Versionsmarke des Stands, auf dem die Eingaben beruhen.</param>
/// <param name="Usage">Verwendung: <c>general</c> oder <c>quotationFollowUp</c>.</param>
/// <param name="Blocks">
/// Alle Textblöcke, die der Mailtext danach hat: mit Id = ändern, ohne Id = neu; ein nicht
/// genannter Textblock wird gelöscht.
/// </param>
public sealed record UpdateMailText(
    Guid Id,
    uint ExpectedVersion,
    Guid? DepartmentId,
    int SortOrder,
    string Name,
    string Usage,
    int DaysBack,
    decimal DiscountPercent,
    IReadOnlyList<MailTextBlockInput> Blocks) : ICommand, IMailTextInput;

public sealed class UpdateMailTextValidator : AbstractValidator<UpdateMailText>
{
    public UpdateMailTextValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        MailTextSupport.AddRules(this);
    }
}

public sealed class UpdateMailTextHandler(
    IMailTextRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<UpdateMailText>
{
    public async Task<Result> Handle(UpdateMailText command, CancellationToken cancellationToken)
    {
        var permission = MailTextSupport.EnsurePermission(currentUser, MailTextPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var mailText = await repository.GetByIdAsync(MailTextId.From(command.Id), cancellationToken);
        if (mailText is null)
        {
            return Result.Fail(MailTextSupport.MailTextNotFound(command.Id));
        }

        if (mailText.Version != command.ExpectedVersion)
        {
            return Result.Fail(MailTextSupport.ChangedByAnotherUser());
        }

        var conflict = await MailTextSupport.FindConflictAsync(repository, command, mailText.Id, cancellationToken);
        if (conflict is not null)
        {
            return Result.Fail(conflict);
        }

        try
        {
            mailText.Change(
                MailTextSupport.ToSettings(command),
                MailTextSupport.ToBlocks(command),
                clock.UtcNow,
                MailTextSupport.Actor(currentUser));

            repository.Update(mailText);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Mailtext löschen (die Zeile bleibt mit ihren Textblöcken als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteMailText(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteMailTextValidator : AbstractValidator<DeleteMailText>
{
    public DeleteMailTextValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteMailTextHandler(
    IMailTextRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteMailText>
{
    public async Task<Result> Handle(DeleteMailText command, CancellationToken cancellationToken)
    {
        var permission = MailTextSupport.EnsurePermission(currentUser, MailTextPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var mailText = await repository.GetByIdAsync(MailTextId.From(command.Id), cancellationToken);
        if (mailText is null)
        {
            return Result.Fail(MailTextSupport.MailTextNotFound(command.Id));
        }

        if (mailText.Version != command.ExpectedVersion)
        {
            return Result.Fail(MailTextSupport.ChangedByAnotherUser());
        }

        // Hinweis: Druckvorlagen, die auf den Mailtext verweisen, behalten ihren Verweis (wie im
        // Altsystem). Sobald die Maske «Vorlage» gebaut ist, gehört hier die Prüfung auf
        // verwendende Vorlagen hin.
        repository.Remove(mailText);
        return Result.Ok();
    }
}
