using FluentResults;
using FluentValidation;
using Helios.Modules.Employee.Domain.Employees;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Modules.Employee.Domain.Vehicles;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Employee.Application.Employees;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt den Mitarbeiter danach neu (GetStaffMember) und erhält die gültige Marke.

// Die Validatoren prüfen, was vor dem Handler feststehen muss und was für übernommene Altdaten
// nicht gilt (Name vorhanden, Daten in der richtigen Reihenfolge, E-Mail-Adresse plausibel).
// Längen und Wertebereiche prüft der Mitarbeiter selbst (StaffMember.Change). Meldungen zu
// Angaben des Mitarbeiters tragen den Namen des Felds ohne den Vorsatz «Data.», damit die Maske
// sie dem Eingabefeld zuordnet.

// ---------------------------------------------------------------------------
// Mitarbeiter anlegen (Altsystem: Menü Neu, Speichern)
// ---------------------------------------------------------------------------

public sealed record CreateStaffMember(StaffMemberData Data) : ICommand<Guid>;

public sealed class CreateStaffMemberValidator : AbstractValidator<CreateStaffMember>
{
    public CreateStaffMemberValidator()
    {
        RuleFor(command => command.Data).NotNull().WithMessage(StaffMemberSupport.DataRequiredMessage);

        When(command => command.Data is not null, () =>
        {
            // Das Altsystem speicherte einen Mitarbeiter ohne Person; in jeder Auswahlliste stand
            // dann eine leere Zeile.
            RuleFor(command => command.Data.LastName)
                .NotEmpty().WithMessage(StaffMemberSupport.LastNameRequiredMessage)
                .MaximumLength(StaffMember.TextMaxLength)
                .OverridePropertyName(nameof(StaffMemberData.LastName));

            RuleFor(command => command.Data.PersonnelNumber)
                .GreaterThanOrEqualTo(0).WithMessage(StaffMemberSupport.NumberNegativeMessage)
                .OverridePropertyName(nameof(StaffMemberData.PersonnelNumber));

            RuleFor(command => command.Data.Email)
                .Must(StaffMemberSupport.IsEmailPlausible).WithMessage(StaffMemberSupport.EmailInvalidMessage)
                .OverridePropertyName(nameof(StaffMemberData.Email));

            RuleFor(command => command.Data.DateOfLeaving)
                .Must((command, _) => StaffMemberSupport.AreDatesInOrder(command.Data))
                .WithMessage(StaffMemberSupport.LeavingBeforeJoiningMessage)
                .OverridePropertyName(nameof(StaffMemberData.DateOfLeaving));
        });
    }
}

