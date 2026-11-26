using FluentResults;
using Helios.Modules.Employee.Domain.Employees;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Employee.Application.Employees;

/// <summary>
/// Alle Mitarbeiter des Mandanten, auch die nicht aktiven, nach Name (Altsystem:
/// <c>usp_EMPL_InitEmployee</c>).
/// </summary>
/// <remarks>
/// Das Altsystem zeigte nur die Mitarbeiter des Bereichs, in dem der Benutzer gerade arbeitet. Hier
/// erscheinen alle; die Maske filtert nach Bereich.
/// </remarks>
public sealed record ListStaffMembers : IQuery<IReadOnlyList<StaffMemberDto>>;

public sealed class ListStaffMembersHandler(
    IStaffMemberRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListStaffMembers, IReadOnlyList<StaffMemberDto>>
{
    public async Task<Result<IReadOnlyList<StaffMemberDto>>> Handle(ListStaffMembers query, CancellationToken cancellationToken)
    {
        var permission = StaffMemberSupport.EnsurePermission(currentUser, StaffMemberPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var members = await repository.ListAsync(cancellationToken);

        // Heikle Angaben verlassen den Server nur für Administratoren.
        var includeSensitive = StaffMemberSupport.IsAdministrator(currentUser);

        IReadOnlyList<StaffMemberDto> result = members
            .InDisplayOrder()
            .Select(member => member.ToDto(includeSensitive))
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Ein Mitarbeiter.</summary>
public sealed record GetStaffMember(Guid Id) : IQuery<StaffMemberDto>;

public sealed class GetStaffMemberHandler(
    IStaffMemberRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetStaffMember, StaffMemberDto>
{
    public async Task<Result<StaffMemberDto>> Handle(GetStaffMember query, CancellationToken cancellationToken)
    {
        var permission = StaffMemberSupport.EnsurePermission(currentUser, StaffMemberPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var member = await repository.GetByIdAsync(StaffMemberId.From(query.Id), cancellationToken);
        return member is null
            ? Result.Fail<StaffMemberDto>(StaffMemberSupport.StaffMemberNotFound(query.Id))
            : Result.Ok(member.ToDto(includeSensitive: StaffMemberSupport.IsAdministrator(currentUser)));
    }
}

/// <summary>
/// Auswahlliste der Mitarbeiter für andere Masken (Fahrzeug, Einsatzplanung, Auftrag, Rückmeldung).
/// Verlangt nur eine Anmeldung, kein Recht auf die Maske «Mitarbeiter». Sie enthält keine heiklen
/// Angaben (Führungszeugnis, Lohnart, Feriensaldo, Grund einer Absenz), auch nicht für Administratoren.
/// </summary>
/// <param name="IncludeInactive">
/// Auch nicht aktive Mitarbeiter liefern, um eine bestehende Zuordnung zu beschriften. Für neue
/// Zuordnungen werden nur aktive angeboten (Altsystem: <c>IsActive = 1</c> in
/// <c>usp_EMPL_GetEmployeeAvailable</c>).
/// </param>
/// <param name="DepartmentId">Nur Mitarbeiter dieses Bereichs. Ohne Angabe alle Bereiche.</param>
/// <param name="FunctionId">Nur Mitarbeiter mit dieser Funktion, Fähigkeit oder Beurteilung. Ohne Angabe alle.</param>
/// <param name="EmployeeType">Nur Mitarbeiter dieser Art (Nummer des Typs 1012). Ohne Angabe alle.</param>
public sealed record ListStaffMemberOptions(
    bool IncludeInactive = false,
    Guid? DepartmentId = null,
    Guid? FunctionId = null,
    int? EmployeeType = null) : IQuery<IReadOnlyList<StaffMemberOptionDto>>;

public sealed class ListStaffMemberOptionsHandler(
    IStaffMemberRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListStaffMemberOptions, IReadOnlyList<StaffMemberOptionDto>>
{
    public async Task<Result<IReadOnlyList<StaffMemberOptionDto>>> Handle(ListStaffMemberOptions query, CancellationToken cancellationToken)
    {
        var signedIn = StaffMemberSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var members = await repository.ListAsync(cancellationToken);

        IReadOnlyList<StaffMemberOptionDto> result = members
            .Where(member => query.IncludeInactive || member.IsActive)
            .Where(member => query.DepartmentId is null || member.DepartmentId == query.DepartmentId)
            .Where(member => query.FunctionId is null
                || member.Qualifications.Any(qualification => qualification.FunctionId.Value == query.FunctionId))
            .Where(member => query.EmployeeType is null || member.EmployeeType == query.EmployeeType)
            .InDisplayOrder()
            .Select(member => member.ToOption())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>
/// Absenzen eines Mitarbeiters im Zeitraum, beide Tage eingeschlossen (Altsystem:
/// <c>usp_EMPL_GetEmployeeLeaveDetail</c>, erste Ergebnismenge).
/// </summary>
public sealed record ListStaffLeaves(Guid StaffMemberId, DateOnly From, DateOnly To) : IQuery<IReadOnlyList<StaffLeaveDto>>;

public sealed class ListStaffLeavesHandler(
    IStaffMemberRepository members,
    IStaffLeaveRepository leaves,
    ICurrentUser currentUser)
    : IQueryHandler<ListStaffLeaves, IReadOnlyList<StaffLeaveDto>>
{
    public async Task<Result<IReadOnlyList<StaffLeaveDto>>> Handle(ListStaffLeaves query, CancellationToken cancellationToken)
    {
        var permission = StaffMemberSupport.EnsurePermission(currentUser, StaffMemberPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var staffMemberId = StaffMemberId.From(query.StaffMemberId);
        if (!await members.ExistsAsync(staffMemberId, cancellationToken))
        {
            return Result.Fail<IReadOnlyList<StaffLeaveDto>>(StaffMemberSupport.StaffMemberNotFound(query.StaffMemberId));
        }

        // Ein Zeitraum, der vor seinem Beginn endet, enthält keinen Tag.
        IReadOnlyList<StaffLeave> found = [];
        if (query.To >= query.From)
        {
            found = await leaves.ListForStaffMemberAsync(staffMemberId, query.From, query.To, cancellationToken);
        }

        // Den Grund der Absenz erhält nur ein Administrator.
        var includeReason = StaffMemberSupport.IsAdministrator(currentUser);

        IReadOnlyList<StaffLeaveDto> result = found
            .InDisplayOrder()
            .Select(leave => leave.ToDto(includeReason))
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>
/// Absenzen aller Mitarbeiter im Zeitraum, beide Tage eingeschlossen, für Einsatzplanung und
/// Dashboard. Verlangt nur eine Anmeldung. Der Zeitraum umfasst höchstens 400 Tage; ein längerer
/// wird am Ende gekürzt. Geliefert wird nur, wer wann fehlt; den Grund (<c>LeaveReason</c>) erhält
/// allein ein Administrator, für alle anderen ist er <c>null</c>.
/// </summary>
public sealed record ListStaffLeavesInRange(DateOnly From, DateOnly To) : IQuery<IReadOnlyList<StaffLeaveDto>>;

public sealed class ListStaffLeavesInRangeHandler(
    IStaffLeaveRepository leaves,
    ICurrentUser currentUser)
    : IQueryHandler<ListStaffLeavesInRange, IReadOnlyList<StaffLeaveDto>>
{
    public async Task<Result<IReadOnlyList<StaffLeaveDto>>> Handle(ListStaffLeavesInRange query, CancellationToken cancellationToken)
    {
        var signedIn = StaffMemberSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        if (query.To < query.From)
        {
            return Result.Ok<IReadOnlyList<StaffLeaveDto>>([]);
        }

        var last = query.From.DayNumber + StaffMemberSupport.LeaveQueryMaxDays - 1 < query.To.DayNumber
            ? query.From.AddDays(StaffMemberSupport.LeaveQueryMaxDays - 1)
            : query.To;

        var found = await leaves.ListInRangeAsync(query.From, last, cancellationToken);

        // Den Grund der Absenz erhält nur ein Administrator.
        var includeReason = StaffMemberSupport.IsAdministrator(currentUser);

        IReadOnlyList<StaffLeaveDto> result = found
            .InDisplayOrder()
            .Select(leave => leave.ToDto(includeReason))
            .ToList();

        return Result.Ok(result);
    }
}
