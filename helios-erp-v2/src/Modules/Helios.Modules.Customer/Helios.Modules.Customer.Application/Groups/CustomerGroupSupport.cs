using FluentResults;
using Helios.Modules.Customer.Domain.Groups;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Customer.Application.Groups;

internal static class CustomerGroupSupport
{
    public const string NameRequiredMessage = "Der Name ist erforderlich.";
    public const string TypeNotNegativeMessage = "Der Typ darf nicht negativ sein.";
    public const string DepartmentInvalidMessage = "Der Bereich ist keine gültige Id.";

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    public static ConflictError ChangedByAnotherUser() =>
        new("Die Kundengruppe wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError GroupNotFound(Guid id) => new("Kundengruppe", id);

    /// <summary>
    /// Verhindert zwei aktive Gruppen mit demselben Namen (ohne Rücksicht auf Gross- und
    /// Kleinschreibung). Das Altsystem prüfte das nicht; in der Auswahlliste des Kunden, die
    /// alle Gruppen der Firma mit ihrem Namen zeigt, wären zwei gleich benannte Gruppen aber
    /// nicht zu unterscheiden.
    /// </summary>
    public static async Task<ConflictError?> FindNameConflictAsync(
        ICustomerGroupRepository repository,
        string? name,
        CustomerGroupId? except,
        CancellationToken cancellationToken)
    {
        var key = CustomerGroup.NormalizeNameKey(name);
        if (key.Length == 0)
        {
            return null;
        }

        var groups = await repository.ListAsync(cancellationToken);
        var exists = groups.Any(group => group.NameKey == key && (except is null || group.Id != except.Value));

        return exists ? ConflictError.AlreadyExists("Kundengruppe", CustomerGroup.NormalizeName(name)) : null;
    }
}
