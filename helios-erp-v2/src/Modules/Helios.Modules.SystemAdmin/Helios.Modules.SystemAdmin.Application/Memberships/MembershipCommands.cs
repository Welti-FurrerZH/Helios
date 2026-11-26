using FluentResults;
using FluentValidation;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Application.Memberships;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt die Zuordnung danach neu (GetMembership) und erhält die gültige Marke.
//
// Hinweis zur Wirkung: Die Sitzungsprüfung liest Zuordnung und Rolle bei jeder Anfrage neu
// (SessionAuthenticator). Eine geänderte Rolle, ein geändertes Kennzeichen «Administrator»
// und eine gelöschte Zuordnung wirken für den betroffenen Benutzer deshalb ab seiner
// nächsten Anfrage; nach dem Löschen endet seine Sitzung in dieser Firma dabei von selbst.
// Die Befehle müssen dafür nichts weiter tun.
//
// Hinweis zu den Schutzregeln:
// - Wer das Kennzeichen «Administrator» setzt oder entfernt oder die Zuordnung eines
//   Administrators ändert oder löscht, muss das Kennzeichen selbst tragen.
// - Niemand ändert Rolle oder Kennzeichen der eigenen Zuordnung oder löscht sie. Sonst
//   könnte sich jeder mit Änderungsrecht auf dieser Maske selbst eine beliebige Rolle geben.
// - Niemand ändert den Bereich der eigenen Zuordnung. Der Bereich bestimmt Nummernkreise,
//   Dokumententexte und das Verzeichnis für gespeicherte Dokumente; wie im Altsystem legt ihn
//   ein anderer Verwalter fest.
//
// Hinweis zum Bereich: Er ist wahlfrei. Geprüft wird er nur, wenn er sich ändert; eine
// Zuordnung, die noch auf einen gelöschten Bereich verweist (Altdaten), lässt sich deshalb
// weiterhin speichern, solange der Bereich bleibt, wie er ist.

// ---------------------------------------------------------------------------
// Benutzer der Firma zuordnen (Altsystem: Menü Neu, Speichern)
// ---------------------------------------------------------------------------

public sealed record CreateMembership(
    Guid UserId,
    Guid RoleId,
    bool IsAdministrator,
    string? Printer1,
    string? Printer2,
    string? Printer3,
    Guid? DepartmentId = null) : ICommand<Guid>;

public sealed class CreateMembershipValidator : AbstractValidator<CreateMembership>
{
    public CreateMembershipValidator()
    {
        RuleFor(command => command.UserId).NotEmpty().WithMessage(MembershipRules.UserRequiredMessage);
        RuleFor(command => command.RoleId).NotEmpty().WithMessage(MembershipRules.RoleRequiredMessage);
        RuleFor(command => command.Printer1).ValidPrinter();
        RuleFor(command => command.Printer2).ValidPrinter();
        RuleFor(command => command.Printer3).ValidPrinter();
    }
}

