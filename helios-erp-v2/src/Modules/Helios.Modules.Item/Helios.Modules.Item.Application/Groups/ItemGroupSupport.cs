using FluentResults;
using Helios.Modules.Item.Domain.Groups;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Item.Application.Groups;

internal static class ItemGroupSupport
{
    public const string NameRequiredMessage = "Die Beschreibung ist erforderlich.";
    public const string TypeNotNegativeMessage = "Der Typ darf nicht negativ sein.";

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    public static ConflictError ChangedByAnotherUser() =>
        new("Die Artikelgruppe wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError GroupNotFound(Guid id) => new("Artikelgruppe", id);

    /// <summary>
    /// Verhindert zwei aktive Gruppen desselben Typs mit derselben Beschreibung (ohne Rücksicht
    /// auf Gross- und Kleinschreibung). Das Altsystem prüfte das nicht; in der Auswahlliste des
    /// Artikels wären zwei gleich benannte Gruppen aber nicht zu unterscheiden. Über Typen hinweg
    /// darf sich die Beschreibung wiederholen (z. B. dieselbe Gruppe für Verkauf und Miete).
    /// </summary>
    public static async Task<ConflictError?> FindNameConflictAsync(
        IItemGroupRepository repository,
        int typeNumber,
        string? name,
        ItemGroupId? except,
        CancellationToken cancellationToken)
    {
        var key = ItemGroup.NormalizeNameKey(name);
        if (key.Length == 0)
        {
            return null;
        }

        var groups = await repository.ListAsync(cancellationToken);
        var exists = groups.Any(group =>
            group.TypeNumber == typeNumber && group.NameKey == key && (except is null || group.Id != except.Value));

        return exists ? ConflictError.AlreadyExists("Artikelgruppe", ItemGroup.NormalizeName(name)) : null;
    }
}
