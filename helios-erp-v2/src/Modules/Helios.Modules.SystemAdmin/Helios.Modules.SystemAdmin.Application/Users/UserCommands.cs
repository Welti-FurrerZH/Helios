using FluentResults;
using FluentValidation;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Application.Users;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt den Benutzer danach neu (GetUser) und erhält die gültige Marke.
//
// Das Passwort gehört nicht zu diesen Befehlen. Es wird mit SetUserPassword gesetzt
// (Altsystem: Schaltfläche «Passwort» der Maske).

// ---------------------------------------------------------------------------
// Benutzer anlegen (Altsystem: Menü Neu, Speichern)
// ---------------------------------------------------------------------------

/// <summary>
/// Legt einen Benutzer an. Er hat noch kein Passwort und ist noch keiner Firma zugeordnet;
/// anmelden kann er sich erst, wenn beides nachgeholt ist (Schaltfläche «Passwort setzen»,
/// Maske «Firmenbenutzer»).
/// </summary>
public sealed record CreateUser(
    string UserName,
    string? FirstName,
    string? LastName,
    string? Initials,
    int? AbacusNumber,
    string? Email,
    string? Phone,
    string? Fax,
    string? Website,
    string? Street,
    string? PostalCode,
    string? City,
    string? JobFunction,
    string? ManagementLevel,
    string? LanguageCode,
    string? WorkLanguageCode,
    bool IsLocked,
    bool IsFieldStaff,
    bool CanTransferOrders,
    bool IsMiddleman,
    bool CanLockCustomers,
    bool CanEditInvoiceValueDate) : ICommand<Guid>, IUserFields;

public sealed class CreateUserValidator : AbstractValidator<CreateUser>
{
    public CreateUserValidator()
    {
        RuleFor(command => command.UserName)
            .NotEmpty().WithMessage(UserRules.UserNameRequiredMessage)
            .MaxLength(User.UserNameMaxLength, "Der Benutzername")
            .NotReservedUserName();
        RuleFor(command => command.FirstName).MaxLength(User.NameMaxLength, "Der Vorname");
        RuleFor(command => command.LastName).MaxLength(User.NameMaxLength, "Der Nachname");
        RuleFor(command => command.Initials).MaxLength(User.InitialsMaxLength, "Das Kürzel");
        RuleFor(command => command.AbacusNumber).GreaterThanOrEqualTo(0).WithMessage(UserRules.AbacusNumberMessage);
        RuleFor(command => command.Email).MaxLength(User.EmailMaxLength, "Die E-Mail-Adresse").ValidEmail();
        RuleFor(command => command.Phone).MaxLength(User.PhoneMaxLength, "Die Telefonnummer");
        RuleFor(command => command.Fax).MaxLength(User.PhoneMaxLength, "Die Telefaxnummer");
        RuleFor(command => command.Website).MaxLength(User.WebsiteMaxLength, "Die URL");
        RuleFor(command => command.Street).MaxLength(User.StreetMaxLength, "Die Strasse");
        RuleFor(command => command.PostalCode).MaxLength(User.PostalCodeMaxLength, "Die Postleitzahl");
        RuleFor(command => command.City).MaxLength(User.CityMaxLength, "Der Ort");
        RuleFor(command => command.JobFunction).MaxLength(User.JobFunctionMaxLength, "Die Funktion");
        RuleFor(command => command.ManagementLevel).MaxLength(User.ManagementLevelMaxLength, "Die Kaderstufe");
        RuleFor(command => command.LanguageCode).SupportedLanguage();
        RuleFor(command => command.WorkLanguageCode).SupportedLanguage();
    }
}

