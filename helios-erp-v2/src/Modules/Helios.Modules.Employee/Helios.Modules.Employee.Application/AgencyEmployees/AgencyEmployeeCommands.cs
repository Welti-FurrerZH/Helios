using FluentResults;
using FluentValidation;
using Helios.Modules.Employee.Application.AgencyResources;
using Helios.Modules.Employee.Domain.Agencies;
using Helios.Modules.Employee.Domain.AgencyEmployees;
using Helios.Modules.Employee.Domain.AgencyResources;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Employee.Application.AgencyEmployees;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt den Agenturmitarbeiter danach neu (GetAgencyEmployee) und erhält die
// gültige Marke.
//
// Die Zeiträume (Liste «Detail») gehören nicht zu diesen Befehlen: Sie werden einzeln und sofort
// gespeichert, wie beim Agenturfahrzeug (AgencyEmployeePeriodCommands.cs).

/// <summary>Eingaben der Maske «Agenturmitarbeiter», gemeinsam für Anlegen und Ändern.</summary>
/// <param name="Name">Name des Mitarbeiters; Pflicht.</param>
/// <param name="AgencyId">Id der Agentur (Maske «Agentur Kontakt»); leer = keine.</param>
/// <param name="AgencyName">Freier Text zur Agentur.</param>
/// <param name="CountryId">Id eines Landes des Moduls Adresse; leer = kein Land.</param>
/// <param name="Remarks">Bemerkung, reiner Text.</param>
/// <param name="FunctionId">Id einer Funktion für Mitarbeiter (Feld «Fähigkeit»); leer = keine.</param>
/// <param name="LicenseType">Führerschein: Nummer eines Werts des Typs 1031; leer oder 0 = keiner.</param>
/// <param name="IsActive">
/// «Aktiv»: Nur ein Administrator schaltet es. Beim Anlegen gilt für alle anderen der Vorgabewert
/// (aktiv); beim Ändern wird ein abweichender Wert von ihnen abgelehnt.
/// </param>
/// <param name="DepartmentId">Id des Bereichs der Systemverwaltung; Pflicht.</param>
public sealed record AgencyEmployeeInput(
    string Name,
    Guid? AgencyId,
    string? AgencyName,
    string? Street,
    string? PostalCode,
    string? City,
    Guid? CountryId,
    string? PhonePrivate,
    string? PhoneBusiness,
    string? Remarks,
    Guid? FunctionId,
    int? LicenseType,
    bool IsActive,
    bool IsInternal,
    Guid? DepartmentId);

public sealed class AgencyEmployeeInputValidator : AbstractValidator<AgencyEmployeeInput>
{
    public AgencyEmployeeInputValidator()
    {
        RuleFor(input => input.Name)
            .NotEmpty().WithMessage(AgencyEmployeeSupport.NameRequiredMessage)
            .MaximumLength(AgencyEmployee.NameMaxLength);
        RuleFor(input => input.AgencyId)
            .Must(id => id != Guid.Empty).WithMessage(AgencyEmployeeSupport.AgencyInvalidMessage);
        RuleFor(input => input.AgencyName).MaximumLength(AgencyEmployee.AgencyNameMaxLength);
        RuleFor(input => input.Street).MaximumLength(AgencyEmployee.StreetMaxLength);
        RuleFor(input => input.PostalCode).MaximumLength(AgencyEmployee.PostalCodeMaxLength);
        RuleFor(input => input.City).MaximumLength(AgencyEmployee.CityMaxLength);
        RuleFor(input => input.CountryId)
            .Must(id => id != Guid.Empty).WithMessage(AgencyEmployeeSupport.CountryInvalidMessage);
        RuleFor(input => input.PhonePrivate).MaximumLength(AgencyEmployee.PhoneMaxLength);
        RuleFor(input => input.PhoneBusiness).MaximumLength(AgencyEmployee.PhoneMaxLength);
        RuleFor(input => input.Remarks).MaximumLength(AgencyEmployee.RemarksMaxLength);
        RuleFor(input => input.FunctionId)
            .Must(id => id != Guid.Empty).WithMessage(AgencyEmployeeSupport.FunctionInvalidMessage);
        RuleFor(input => input.LicenseType)
            .Must(type => type is null or >= 0).WithMessage(AgencyEmployeeSupport.LicenseTypeInvalidMessage);

        // Im Altsystem setzte die Maske den Bereich des Benutzers ein; ohne Bereich erscheint der
        // Mitarbeiter weder in der Maske noch in der Einsatzplanung.
        RuleFor(input => input.DepartmentId)
            .Must(id => id is { } value && value != Guid.Empty).WithMessage(AgencyEmployeeSupport.DepartmentRequiredMessage);
    }
}

internal static class AgencyEmployeeInputMapping
{
    /// <summary>Die Eingaben in der Form der Domäne.</summary>
    public static AgencyEmployeeDetails ToDetails(this AgencyEmployeeInput input) =>
        new(
            input.AgencyId,
            input.AgencyName,
            input.Name,
            input.Street,
            input.PostalCode,
            input.City,
            input.CountryId,
            input.PhonePrivate,
            input.PhoneBusiness,
            input.Remarks,
            input.FunctionId,
            input.LicenseType,
            input.IsActive,
            input.IsInternal,
            input.DepartmentId);
}

// ---------------------------------------------------------------------------
// Agenturmitarbeiter anlegen (Altsystem: Menü Neu › Mitarbeiter, Speichern)
// ---------------------------------------------------------------------------

