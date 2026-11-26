using FluentResults;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.SystemAdmin.Application.Roles;

/// <summary>Namen der Geschäftsregeln der Maske «Rolle», wie die API sie im Feld <c>rule</c> meldet.</summary>
public static class RoleRules
{
    /// <summary>Eine Rolle mit Benutzern lässt sich nicht löschen.</summary>
    public const string HasMembers = "systemadmin.role.has_members";

    /// <summary>Niemand löscht die Rolle, mit der er selbst angemeldet ist.</summary>
    public const string OwnRole = "systemadmin.role.own_role";

    public const string NameRequiredMessage = "Der Name ist erforderlich.";
}

internal static class RoleSupport
{
    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    public static ConflictError ChangedByAnotherUser() =>
        new("Die Rolle wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError RoleNotFound(Guid id) => new("Rolle", id);

    /// <summary>
    /// Verhindert zwei Rollen mit demselben Namen in einer Firma; Gross- und Kleinschreibung
    /// zählen nicht. Das Altsystem prüfte das nicht; die Auswahl der Rolle in den Masken
    /// «Firmenbenutzer» und «Zugriffsberechtigung» zeigt aber nur den Namen.
    /// </summary>
    public static async Task<ConflictError?> FindNameConflictAsync(
        IRoleAdminRepository repository,
        string? name,
        RoleId? except,
        CancellationToken cancellationToken)
    {
        var normalized = (name ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            return null;
        }

        var roles = await repository.ListAsync(cancellationToken);
        var exists = roles.Any(role =>
            string.Equals(role.Name, normalized, StringComparison.OrdinalIgnoreCase)
            && (except is null || role.Id != except.Value));

        return exists ? ConflictError.AlreadyExists("Rolle", normalized) : null;
    }

    public static BusinessRuleError HasMembers(Role role, int memberCount)
    {
        var members = memberCount == 1 ? "einem Benutzer" : $"{memberCount} Benutzern";
        var whom = memberCount == 1 ? "diesem Benutzer" : "diesen Benutzern";
        return Rule(
            RoleRules.HasMembers,
            $"Die Rolle «{role.Name}» ist noch {members} zugeordnet und kann nicht gelöscht werden. "
            + $"Ordnen Sie {whom} in der Maske «Firmenbenutzer» zuerst eine andere Rolle zu.");
    }

    public static BusinessRuleError OwnRole(Role role) =>
        Rule(
            RoleRules.OwnRole,
            $"Mit der Rolle «{role.Name}» sind Sie selbst angemeldet. Die eigene Rolle kann nicht gelöscht werden.");

    private static BusinessRuleError Rule(string rule, string message)
    {
        var error = new BusinessRuleError(message);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, rule);
        return error;
    }
}
