using FluentResults;
using FluentValidation;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.SystemAdmin.Application.Roles;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt die Rolle danach neu (GetRole) und erhält die gültige Marke.

// ---------------------------------------------------------------------------
// Rolle anlegen (Altsystem: Menü Neu, Speichern)
// ---------------------------------------------------------------------------

/// <summary>
/// Legt eine Rolle an. Sie hat zunächst keine Rechte: ohne Eintrag gibt es keinen Zugriff
/// auf eine Maske. Die Rechte werden in der Maske «Zugriffsberechtigung» vergeben.
/// (Im Altsystem hatte eine neue Rolle vollen Zugriff auf alles.)
/// </summary>
public sealed record CreateRole(string Name, string? Description) : ICommand<Guid>;

public sealed class CreateRoleValidator : AbstractValidator<CreateRole>
{
    public CreateRoleValidator()
    {
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage(RoleRules.NameRequiredMessage)
            .MaximumLength(Role.NameMaxLength);
        RuleFor(command => command.Description).MaximumLength(Role.DescriptionMaxLength);
    }
}

public sealed class CreateRoleHandler(
    IRoleAdminRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<CreateRole, Guid>
{
    public async Task<Result<Guid>> Handle(CreateRole command, CancellationToken cancellationToken)
    {
        var permission = RoleSupport.EnsurePermission(currentUser, SystemAdminPermissions.Roles.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var duplicate = await RoleSupport.FindNameConflictAsync(repository, command.Name, null, cancellationToken);
        if (duplicate is not null)
        {
            return Result.Fail<Guid>(duplicate);
        }

        try
        {
            var role = Role.Create(RoleId.New(), command.Name, command.Description);

            await repository.AddAsync(role, cancellationToken);
            return Result.Ok(role.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Rolle ändern
// ---------------------------------------------------------------------------

public sealed record UpdateRole(Guid Id, uint ExpectedVersion, string Name, string? Description) : ICommand;

public sealed class UpdateRoleValidator : AbstractValidator<UpdateRole>
{
    public UpdateRoleValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage(RoleRules.NameRequiredMessage)
            .MaximumLength(Role.NameMaxLength);
        RuleFor(command => command.Description).MaximumLength(Role.DescriptionMaxLength);
    }
}

public sealed class UpdateRoleHandler(
    IRoleAdminRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateRole>
{
    public async Task<Result> Handle(UpdateRole command, CancellationToken cancellationToken)
    {
        var permission = RoleSupport.EnsurePermission(currentUser, SystemAdminPermissions.Roles.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var role = await repository.GetByIdAsync(RoleId.From(command.Id), cancellationToken);
        if (role is null)
        {
            return Result.Fail(RoleSupport.RoleNotFound(command.Id));
        }

        if (role.Version != command.ExpectedVersion)
        {
            return Result.Fail(RoleSupport.ChangedByAnotherUser());
        }

        var duplicate = await RoleSupport.FindNameConflictAsync(repository, command.Name, role.Id, cancellationToken);
        if (duplicate is not null)
        {
            return Result.Fail(duplicate);
        }

        try
        {
            role.Change(command.Name, command.Description);

            repository.Update(role);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Rolle löschen (bleibt mit ihren Rechte-Einträgen als Historie erhalten)
// ---------------------------------------------------------------------------

/// <summary>
/// Löscht eine Rolle, der kein Benutzer mehr zugeordnet ist. (Das Altsystem liess das Löschen
/// immer zu; die betroffenen Benutzer standen danach ohne Rolle da und hatten vollen Zugriff.)
/// </summary>
public sealed record DeleteRole(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteRoleValidator : AbstractValidator<DeleteRole>
{
    public DeleteRoleValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteRoleHandler(
    IRoleAdminRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteRole>
{
    public async Task<Result> Handle(DeleteRole command, CancellationToken cancellationToken)
    {
        var permission = RoleSupport.EnsurePermission(currentUser, SystemAdminPermissions.Roles.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var role = await repository.GetByIdAsync(RoleId.From(command.Id), cancellationToken);
        if (role is null)
        {
            return Result.Fail(RoleSupport.RoleNotFound(command.Id));
        }

        if (role.Version != command.ExpectedVersion)
        {
            return Result.Fail(RoleSupport.ChangedByAnotherUser());
        }

        // Die eigene Rolle zuerst: sie hat immer mindestens einen Benutzer, die Meldung
        // «eigene Rolle» sagt dem Anwender aber genauer, woran es liegt.
        if (currentUser.Id is { } userId
            && await repository.FindRoleOfUserAsync(userId, cancellationToken) == role.Id)
        {
            return Result.Fail(RoleSupport.OwnRole(role));
        }

        var memberCount = await repository.CountMembersAsync(role.Id, cancellationToken);
        if (memberCount > 0)
        {
            return Result.Fail(RoleSupport.HasMembers(role, memberCount));
        }

        repository.Remove(role);
        return Result.Ok();
    }
}
