using FluentResults;
using FluentValidation;
using Helios.Modules.SystemAdmin.Domain.Replacements;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Application.Replacements;

// Hinweis zu den Rückgabewerten: Befehle geben nur die Id zurück; der Aufrufer lädt die
// Stellvertretung danach neu (GetReplacement).
//
// Hinweis zur Versionsmarke: Eine Stellvertretung wird nie geändert, nur angelegt und
// gelöscht. Es gibt deshalb keinen Stand, den ein zweiter Benutzer überschreiben könnte:
// wer eine bereits gelöschte Zeile löscht, erhält «nicht gefunden», wer ein vorhandenes
// Paar noch einmal anlegt, einen Konflikt. Legen zwei Anfragen dasselbe Paar gleichzeitig
// an, lässt der eindeutige Index nur eine zu; die andere erhält ebenfalls einen Konflikt.

// ---------------------------------------------------------------------------
// Stellvertretung hinzufügen (Altsystem: Menü Neu, Speichern)
// ---------------------------------------------------------------------------

/// <summary>Trägt ein, dass ein Benutzer einen anderen vertritt.</summary>
/// <param name="UserId">Der Stellvertreter oder Gruppenleiter.</param>
/// <param name="RepresentedUserId">Der Benutzer, dessen Vorgänge er zusätzlich sieht.</param>
public sealed record AddReplacement(Guid UserId, Guid RepresentedUserId) : ICommand<Guid>;

public sealed class AddReplacementValidator : AbstractValidator<AddReplacement>
{
    public AddReplacementValidator()
    {
        RuleFor(command => command.UserId).NotEmpty().WithMessage(ReplacementSupport.UserRequiredMessage);
        RuleFor(command => command.RepresentedUserId).NotEmpty().WithMessage(ReplacementSupport.RepresentedUserRequiredMessage);
        RuleFor(command => command.RepresentedUserId)
            .NotEqual(command => command.UserId)
            .WithMessage(UserReplacement.SelfReplacementMessage)
            .When(command => command.UserId != Guid.Empty);
    }
}

public sealed class AddReplacementHandler(
    IReplacementRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<AddReplacement, Guid>
{
    public async Task<Result<Guid>> Handle(AddReplacement command, CancellationToken cancellationToken)
    {
        var permission = ReplacementSupport.EnsurePermission(currentUser, ReplacementPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var userId = UserId.From(command.UserId);
        var representedUserId = UserId.From(command.RepresentedUserId);

        // Beide Seiten müssen der eigenen Firma zugeordnet sein. Benutzer stehen über den
        // Firmen; ohne diese Prüfung liessen sich Benutzer anderer Firmen eintragen.
        var user = userId.IsEmpty ? null : await repository.FindUserAsync(userId, cancellationToken);
        if (user is null || !ReplacementSupport.CanRepresent(user))
        {
            return Result.Fail<Guid>(new ValidationError(nameof(command.UserId), ReplacementSupport.UserNotAvailableMessage));
        }

        if (userId == representedUserId)
        {
            return Result.Fail<Guid>(new ValidationError(nameof(command.RepresentedUserId), UserReplacement.SelfReplacementMessage));
        }

        var represented = representedUserId.IsEmpty ? null : await repository.FindUserAsync(representedUserId, cancellationToken);
        if (represented is null || !ReplacementSupport.CanBeRepresented(represented))
        {
            return Result.Fail<Guid>(new ValidationError(nameof(command.RepresentedUserId), ReplacementSupport.RepresentedUserNotAvailableMessage));
        }

        // Die Datenbank hat dafür einen eindeutigen Index; die Prüfung vorab liefert die verständliche Meldung.
        if (await repository.ExistsAsync(userId, representedUserId, cancellationToken))
        {
            return Result.Fail<Guid>(new ConflictError(ErrorCodes.Resource.AlreadyExists, ReplacementSupport.AlreadyExistsMessage));
        }

        try
        {
            var replacement = UserReplacement.Create(UserReplacementId.New(), userId, representedUserId);
            await repository.AddAsync(replacement, cancellationToken);
            return Result.Ok(replacement.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Stellvertretung entfernen (bleibt als Historie erhalten).
// Geht auch, wenn einer der beiden Benutzer gelöscht, gesperrt oder nicht mehr zugeordnet ist.
// ---------------------------------------------------------------------------

public sealed record RemoveReplacement(Guid Id) : ICommand;

public sealed class RemoveReplacementValidator : AbstractValidator<RemoveReplacement>
{
    public RemoveReplacementValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class RemoveReplacementHandler(
    IReplacementRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<RemoveReplacement>
{
    public async Task<Result> Handle(RemoveReplacement command, CancellationToken cancellationToken)
    {
        var permission = ReplacementSupport.EnsurePermission(currentUser, ReplacementPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var replacement = await repository.GetByIdAsync(UserReplacementId.From(command.Id), cancellationToken);
        if (replacement is null)
        {
            return Result.Fail(ReplacementSupport.ReplacementNotFound(command.Id));
        }

        repository.Remove(replacement);
        return Result.Ok();
    }
}
