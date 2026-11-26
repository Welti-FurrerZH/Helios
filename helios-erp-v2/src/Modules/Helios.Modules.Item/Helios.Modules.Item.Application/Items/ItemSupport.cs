using FluentResults;
using FluentValidation;
using Helios.Modules.Item.Domain.Categories;
using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Items;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Item.Application.Items;

/// <summary>Prüft die Angaben eines Artikels, bevor ein Handler sie verarbeitet.</summary>
public sealed class ItemDataValidator : AbstractValidator<ItemData>
{
    public ItemDataValidator()
    {
        RuleFor(data => data.Name)
            .NotEmpty().WithMessage(ItemSupport.NameRequiredMessage)
            .MaximumLength(ItemDefinition.NameMaxLength);
        RuleFor(data => data.Description).MaximumLength(ItemDefinition.DescriptionMaxLength);

        // Französisch, Italienisch und Englisch sind freiwillig; Deutsch (oben) ist die Hauptsprache.
        RuleFor(data => data.NameFr).MaximumLength(ItemDefinition.NameMaxLength);
        RuleFor(data => data.NameIt).MaximumLength(ItemDefinition.NameMaxLength);
        RuleFor(data => data.NameEn).MaximumLength(ItemDefinition.NameMaxLength);
        RuleFor(data => data.DescriptionFr).MaximumLength(ItemDefinition.DescriptionMaxLength);
        RuleFor(data => data.DescriptionIt).MaximumLength(ItemDefinition.DescriptionMaxLength);
        RuleFor(data => data.DescriptionEn).MaximumLength(ItemDefinition.DescriptionMaxLength);

        RuleFor(data => data.Number).MaximumLength(ItemDefinition.NumberMaxLength);
        RuleFor(data => data.Number1).MaximumLength(ItemDefinition.NumberMaxLength);
        RuleFor(data => data.Number2).MaximumLength(ItemDefinition.NumberMaxLength);
        RuleFor(data => data.Number3).MaximumLength(ItemDefinition.NumberMaxLength);
        RuleFor(data => data.Number4).MaximumLength(ItemDefinition.NumberMaxLength);
        RuleFor(data => data.Manufacturer).MaximumLength(ItemDefinition.ManufacturerMaxLength);
        RuleFor(data => data.UnitNumber)
            .GreaterThanOrEqualTo(0).WithMessage("Die Mengeneinheit darf nicht negativ sein.");

        RuleFor(data => data.PurchasePrice)
            .InclusiveBetween(0m, ItemDefinition.AmountMax).WithMessage(ItemSupport.AmountRangeMessage)
            .PrecisionScale(10, 2, true).WithMessage(ItemSupport.AmountPrecisionMessage);
        RuleFor(data => data.ValuePrice)
            .InclusiveBetween(0m, ItemDefinition.AmountMax).WithMessage(ItemSupport.AmountRangeMessage)
            .PrecisionScale(10, 2, true).WithMessage(ItemSupport.AmountPrecisionMessage);
        RuleFor(data => data.Volume)
            .InclusiveBetween(0m, ItemDefinition.VolumeMax).WithMessage(ItemSupport.VolumeRangeMessage)
            .PrecisionScale(10, 2, true).WithMessage(ItemSupport.AmountPrecisionMessage);
        RuleFor(data => data.MinQuantity)
            .InclusiveBetween(0m, ItemDefinition.AmountMax).WithMessage(ItemSupport.AmountRangeMessage)
            .PrecisionScale(10, 2, true).WithMessage(ItemSupport.AmountPrecisionMessage);
        RuleFor(data => data.QuantityOnPallet)
            .InclusiveBetween(0m, ItemDefinition.AmountMax).WithMessage(ItemSupport.AmountRangeMessage)
            .PrecisionScale(10, 2, true).WithMessage(ItemSupport.AmountPrecisionMessage);
    }
}

/// <summary>Gemeinsame Prüfregeln der Abfragen der Artikel.</summary>
public static class ItemRules
{
    public const string LanguageMessage = "Die Sprache wird nicht unterstützt (erlaubt: de, fr, it, en).";

