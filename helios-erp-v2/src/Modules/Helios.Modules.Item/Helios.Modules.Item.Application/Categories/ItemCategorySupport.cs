using FluentResults;
using Helios.Modules.Item.Domain.Categories;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Item.Application.Categories;

internal static class ItemCategorySupport
{
    public const string NameRequiredMessage = "Die Bezeichnung ist erforderlich.";

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    public static ConflictError ChangedByAnotherUser() =>
        new("Die Artikelkategorie wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError CategoryNotFound(Guid id) => new("Artikelkategorie", id);

    /// <summary>
    /// Verhindert zwei aktive Kategorien mit derselben Bezeichnung (ohne Rücksicht auf Gross- und
    /// Kleinschreibung). Das Altsystem prüfte das nicht; in der Auswahlliste des Artikels und in
    /// der Rechnungsauswertung nach Kategorie wären zwei gleich benannte Kategorien aber nicht
    /// zu unterscheiden.
    /// </summary>
    public static async Task<ConflictError?> FindNameConflictAsync(
        IItemCategoryRepository repository,
        string? name,
        ItemCategoryId? except,
        CancellationToken cancellationToken)
    {
        var key = ItemCategory.NormalizeNameKey(name);
        if (key.Length == 0)
        {
            return null;
        }

        var categories = await repository.ListAsync(cancellationToken);
        var exists = categories.Any(category =>
            category.NameKey == key && (except is null || category.Id != except.Value));

        return exists ? ConflictError.AlreadyExists("Artikelkategorie", ItemCategory.NormalizeName(name)) : null;
    }
}
