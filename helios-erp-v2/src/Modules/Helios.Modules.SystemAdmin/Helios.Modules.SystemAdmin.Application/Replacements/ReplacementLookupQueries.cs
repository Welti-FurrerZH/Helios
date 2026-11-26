using FluentResults;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Application.Replacements;

// Abfragen für andere Module (Dashboard, Offerten, Aufgaben). Sie werden über MediatR
// aufgerufen und liefern nur Benutzer-Ids der Firma der laufenden Anfrage:
//
//   var result = await sender.Send(new GetRepresentedUserIds(currentUser.Id.Value), cancellationToken);
//   // result.Value: die Benutzer, für die der Benutzer handeln darf (ohne ihn selbst)
//
// Berechtigung: Jeder angemeldete Benutzer darf seine eigenen Stellvertretungen lesen; das
// braucht sein Dashboard. Die Stellvertretungen anderer Benutzer liest nur, wer die Maske
// «Benutzer Stellvertreter / Gruppenleiter» ansehen darf.
//
// Die Listen enthalten auch gesperrte, gelöschte und nicht mehr zugeordnete Benutzer, solange
// die Stellvertretung besteht: ihre Offerten und Aufgaben gibt es weiterhin, und das Altsystem
// filterte hier ebenfalls nicht. Wer nur aktive Benutzer braucht, filtert im eigenen Modul.

/// <summary>
/// Für welche Benutzer darf der genannte Benutzer handeln? Liefert die Ids der Benutzer,
/// die er als Stellvertreter oder Gruppenleiter vertritt, ohne ihn selbst.
/// </summary>
/// <remarks>
/// Altsystem: der Benutzerkreis der Dashboard-Prozeduren, <c>intReplacementUserID</c> aller
/// Zeilen mit <c>intUserID</c> = angemeldeter Benutzer (<c>usp_DASH_InitDashboard.sql:45-54</c>).
/// Die eigene Id und die Id 0 («kein Benutzer»), die das Altsystem dort mit aufnimmt, fügt
/// der Aufrufer bei Bedarf selbst hinzu.
/// </remarks>
public sealed record GetRepresentedUserIds(UserId UserId) : IQuery<IReadOnlyList<UserId>>;

public sealed class GetRepresentedUserIdsHandler(
    IReplacementRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetRepresentedUserIds, IReadOnlyList<UserId>>
{
    public async Task<Result<IReadOnlyList<UserId>>> Handle(GetRepresentedUserIds query, CancellationToken cancellationToken)
    {
        var permission = ReplacementLookupAccess.Ensure(currentUser, query.UserId);
        if (permission.IsFailed)
        {
            return permission;
        }

        var ids = await repository.ListRepresentedUserIdsAsync(query.UserId, cancellationToken);
        return Result.Ok(ids);
    }
}

/// <summary>
/// Die Gegenrichtung: Welche Benutzer dürfen für den genannten Benutzer handeln? Liefert
/// die Ids seiner Stellvertreter und Gruppenleiter, ohne ihn selbst.
/// </summary>
public sealed record GetRepresentingUserIds(UserId UserId) : IQuery<IReadOnlyList<UserId>>;

public sealed class GetRepresentingUserIdsHandler(
    IReplacementRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetRepresentingUserIds, IReadOnlyList<UserId>>
{
    public async Task<Result<IReadOnlyList<UserId>>> Handle(GetRepresentingUserIds query, CancellationToken cancellationToken)
    {
        var permission = ReplacementLookupAccess.Ensure(currentUser, query.UserId);
        if (permission.IsFailed)
        {
            return permission;
        }

        var ids = await repository.ListRepresentingUserIdsAsync(query.UserId, cancellationToken);
        return Result.Ok(ids);
    }
}

internal static class ReplacementLookupAccess
{
    /// <summary>
    /// Angemeldet, mit Firma, und entweder nach sich selbst gefragt oder mit Leserecht auf der Maske.
    /// </summary>
    public static Result Ensure(ICurrentUser currentUser, UserId userId)
    {
        if (!currentUser.IsAuthenticated || currentUser.TenantId is not { IsEmpty: false } || userId.IsEmpty)
        {
            return Result.Fail(ForbiddenError.MissingPermission(ReplacementPermissions.View));
        }

        var isOwn = currentUser.Id is { } own && own == userId;
        return isOwn || currentUser.HasPermission(ReplacementPermissions.View)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(ReplacementPermissions.View));
    }
}