    /// <summary>Sprache der Texte: leer (dann Deutsch) oder eine der vier Systemsprachen.</summary>
    public static IRuleBuilderOptions<T, string?> SupportedItemLanguage<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(language => string.IsNullOrWhiteSpace(language) || LanguageCode.IsSupported(language))
            .WithMessage(LanguageMessage);
}

internal static class ItemSupport
{
    public const string NameRequiredMessage = "Die Bezeichnung ist erforderlich.";

    /// <summary>
    /// Die verlangte Sprache; ohne Angabe Deutsch. Eine unbekannte Sprache lehnt die Validierung
    /// ab; wo sie nicht läuft, gilt ebenfalls Deutsch.
    /// </summary>
    public static LanguageCode LanguageOrDefault(string? language) =>
        LanguageCode.TryParse(language, out var parsed) ? parsed : LanguageCode.Default;
    public const string AmountRangeMessage = "Der Wert muss zwischen 0 und 99999999.99 liegen.";
    public const string VolumeRangeMessage = "Das Volumen muss zwischen 0 und 10000 liegen.";
    public const string AmountPrecisionMessage = "Höchstens zwei Nachkommastellen.";

    /// <summary>Name der Regel, wenn die gewählte Artikelgruppe nicht (mehr) vorhanden ist.</summary>
    public const string GroupNotFoundRule = "item.item.group_not_found";

    /// <summary>Name der Regel, wenn die gewählte Artikelkategorie nicht (mehr) vorhanden ist.</summary>
    public const string CategoryNotFoundRule = "item.item.category_not_found";

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    public static ConflictError ChangedByAnotherUser() =>
        new("Der Artikel wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError ItemNotFound(Guid id) => new("Artikel", id);

    /// <summary>Der Artikel hat noch Preise in Preislisten und lässt sich deshalb nicht löschen.</summary>
    /// <param name="priceCount">Anzahl der nicht gelöschten Preise des Artikels.</param>
    public static ConflictError HasPrices(int priceCount)
    {
        var prices = priceCount == 1 ? "einen Preis" : $"{priceCount} Preise";
        return new ConflictError(
            $"Der Artikel hat noch {prices} in Preislisten und kann nicht gelöscht werden. "
            + "Bitte zuerst in der Maske «Artikelpreise» die Preise entfernen.");
    }

    /// <summary>Seite (ab 1) und Seitengrösse (1 bis <see cref="PagedQuery.MaxPageSize"/>) in gültigen Grenzen.</summary>
    public static (int Page, int PageSize) Paging(int page, int pageSize) =>
        (page < 1 ? 1 : page,
         pageSize < 1 ? PagedQuery.DefaultPageSize : Math.Min(pageSize, PagedQuery.MaxPageSize));

    /// <summary>
    /// Prüft, dass es die gewählte Gruppe und Kategorie gibt. Ein Verweis, den der Artikel schon
    /// trägt, wird nicht erneut geprüft: Ein Artikel, dessen Gruppe inzwischen gelöscht wurde,
    /// bleibt speicherbar.
    /// </summary>
    /// <param name="current">Der Artikel im Stand vor der Änderung; <c>null</c> beim Anlegen.</param>
    public static async Task<BusinessRuleError?> FindMissingReferenceAsync(
        IItemGroupRepository groups,
        IItemCategoryRepository categories,
        ItemValues values,
        ItemDefinition? current,
        CancellationToken cancellationToken)
    {
        if (values.GroupId is { IsEmpty: false } groupId
            && current?.GroupId != groupId
            && !await groups.ExistsAsync(groupId, cancellationToken))
        {
            return Rule(GroupNotFoundRule, "Die gewählte Artikelgruppe ist nicht (mehr) vorhanden.");
        }

        if (values.CategoryId is { IsEmpty: false } categoryId
            && current?.CategoryId != categoryId
            && !await categories.ExistsAsync(categoryId, cancellationToken))
        {
            return Rule(CategoryNotFoundRule, "Die gewählte Artikelkategorie ist nicht (mehr) vorhanden.");
        }

        return null;
    }

    /// <summary>Fehler einer Geschäftsregel mit Regelname, wie ihn die Domäne meldet.</summary>
    private static BusinessRuleError Rule(string rule, string message) =>
        BusinessRuleError.FromException(new BusinessRuleViolationException(rule, message));
}
