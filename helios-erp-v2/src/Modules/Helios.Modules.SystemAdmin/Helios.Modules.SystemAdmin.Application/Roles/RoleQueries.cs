using FluentResults;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.SystemAdmin.Application.Roles;

/// <summary>
/// Alle Rollen der Firma mit der Anzahl ihrer Benutzer, sortiert nach Name
/// (Altsystem: <c>usp_COMM_GetRole</c>).
/// </summary>
public sealed record ListRoles : IQuery<IReadOnlyList<RoleDto>>;

public sealed class ListRolesHandler(
    IRoleAdminRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListRoles, IReadOnlyList<RoleDto>>
{
    public async Task<Result<IReadOnlyList<RoleDto>>> Handle(ListRoles query, CancellationToken cancellationToken)
    {
        var permission = RoleSupport.EnsurePermission(currentUser, SystemAdminPermissions.Roles.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var roles = await repository.ListAsync(cancellationToken);

        IReadOnlyList<RoleDto> result = roles
            .OrderBy(role => role.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(role => role.Id.Value)
            .Select(role => role.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Eine Rolle der Firma mit der Anzahl ihrer Benutzer.</summary>
public sealed record GetRole(Guid Id) : IQuery<RoleDto>;

public sealed class GetRoleHandler(
    IRoleAdminRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetRole, RoleDto>
{
    public async Task<Result<RoleDto>> Handle(GetRole query, CancellationToken cancellationToken)
    {
        var permission = RoleSupport.EnsurePermission(currentUser, SystemAdminPermissions.Roles.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var role = await repository.GetByIdAsync(RoleId.From(query.Id), cancellationToken);
        if (role is null)
        {
            return Result.Fail<RoleDto>(RoleSupport.RoleNotFound(query.Id));
        }

        var memberCount = await repository.CountMembersAsync(role.Id, cancellationToken);
        return Result.Ok(role.ToDto(memberCount));
    }
}
