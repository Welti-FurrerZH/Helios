using FluentResults;
using FluentValidation;
using Helios.Modules.Employee.Application.AgencyResources;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Modules.Employee.Domain.Vehicles;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Employee.Application.Vehicles;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt das Fahrzeug danach neu (GetVehicle) und erhält die gültige Marke.

// Die Validatoren prüfen nur, was vor dem Handler feststehen muss. Längen und Wertebereiche
// prüft das Fahrzeug selbst (Vehicle.Change). Meldungen zu Angaben des Fahrzeugs tragen den
// Namen des Felds ohne den Vorsatz «Data.», damit die Maske sie dem Eingabefeld zuordnet.

// ---------------------------------------------------------------------------
// Fahrzeug anlegen (Altsystem: Menü Neu, Speichern)
// ---------------------------------------------------------------------------

public sealed record CreateVehicle(VehicleData Data) : ICommand<Guid>;

public sealed class CreateVehicleValidator : AbstractValidator<CreateVehicle>
{
    public CreateVehicleValidator()
    {
        RuleFor(command => command.Data).NotNull().WithMessage(VehicleSupport.DataRequiredMessage);

        When(command => command.Data is not null, () =>
        {
            // Das Altsystem speicherte ein Fahrzeug ohne Bezeichnung; in jeder Auswahlliste stand
            // dann nur die Nummer.
            RuleFor(command => command.Data.Description)
                .NotEmpty().WithMessage(VehicleSupport.DescriptionRequiredMessage)
                .MaximumLength(Vehicle.DescriptionMaxLength)
                .OverridePropertyName(nameof(VehicleData.Description));

            RuleFor(command => command.Data.VehicleNumber)
                .GreaterThanOrEqualTo(0).WithMessage(VehicleSupport.NumberNegativeMessage)
                .OverridePropertyName(nameof(VehicleData.VehicleNumber));
        });
    }
}

public sealed class CreateVehicleHandler(
    IVehicleRepository repository,
    IResourceFunctionRepository functions,
    ICurrentUser currentUser)
    : ICommandHandler<CreateVehicle, Guid>
{
    public async Task<Result<Guid>> Handle(CreateVehicle command, CancellationToken cancellationToken)
    {
        var permission = VehicleSupport.EnsurePermission(currentUser, VehiclePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var vehicles = await repository.ListAsync(cancellationToken);

        var problem = await VehicleSupport.CheckAsync(command.Data, null, vehicles, functions, cancellationToken);
        if (problem is not null)
        {
            return Result.Fail<Guid>(problem);
        }

        try
        {
            // «Aktiv» schaltet nur der Administrator; für alle anderen gilt beim Anlegen der Vorgabewert.
            var data = command.Data with
            {
                IsActive = AdministratorPermission.ActiveOnCreate(currentUser, command.Data.IsActive),
            };

            var vehicle = Vehicle.Create(VehicleId.New(), data);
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
// Fahrzeug ändern
// ---------------------------------------------------------------------------

public sealed record UpdateVehicle(Guid Id, uint ExpectedVersion, VehicleData Data) : ICommand;

public sealed class UpdateVehicleValidator : AbstractValidator<UpdateVehicle>
{
    public UpdateVehicleValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Data).NotNull().WithMessage(VehicleSupport.DataRequiredMessage);

        When(command => command.Data is not null, () =>
        {
            RuleFor(command => command.Data.Description)
                .NotEmpty().WithMessage(VehicleSupport.DescriptionRequiredMessage)
                .MaximumLength(Vehicle.DescriptionMaxLength)
                .OverridePropertyName(nameof(VehicleData.Description));

            RuleFor(command => command.Data.VehicleNumber)
                .GreaterThanOrEqualTo(0).WithMessage(VehicleSupport.NumberNegativeMessage)
                .OverridePropertyName(nameof(VehicleData.VehicleNumber));
        });
    }
}

public sealed class UpdateVehicleHandler(
    IVehicleRepository repository,
    IResourceFunctionRepository functions,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateVehicle>
{
    public async Task<Result> Handle(UpdateVehicle command, CancellationToken cancellationToken)
    {
        var permission = VehicleSupport.EnsurePermission(currentUser, VehiclePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var vehicle = await repository.GetByIdAsync(VehicleId.From(command.Id), cancellationToken);
        if (vehicle is null)
        {
            return Result.Fail(VehicleSupport.VehicleNotFound(command.Id));
        }

        if (vehicle.Version != command.ExpectedVersion)
        {
            return Result.Fail(VehicleSupport.ChangedByAnotherUser());
        }

        // «Aktiv» schaltet nur der Administrator.
        var activeDenied = AdministratorPermission.CheckActiveChange(currentUser, vehicle.IsActive, command.Data.IsActive);
        if (activeDenied is not null)
        {
            return Result.Fail(activeDenied);
        }

        var vehicles = await repository.ListAsync(cancellationToken);

        var problem = await VehicleSupport.CheckAsync(command.Data, vehicle, vehicles, functions, cancellationToken);
        if (problem is not null)
        {
            return Result.Fail(problem);
        }

        try
        {
            vehicle.Change(command.Data);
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
// Fahrzeug löschen (die Zeile bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteVehicle(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteVehicleValidator : AbstractValidator<DeleteVehicle>
{
    public DeleteVehicleValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteVehicleHandler(
    IVehicleRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteVehicle>
{
    public async Task<Result> Handle(DeleteVehicle command, CancellationToken cancellationToken)
    {
        var permission = VehicleSupport.EnsurePermission(currentUser, VehiclePermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var vehicle = await repository.GetByIdAsync(VehicleId.From(command.Id), cancellationToken);
        if (vehicle is null)
        {
            return Result.Fail(VehicleSupport.VehicleNotFound(command.Id));
        }

        if (vehicle.Version != command.ExpectedVersion)
        {
            return Result.Fail(VehicleSupport.ChangedByAnotherUser());
        }

        // Das Altsystem löschte ohne Prüfung; der Standard-Anhänger anderer Fahrzeuge zeigte dann ins Leere.
        var vehicles = await repository.ListAsync(cancellationToken);
        if (VehicleSupport.CountUsesAsTrailer(vehicles, vehicle.Id) > 0)
        {
            return Result.Fail(VehicleSupport.Rule(
                VehicleSupport.UsedAsTrailerRule,
                "Das Fahrzeug ist bei anderen Fahrzeugen als Standard-Anhänger eingetragen und kann deshalb nicht gelöscht werden."));
        }

        // Hinweis: Einsätze und Aufträge, die auf das Fahrzeug verweisen, behalten ihren Verweis
        // (wie im Altsystem). Sobald Einsatzplanung und Auftrag gebaut sind, gehört hier die
        // Prüfung auf Verwendung hin. Die Ausfälle des Fahrzeugs bleiben als Historie erhalten.
        repository.Remove(vehicle);
        return Result.Ok();
    }
}
