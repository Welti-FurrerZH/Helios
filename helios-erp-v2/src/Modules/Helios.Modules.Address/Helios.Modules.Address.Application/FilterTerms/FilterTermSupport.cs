using FluentResults;
using Helios.Modules.Address.Domain.FilterTerms;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Address.Application.FilterTerms;

/// <summary>Namen der Geschäftsregeln und Meldungen der Maske «Adressen Filterbegriffe».</summary>
public static class FilterTermRules
{
    /// <summary>Den Begriff gibt es in der Gruppe bereits; die API meldet die Regel im Feld <c>rule</c>.</summary>
    public const string TermNameTaken = FilterTermGroup.TermNameTakenRule;

    public const string GroupNameRequiredMessage = "Der Name der Gruppe ist erforderlich.";

    public const string TermNameRequiredMessage = "Der Filterbegriff ist erforderlich.";
}

internal static class FilterTermSupport
{
    /// <summary>Name für Audit-Einträge, wenn kein Benutzer angemeldet ist (z. B. Hintergrundjob).</summary>
    public const string SystemUser = "system";

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    /// <summary>
    /// Die Auswahl der Filterbegriffe gehört zur Maske «Adresse» und zu ihrer Suche. Sie verlangt
    /// deshalb kein Recht auf die Maske «Adressen Filterbegriffe», nur eine Anmeldung.
    /// </summary>
    public static Result EnsureSignedIn(ICurrentUser currentUser) =>
        currentUser.IsAuthenticated
            ? Result.Ok()
            : Result.Fail(new UnauthorizedError());

    public static string ActorName(ICurrentUser currentUser) =>
        string.IsNullOrWhiteSpace(currentUser.UserName) ? SystemUser : currentUser.UserName;

    public static ConflictError ChangedByAnotherUser(string what) =>
        new($"{what} wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError GroupNotFound(Guid id) => new("Gruppe", id);

    public static NotFoundError TermNotFound(Guid id) => new("Filterbegriff", id);
}
