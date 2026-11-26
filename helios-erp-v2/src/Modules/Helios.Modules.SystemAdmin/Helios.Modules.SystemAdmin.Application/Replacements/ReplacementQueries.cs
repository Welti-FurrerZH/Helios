using FluentResults;
using Helios.Modules.SystemAdmin.Domain.Replacements;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Application.Replacements;

/// <summary>
/// Die Benutzer der Maske mit der Anzahl der Benutzer, die sie vertreten, sortiert nach
/// Anmeldename (Altsystem: Auswahl «Benutzer» aus <c>usp_COMM_GetUser</c>; dort standen die
/// Benutzer aller Firmen zur Auswahl).
/// </summary>
public sealed record ListReplacementUsers : IQuery<IReadOnlyList<ReplacementUserDto>>;

public sealed class ListReplacementUsersHandler(
    IReplacementRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListReplacementUsers, IReadOnlyList<ReplacementUserDto>>
{
    public async Task<Result<IReadOnlyList<ReplacementUserDto>>> Handle(ListReplacementUsers query, CancellationToken cancellationToken)
    {
        var permission = ReplacementSupport.EnsurePermission(currentUser, ReplacementPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var rows = await repository.ListUsersAsync(cancellationToken);

        IReadOnlyList<ReplacementUserDto> result = rows
            .OrderBy(row => row.UserName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.Id.Value)
            .Select(row => row.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>
/// Ein Benutzer mit allen Benutzern, die er vertritt, sortiert nach Anmeldename
/// (Altsystem: <c>usp_COMM_GetUserReplacement</c>, im Client auf den gewählten Benutzer gefiltert).
/// </summary>
public sealed record GetUserReplacements(Guid UserId) : IQuery<UserReplacementsDto>;

public sealed class GetUserReplacementsHandler(
    IReplacementRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetUserReplacements, UserReplacementsDto>
{
    public async Task<Result<UserReplacementsDto>> Handle(GetUserReplacements query, CancellationToken cancellationToken)
    {
        var permission = ReplacementSupport.EnsurePermission(currentUser, ReplacementPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var userId = UserId.From(query.UserId);
        var user = await repository.FindUserAsync(userId, cancellationToken);

        // Benutzer anderer Firmen gelten als nicht vorhanden.
        if (user is null || !ReplacementSupport.IsListed(user))
        {
            return Result.Fail<UserReplacementsDto>(ReplacementSupport.UserNotFound(query.UserId));
        }

        var rows = await repository.ListForUserAsync(userId, cancellationToken);

        return Result.Ok(new UserReplacementsDto(
            user.ToDto(),
            rows
                .OrderBy(row => row.UserName, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(row => row.Id.Value)
                .Select(row => row.ToDto())
                .ToList()));
    }
}

/// <summary>Eine Stellvertretung der eigenen Firma.</summary>
public sealed record GetReplacement(Guid Id) : IQuery<ReplacementDto>;

public sealed class GetReplacementHandler(
    IReplacementRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetReplacement, ReplacementDto>
{
    public async Task<Result<ReplacementDto>> Handle(GetReplacement query, CancellationToken cancellationToken)
    {
        var permission = ReplacementSupport.EnsurePermission(currentUser, ReplacementPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var row = await repository.FindRowAsync(UserReplacementId.From(query.Id), cancellationToken);
        return row is null
            ? Result.Fail<ReplacementDto>(ReplacementSupport.ReplacementNotFound(query.Id))
            : Result.Ok(row.ToDto());
    }
}
