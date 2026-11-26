using FluentResults;
using FluentValidation;
using Helios.Modules.Employee.Application.AgencyResources;
using Helios.Modules.Employee.Domain.Agencies;
using Helios.Modules.Employee.Domain.AgencyResources;
using Helios.Modules.Employee.Domain.AgencyVehicles;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Employee.Application.AgencyVehicles;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt das Agenturfahrzeug danach neu (GetAgencyVehicle) und erhält die gültige Marke.

/// <summary>Eingaben der Maske «Agenturfahrzeug», gemeinsam für Anlegen und Ändern.</summary>
/// <param name="Name">Bezeichnung des Fahrzeugs (Feld «Name»); Pflicht.</param>
/// <param name="AgencyId">Id der Agentur (Maske «Agentur Kontakt»); leer = keine.</param>
/// <param name="AgencyName">Freier Agenturname aus dem Altsystem; neu nur noch zur Beschriftung ohne Agentur.</param>
/// <param name="FunctionId">Fahrzeugtyp: Id einer Funktion der Art «Fahrzeugtyp»; leer = keiner.</param>
/// <param name="LicenseType">Verlangter Führerschein: Nummer eines Werts des Typs 1031; leer = keiner.</param>
/// <param name="IsActive">
/// «Aktiv»: Nur ein Administrator schaltet es. Beim Anlegen gilt für alle anderen der Vorgabewert
/// (aktiv); beim Ändern wird ein abweichender Wert von ihnen abgelehnt.
/// </param>
/// <param name="IsInternal">Kennzeichen «Agentur intern».</param>
/// <param name="DepartmentId">Id des Bereichs der Systemverwaltung; Pflicht.</param>
public sealed record AgencyVehicleInput(
    string Name,
    Guid? AgencyId,
    string? AgencyName,
    Guid? FunctionId,
    int? LicenseType,
    bool IsActive,
    bool IsInternal,
    Guid? DepartmentId);

public sealed class AgencyVehicleInputValidator : AbstractValidator<AgencyVehicleInput>
{
    public AgencyVehicleInputValidator()
    {
        // Das Altsystem speicherte ein Agenturfahrzeug ohne Namen; in der Einsatzplanung stand
        // dann nur die Nummer.
        RuleFor(input => input.Name)
            .NotEmpty().WithMessage(AgencyVehicleSupport.NameRequiredMessage)
            .MaximumLength(AgencyVehicle.NameMaxLength);
        RuleFor(input => input.AgencyName).MaximumLength(AgencyVehicle.AgencyNameMaxLength);
        RuleFor(input => input.AgencyId)
            .Must(id => id != Guid.Empty).WithMessage(AgencyVehicleSupport.AgencyInvalidMessage);
        RuleFor(input => input.FunctionId)
            .Must(id => id != Guid.Empty).WithMessage(AgencyVehicleSupport.FunctionInvalidMessage);
        RuleFor(input => input.LicenseType)
            .Must(type => type is null or > 0).WithMessage(AgencyVehicleSupport.LicenseTypeInvalidMessage);

        // Im Altsystem setzte die Maske den Bereich des Benutzers ein; ohne Bereich bietet die
        // Einsatzplanung das Fahrzeug keinem Bereich an.
        RuleFor(input => input.DepartmentId)
            .Must(id => id is { } value && value != Guid.Empty).WithMessage(AgencyVehicleSupport.DepartmentRequiredMessage);
    }
}

internal static class AgencyVehicleInputMapping
{
    public static AgencyVehicleDetails ToDetails(this AgencyVehicleInput input) =>
        new(
            input.Name,
            input.AgencyId,
            input.AgencyName,
            input.FunctionId,
            input.LicenseType,
            input.IsActive,
            input.IsInternal,
            input.DepartmentId);
}

// ---------------------------------------------------------------------------
// Agenturfahrzeug anlegen (Altsystem: Menü Neu › Fahrzeug, Speichern)
// ---------------------------------------------------------------------------

public sealed record CreateAgencyVehicle(AgencyVehicleInput Data) : ICommand<Guid>;

public sealed class CreateAgencyVehicleValidator : AbstractValidator<CreateAgencyVehicle>
{
    public CreateAgencyVehicleValidator()
    {
        RuleFor(command => command.Data)
            .NotNull().WithMessage(AgencyVehicleSupport.DataRequiredMessage)
            .SetValidator(new AgencyVehicleInputValidator());
    }
}

