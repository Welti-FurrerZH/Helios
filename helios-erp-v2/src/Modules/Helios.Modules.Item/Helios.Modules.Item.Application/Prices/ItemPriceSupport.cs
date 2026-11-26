using FluentResults;
using FluentValidation;
using Helios.Modules.Item.Domain.Prices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Item.Application.Prices;

/// <summary>Prüft die Angaben einer Preisliste, bevor ein Handler sie verarbeitet.</summary>
public sealed class PriceListDataValidator : AbstractValidator<PriceListData>
{
    public PriceListDataValidator()
    {
        RuleFor(data => data.Name)
            .NotEmpty().WithMessage(ItemPriceSupport.NameRequiredMessage)
            .MaximumLength(PriceList.NameMaxLength);
    }
}

/// <summary>Prüft die Angaben einer Periode, bevor ein Handler sie verarbeitet.</summary>
public sealed class PriceListPeriodDataValidator : AbstractValidator<PriceListPeriodData>
{
    public PriceListPeriodDataValidator()
    {
        RuleFor(data => data.Name).MaximumLength(PriceListPeriod.NameMaxLength);
        RuleFor(data => data.ValidFrom)
            .NotEqual(default(DateOnly)).WithMessage("Das Von-Datum ist erforderlich.");
        RuleFor(data => data.ValidTo)
            .NotEqual(default(DateOnly)).WithMessage("Das Bis-Datum ist erforderlich.")
            .GreaterThanOrEqualTo(data => data.ValidFrom).WithMessage(ItemPriceSupport.ValidityMessage);
    }
}

internal static class ItemPriceSupport
{
    public const string NameRequiredMessage = "Die Bezeichnung ist erforderlich.";
    public const string ValidityMessage = "Das Bis-Datum darf nicht vor dem Von-Datum liegen.";
    public const string PriceRangeMessage = "Der Preis muss zwischen -99999999.99 und 99999999.99 liegen.";
    public const string PricePrecisionMessage = "Höchstens zwei Nachkommastellen.";

    /// <summary>Höchstzahl der Artikel, die ein Aufruf einer Periode hinzufügt.</summary>
    public const int MaxItemsPerCall = 2000;

    /// <summary>Name der Regel, wenn die Periode nicht (mehr) vorhanden ist.</summary>
    public const string PeriodNotFoundRule = "item.price.period_not_found";

    /// <summary>Name der Regel, wenn der Artikel nicht (mehr) vorhanden ist.</summary>
    public const string ItemNotFoundRule = "item.price.item_not_found";

    /// <summary>Name der Regel, wenn der Artikel in der Periode schon einen Preis hat.</summary>
    public const string DuplicateRule = "item.price.duplicate";

    /// <summary>Name der Regel, wenn die Preisliste der Abfrage nicht (mehr) vorhanden ist.</summary>
    public const string PriceListNotFoundRule = "item.price.price_list_not_found";

    /// <summary>Name der Regel, wenn Quelle und Ziel einer Kopie dieselbe Periode sind.</summary>
    public const string CopySamePeriodRule = "item.price.copy_same_period";

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    public static ConflictError ChangedByAnotherUser(string what) =>
        new($"{what} wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError PriceListNotFound(Guid id) => new("Preisliste", id);

    public static NotFoundError PeriodNotFound(Guid id) => new("Periode der Preisliste", id);

    public static NotFoundError PriceNotFound(Guid id) => new("Artikelpreis", id);

    /// <summary>Seite (ab 1) und Seitengrösse (1 bis <see cref="PagedQuery.MaxPageSize"/>) in gültigen Grenzen.</summary>
    public static (int Page, int PageSize) Paging(int page, int pageSize) =>
        (page < 1 ? 1 : page,
         pageSize < 1 ? PagedQuery.DefaultPageSize : Math.Min(pageSize, PagedQuery.MaxPageSize));

    /// <summary>Fehler einer Geschäftsregel mit Regelname, wie ihn die Domäne meldet.</summary>
    public static BusinessRuleError Rule(string rule, string message) =>
        BusinessRuleError.FromException(new BusinessRuleViolationException(rule, message));

    /// <summary>Regeln für einen Preis in einem Befehl.</summary>
    public static IRuleBuilderOptions<T, decimal> ValidPrice<T>(this IRuleBuilder<T, decimal> rule) =>
        rule.InclusiveBetween(ItemPrice.PriceMin, ItemPrice.PriceMax).WithMessage(PriceRangeMessage)
            .PrecisionScale(10, 2, true).WithMessage(PricePrecisionMessage);
}
