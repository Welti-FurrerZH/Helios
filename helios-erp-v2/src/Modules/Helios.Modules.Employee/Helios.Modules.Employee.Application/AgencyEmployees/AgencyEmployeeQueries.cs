using FluentResults;
using Helios.Modules.Employee.Application.AgencyResources;
using Helios.Modules.Employee.Domain.Agencies;
using Helios.Modules.Employee.Domain.AgencyEmployees;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Employee.Application.AgencyEmployees;

/// <summary>
/// Die Agenturmitarbeiter des Mandanten für die Liste der Maske, auch die nicht aktiven, sortiert
/// nach Name (Altsystem: <c>usp_EMPL_InitTempResource</c> mit <c>@intResourceType = 1</c>).
/// </summary>
/// <param name="DepartmentId">
/// Nur Agenturmitarbeiter dieses Bereichs. Das Altsystem zeigte immer nur die des Bereichs des
/// Benutzers; ohne Angabe kommen hier die aller Bereiche, auch solche ohne Bereich.
/// </param>
public sealed record ListAgencyEmployees(Guid? DepartmentId = null) : IQuery<IReadOnlyList<AgencyEmployeeListItemDto>>;

public sealed class ListAgencyEmployeesHandler(
    IAgencyEmployeeRepository repository,
    IAgencyRepository agencies,
    ICurrentUser currentUser)
    : IQueryHandler<ListAgencyEmployees, IReadOnlyList<AgencyEmployeeListItemDto>>
{
    public async Task<Result<IReadOnlyList<AgencyEmployeeListItemDto>>> Handle(ListAgencyEmployees query, CancellationToken cancellationToken)
    {
        var permission = AgencyEmployeeSupport.EnsurePermission(currentUser, AgencyEmployeePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var employees = await repository.ListAsync(cancellationToken);
        var agencyNames = (await agencies.ListAsync(cancellationToken)).ToNames();

        IReadOnlyList<AgencyEmployeeListItemDto> result = employees
            .Where(employee => query.DepartmentId is null || employee.DepartmentId == query.DepartmentId)
            .InDisplayOrder()
            .Select(employee => employee.ToListItem(agencyNames))
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Ein Agenturmitarbeiter. Seine Zeiträume liefert <see cref="ListAgencyEmployeePeriods"/>.</summary>
public sealed record GetAgencyEmployee(Guid Id) : IQuery<AgencyEmployeeDto>;

public sealed class GetAgencyEmployeeHandler(
    IAgencyEmployeeRepository repository,
    IAgencyRepository agencies,
    ICurrentUser currentUser)
    : IQueryHandler<GetAgencyEmployee, AgencyEmployeeDto>
{
    public async Task<Result<AgencyEmployeeDto>> Handle(GetAgencyEmployee query, CancellationToken cancellationToken)
    {
        var permission = AgencyEmployeeSupport.EnsurePermission(currentUser, AgencyEmployeePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var employee = await repository.GetByIdAsync(AgencyEmployeeId.From(query.Id), cancellationToken);
        if (employee is null)
        {
            return Result.Fail<AgencyEmployeeDto>(AgencyEmployeeSupport.EmployeeNotFound(query.Id));
        }

        var agencyNames = new Dictionary<AgencyId, string>();
        if (employee.AgencyId is { } agencyId && await agencies.GetByIdAsync(agencyId, cancellationToken) is { } agency)
        {
            agencyNames[agencyId] = agency.Name;
        }

        return Result.Ok(employee.ToDto(agencyNames));
    }
}

/// <summary>Die Zeiträume eines Agenturmitarbeiters, der jüngste Beginn zuerst (Altsystem: <c>usp_EMPL_GetTempResourceDetail</c>).</summary>
public sealed record ListAgencyEmployeePeriods(Guid AgencyEmployeeId) : IQuery<IReadOnlyList<AgencyEmployeePeriodDto>>;

public sealed class ListAgencyEmployeePeriodsHandler(
    IAgencyEmployeeRepository employees,
    IAgencyEmployeePeriodRepository periods,
    ICurrentUser currentUser)
    : IQueryHandler<ListAgencyEmployeePeriods, IReadOnlyList<AgencyEmployeePeriodDto>>
{
    public async Task<Result<IReadOnlyList<AgencyEmployeePeriodDto>>> Handle(ListAgencyEmployeePeriods query, CancellationToken cancellationToken)
    {
        var permission = AgencyEmployeeSupport.EnsurePermission(currentUser, AgencyEmployeePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var employeeId = AgencyEmployeeId.From(query.AgencyEmployeeId);
        if (!await employees.ExistsAsync(employeeId, cancellationToken))
        {
            return Result.Fail<IReadOnlyList<AgencyEmployeePeriodDto>>(AgencyEmployeeSupport.EmployeeNotFound(query.AgencyEmployeeId));
        }

        var found = await periods.ListForEmployeeAsync(employeeId, cancellationToken);

        IReadOnlyList<AgencyEmployeePeriodDto> result = found
            .InDisplayOrder()
            .Select(period => period.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}

// Lesezugriff für andere Masken (Einsatzplanung, Agentur Bestellung, Nachkalkulation):
//
//   var options = await sender.Send(new ListAgencyEmployeeOptions(departmentId, agencyId, day), cancellationToken);
//
//   // Zeiträume aller Agenturmitarbeiter in einer Woche (Planungsübersicht):
//   var periods = await sender.Send(new ListAgencyEmployeePeriodsInRange(monday, sunday), cancellationToken);
//
// Im Altsystem lesen diese Masken tblTempResource direkt, ohne eigenes Recht auf die Maske
// «Agenturmitarbeiter». Die Abfrage verlangt deshalb nur eine Anmeldung.

/// <summary>Auswahlliste der Agenturmitarbeiter für andere Masken, sortiert nach Name.</summary>
/// <param name="DepartmentId">
/// Nur Agenturmitarbeiter dieses Bereichs (Altsystem: der disponierende Bereich,
/// <c>E.intCompDepID = @intCompDepID</c>). Ohne Angabe die aller Bereiche.
/// </param>
/// <param name="AgencyId">Nur die Mitarbeiter dieser Agentur (Maske «Agentur Bestellung»).</param>
/// <param name="AvailableOn">
/// Nur Mitarbeiter, die an diesem Tag zur Verfügung stehen: Der Tag liegt in einem ihrer Zeiträume
/// (Altsystem: <c>usp_ORDE_Scheduling</c>). Ohne Angabe zählt die Verfügbarkeit nicht.
/// </param>
/// <param name="IncludeInactive">
/// Auch nicht aktive Agenturmitarbeiter liefern, um einen bestehenden Einsatz zu beschriften. Für
/// neue Einsätze werden nur aktive angeboten.
/// </param>
public sealed record ListAgencyEmployeeOptions(
    Guid? DepartmentId = null,
    Guid? AgencyId = null,
    DateOnly? AvailableOn = null,
    bool IncludeInactive = false)
    : IQuery<IReadOnlyList<AgencyEmployeeOptionDto>>;

public sealed class ListAgencyEmployeeOptionsHandler(
    IAgencyEmployeeRepository repository,
    IAgencyRepository agencies,
    ICurrentUser currentUser)
    : IQueryHandler<ListAgencyEmployeeOptions, IReadOnlyList<AgencyEmployeeOptionDto>>
{
    public async Task<Result<IReadOnlyList<AgencyEmployeeOptionDto>>> Handle(ListAgencyEmployeeOptions query, CancellationToken cancellationToken)
    {
        var signedIn = AgencyEmployeeSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var employees = query.AvailableOn is { } day
            ? await repository.ListAvailableOnAsync(day, cancellationToken)
            : await repository.ListAsync(cancellationToken);
        var agencyNames = (await agencies.ListAsync(cancellationToken)).ToNames();

        IReadOnlyList<AgencyEmployeeOptionDto> result = employees
            .Where(employee => query.IncludeInactive || employee.IsActive)
            .Where(employee => query.DepartmentId is null || employee.DepartmentId == query.DepartmentId)
            .Where(employee => query.AgencyId is null || employee.AgencyId?.Value == query.AgencyId)
            .InDisplayOrder()
            .Select(employee => employee.ToOption(agencyNames))
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>
/// Zeiträume aller Agenturmitarbeiter, die mindestens einen Tag mit dem angegebenen Zeitraum
/// gemeinsam haben (beide Tage eingeschlossen), für die Einsatzplanung. Verlangt nur eine
/// Anmeldung. Der Zeitraum umfasst höchstens 400 Tage; ein längerer wird am Ende gekürzt.
/// Zeiträume gelöschter Mitarbeiter kommen nicht.
/// </summary>
public sealed record ListAgencyEmployeePeriodsInRange(DateOnly From, DateOnly To) : IQuery<IReadOnlyList<AgencyEmployeePeriodDto>>;

public sealed class ListAgencyEmployeePeriodsInRangeHandler(
    IAgencyEmployeeRepository employees,
    IAgencyEmployeePeriodRepository periods,
    ICurrentUser currentUser)
    : IQueryHandler<ListAgencyEmployeePeriodsInRange, IReadOnlyList<AgencyEmployeePeriodDto>>
{
    public async Task<Result<IReadOnlyList<AgencyEmployeePeriodDto>>> Handle(ListAgencyEmployeePeriodsInRange query, CancellationToken cancellationToken)
    {
        var signedIn = AgencyEmployeeSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        // Ein Zeitraum, der vor seinem Beginn endet, enthält keinen Tag.
        if (query.To < query.From)
        {
            return Result.Ok<IReadOnlyList<AgencyEmployeePeriodDto>>([]);
        }

        var last = query.From.DayNumber + AgencyResourcePeriodSupport.QueryMaxDays - 1 < query.To.DayNumber
            ? query.From.AddDays(AgencyResourcePeriodSupport.QueryMaxDays - 1)
            : query.To;

        var found = await periods.ListOverlappingAsync(query.From, last, cancellationToken);
        var existing = (await employees.ListAsync(cancellationToken)).Select(employee => employee.Id).ToHashSet();

        IReadOnlyList<AgencyEmployeePeriodDto> result = found
            .Where(period => existing.Contains(period.AgencyEmployeeId))
            .OrderBy(period => period.DateFrom)
            .ThenBy(period => period.DateTo)
            .ThenBy(period => period.Id.Value)
            .Select(period => period.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}
