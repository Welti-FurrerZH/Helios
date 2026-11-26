using FluentResults;
using Helios.Modules.SystemAdmin.Domain.Notices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.SystemAdmin.Application.Notices;

/// <summary>
/// Alle Mitteilungen der Firma für die Pflege, die neuste zuerst
/// (Altsystem: <c>usp_DASH_GetTextDashboard</c>, <c>ORDER BY dtmIssueDate DESC</c>).
/// </summary>
public sealed record ListNotices : IQuery<IReadOnlyList<NoticeDto>>;

public sealed class ListNoticesHandler(
    INoticeRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListNotices, IReadOnlyList<NoticeDto>>
{
    public async Task<Result<IReadOnlyList<NoticeDto>>> Handle(ListNotices query, CancellationToken cancellationToken)
    {
        var permission = NoticeSupport.EnsurePermission(currentUser, NoticePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var notices = await repository.ListAsync(cancellationToken);

        // Das Altsystem sortierte nur nach dem Datum; die weiteren Kriterien machen die
        // Reihenfolge bei gleichem Datum eindeutig.
        IReadOnlyList<NoticeDto> result = notices
            .OrderByDescending(notice => notice.IssueDate)
            .ThenBy(notice => notice.SortOrder)
            .ThenBy(notice => notice.Title, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(notice => notice.Id.Value)
            .Select(notice => notice.ToDto())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Eine Mitteilung der Firma.</summary>
public sealed record GetNotice(Guid Id) : IQuery<NoticeDto>;

public sealed class GetNoticeHandler(
    INoticeRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetNotice, NoticeDto>
{
    public async Task<Result<NoticeDto>> Handle(GetNotice query, CancellationToken cancellationToken)
    {
        var permission = NoticeSupport.EnsurePermission(currentUser, NoticePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var notice = await repository.GetByIdAsync(NoticeId.From(query.Id), cancellationToken);
        return notice is null
            ? Result.Fail<NoticeDto>(NoticeSupport.NoticeNotFound(query.Id))
            : Result.Ok(notice.ToDto());
    }
}

/// <summary>
/// Die heute gültigen Mitteilungen der Firma für die Startseite, in der Reihenfolge des Feldes
/// «Sortierung» (Altsystem: <c>usp_DASH_InitDashboard</c>, <c>IsActive = 1</c>, <c>ORDER BY intSort</c>).
/// </summary>
/// <remarks>
/// Jeder angemeldete Benutzer darf sie lesen; eine Berechtigung auf die Maske der Mitteilungen
/// braucht es dazu nicht. Gültig ist eine Mitteilung, wenn sie aktiv ist und ihr Datum erreicht
/// ist; das Altsystem achtete nur auf «Aktiv».
/// </remarks>
public sealed record ListCurrentNotices : IQuery<IReadOnlyList<CurrentNoticeDto>>;

public sealed class ListCurrentNoticesHandler(
    INoticeRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : IQueryHandler<ListCurrentNotices, IReadOnlyList<CurrentNoticeDto>>
{
    public async Task<Result<IReadOnlyList<CurrentNoticeDto>>> Handle(ListCurrentNotices query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<CurrentNoticeDto>>(new UnauthorizedError());
        }

        var today = clock.Today;
        var notices = await repository.ListVisibleOnAsync(today, cancellationToken);

        // Das Altsystem sortierte nur nach «Sortierung»; bei gleichem Wert steht hier die
        // neuere Mitteilung zuerst, damit die Reihenfolge eindeutig ist.
        IReadOnlyList<CurrentNoticeDto> result = notices
            .OrderBy(notice => notice.SortOrder)
            .ThenByDescending(notice => notice.IssueDate)
            .ThenBy(notice => notice.Title, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(notice => notice.Id.Value)
            .Select(notice => notice.ToCurrentDto())
            .ToList();

        return Result.Ok(result);
    }
}