public sealed class CreateStaffMemberHandler(
    IStaffMemberRepository repository,
    IResourceFunctionRepository functions,
    ICurrentUser currentUser)
    : ICommandHandler<CreateStaffMember, Guid>
{
    public async Task<Result<Guid>> Handle(CreateStaffMember command, CancellationToken cancellationToken)
    {
        var permission = StaffMemberSupport.EnsurePermission(currentUser, StaffMemberPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var members = await repository.ListAsync(cancellationToken);

        // Wer kein Administrator ist, erhält für «Aktiv» den Vorgabewert und legt keine heiklen
        // Angaben an. Die Personalnummer vergibt die Anwendung nur beim Typ, dessen Personalien hier
        // gepflegt werden (Altsystem: Trigger auf tblEmployeeAddress «for non Abacus employee»);
        // sonst kommt sie aus Abacus.
        var data = StaffMemberSupport.ForCreation(command.Data, StaffMemberSupport.IsAdministrator(currentUser), members);

        var problem = await StaffMemberSupport.CheckAsync(data, null, members, functions, cancellationToken);
        if (problem is not null)
        {
            return Result.Fail<Guid>(problem);
        }

        try
        {
            var member = StaffMember.Create(StaffMemberId.New(), data);
            await repository.AddAsync(member, cancellationToken);
            return Result.Ok(member.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Mitarbeiter ändern
// ---------------------------------------------------------------------------

public sealed record UpdateStaffMember(Guid Id, uint ExpectedVersion, StaffMemberData Data) : ICommand;

public sealed class UpdateStaffMemberValidator : AbstractValidator<UpdateStaffMember>
{
    public UpdateStaffMemberValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Data).NotNull().WithMessage(StaffMemberSupport.DataRequiredMessage);

        When(command => command.Data is not null, () =>
        {
            RuleFor(command => command.Data.PersonnelNumber)
                .GreaterThanOrEqualTo(0).WithMessage(StaffMemberSupport.NumberNegativeMessage)
                .OverridePropertyName(nameof(StaffMemberData.PersonnelNumber));
        });

        // Die Personalien prüft die Anwendung nur, wo sie hier gepflegt werden. Führt Abacus sie,
        // sind sie schreibgeschützt; ein übernommener Mitarbeiter ohne Namen oder mit einer
        // unplausiblen E-Mail-Adresse muss sich in den übrigen Feldern trotzdem ändern lassen.
        When(command => command.Data is not null && !StaffPersonRules.IsManagedInAbacus(command.Data.EmployeeType), () =>
        {
            RuleFor(command => command.Data.LastName)
                .NotEmpty().WithMessage(StaffMemberSupport.LastNameRequiredMessage)
                .MaximumLength(StaffMember.TextMaxLength)
                .OverridePropertyName(nameof(StaffMemberData.LastName));

            RuleFor(command => command.Data.Email)
                .Must(StaffMemberSupport.IsEmailPlausible).WithMessage(StaffMemberSupport.EmailInvalidMessage)
                .OverridePropertyName(nameof(StaffMemberData.Email));

            RuleFor(command => command.Data.DateOfLeaving)
                .Must((command, _) => StaffMemberSupport.AreDatesInOrder(command.Data))
                .WithMessage(StaffMemberSupport.LeavingBeforeJoiningMessage)
                .OverridePropertyName(nameof(StaffMemberData.DateOfLeaving));
        });
    }
}

public sealed class UpdateStaffMemberHandler(
    IStaffMemberRepository repository,
    IResourceFunctionRepository functions,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateStaffMember>
{
    public async Task<Result> Handle(UpdateStaffMember command, CancellationToken cancellationToken)
    {
        var permission = StaffMemberSupport.EnsurePermission(currentUser, StaffMemberPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var member = await repository.GetByIdAsync(StaffMemberId.From(command.Id), cancellationToken);
        if (member is null)
        {
            return Result.Fail(StaffMemberSupport.StaffMemberNotFound(command.Id));
        }

        if (member.Version != command.ExpectedVersion)
        {
            return Result.Fail(StaffMemberSupport.ChangedByAnotherUser());
        }

        var members = await repository.ListAsync(cancellationToken);

        var problem = await StaffMemberSupport.CheckAsync(command.Data, member, members, functions, cancellationToken);
        if (problem is not null)
        {
            return Result.Fail(problem);
        }

        try
        {
            // Heikle Angaben, «Aktiv» und die Personalnummer nur für Administratoren; Personalien
            // nur beim Typ, den nicht Abacus führt. Der Mitarbeiter setzt das selbst durch.
            member.ChangeByUser(command.Data, StaffMemberSupport.IsAdministrator(currentUser));
            repository.Update(member);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Mitarbeiter löschen (die Zeile bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteStaffMember(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteStaffMemberValidator : AbstractValidator<DeleteStaffMember>
{
    public DeleteStaffMemberValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteStaffMemberHandler(
    IStaffMemberRepository repository,
    IVehicleRepository vehicles,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteStaffMember>
{
    public async Task<Result> Handle(DeleteStaffMember command, CancellationToken cancellationToken)
    {
        var permission = StaffMemberSupport.EnsurePermission(currentUser, StaffMemberPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var member = await repository.GetByIdAsync(StaffMemberId.From(command.Id), cancellationToken);
        if (member is null)
        {
            return Result.Fail(StaffMemberSupport.StaffMemberNotFound(command.Id));
        }

        if (member.Version != command.ExpectedVersion)
        {
            return Result.Fail(StaffMemberSupport.ChangedByAnotherUser());
        }

        // Das Altsystem löschte ohne Prüfung; der Fahrer eines Fahrzeugs zeigte dann ins Leere.
        var allVehicles = await vehicles.ListAsync(cancellationToken);
        if (StaffMemberSupport.CountUsesAsDriver(allVehicles, member.Id) > 0)
        {
            return Result.Fail(StaffMemberSupport.Rule(
                StaffMemberSupport.UsedAsDriverRule,
                "Der Mitarbeiter ist bei einem Fahrzeug als Fahrer oder stellvertretender Fahrer eingetragen und kann deshalb nicht gelöscht werden. " +
                "Wer nicht mehr eingesetzt wird, wird auf «nicht aktiv» gesetzt."));
        }

        // Hinweis: Einsätze, Aufträge und Rückmeldungen, die auf den Mitarbeiter verweisen, behalten
        // ihren Verweis (wie im Altsystem). Sobald diese Masken gebaut sind, gehört hier die Prüfung
        // auf Verwendung hin. Die Absenzen des Mitarbeiters bleiben als Historie erhalten.
        repository.Remove(member);
        return Result.Ok();
    }
}
