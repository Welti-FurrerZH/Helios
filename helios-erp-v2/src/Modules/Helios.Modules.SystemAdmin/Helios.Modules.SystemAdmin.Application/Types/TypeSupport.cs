using FluentResults;
using Helios.Modules.SystemAdmin.Domain.Types;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.SystemAdmin.Application.Types;

/// <summary>Namen der Geschäftsregeln der Maske «Typen», wie die API sie im Feld <c>rule</c> meldet.</summary>
public static class TypeRules
{
    /// <summary>Die Nummer ist im Typ bereits vergeben, auch an einen gelöschten Wert.</summary>
    public const string ValueNumberTaken = "systemadmin.type.value_number_taken";

    public const string NameRequiredMessage = "Die Beschreibung ist erforderlich.";

    public const string NumberNotNegativeMessage = "Der Wert muss eine ganze Zahl ab 0 sein.";
}

internal static class TypeSupport
{
    /// <summary>Name für Audit-Einträge, wenn kein Benutzer angemeldet ist (z. B. Hintergrundjob).</summary>
    public const string SystemUser = "system";

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    public static string ActorName(ICurrentUser currentUser) =>
        string.IsNullOrWhiteSpace(currentUser.UserName) ? SystemUser : currentUser.UserName;

    public static ConflictError ChangedByAnotherUser(string what) =>
        new($"{what} wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError GroupNotFound(Guid id) => new("Typ", id);

    public static NotFoundError ValueNotFound(Guid id) => new("Wert", id);

    /// <summary>
    /// Verhindert zwei Typen mit derselben Beschreibung in einer Firma; Gross- und
    /// Kleinschreibung zählen nicht. Das Altsystem prüfte das nicht; der Baum der Maske zeigt
    /// aber nur die Beschreibung.
    /// </summary>
    public static async Task<ConflictError?> FindNameConflictAsync(
        ITypeGroupRepository repository,
        string? name,
        TypeGroupId? except,
        CancellationToken cancellationToken)
    {
        var normalized = (name ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            return null;
        }

        var groups = await repository.ListAsync(cancellationToken);
        var exists = groups.Any(group =>
            string.Equals(group.Name, normalized, StringComparison.OrdinalIgnoreCase)
            && (except is null || group.Id != except.Value));

        return exists ? ConflictError.AlreadyExists("Typ", normalized) : null;
    }
}
