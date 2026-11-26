using FluentResults;
using FluentValidation;
using Helios.Modules.SystemAdmin.Domain.ApprovalLimits;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Application.ApprovalLimits;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück; der
// Aufrufer lädt die Grenze danach neu (GetApprovalLimitEntry) und erhält die gültige Marke.
//
// Schutz, den das Altsystem nicht kannte (dort durfte jeder mit Zugriff auf die Maske jede
// Zeile ändern, auch die eigene):
//   1. Schreiben verlangt neben dem Recht der Maske das Kennzeichen «Administrator».
//   2. Niemand legt seine eigene Grenze an, ändert oder löscht sie.

// ---------------------------------------------------------------------------
// Freigabegrenze anlegen (Altsystem: Menü Neu, Speichern)
// ---------------------------------------------------------------------------

/// <summary>Legt eine Freigabegrenze an.</summary>
/// <param name="Module">Nummer des Moduls (78 = Offerte).</param>
/// <param name="DepartmentId"><c>null</c>: die Grenze gilt für Belege ohne Bereich.</param>
/// <param name="Amount">Betrag in der Firmenwährung, ab 0, höchstens zwei Nachkommastellen.</param>
public sealed record CreateApprovalLimit(int Module, Guid UserId, Guid? DepartmentId, decimal Amount, string? Description)
    : ICommand<Guid>;

public sealed class CreateApprovalLimitValidator : AbstractValidator<CreateApprovalLimit>
{
    public CreateApprovalLimitValidator()
    {
        RuleFor(command => command.Module)
            .Must(module => ApprovalModules.IsDefined(module)).WithMessage(ApprovalLimitRules.ModuleUnknownMessage);
        RuleFor(command => command.UserId).NotEmpty().WithMessage(ApprovalLimitRules.UserRequiredMessage);
        RuleFor(command => command.DepartmentId)
            .Must(id => id != Guid.Empty).WithMessage(ApprovalLimitRules.DepartmentNotFoundMessage);
        RuleFor(command => command.Amount).ValidApprovalAmount();
        RuleFor(command => command.Description)
            .MaximumLength(ApprovalLimit.DescriptionMaxLength).WithMessage(ApprovalLimit.DescriptionTooLongMessage);
    }
}

