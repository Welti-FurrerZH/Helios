using FluentResults;
using Helios.Modules.Customer.Domain.Groups;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Customer.Application.Groups;

// ---------------------------------------------------------------------------
// Abfragen der Maske «Kundengruppe» (brauchen das Leserecht der Maske)
// ---------------------------------------------------------------------------

/// <summary>
/// Alle Kundengruppen des Mandanten, sortiert nach Priorität und Name
/// (Altsystem: <c>usp_CUST_GetCustomerGroup</c>).
/// </summary>
public sealed record ListCustomerGroups : IQuery<IReadOnlyList<CustomerGroupDto>>;

public sealed class ListCustomerGroupsHandler(
    ICustomerGroupRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListCustomerGroups, IReadOnlyList<CustomerGroupDto>>
{
    public async Task<Result<IReadOnlyList<CustomerGroupDto>>> Handle(ListCustomerGroups query, CancellationToken cancellationToken)
    {
        var permission = CustomerGroupSupport.EnsurePermission(currentUser, CustomerGroupPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var groups = await repository.ListAsync(cancellationToken);

        IReadOnlyList<CustomerGroupDto> result = groups.InListOrder().Select(group => group.ToDto()).ToList();
        return Result.Ok(result);
    }
}

/// <summary>Eine Kundengruppe.</summary>
public sealed record GetCustomerGroup(Guid Id) : IQuery<CustomerGroupDto>;

public sealed class GetCustomerGroupHandler(
    ICustomerGroupRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetCustomerGroup, CustomerGroupDto>
{
    public async Task<Result<CustomerGroupDto>> Handle(GetCustomerGroup query, CancellationToken cancellationToken)
    {
        var permission = CustomerGroupSupport.EnsurePermission(currentUser, CustomerGroupPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var group = await repository.GetByIdAsync(CustomerGroupId.From(query.Id), cancellationToken);
        return group is null
            ? Result.Fail<CustomerGroupDto>(CustomerGroupSupport.GroupNotFound(query.Id))
            : Result.Ok(group.ToDto());
    }
}

// ---------------------------------------------------------------------------
// Kundengruppen für andere Masken (Auswahllisten)
// ---------------------------------------------------------------------------

/// <summary>
/// Die Kundengruppen für die Auswahllisten anderer Masken (Altsystem: <c>usp_CUST_GetCustomerGroup</c>
/// in den Contexts «Customer» und «EmployeeTeam»), sortiert nach Priorität und Name.
/// </summary>
/// <remarks>
/// Die Abfrage setzt nur eine Anmeldung voraus, nicht das Leserecht der Maske «Kundengruppe»:
/// wer Kunden bearbeitet, muss die Gruppen sehen, ohne sie verwalten zu dürfen.
/// </remarks>
/// <param name="DepartmentId">
/// Nur Gruppen dieses Bereichs (Altsystem: Parameter <c>@intCompDepID</c>); ohne Angabe alle Gruppen.
/// </param>
public sealed record ListCustomerGroupOptions(Guid? DepartmentId = null) : IQuery<IReadOnlyList<CustomerGroupOptionDto>>;

public sealed class ListCustomerGroupOptionsHandler(
    ICustomerGroupRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListCustomerGroupOptions, IReadOnlyList<CustomerGroupOptionDto>>
{
    public async Task<Result<IReadOnlyList<CustomerGroupOptionDto>>> Handle(ListCustomerGroupOptions query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<CustomerGroupOptionDto>>(new UnauthorizedError());
        }

        var groups = await repository.ListAsync(cancellationToken);

        IReadOnlyList<CustomerGroupOptionDto> result = groups
            .Where(group => query.DepartmentId is null || group.DepartmentId == query.DepartmentId)
            .InListOrder()
            .Select(group => group.ToOption())
            .ToList();

        return Result.Ok(result);
    }
}
