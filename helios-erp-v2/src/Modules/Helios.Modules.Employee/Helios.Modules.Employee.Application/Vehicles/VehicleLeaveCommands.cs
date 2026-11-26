using FluentResults;
using FluentValidation;
using Helios.Modules.Employee.Domain.Vehicles;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Employee.Application.Vehicles;

// Ausfälle eines Fahrzeugs (Altsystem: Registerkarte «Verfügbarkeit», tblVehicleLeaveDetail).
// Sie gehören zur Pflege des Fahrzeugs und verlangen dessen Änderungsrecht.

// ---------------------------------------------------------------------------
// Ausfall erfassen: ein Tag oder ein Zeitraum (je Tag eine Zeile, wie im Altsystem)
// ---------------------------------------------------------------------------

/// <param name="DateTo">Letzter Tag des Zeitraums; ohne Angabe nur <paramref name="DateFrom"/>.</param>
/// <param name="TimeFrom">Beginn am Tag; zusammen mit <paramref name="TimeTo"/> leer für den ganzen Tag.</param>
public sealed record CreateVehicleLeaves(
    Guid VehicleId,
    int LeaveType,
    DateOnly DateFrom,
    DateOnly? DateTo,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo) : ICommand<IReadOnlyList<Guid>>;

public sealed class CreateVehicleLeavesValidator : AbstractValidator<CreateVehicleLeaves>
{
    public CreateVehicleLeavesValidator()
    {
        RuleFor(command => command.VehicleId).NotEmpty();
        RuleFor(command => command.LeaveType)
            .GreaterThan(0).WithMessage(VehicleSupport.LeaveTypeRequiredMessage);
        RuleFor(command => command.DateFrom)
            .NotEmpty().WithMessage(VehicleSupport.LeaveDateRequiredMessage);
        RuleFor(command => command.DateTo)
            .Must((command, dateTo) => dateTo is null || dateTo >= command.DateFrom)
            .WithMessage(VehicleSupport.LeaveRangeMessage);
    }
}

public sealed class CreateVehicleLeavesHandler(
    IVehicleRepository vehicles,
    IVehicleLeaveRepository leaves,
    ICurrentUser currentUser)
    : ICommandHandler<CreateVehicleLeaves, IReadOnlyList<Guid>>
{
    public async Task<Result<IReadOnlyList<Guid>>> Handle(CreateVehicleLeaves command, CancellationToken cancellationToken)
    {
        var permission = VehicleSupport.EnsurePermission(currentUser, VehiclePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var vehicleId = VehicleId.From(command.VehicleId);
        if (!await vehicles.ExistsAsync(vehicleId, cancellationToken))
        {
            return Result.Fail<IReadOnlyList<Guid>>(VehicleSupport.VehicleNotFound(command.VehicleId));
        }

        var last = command.DateTo ?? command.DateFrom;
        var days = last.DayNumber - command.DateFrom.DayNumber + 1;
        if (days < 1)
        {
            return Result.Fail<IReadOnlyList<Guid>>(VehicleSupport.Rule(
                "employee.vehicle_leave.range_invalid", VehicleSupport.LeaveRangeMessage));
        }

        if (days > VehicleSupport.LeaveRangeMaxDays)
        {
            return Result.Fail<IReadOnlyList<Guid>>(VehicleSupport.Rule(
                VehicleSupport.LeaveRangeTooLongRule,
                $"Ein Ausfall kann in einem Zug für höchstens {VehicleSupport.LeaveRangeMaxDays} Tage erfasst werden."));
        }

        try
        {
            // Erst alle Tage bilden, dann speichern: Bei einem Fehler entsteht keine Zeile.
            var created = Enumerable.Range(0, days)
                .Select(offset => VehicleLeave.Create(
                    VehicleLeaveId.New(),
                    vehicleId,
                    command.LeaveType,
                    command.DateFrom.AddDays(offset),
                    command.TimeFrom,
                    command.TimeTo))
                .ToList();

            foreach (var leave in created)
            {
                await leaves.AddAsync(leave, cancellationToken);
            }

            return Result.Ok<IReadOnlyList<Guid>>(created.Select(leave => leave.Id.Value).ToList());
        }
        catch (DomainException exception)
        {
            return Result.Fail<IReadOnlyList<Guid>>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Ausfall ändern
// ---------------------------------------------------------------------------

/// <param name="VehicleId">Das Fahrzeug, zu dem der Ausfall gehören muss.</param>
public sealed record UpdateVehicleLeave(
    Guid VehicleId,
    Guid Id,
    uint ExpectedVersion,
    int LeaveType,
    DateOnly Date,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo) : ICommand;

public sealed class UpdateVehicleLeaveValidator : AbstractValidator<UpdateVehicleLeave>
{
    public UpdateVehicleLeaveValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.LeaveType)
            .GreaterThan(0).WithMessage(VehicleSupport.LeaveTypeRequiredMessage);
        RuleFor(command => command.Date)
            .NotEmpty().WithMessage(VehicleSupport.LeaveDateRequiredMessage);
    }
}

public sealed class UpdateVehicleLeaveHandler(
    IVehicleLeaveRepository leaves,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateVehicleLeave>
{
    public async Task<Result> Handle(UpdateVehicleLeave command, CancellationToken cancellationToken)
    {
        var permission = VehicleSupport.EnsurePermission(currentUser, VehiclePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var leave = await leaves.GetByIdAsync(VehicleLeaveId.From(command.Id), cancellationToken);
        if (leave is null || leave.VehicleId.Value != command.VehicleId)
        {
            // Ein Ausfall eines anderen Fahrzeugs gilt als nicht vorhanden.
            return Result.Fail(VehicleSupport.LeaveNotFound(command.Id));
        }

        if (leave.Version != command.ExpectedVersion)
        {
            return Result.Fail(VehicleSupport.LeaveChangedByAnotherUser());
        }

        try
        {
            leave.Change(command.LeaveType, command.Date, command.TimeFrom, command.TimeTo);
            leaves.Update(leave);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Ausfall löschen (die Zeile bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

/// <param name="VehicleId">Das Fahrzeug, zu dem der Ausfall gehören muss.</param>
public sealed record DeleteVehicleLeave(Guid VehicleId, Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteVehicleLeaveValidator : AbstractValidator<DeleteVehicleLeave>
{
    public DeleteVehicleLeaveValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteVehicleLeaveHandler(
    IVehicleLeaveRepository leaves,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteVehicleLeave>
{
    public async Task<Result> Handle(DeleteVehicleLeave command, CancellationToken cancellationToken)
    {
        var permission = VehicleSupport.EnsurePermission(currentUser, VehiclePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var leave = await leaves.GetByIdAsync(VehicleLeaveId.From(command.Id), cancellationToken);
        if (leave is null || leave.VehicleId.Value != command.VehicleId)
        {
            // Ein Ausfall eines anderen Fahrzeugs gilt als nicht vorhanden.
            return Result.Fail(VehicleSupport.LeaveNotFound(command.Id));
        }

        if (leave.Version != command.ExpectedVersion)
        {
            return Result.Fail(VehicleSupport.LeaveChangedByAnotherUser());
        }

        leaves.Remove(leave);
        return Result.Ok();
    }
}
