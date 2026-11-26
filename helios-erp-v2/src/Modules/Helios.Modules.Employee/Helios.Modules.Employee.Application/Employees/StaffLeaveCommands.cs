using FluentResults;
using FluentValidation;
using Helios.Modules.Employee.Domain.Employees;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Employee.Application.Employees;

// Absenzen eines Mitarbeiters (Altsystem: Registerkarte «Verfügbarkeit», tblEmployeeLeaveDetail).
// Sie gehören zur Pflege des Mitarbeiters und verlangen dessen Änderungsrecht.

// ---------------------------------------------------------------------------
// Absenz erfassen: ein Tag oder ein Zeitraum (je Tag eine Zeile, wie im Altsystem)
// ---------------------------------------------------------------------------

/// <param name="DateTo">Letzter Tag des Zeitraums; ohne Angabe nur <paramref name="DateFrom"/>.</param>
/// <param name="TimeFrom">Beginn am Tag; zusammen mit <paramref name="TimeTo"/> leer für den ganzen Tag.</param>
/// <param name="LeaveReason">
/// Grund der Absenz (Nummer des Typs 1024). Er gilt nur, wenn ein Administrator erfasst; sonst
/// entsteht die Absenz ohne Grund.
/// </param>
public sealed record CreateStaffLeaves(
    Guid StaffMemberId,
    DateOnly DateFrom,
    DateOnly? DateTo,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo,
    int? LeaveReason = null) : ICommand<IReadOnlyList<Guid>>;

public sealed class CreateStaffLeavesValidator : AbstractValidator<CreateStaffLeaves>
{
    public CreateStaffLeavesValidator()
    {
        RuleFor(command => command.StaffMemberId).NotEmpty();
        RuleFor(command => command.DateFrom)
            .NotEmpty().WithMessage(StaffMemberSupport.LeaveDateRequiredMessage);
        RuleFor(command => command.DateTo)
            .Must((command, dateTo) => dateTo is null || dateTo >= command.DateFrom)
            .WithMessage(StaffMemberSupport.LeaveRangeMessage);
    }
}

