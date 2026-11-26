using FluentResults;
using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.SystemAdmin.Application.Access;

/// <summary>
/// Rechte aller Rollen der Firma auf allen Masken des Menükatalogs
/// (Altsystem: <c>usp_COMM_GetRole</c>, <c>xsp_SYST_GetContextList</c> und <c>xsp_SYST_InitContextAccess</c>).
/// </summary>
/// <remarks>
/// Anders als im Altsystem legt das Lesen keine Einträge an. Dort erzeugte das Öffnen der
/// Maske für jede Rolle und jede Maske ohne Eintrag eine Zeile mit vollem Zugriff. Hier
/// bedeutet ein fehlender Eintrag «kein Zugriff» und erscheint mit vier leeren Schaltern.
/// </remarks>
public sealed record GetAccessMatrix : IQuery<AccessMatrixDto>;

public sealed class GetAccessMatrixHandler(
    IAccessAdminRepository repository,
    ICurrentUser currentUser,
    SessionContext sessionContext)
    : IQueryHandler<GetAccessMatrix, AccessMatrixDto>
{
    public async Task<Result<AccessMatrixDto>> Handle(GetAccessMatrix query, CancellationToken cancellationToken)
    {
        var permission = AccessSupport.EnsurePermission(currentUser, SystemAdminPermissions.Access.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var screens = AccessScreens.Default;
        var roles = await repository.ListRolesAsync(cancellationToken);

        // Wie im Altsystem nach Name sortiert.
        IReadOnlyList<AccessRoleDto> roleDtos = roles
            .OrderBy(role => role.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(role => role.Id.Value)
            .Select(role => role.ToDto(screens))
            .ToList();

        return Result.Ok(new AccessMatrixDto(screens, roleDtos, sessionContext.Current?.RoleId.Value));
    }
}

/// <summary>Rechte einer Rolle auf allen Masken des Katalogs, im gespeicherten Stand.</summary>
public sealed record GetRoleAccess(Guid RoleId) : IQuery<AccessRoleDto>;

public sealed class GetRoleAccessHandler(
    IAccessAdminRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetRoleAccess, AccessRoleDto>
{
    public async Task<Result<AccessRoleDto>> Handle(GetRoleAccess query, CancellationToken cancellationToken)
    {
        var permission = AccessSupport.EnsurePermission(currentUser, SystemAdminPermissions.Access.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var role = await repository.FindRoleAsync(RoleId.From(query.RoleId), cancellationToken);
        return role is null
            ? Result.Fail<AccessRoleDto>(AccessSupport.RoleNotFound(query.RoleId))
            : Result.Ok(role.ToDto(AccessScreens.Default));
    }
}
