using FluentResults;
using FluentValidation;
using Helios.Modules.Employee.Application.AgencyResources;
using Helios.Modules.Employee.Domain.AgencyEmployees;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Employee.Application.AgencyEmployees;

// Zeiträume eines Agenturmitarbeiters (Altsystem: Liste «Detail», tblTempResourceDetail).
// Sie gehören zur Pflege des Mitarbeiters und verlangen dessen Änderungsrecht. Bedient werden sie
// wie die Zeiträume des Agenturfahrzeugs: jeder Zeitraum einzeln, sofort gespeichert, mit eigener
// Versionsmarke; das Ende liegt nicht vor dem Beginn, und zwei Zeiträume desselben Mitarbeiters
// haben keinen Tag gemeinsam.

// ---------------------------------------------------------------------------
// Zeitraum erfassen (Altsystem: Menü Neu › Details)
// ---------------------------------------------------------------------------

/// <param name="AgencyEmployeeId">Der Agenturmitarbeiter, der zur Verfügung steht.</param>
/// <param name="DateTo">Letzter Tag, eingeschlossen.</param>
public sealed record CreateAgencyEmployeePeriod(Guid AgencyEmployeeId, DateOnly DateFrom, DateOnly DateTo) : ICommand<Guid>;

public sealed class CreateAgencyEmployeePeriodValidator : AbstractValidator<CreateAgencyEmployeePeriod>
{
    public CreateAgencyEmployeePeriodValidator()
    {
        RuleFor(command => command.AgencyEmployeeId).NotEmpty();
        RuleFor(command => command.DateFrom)
            .NotEmpty().WithMessage(AgencyResourcePeriodSupport.DateRequiredMessage);
        RuleFor(command => command.DateTo)
            .NotEmpty().WithMessage(AgencyResourcePeriodSupport.DateRequiredMessage)
            .GreaterThanOrEqualTo(command => command.DateFrom).WithMessage(AgencyResourcePeriodSupport.OrderMessage);
    }
}

public sealed class CreateAgencyEmployeePeriodHandler(
    IAgencyEmployeeRepository employees,
    IAgencyEmployeePeriodRepository periods,
    ICurrentUser currentUser)
    : ICommandHandler<CreateAgencyEmployeePeriod, Guid>
{
    public async Task<Result<Guid>> Handle(CreateAgencyEmployeePeriod command, CancellationToken cancellationToken)
    {
        var permission = AgencyEmployeeSupport.EnsurePermission(currentUser, AgencyEmployeePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var employeeId = AgencyEmployeeId.From(command.AgencyEmployeeId);
        if (!await employees.ExistsAsync(employeeId, cancellationToken))
        {
            return Result.Fail<Guid>(AgencyEmployeeSupport.EmployeeNotFound(command.AgencyEmployeeId));
        }

        var existing = await periods.ListForEmployeeAsync(employeeId, cancellationToken);
        var overlap = AgencyEmployeeSupport.FindOverlap(existing, command.DateFrom, command.DateTo, null);
        if (overlap is not null)
        {
            return Result.Fail<Guid>(overlap);
        }

        try
        {
            var period = AgencyEmployeePeriod.Create(AgencyEmployeePeriodId.New(), employeeId, command.DateFrom, command.DateTo);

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

/// <param name="AgencyEmployeeId">Der Agenturmitarbeiter, zu dem der Zeitraum gehören muss.</param>
public sealed record UpdateAgencyEmployeePeriod(
    Guid AgencyEmployeeId,
    Guid Id,
    uint ExpectedVersion,
    DateOnly DateFrom,
    DateOnly DateTo) : ICommand;

public sealed class UpdateAgencyEmployeePeriodValidator : AbstractValidator<UpdateAgencyEmployeePeriod>
{
    public UpdateAgencyEmployeePeriodValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.DateFrom)
            .NotEmpty().WithMessage(AgencyResourcePeriodSupport.DateRequiredMessage);
        RuleFor(command => command.DateTo)
            .NotEmpty().WithMessage(AgencyResourcePeriodSupport.DateRequiredMessage)
            .GreaterThanOrEqualTo(command => command.DateFrom).WithMessage(AgencyResourcePeriodSupport.OrderMessage);
    }
}

public sealed class UpdateAgencyEmployeePeriodHandler(
    IAgencyEmployeePeriodRepository periods,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateAgencyEmployeePeriod>
{
    public async Task<Result> Handle(UpdateAgencyEmployeePeriod command, CancellationToken cancellationToken)
    {
        var permission = AgencyEmployeeSupport.EnsurePermission(currentUser, AgencyEmployeePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var period = await periods.GetByIdAsync(AgencyEmployeePeriodId.From(command.Id), cancellationToken);
        if (period is null || period.AgencyEmployeeId.Value != command.AgencyEmployeeId)
        {
            // Ein Zeitraum eines anderen Mitarbeiters gilt als nicht vorhanden.
            return Result.Fail(AgencyResourcePeriodSupport.NotFound(command.Id));
        }

        if (period.Version != command.ExpectedVersion)
        {
            return Result.Fail(AgencyResourcePeriodSupport.ChangedByAnotherUser());
        }

        // Überschneidungen aus der Übernahme bleiben bestehen: Ein Zeitraum, mit dem sich dieser
        // schon vor der Änderung überschnitt, sperrt nicht.
        var existing = await periods.ListForEmployeeAsync(period.AgencyEmployeeId, cancellationToken);
        var overlap = AgencyEmployeeSupport.FindOverlap(existing, command.DateFrom, command.DateTo, period);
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

/// <param name="AgencyEmployeeId">Der Agenturmitarbeiter, zu dem der Zeitraum gehören muss.</param>
public sealed record DeleteAgencyEmployeePeriod(Guid AgencyEmployeeId, Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteAgencyEmployeePeriodValidator : AbstractValidator<DeleteAgencyEmployeePeriod>
{
    public DeleteAgencyEmployeePeriodValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteAgencyEmployeePeriodHandler(
    IAgencyEmployeePeriodRepository periods,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteAgencyEmployeePeriod>
{
    public async Task<Result> Handle(DeleteAgencyEmployeePeriod command, CancellationToken cancellationToken)
    {
        var permission = AgencyEmployeeSupport.EnsurePermission(currentUser, AgencyEmployeePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var period = await periods.GetByIdAsync(AgencyEmployeePeriodId.From(command.Id), cancellationToken);
        if (period is null || period.AgencyEmployeeId.Value != command.AgencyEmployeeId)
        {
            // Ein Zeitraum eines anderen Mitarbeiters gilt als nicht vorhanden.
            return Result.Fail(AgencyResourcePeriodSupport.NotFound(command.Id));
        }

        if (period.Version != command.ExpectedVersion)
        {
            return Result.Fail(AgencyResourcePeriodSupport.ChangedByAnotherUser());
        }

        periods.Remove(period);
        return Result.Ok();
    }
}