public sealed class CreateStaffLeavesHandler(
    IStaffMemberRepository members,
    IStaffLeaveRepository leaves,
    ICurrentUser currentUser)
    : ICommandHandler<CreateStaffLeaves, IReadOnlyList<Guid>>
{
    public async Task<Result<IReadOnlyList<Guid>>> Handle(CreateStaffLeaves command, CancellationToken cancellationToken)
    {
        var permission = StaffMemberSupport.EnsurePermission(currentUser, StaffMemberPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var staffMemberId = StaffMemberId.From(command.StaffMemberId);
        if (!await members.ExistsAsync(staffMemberId, cancellationToken))
        {
            return Result.Fail<IReadOnlyList<Guid>>(StaffMemberSupport.StaffMemberNotFound(command.StaffMemberId));
        }

        var last = command.DateTo ?? command.DateFrom;
        var days = last.DayNumber - command.DateFrom.DayNumber + 1;
        if (days < 1)
        {
            return Result.Fail<IReadOnlyList<Guid>>(StaffMemberSupport.Rule(
                "employee.staff_leave.range_invalid", StaffMemberSupport.LeaveRangeMessage));
        }

        if (days > StaffMemberSupport.LeaveRangeMaxDays)
        {
            return Result.Fail<IReadOnlyList<Guid>>(StaffMemberSupport.Rule(
                StaffMemberSupport.LeaveRangeTooLongRule,
                $"Eine Absenz kann in einem Zug für höchstens {StaffMemberSupport.LeaveRangeMaxDays} Tage erfasst werden."));
        }

        // Den Grund der Absenz erfasst nur ein Administrator; von allen anderen wird er nicht übernommen.
        var leaveReason = StaffMemberSupport.IsAdministrator(currentUser) ? command.LeaveReason : null;

        try
        {
            // Erst alle Tage bilden, dann speichern: Bei einem Fehler entsteht keine Zeile.
            var created = Enumerable.Range(0, days)
                .Select(offset => StaffLeave.Create(
                    StaffLeaveId.New(),
                    staffMemberId,
                    command.DateFrom.AddDays(offset),
                    command.TimeFrom,
                    command.TimeTo,
                    legacyId: null,
                    leaveReason: leaveReason))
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
// Absenz ändern
// ---------------------------------------------------------------------------

/// <param name="StaffMemberId">Der Mitarbeiter, zu dem die Absenz gehören muss.</param>
/// <param name="LeaveReason">
/// Grund der Absenz (Nummer des Typs 1024): ohne Angabe bleibt er unverändert, 0 entfernt ihn. Er
/// gilt nur, wenn ein Administrator ändert; sonst bleibt der Grund unverändert.
/// </param>
public sealed record UpdateStaffLeave(
    Guid StaffMemberId,
    Guid Id,
    uint ExpectedVersion,
    DateOnly Date,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo,
    int? LeaveReason = null) : ICommand;

public sealed class UpdateStaffLeaveValidator : AbstractValidator<UpdateStaffLeave>
{
    public UpdateStaffLeaveValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Date)
            .NotEmpty().WithMessage(StaffMemberSupport.LeaveDateRequiredMessage);
    }
}

public sealed class UpdateStaffLeaveHandler(
    IStaffLeaveRepository leaves,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateStaffLeave>
{
    public async Task<Result> Handle(UpdateStaffLeave command, CancellationToken cancellationToken)
    {
        var permission = StaffMemberSupport.EnsurePermission(currentUser, StaffMemberPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var leave = await leaves.GetByIdAsync(StaffLeaveId.From(command.Id), cancellationToken);
        if (leave is null || leave.StaffMemberId.Value != command.StaffMemberId)
        {
            // Eine Absenz eines anderen Mitarbeiters gilt als nicht vorhanden.
            return Result.Fail(StaffMemberSupport.LeaveNotFound(command.Id));
        }

        if (leave.Version != command.ExpectedVersion)
        {
            return Result.Fail(StaffMemberSupport.LeaveChangedByAnotherUser());
        }

        // Den Grund ändert nur ein Administrator und nur, wenn die Anfrage ihn nennt.
        var changesReason = command.LeaveReason is not null && StaffMemberSupport.IsAdministrator(currentUser);

        try
        {
            // Erst prüfen, dann zuweisen: Bei einem Fehler bleibt die Absenz unverändert.
            var leaveReason = changesReason ? StaffLeave.NormalizeReason(command.LeaveReason) : leave.LeaveReason;
            leave.Change(command.Date, command.TimeFrom, command.TimeTo);
            leave.ChangeReason(leaveReason);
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
// Absenz löschen (die Zeile bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

/// <param name="StaffMemberId">Der Mitarbeiter, zu dem die Absenz gehören muss.</param>
public sealed record DeleteStaffLeave(Guid StaffMemberId, Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteStaffLeaveValidator : AbstractValidator<DeleteStaffLeave>
{
    public DeleteStaffLeaveValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteStaffLeaveHandler(
    IStaffLeaveRepository leaves,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteStaffLeave>
{
    public async Task<Result> Handle(DeleteStaffLeave command, CancellationToken cancellationToken)
    {
        var permission = StaffMemberSupport.EnsurePermission(currentUser, StaffMemberPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var leave = await leaves.GetByIdAsync(StaffLeaveId.From(command.Id), cancellationToken);
        if (leave is null || leave.StaffMemberId.Value != command.StaffMemberId)
        {
            // Eine Absenz eines anderen Mitarbeiters gilt als nicht vorhanden.
            return Result.Fail(StaffMemberSupport.LeaveNotFound(command.Id));
        }

        if (leave.Version != command.ExpectedVersion)
        {
            return Result.Fail(StaffMemberSupport.LeaveChangedByAnotherUser());
        }

        leaves.Remove(leave);
        return Result.Ok();
    }
}