public sealed class CreateApprovalLimitHandler(
    IApprovalLimitRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<CreateApprovalLimit, Guid>
{
    public async Task<Result<Guid>> Handle(CreateApprovalLimit command, CancellationToken cancellationToken)
    {
        var permission = ApprovalLimitSupport.EnsureMayWrite(currentUser, ApprovalLimitPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var userId = UserId.From(command.UserId);
        if (ApprovalLimitSupport.IsOwn(currentUser, userId))
        {
            return Result.Fail<Guid>(ApprovalLimitSupport.OwnLimit());
        }

        if (!ApprovalModules.IsDefined(command.Module))
        {
            return Result.Fail<Guid>(new ValidationError(nameof(command.Module), ApprovalLimitRules.ModuleUnknownMessage));
        }

        var module = (ApprovalModule)command.Module;

        // Benutzer stehen über den Firmen; ohne diese Prüfung liessen sich Benutzer anderer Firmen eintragen.
        var user = userId.IsEmpty ? null : await repository.FindUserAsync(userId, cancellationToken);
        if (user is null || !ApprovalLimitSupport.CanReceiveLimit(user))
        {
            return Result.Fail<Guid>(new ValidationError(nameof(command.UserId), ApprovalLimitRules.UserNotAvailableMessage));
        }

        DepartmentId? departmentId = command.DepartmentId is { } department ? DepartmentId.From(department) : null;
        if (departmentId is { } requested
            && (requested.IsEmpty || !await repository.DepartmentExistsAsync(requested, cancellationToken)))
        {
            return Result.Fail<Guid>(new ValidationError(nameof(command.DepartmentId), ApprovalLimitRules.DepartmentNotFoundMessage));
        }

        if (ApprovalLimit.CheckAmount(command.Amount) is { } amountMessage)
        {
            return Result.Fail<Guid>(new ValidationError(nameof(command.Amount), amountMessage));
        }

        // Die Datenbank hat dafür eindeutige Indizes; die Prüfung vorab liefert die verständliche Meldung.
        if (await repository.ExistsAsync(module, userId, departmentId, cancellationToken))
        {
            return Result.Fail<Guid>(new ConflictError(ErrorCodes.Resource.AlreadyExists, ApprovalLimitRules.AlreadyExistsMessage));
        }

        try
        {
            var limit = ApprovalLimit.Create(ApprovalLimitId.New(), module, userId, departmentId, command.Amount, command.Description);
            await repository.AddAsync(limit, cancellationToken);
            return Result.Ok(limit.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Freigabegrenze ändern: Betrag und Beschreibung. Modul, Benutzer und Bereich stehen fest.
// Geht auch, wenn der Benutzer gesperrt, gelöscht oder nicht mehr zugeordnet ist.
// ---------------------------------------------------------------------------

public sealed record UpdateApprovalLimit(Guid Id, uint ExpectedVersion, decimal Amount, string? Description) : ICommand;

public sealed class UpdateApprovalLimitValidator : AbstractValidator<UpdateApprovalLimit>
{
    public UpdateApprovalLimitValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Amount).ValidApprovalAmount();
        RuleFor(command => command.Description)
            .MaximumLength(ApprovalLimit.DescriptionMaxLength).WithMessage(ApprovalLimit.DescriptionTooLongMessage);
    }
}

public sealed class UpdateApprovalLimitHandler(
    IApprovalLimitRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateApprovalLimit>
{
    public async Task<Result> Handle(UpdateApprovalLimit command, CancellationToken cancellationToken)
    {
        var permission = ApprovalLimitSupport.EnsureMayWrite(currentUser, ApprovalLimitPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var limit = await repository.GetByIdAsync(ApprovalLimitId.From(command.Id), cancellationToken);
        if (limit is null)
        {
            return Result.Fail(ApprovalLimitSupport.LimitNotFound(command.Id));
        }

        if (ApprovalLimitSupport.IsOwn(currentUser, limit.UserId))
        {
            return Result.Fail(ApprovalLimitSupport.OwnLimit());
        }

        if (limit.Version != command.ExpectedVersion)
        {
            return Result.Fail(ApprovalLimitSupport.ChangedByAnotherUser());
        }

        if (ApprovalLimit.CheckAmount(command.Amount) is { } amountMessage)
        {
            return Result.Fail(new ValidationError(nameof(command.Amount), amountMessage));
        }

        try
        {
            limit.Change(command.Amount, command.Description);
            repository.Update(limit);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Freigabegrenze löschen (bleibt als Historie erhalten). Danach darf der Benutzer in diesem
// Modul und Bereich nichts mehr freigeben.
// ---------------------------------------------------------------------------

public sealed record DeleteApprovalLimit(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteApprovalLimitValidator : AbstractValidator<DeleteApprovalLimit>
{
    public DeleteApprovalLimitValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteApprovalLimitHandler(
    IApprovalLimitRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteApprovalLimit>
{
    public async Task<Result> Handle(DeleteApprovalLimit command, CancellationToken cancellationToken)
    {
        var permission = ApprovalLimitSupport.EnsureMayWrite(currentUser, ApprovalLimitPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var limit = await repository.GetByIdAsync(ApprovalLimitId.From(command.Id), cancellationToken);
        if (limit is null)
        {
            return Result.Fail(ApprovalLimitSupport.LimitNotFound(command.Id));
        }

        if (ApprovalLimitSupport.IsOwn(currentUser, limit.UserId))
        {
            return Result.Fail(ApprovalLimitSupport.OwnLimit());
        }

        if (limit.Version != command.ExpectedVersion)
        {
            return Result.Fail(ApprovalLimitSupport.ChangedByAnotherUser());
        }

        repository.Remove(limit);
        return Result.Ok();
    }
}

/// <summary>Gemeinsame Regel der Validatoren.</summary>
public static class ApprovalLimitValidation
{
    /// <summary>Betrag ab 0, höchstens <see cref="ApprovalLimit.AmountMax"/>, höchstens zwei Nachkommastellen.</summary>
    public static IRuleBuilderOptions<T, decimal> ValidApprovalAmount<T>(this IRuleBuilder<T, decimal> rule) =>
        rule.Must(amount => ApprovalLimit.CheckAmount(amount) is null)
            .WithMessage((_, amount) => ApprovalLimit.CheckAmount(amount) ?? string.Empty);
}