public sealed class CreateUserHandler(
    IUserAdminRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<CreateUser, Guid>
{
    public async Task<Result<Guid>> Handle(CreateUser command, CancellationToken cancellationToken)
    {
        var permission = UserAdminSupport.Authorize(currentUser, SystemAdminPermissions.Users.Edit, out _);
        if (permission.IsFailed)
        {
            return permission;
        }

        var duplicate = await UserAdminSupport.FindUserNameConflictAsync(repository, command.UserName, null, cancellationToken);
        if (duplicate is not null)
        {
            return Result.Fail<Guid>(duplicate);
        }

        try
        {
            var user = User.Create(
                UserId.From(Guid.CreateVersion7()),
                command.UserName,
                command.FirstName,
                command.LastName,
                command.Email,
                command.LanguageCode,
                command.WorkLanguageCode);
            UserAdminSupport.Apply(user, command);

            if (command.IsLocked)
            {
                user.Lock();
            }

            await repository.AddAsync(user, cancellationToken);
            return Result.Ok(user.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Benutzer ändern, einschliesslich Sperren und Entsperren (Feld «Gesperrt»)
// ---------------------------------------------------------------------------

public sealed record UpdateUser(
    Guid Id,
    uint ExpectedVersion,
    string UserName,
    string? FirstName,
    string? LastName,
    string? Initials,
    int? AbacusNumber,
    string? Email,
    string? Phone,
    string? Fax,
    string? Website,
    string? Street,
    string? PostalCode,
    string? City,
    string? JobFunction,
    string? ManagementLevel,
    string? LanguageCode,
    string? WorkLanguageCode,
    bool IsLocked,
    bool IsFieldStaff,
    bool CanTransferOrders,
    bool IsMiddleman,
    bool CanLockCustomers,
    bool CanEditInvoiceValueDate) : ICommand, IUserFields;

public sealed class UpdateUserValidator : AbstractValidator<UpdateUser>
{
    public UpdateUserValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.UserName)
            .NotEmpty().WithMessage(UserRules.UserNameRequiredMessage)
            .MaxLength(User.UserNameMaxLength, "Der Benutzername")
            .NotReservedUserName();
        RuleFor(command => command.FirstName).MaxLength(User.NameMaxLength, "Der Vorname");
        RuleFor(command => command.LastName).MaxLength(User.NameMaxLength, "Der Nachname");
        RuleFor(command => command.Initials).MaxLength(User.InitialsMaxLength, "Das Kürzel");
        RuleFor(command => command.AbacusNumber).GreaterThanOrEqualTo(0).WithMessage(UserRules.AbacusNumberMessage);
        RuleFor(command => command.Email).MaxLength(User.EmailMaxLength, "Die E-Mail-Adresse").ValidEmail();
        RuleFor(command => command.Phone).MaxLength(User.PhoneMaxLength, "Die Telefonnummer");
        RuleFor(command => command.Fax).MaxLength(User.PhoneMaxLength, "Die Telefaxnummer");
        RuleFor(command => command.Website).MaxLength(User.WebsiteMaxLength, "Die URL");
        RuleFor(command => command.Street).MaxLength(User.StreetMaxLength, "Die Strasse");
        RuleFor(command => command.PostalCode).MaxLength(User.PostalCodeMaxLength, "Die Postleitzahl");
        RuleFor(command => command.City).MaxLength(User.CityMaxLength, "Der Ort");
        RuleFor(command => command.JobFunction).MaxLength(User.JobFunctionMaxLength, "Die Funktion");
        RuleFor(command => command.ManagementLevel).MaxLength(User.ManagementLevelMaxLength, "Die Kaderstufe");
        RuleFor(command => command.LanguageCode).SupportedLanguage();
        RuleFor(command => command.WorkLanguageCode).SupportedLanguage();
    }
}

public sealed class UpdateUserHandler(
    IUserAdminRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<UpdateUser>
{
    public async Task<Result> Handle(UpdateUser command, CancellationToken cancellationToken)
    {
        var permission = UserAdminSupport.Authorize(currentUser, SystemAdminPermissions.Users.Edit, out var companyId);
        if (permission.IsFailed)
        {
            return permission;
        }

        var row = await repository.FindAsync(UserId.From(command.Id), companyId, cancellationToken);
        if (row is null)
        {
            return Result.Fail(UserAdminSupport.UserNotFound(command.Id));
        }

        if (UserAdminSupport.ChangeDenied(row, currentUser) is { } denied)
        {
            return Result.Fail(denied);
        }

        var user = row.User;
        if (user.Version != command.ExpectedVersion)
        {
            return Result.Fail(UserAdminSupport.ChangedByAnotherUser());
        }

        // Wer sich selbst sperrt, beendet die eigene Sitzung und kommt allein nicht mehr hinein.
        var locks = command.IsLocked && !user.IsLocked;
        if (locks && UserAdminSupport.IsSelf(currentUser, user.Id))
        {
            return Result.Fail(new ForbiddenError(UserAdminSupport.OwnLockMessage));
        }

        if (User.Normalize(command.UserName) != user.NormalizedUserName)
        {
            var duplicate = await UserAdminSupport.FindUserNameConflictAsync(repository, command.UserName, user.Id, cancellationToken);
            if (duplicate is not null)
            {
                return Result.Fail(duplicate);
            }
        }

        try
        {
            user.Rename(command.UserName);
            UserAdminSupport.Apply(user, command);
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }

        if (locks)
        {
            // Die Sperre wirkt bei der nächsten Anfrage ohnehin; so steht das Ende auch im Sitzungsregister.
            user.Lock();
            await UserAdminSupport.EndSessionsAsync(repository, user.Id, clock.UtcNow, cancellationToken);
        }
        else if (!command.IsLocked && user.IsLocked)
        {
            user.Unlock();
        }

        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Benutzer löschen (bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteUser(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteUserValidator : AbstractValidator<DeleteUser>
{
    public DeleteUserValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteUserHandler(
    IUserAdminRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<DeleteUser>
{
    public async Task<Result> Handle(DeleteUser command, CancellationToken cancellationToken)
    {
        var permission = UserAdminSupport.Authorize(currentUser, SystemAdminPermissions.Users.Delete, out var companyId);
        if (permission.IsFailed)
        {
            return permission;
        }

        var userId = UserId.From(command.Id);
        if (UserAdminSupport.IsSelf(currentUser, userId))
        {
            return Result.Fail(new ForbiddenError(UserAdminSupport.OwnDeleteMessage));
        }

        var row = await repository.FindAsync(userId, companyId, cancellationToken);
        if (row is null)
        {
            return Result.Fail(UserAdminSupport.UserNotFound(command.Id));
        }

        if (UserAdminSupport.ChangeDenied(row, currentUser) is { } denied)
        {
            return Result.Fail(denied);
        }

        if (row.User.Version != command.ExpectedVersion)
        {
            return Result.Fail(UserAdminSupport.ChangedByAnotherUser());
        }

        repository.Remove(row.User);
        await UserAdminSupport.EndSessionsAsync(repository, userId, clock.UtcNow, cancellationToken);
        return Result.Ok();
    }
}
