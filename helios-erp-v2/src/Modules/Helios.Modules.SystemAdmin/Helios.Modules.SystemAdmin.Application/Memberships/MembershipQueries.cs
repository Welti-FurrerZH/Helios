using FluentResults;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.SystemAdmin.Application.Memberships;

/// <summary>
/// Alle Firmenbenutzer der eigenen Firma, sortiert nach Rolle und Anmeldename
/// (Altsystem: <c>usp_COMM_GetUserCompany</c>, <c>ORDER BY strRoleName, strUserName</c>).
/// </summary>
public sealed record ListMemberships : IQuery<IReadOnlyList<MembershipDto>>;

public sealed class ListMembershipsHandler(
    IMembershipAdminRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListMemberships, IReadOnlyList<MembershipDto>>
{
    public async Task<Result<IReadOnlyList<MembershipDto>>> Handle(ListMemberships query, CancellationToken cancellationToken)
    {
        var permission = MembershipSupport.EnsurePermission(currentUser, SystemAdminPermissions.Memberships.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var rows = await repository.ListAsync(cancellationToken);

        IReadOnlyList<MembershipDto> result = rows
            .OrderBy(row => row.RoleName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.UserName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.Id.Value)
            .Select(row => row.ToDto(currentUser.Id))
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Ein Firmenbenutzer der eigenen Firma.</summary>
public sealed record GetMembership(Guid Id) : IQuery<MembershipDto>;

public sealed class GetMembershipHandler(
    IMembershipAdminRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetMembership, MembershipDto>
{
    public async Task<Result<MembershipDto>> Handle(GetMembership query, CancellationToken cancellationToken)
    {
        var permission = MembershipSupport.EnsurePermission(currentUser, SystemAdminPermissions.Memberships.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var row = await repository.FindRowAsync(MembershipId.From(query.Id), cancellationToken);
        return row is null
            ? Result.Fail<MembershipDto>(MembershipSupport.MembershipNotFound(query.Id))
            : Result.Ok(row.ToDto(currentUser.Id));
    }
}

/// <summary>
/// Auswahllisten des Formulars: die Rollen der Firma und die Benutzer, die sich zuordnen
/// lassen (Altsystem: <c>usp_COMM_GetRole</c> und <c>usp_COMM_GetUser</c>; dort standen alle
/// Benutzer zur Auswahl).
/// </summary>
public sealed record GetMembershipLookups : IQuery<MembershipLookupsDto>;

public sealed class GetMembershipLookupsHandler(
    IMembershipAdminRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetMembershipLookups, MembershipLookupsDto>
{
    public async Task<Result<MembershipLookupsDto>> Handle(GetMembershipLookups query, CancellationToken cancellationToken)
    {
        var permission = MembershipSupport.EnsurePermission(currentUser, SystemAdminPermissions.Memberships.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var roles = await repository.ListRolesAsync(cancellationToken);

        // Benutzer stehen über den Firmen. Die Namen der noch nicht zugeordneten sieht nur,
        // wer auch zuordnen darf.
        IReadOnlyList<AssignableUserRow> users = currentUser.HasPermission(SystemAdminPermissions.Memberships.Edit)
            ? await repository.ListAssignableUsersAsync(cancellationToken)
            : [];

        return Result.Ok(new MembershipLookupsDto(
            users
                .OrderBy(user => user.UserName, StringComparer.CurrentCultureIgnoreCase)
                .Select(user => user.ToDto())
                .ToList(),
            roles
                .OrderBy(role => role.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(role => new RoleOptionDto(role.Id.Value, role.Name))
                .ToList()));
    }
}