public sealed class CreateAgencyVehicleHandler(
    IAgencyVehicleRepository repository,
    IResourceFunctionRepository functions,
    IAgencyRepository agencies,
    IAgencyResourceNumberAllocator numbers,
    ICurrentUser currentUser)
    : ICommandHandler<CreateAgencyVehicle, Guid>
{
    public async Task<Result<Guid>> Handle(CreateAgencyVehicle command, CancellationToken cancellationToken)
    {
        var permission = AgencyVehicleSupport.EnsurePermission(currentUser, AgencyVehiclePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var problem = await AgencyVehicleSupport.CheckAsync(command.Data, null, functions, agencies, cancellationToken);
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

            // Die Nummer stammt aus der gemeinsamen Folge der Agenturmitarbeiter und Agenturfahrzeuge
            // (Altsystem: Trigger utr_EMPL_InsTempResource); zwei gleichzeitige Anlagen erhalten nie
            // dieselbe. Scheitert das Anlegen danach, bleibt die Nummer unbenutzt.
            var number = await numbers.NextAsync(cancellationToken);
            var vehicle = AgencyVehicle.Create(AgencyVehicleId.New(), number, details);

            await repository.AddAsync(vehicle, cancellationToken);
            return Result.Ok(vehicle.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Agenturfahrzeug ändern
// ---------------------------------------------------------------------------

public sealed record UpdateAgencyVehicle(Guid Id, uint ExpectedVersion, AgencyVehicleInput Data) : ICommand;

public sealed class UpdateAgencyVehicleValidator : AbstractValidator<UpdateAgencyVehicle>
{
    public UpdateAgencyVehicleValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Data)
            .NotNull().WithMessage(AgencyVehicleSupport.DataRequiredMessage)
            .SetValidator(new AgencyVehicleInputValidator());
    }
}

public sealed class UpdateAgencyVehicleHandler(
    IAgencyVehicleRepository repository,
    IResourceFunctionRepository functions,
    IAgencyRepository agencies,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateAgencyVehicle>
{
    public async Task<Result> Handle(UpdateAgencyVehicle command, CancellationToken cancellationToken)
    {
        var permission = AgencyVehicleSupport.EnsurePermission(currentUser, AgencyVehiclePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var vehicle = await repository.GetByIdAsync(AgencyVehicleId.From(command.Id), cancellationToken);
        if (vehicle is null)
        {
            return Result.Fail(AgencyVehicleSupport.VehicleNotFound(command.Id));
        }

        if (vehicle.Version != command.ExpectedVersion)
        {
            return Result.Fail(AgencyVehicleSupport.ChangedByAnotherUser());
        }

        // «Aktiv» schaltet nur der Administrator.
        var activeDenied = AdministratorPermission.CheckActiveChange(currentUser, vehicle.IsActive, command.Data.IsActive);
        if (activeDenied is not null)
        {
            return Result.Fail(activeDenied);
        }

        var problem = await AgencyVehicleSupport.CheckAsync(command.Data, vehicle, functions, agencies, cancellationToken);
        if (problem is not null)
        {
            return Result.Fail(problem);
        }

        try
        {
            vehicle.Change(command.Data.ToDetails());

            repository.Update(vehicle);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Agenturfahrzeug löschen (die Zeile bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteAgencyVehicle(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteAgencyVehicleValidator : AbstractValidator<DeleteAgencyVehicle>
{
    public DeleteAgencyVehicleValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteAgencyVehicleHandler(
    IAgencyVehicleRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteAgencyVehicle>
{
    public async Task<Result> Handle(DeleteAgencyVehicle command, CancellationToken cancellationToken)
    {
        var permission = AgencyVehicleSupport.EnsurePermission(currentUser, AgencyVehiclePermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var vehicle = await repository.GetByIdAsync(AgencyVehicleId.From(command.Id), cancellationToken);
        if (vehicle is null)
        {
            return Result.Fail(AgencyVehicleSupport.VehicleNotFound(command.Id));
        }

        if (vehicle.Version != command.ExpectedVersion)
        {
            return Result.Fail(AgencyVehicleSupport.ChangedByAnotherUser());
        }

        // Die Zeiträume des Fahrzeugs bleiben als Historie stehen; ohne ihr Fahrzeug liefert sie
        // keine Abfrage mehr. Einsätze, die auf das Fahrzeug verweisen, behalten ihren Verweis (wie
        // im Altsystem). Sobald die Einsatzplanung gebaut ist, gehört hier die Prüfung auf
        // Verwendung hin.
        repository.Remove(vehicle);
        return Result.Ok();
    }
}