public sealed record CreateAgencyEmployee(AgencyEmployeeInput Data) : ICommand<Guid>;

public sealed class CreateAgencyEmployeeValidator : AbstractValidator<CreateAgencyEmployee>
{
    public CreateAgencyEmployeeValidator()
    {
        RuleFor(command => command.Data).NotNull().SetValidator(new AgencyEmployeeInputValidator());
    }
}

public sealed class CreateAgencyEmployeeHandler(
    IAgencyEmployeeRepository repository,
    IAgencyRepository agencies,
    IResourceFunctionRepository functions,
    IAgencyResourceNumberAllocator numbers,
    ICurrentUser currentUser)
    : ICommandHandler<CreateAgencyEmployee, Guid>
{
    public async Task<Result<Guid>> Handle(CreateAgencyEmployee command, CancellationToken cancellationToken)
    {
        var permission = AgencyEmployeeSupport.EnsurePermission(currentUser, AgencyEmployeePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var problem = await AgencyEmployeeSupport.CheckReferencesAsync(
            command.Data.AgencyId, command.Data.FunctionId, null, agencies, functions, cancellationToken);
        if (problem is not null)
        {
            return Result.Fail<Guid>(problem);
        }

        try
        {
            // «Aktiv» schaltet nur der Administrator; für alle anderen gilt beim Anlegen der Vorgabewert.
            var details = command.Data.ToDetails() with
            {
                IsActive = AdministratorPermission.ActiveOnCreate(currentUser, command.Data.IsActive),
            };

            // Die Mitarbeiter-Nummer stammt aus der gemeinsamen Folge der Agenturmitarbeiter und
            // Agenturfahrzeuge (Altsystem: Trigger utr_EMPL_InsTempResource); zwei gleichzeitige
            // Anlagen erhalten nie dieselbe. Scheitert das Anlegen danach, bleibt die Nummer unbenutzt.
            var number = await numbers.NextAsync(cancellationToken);
            var employee = AgencyEmployee.Create(AgencyEmployeeId.New(), number, details);

            await repository.AddAsync(employee, cancellationToken);
            return Result.Ok(employee.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Agenturmitarbeiter ändern
// ---------------------------------------------------------------------------

public sealed record UpdateAgencyEmployee(Guid Id, uint ExpectedVersion, AgencyEmployeeInput Data) : ICommand;

public sealed class UpdateAgencyEmployeeValidator : AbstractValidator<UpdateAgencyEmployee>
{
    public UpdateAgencyEmployeeValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new AgencyEmployeeInputValidator());
    }
}

public sealed class UpdateAgencyEmployeeHandler(
    IAgencyEmployeeRepository repository,
    IAgencyRepository agencies,
    IResourceFunctionRepository functions,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateAgencyEmployee>
{
    public async Task<Result> Handle(UpdateAgencyEmployee command, CancellationToken cancellationToken)
    {
        var permission = AgencyEmployeeSupport.EnsurePermission(currentUser, AgencyEmployeePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var employee = await repository.GetByIdAsync(AgencyEmployeeId.From(command.Id), cancellationToken);
        if (employee is null)
        {
            return Result.Fail(AgencyEmployeeSupport.EmployeeNotFound(command.Id));
        }

        if (employee.Version != command.ExpectedVersion)
        {
            return Result.Fail(AgencyEmployeeSupport.ChangedByAnotherUser());
        }

        // «Aktiv» schaltet nur der Administrator.
        var activeDenied = AdministratorPermission.CheckActiveChange(currentUser, employee.IsActive, command.Data.IsActive);
        if (activeDenied is not null)
        {
            return Result.Fail(activeDenied);
        }

        var problem = await AgencyEmployeeSupport.CheckReferencesAsync(
            command.Data.AgencyId, command.Data.FunctionId, employee, agencies, functions, cancellationToken);
        if (problem is not null)
        {
            return Result.Fail(problem);
        }

        try
        {
            employee.Change(command.Data.ToDetails());

            repository.Update(employee);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Agenturmitarbeiter löschen (die Zeile bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteAgencyEmployee(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteAgencyEmployeeValidator : AbstractValidator<DeleteAgencyEmployee>
{
    public DeleteAgencyEmployeeValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteAgencyEmployeeHandler(
    IAgencyEmployeeRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteAgencyEmployee>
{
    public async Task<Result> Handle(DeleteAgencyEmployee command, CancellationToken cancellationToken)
    {
        var permission = AgencyEmployeeSupport.EnsurePermission(currentUser, AgencyEmployeePermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var employee = await repository.GetByIdAsync(AgencyEmployeeId.From(command.Id), cancellationToken);
        if (employee is null)
        {
            return Result.Fail(AgencyEmployeeSupport.EmployeeNotFound(command.Id));
        }

        if (employee.Version != command.ExpectedVersion)
        {
            return Result.Fail(AgencyEmployeeSupport.ChangedByAnotherUser());
        }

        // Die Zeiträume des Mitarbeiters bleiben als Historie stehen; ohne ihren Mitarbeiter liefert
        // sie keine Abfrage mehr. Einsätze der Einsatzplanung, die auf den Agenturmitarbeiter
        // verweisen, behalten ihren Verweis (wie im Altsystem). Sobald die Einsatzplanung gebaut
        // ist, gehört hier die Prüfung auf Verwendung hin.
        repository.Remove(employee);
        return Result.Ok();
    }
}
