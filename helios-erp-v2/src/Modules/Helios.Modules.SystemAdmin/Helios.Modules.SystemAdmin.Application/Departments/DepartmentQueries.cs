using FluentResults;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.SystemAdmin.Application.Departments;

// ---------------------------------------------------------------------------
// Abfragen der Maske «Bereich»
// ---------------------------------------------------------------------------

/// <summary>
/// Alle Bereiche der Firma mit Sparten und Standorten, sortiert nach Nummer und Name
/// (Altsystem: <c>usp_COMM_InitCompanyDepartment</c>, Reihenfolge <c>intDepNumber</c>).
/// </summary>
public sealed record ListDepartments : IQuery<IReadOnlyList<DepartmentDto>>;

public sealed class ListDepartmentsHandler(
    IDepartmentRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListDepartments, IReadOnlyList<DepartmentDto>>
{
    public async Task<Result<IReadOnlyList<DepartmentDto>>> Handle(ListDepartments query, CancellationToken cancellationToken)
    {
        var permission = DepartmentSupport.EnsurePermission(currentUser, DepartmentPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var departments = await repository.ListAsync(includeDeleted: false, cancellationToken);

        IReadOnlyList<DepartmentDto> result = departments
            .OrderBy(department => department.Number)
            .ThenBy(department => department.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(department => department.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}

// ---------------------------------------------------------------------------
// Abfragen für andere Masken
// ---------------------------------------------------------------------------

/// <summary>
/// Ein Bereich mit Texten, Sparten und Standorten (Altsystem: <c>usp_COMM_GetCompanyDepartment</c>
/// mit <c>@intCompDepID</c>).
/// </summary>
/// <remarks>
/// Die Abfrage setzt nur eine Anmeldung voraus, nicht das Leserecht der Maske «Bereich»: Wer
/// eine Offerte druckt, braucht Kopf, Fusszeile und Verzeichnisse seines Bereichs, ohne
/// Bereiche verwalten zu dürfen. Gelesen wird in der Firma der laufenden Anfrage; ein
/// gelöschter Bereich gilt als nicht vorhanden.
/// </remarks>
public sealed record GetDepartment(Guid Id) : IQuery<DepartmentDto>;

public sealed class GetDepartmentHandler(
    IDepartmentRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetDepartment, DepartmentDto>
{
    public async Task<Result<DepartmentDto>> Handle(GetDepartment query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<DepartmentDto>(new UnauthorizedError());
        }

        var department = await repository.GetByIdAsync(DepartmentId.From(query.Id), cancellationToken);
        return department is null
            ? Result.Fail<DepartmentDto>(DepartmentSupport.DepartmentNotFound(query.Id))
            : Result.Ok(department.ToDto());
    }
}

/// <summary>
/// Die Bereiche der Firma für die Auswahllisten anderer Masken, mit ihren Sparten und
/// Standorten, sortiert nach Nummer und Name (Altsystem: <c>usp_COMM_GetCompanyDepartment</c>
/// bzw. <c>usp_COMM_InitCompanyDepartment</c> ohne Einschränkung).
/// </summary>
/// <remarks>
/// Die Abfrage setzt nur eine Anmeldung voraus, nicht das Leserecht der Maske «Bereich».
/// </remarks>
/// <param name="IncludeDeleted">
/// Liefert auch gelöschte Bereiche, Sparten und Standorte, um einen alten Datensatz zu
/// beschriften. Für die Auswahl in einem Formular bleibt es bei <c>false</c>.
/// </param>
/// <param name="SchedulingOnly">
/// Nur Dispositionsbereiche (Altsystem: Parameter <c>@IsForScheduling = 1</c>).
/// </param>
public sealed record ListDepartmentOptions(bool IncludeDeleted = false, bool SchedulingOnly = false)
    : IQuery<IReadOnlyList<DepartmentOption>>;

public sealed class ListDepartmentOptionsHandler(
    IDepartmentRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListDepartmentOptions, IReadOnlyList<DepartmentOption>>
{
    public async Task<Result<IReadOnlyList<DepartmentOption>>> Handle(ListDepartmentOptions query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<DepartmentOption>>(new UnauthorizedError());
        }

        var departments = await repository.ListAsync(query.IncludeDeleted, cancellationToken);

        IReadOnlyList<DepartmentOption> result = departments
            .Where(department => !query.SchedulingOnly || department.IsSchedulingDepartment)
            .OrderBy(department => department.Number)
            .ThenBy(department => department.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(department => department.ToOption(query.IncludeDeleted))
            .ToList();

        return Result.Ok(result);
    }
}
