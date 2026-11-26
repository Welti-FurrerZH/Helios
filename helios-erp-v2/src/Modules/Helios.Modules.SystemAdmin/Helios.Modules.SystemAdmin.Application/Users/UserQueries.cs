using FluentResults;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Application.Users;

/// <summary>
/// Die Benutzer der Maske «Benutzer»: wer der Firma des Aufrufers zugeordnet ist, dazu
/// Benutzer ohne jede Zuordnung. Sortiert nach Nachname, Vorname und Benutzername
/// (Altsystem: <c>usp_COMM_GetUser</c>, dort ohne Trennung nach Firma).
/// </summary>
public sealed record ListUsers : IQuery<IReadOnlyList<UserDto>>;

public sealed class ListUsersHandler(
    IUserAdminRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : IQueryHandler<ListUsers, IReadOnlyList<UserDto>>
{
    public async Task<Result<IReadOnlyList<UserDto>>> Handle(ListUsers query, CancellationToken cancellationToken)
    {
        var permission = UserAdminSupport.Authorize(currentUser, SystemAdminPermissions.Users.View, out var companyId);
        if (permission.IsFailed)
        {
            return permission;
        }

        var now = clock.UtcNow;
        var rows = await repository.ListAsync(companyId, cancellationToken);

        IReadOnlyList<UserDto> result = rows
            .OrderBy(row => row.User.LastName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.User.FirstName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.User.NormalizedUserName, StringComparer.Ordinal)
            .Select(row => row.ToDto(currentUser, now))
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Ein Benutzer der Maske «Benutzer».</summary>
public sealed record GetUser(Guid Id) : IQuery<UserDto>;

public sealed class GetUserHandler(
    IUserAdminRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : IQueryHandler<GetUser, UserDto>
{
    public async Task<Result<UserDto>> Handle(GetUser query, CancellationToken cancellationToken)
    {
        var permission = UserAdminSupport.Authorize(currentUser, SystemAdminPermissions.Users.View, out var companyId);
        if (permission.IsFailed)
        {
            return permission;
        }

        var row = await repository.FindAsync(UserId.From(query.Id), companyId, cancellationToken);
        return row is null
            ? Result.Fail<UserDto>(UserAdminSupport.UserNotFound(query.Id))
            : Result.Ok(row.ToDto(currentUser, clock.UtcNow));
    }
}