public sealed class CreateMembershipHandler(
    IMembershipAdminRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<CreateMembership, Guid>
{
    public async Task<Result<Guid>> Handle(CreateMembership command, CancellationToken cancellationToken)
    {
        var permission = MembershipSupport.EnsurePermission(currentUser, SystemAdminPermissions.Memberships.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (command.IsAdministrator && !MembershipSupport.IsAdministrator(currentUser))
        {
            return Result.Fail<Guid>(MembershipSupport.AdministratorRequired(MembershipSupport.AdministratorFlagMessage));
        }

        var userId = UserId.From(command.UserId);
        if (userId.IsEmpty || !await repository.UserExistsAsync(userId, cancellationToken))
        {
            return Result.Fail<Guid>(new ValidationError(nameof(command.UserId), MembershipSupport.UserNotFoundMessage));
        }

        // Die Datenbank hat dafür einen eindeutigen Index; die Prüfung vorab liefert die verständliche Meldung.
        if (await repository.HasMembershipInThisCompanyAsync(userId, cancellationToken))
        {
            return Result.Fail<Guid>(new ConflictError(ErrorCodes.Resource.AlreadyExists, MembershipSupport.UserAlreadyAssignedMessage));
        }

        // Benutzer stehen über den Firmen: ein Konto, ein Passwort. Wer einen Benutzer einer
        // anderen Firma hier zuordnen dürfte, könnte danach als Verwalter dieser Firma dessen
        // Passwort setzen und das Konto übernehmen.
        if (await repository.HasMembershipInOtherCompanyAsync(userId, cancellationToken))
        {
            return Result.Fail<Guid>(new ForbiddenError(MembershipSupport.UserInOtherCompanyMessage));
        }

        var roleId = RoleId.From(command.RoleId);
        if (roleId.IsEmpty || !await repository.RoleExistsAsync(roleId, cancellationToken))
        {
            return Result.Fail<Guid>(new ValidationError(nameof(command.RoleId), MembershipSupport.RoleNotFoundMessage));
        }

        var departmentId = MembershipSupport.ToDepartmentId(command.DepartmentId);
        if (departmentId is { } department && !await repository.DepartmentExistsAsync(department, cancellationToken))
        {
            return Result.Fail<Guid>(new ValidationError(nameof(command.DepartmentId), MembershipSupport.DepartmentNotFoundMessage));
        }

        try
        {
            var membership = Membership.Create(
                MembershipId.New(),
                userId,
                roleId,
                command.IsAdministrator,
                legacyId: null,
                command.Printer1,
                command.Printer2,
                command.Printer3,
                departmentId);

            await repository.AddAsync(membership, cancellationToken);
            return Result.Ok(membership.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Zuordnung ändern: Rolle, Bereich, Kennzeichen «Administrator», Drucker.
// Der Benutzer einer Zuordnung ändert sich nie.
// ---------------------------------------------------------------------------

public sealed record UpdateMembership(
    Guid Id,
    uint ExpectedVersion,
    Guid RoleId,
    bool IsAdministrator,
    string? Printer1,
    string? Printer2,
    string? Printer3,
    Guid? DepartmentId = null) : ICommand;

public sealed class UpdateMembershipValidator : AbstractValidator<UpdateMembership>
{
    public UpdateMembershipValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.RoleId).NotEmpty().WithMessage(MembershipRules.RoleRequiredMessage);
        RuleFor(command => command.Printer1).ValidPrinter();
        RuleFor(command => command.Printer2).ValidPrinter();
        RuleFor(command => command.Printer3).ValidPrinter();
    }
}

public sealed class UpdateMembershipHandler(
    IMembershipAdminRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateMembership>
{
    public async Task<Result> Handle(UpdateMembership command, CancellationToken cancellationToken)
    {
        var permission = MembershipSupport.EnsurePermission(currentUser, SystemAdminPermissions.Memberships.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var membership = await repository.GetByIdAsync(MembershipId.From(command.Id), cancellationToken);
        if (membership is null)
        {
            return Result.Fail(MembershipSupport.MembershipNotFound(command.Id));
        }

        if (membership.Version != command.ExpectedVersion)
        {
            return Result.Fail(MembershipSupport.ChangedByAnotherUser());
        }

        var roleId = RoleId.From(command.RoleId);
        var isAdministrator = MembershipSupport.IsAdministrator(currentUser);

        // Jede Änderung an der Zuordnung eines Administrators, auch nur an den Druckern.
        if (membership.IsAdministrator && !isAdministrator)
        {
            return Result.Fail(MembershipSupport.AdministratorRequired(MembershipSupport.AdministratorMembershipMessage));
        }

        if (command.IsAdministrator != membership.IsAdministrator && !isAdministrator)
        {
            return Result.Fail(MembershipSupport.AdministratorRequired(MembershipSupport.AdministratorFlagMessage));
        }

        var departmentId = MembershipSupport.ToDepartmentId(command.DepartmentId);
        var departmentChanges = departmentId != membership.DepartmentId;

        // Die eigenen Drucker darf jeder mit Änderungsrecht anpassen, Rolle, Bereich und Kennzeichen nicht.
        if (MembershipSupport.IsOwn(currentUser, membership.UserId)
            && (roleId != membership.RoleId || departmentChanges || command.IsAdministrator != membership.IsAdministrator))
        {
            return Result.Fail(new ForbiddenError(MembershipSupport.OwnMembershipChangeMessage));
        }

        if (roleId.IsEmpty || !await repository.RoleExistsAsync(roleId, cancellationToken))
        {
            return Result.Fail(new ValidationError(nameof(command.RoleId), MembershipSupport.RoleNotFoundMessage));
        }

        // Ein neuer Bereich muss in der Firma bestehen; ein unveränderter wird nicht geprüft.
        if (departmentChanges
            && departmentId is { } department
            && !await repository.DepartmentExistsAsync(department, cancellationToken))
        {
            return Result.Fail(new ValidationError(nameof(command.DepartmentId), MembershipSupport.DepartmentNotFoundMessage));
        }

        try
        {
            // Zuerst die Angaben, die scheitern können: so bleibt die Zuordnung bei einem Fehler unverändert.
            membership.Change(roleId, command.IsAdministrator, command.Printer1, command.Printer2, command.Printer3);
            if (departmentChanges)
            {
                membership.ChangeDepartment(departmentId);
            }

            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Zuordnung löschen (bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteMembership(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteMembershipValidator : AbstractValidator<DeleteMembership>
{
    public DeleteMembershipValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteMembershipHandler(
    IMembershipAdminRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteMembership>
{
    public async Task<Result> Handle(DeleteMembership command, CancellationToken cancellationToken)
    {
        var permission = MembershipSupport.EnsurePermission(currentUser, SystemAdminPermissions.Memberships.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var membership = await repository.GetByIdAsync(MembershipId.From(command.Id), cancellationToken);
        if (membership is null)
        {
            return Result.Fail(MembershipSupport.MembershipNotFound(command.Id));
        }

        if (membership.Version != command.ExpectedVersion)
        {
            return Result.Fail(MembershipSupport.ChangedByAnotherUser());
        }

        if (membership.IsAdministrator && !MembershipSupport.IsAdministrator(currentUser))
        {
            return Result.Fail(MembershipSupport.AdministratorRequired(MembershipSupport.AdministratorMembershipMessage));
        }

        if (MembershipSupport.IsOwn(currentUser, membership.UserId))
        {
            return Result.Fail(new ForbiddenError(MembershipSupport.OwnMembershipDeleteMessage));
        }

        // Der Benutzer selbst bleibt bestehen und lässt sich danach wieder zuordnen.
        repository.Remove(membership);
        return Result.Ok();
    }
}
