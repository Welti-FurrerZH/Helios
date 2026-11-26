using FluentResults;
using FluentValidation;
using Helios.Modules.Employee.Domain.AgencyVehicles;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Employee.Application.AgencyVehicles;

// Zeiträume eines Agenturfahrzeugs (Altsystem: Liste «Detail», tblTempResourceDetail).
// Sie gehören zur Pflege des Fahrzeugs und verlangen dessen Änderungsrecht.

// ---------------------------------------------------------------------------
// Zeitraum erfassen (Altsystem: Menü Neu › Details)
// ---------------------------------------------------------------------------

/// <param name="AgencyVehicleId">Das Agenturfahrzeug, das zur Verfügung steht.</param>
/// <param name="DateTo">Letzter Tag, eingeschlossen.</param>
public sealed record CreateAgencyVehiclePeriod(Guid AgencyVehicleId, DateOnly DateFrom, DateOnly DateTo) : ICommand<Guid>;

public sealed class CreateAgencyVehiclePeriodValidator : AbstractValidator<CreateAgencyVehiclePeriod>
{
    public CreateAgencyVehiclePeriodValidator()
    {
        RuleFor(command => command.AgencyVehicleId).NotEmpty();
        RuleFor(command => command.DateFrom)
            .NotEmpty().WithMessage(AgencyVehicleSupport.PeriodDateRequiredMessage);
        RuleFor(command => command.DateTo)
            .NotEmpty().WithMessage(AgencyVehicleSupport.PeriodDateRequiredMessage)
            .GreaterThanOrEqualTo(command => command.DateFrom).WithMessage(AgencyVehicleSupport.PeriodOrderMessage);
    }
}

public sealed class CreateAgencyVehiclePeriodHandler(
    IAgencyVehicleRepository vehicles,
    IAgencyVehiclePeriodRepository periods,
    ICurrentUser currentUser)
    : ICommandHandler<CreateAgencyVehiclePeriod, Guid>
{
    public async Task<Result<Guid>> Handle(CreateAgencyVehiclePeriod command, CancellationToken cancellationToken)
    {
        var permission = AgencyVehicleSupport.EnsurePermission(currentUser, AgencyVehiclePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var vehicleId = AgencyVehicleId.From(command.AgencyVehicleId);
        if (!await vehicles.ExistsAsync(vehicleId, cancellationToken))
        {
            return Result.Fail<Guid>(AgencyVehicleSupport.VehicleNotFound(command.AgencyVehicleId));
        }

        var existing = await periods.ListForVehicleAsync(vehicleId, cancellationToken);
        var overlap = AgencyVehicleSupport.FindOverlap(existing, command.DateFrom, command.DateTo, null);
        if (overlap is not null)
        {
            return Result.Fail<Guid>(overlap);
        }

        try
        {
            var period = AgencyVehiclePeriod.Create(AgencyVehiclePeriodId.New(), vehicleId, command.DateFrom, command.DateTo);

            await periods.AddAsync(period, cancellationToken);
            return Result.Ok(period.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Zeitraum ändern
// ---------------------------------------------------------------------------

/// <param name="AgencyVehicleId">Das Agenturfahrzeug, zu dem der Zeitraum gehören muss.</param>
public sealed record UpdateAgencyVehiclePeriod(
    Guid AgencyVehicleId,
    Guid Id,
    uint ExpectedVersion,
    DateOnly DateFrom,
    DateOnly DateTo) : ICommand;

public sealed class UpdateAgencyVehiclePeriodValidator : AbstractValidator<UpdateAgencyVehiclePeriod>
{
    public UpdateAgencyVehiclePeriodValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.DateFrom)
            .NotEmpty().WithMessage(AgencyVehicleSupport.PeriodDateRequiredMessage);
        RuleFor(command => command.DateTo)
            .NotEmpty().WithMessage(AgencyVehicleSupport.PeriodDateRequiredMessage)
            .GreaterThanOrEqualTo(command => command.DateFrom).WithMessage(AgencyVehicleSupport.PeriodOrderMessage);
    }
}

public sealed class UpdateAgencyVehiclePeriodHandler(
    IAgencyVehiclePeriodRepository periods,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateAgencyVehiclePeriod>
{
    public async Task<Result> Handle(UpdateAgencyVehiclePeriod command, CancellationToken cancellationToken)
    {
        var permission = AgencyVehicleSupport.EnsurePermission(currentUser, AgencyVehiclePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var period = await periods.GetByIdAsync(AgencyVehiclePeriodId.From(command.Id), cancellationToken);
        if (period is null || period.AgencyVehicleId.Value != command.AgencyVehicleId)
        {
            // Ein Zeitraum eines anderen Fahrzeugs gilt als nicht vorhanden.
            return Result.Fail(AgencyVehicleSupport.PeriodNotFound(command.Id));
        }

        if (period.Version != command.ExpectedVersion)
        {
            return Result.Fail(AgencyVehicleSupport.PeriodChangedByAnotherUser());
        }

        var existing = await periods.ListForVehicleAsync(period.AgencyVehicleId, cancellationToken);
        var overlap = AgencyVehicleSupport.FindOverlap(existing, command.DateFrom, command.DateTo, period);
        if (overlap is not null)
        {
            return Result.Fail(overlap);
        }

        try
        {
            period.Change(command.DateFrom, command.DateTo);
            periods.Update(period);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Zeitraum löschen (die Zeile bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

/// <param name="AgencyVehicleId">Das Agenturfahrzeug, zu dem der Zeitraum gehören muss.</param>
public sealed record DeleteAgencyVehiclePeriod(Guid AgencyVehicleId, Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteAgencyVehiclePeriodValidator : AbstractValidator<DeleteAgencyVehiclePeriod>
{
    public DeleteAgencyVehiclePeriodValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteAgencyVehiclePeriodHandler(
    IAgencyVehiclePeriodRepository periods,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteAgencyVehiclePeriod>
{
    public async Task<Result> Handle(DeleteAgencyVehiclePeriod command, CancellationToken cancellationToken)
    {
        var permission = AgencyVehicleSupport.EnsurePermission(currentUser, AgencyVehiclePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var period = await periods.GetByIdAsync(AgencyVehiclePeriodId.From(command.Id), cancellationToken);
        if (period is null || period.AgencyVehicleId.Value != command.AgencyVehicleId)
        {
            // Ein Zeitraum eines anderen Fahrzeugs gilt als nicht vorhanden.
            return Result.Fail(AgencyVehicleSupport.PeriodNotFound(command.Id));
        }

        if (period.Version != command.ExpectedVersion)
        {
            return Result.Fail(AgencyVehicleSupport.PeriodChangedByAnotherUser());
        }

        periods.Remove(period);
        return Result.Ok();
    }
}
