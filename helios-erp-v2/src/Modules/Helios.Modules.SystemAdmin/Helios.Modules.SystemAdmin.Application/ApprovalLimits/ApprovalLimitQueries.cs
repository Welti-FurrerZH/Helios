using FluentResults;
using Helios.Modules.SystemAdmin.Domain.ApprovalLimits;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.SystemAdmin.Application.ApprovalLimits;

/// <summary>
/// Alle Freigabegrenzen der Firma, sortiert nach Modul, Anmeldename und Bereich
/// (Altsystem: <c>usp_COMM_GetUserAuditRole</c> mit der Firma als einzigem Filter).
/// </summary>
public sealed record ListApprovalLimits : IQuery<IReadOnlyList<ApprovalLimitDto>>;

public sealed class ListApprovalLimitsHandler(
    IApprovalLimitRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListApprovalLimits, IReadOnlyList<ApprovalLimitDto>>
{
    public async Task<Result<IReadOnlyList<ApprovalLimitDto>>> Handle(ListApprovalLimits query, CancellationToken cancellationToken)
    {
        var permission = ApprovalLimitSupport.EnsurePermission(currentUser, ApprovalLimitPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var rows = await repository.ListAsync(cancellationToken);

        IReadOnlyList<ApprovalLimitDto> result = rows
            .OrderBy(row => (int)row.Module)
            .ThenBy(row => row.User.UserName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.Department is null ? 0 : 1)
            .ThenBy(row => row.Department?.Number ?? 0)
            .ThenBy(row => row.Id.Value)
            .Select(row => row.ToDto(currentUser))
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Eine Freigabegrenze der eigenen Firma, wie die Maske sie zeigt.</summary>
public sealed record GetApprovalLimitEntry(Guid Id) : IQuery<ApprovalLimitDto>;

public sealed class GetApprovalLimitEntryHandler(
    IApprovalLimitRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetApprovalLimitEntry, ApprovalLimitDto>
{
    public async Task<Result<ApprovalLimitDto>> Handle(GetApprovalLimitEntry query, CancellationToken cancellationToken)
    {
        var permission = ApprovalLimitSupport.EnsurePermission(currentUser, ApprovalLimitPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var row = await repository.FindRowAsync(ApprovalLimitId.From(query.Id), cancellationToken);
        return row is null
            ? Result.Fail<ApprovalLimitDto>(ApprovalLimitSupport.LimitNotFound(query.Id))
            : Result.Ok(row.ToDto(currentUser));
    }
}

/// <summary>
/// Die Benutzer, für die sich eine Grenze anlegen lässt, sortiert nach Anmeldename
/// (Altsystem: Auswahl «Benutzer» aus <c>usp_COMM_GetUser</c>; dort standen die Benutzer
/// aller Firmen zur Auswahl).
/// </summary>
public sealed record ListApprovalLimitUsers : IQuery<IReadOnlyList<ApprovalLimitUserDto>>;

public sealed class ListApprovalLimitUsersHandler(
    IApprovalLimitRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListApprovalLimitUsers, IReadOnlyList<ApprovalLimitUserDto>>
{
    public async Task<Result<IReadOnlyList<ApprovalLimitUserDto>>> Handle(ListApprovalLimitUsers query, CancellationToken cancellationToken)
    {
        var permission = ApprovalLimitSupport.EnsurePermission(currentUser, ApprovalLimitPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var rows = await repository.ListUsersAsync(cancellationToken);

        IReadOnlyList<ApprovalLimitUserDto> result = rows
            .Where(ApprovalLimitSupport.CanReceiveLimit)
            .OrderBy(row => row.UserName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.Id.Value)
            .Select(row => row.ToDto(currentUser))
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Die Module, für die sich eine Freigabegrenze erfassen lässt (feste Liste).</summary>
public sealed record ListApprovalModules : IQuery<IReadOnlyList<ApprovalModuleDto>>;

public sealed class ListApprovalModulesHandler(ICurrentUser currentUser)
    : IQueryHandler<ListApprovalModules, IReadOnlyList<ApprovalModuleDto>>
{
    public Task<Result<IReadOnlyList<ApprovalModuleDto>>> Handle(ListApprovalModules query, CancellationToken cancellationToken)
    {
        var permission = ApprovalLimitSupport.EnsurePermission(currentUser, ApprovalLimitPermissions.View);
        if (permission.IsFailed)
        {
            return Task.FromResult<Result<IReadOnlyList<ApprovalModuleDto>>>(permission);
        }

        IReadOnlyList<ApprovalModuleDto> result = ApprovalModules.All
            .Select(module => new ApprovalModuleDto((int)module, ApprovalLimitSupport.NameOf(module)))
            .ToList();

        return Task.FromResult(Result.Ok(result));
    }
}
