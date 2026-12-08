using FluentValidation;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Goods;

/// <summary>Eingaben der Liste (R-KL-34).</summary>
public sealed class SearchCustomerGoodsValidator : AbstractValidator<SearchCustomerGoods>
{
    public SearchCustomerGoodsValidator()
    {
        RuleFor(query => query.CustomerId).NotEmpty().WithMessage("Bitte einen Kunden wählen.");
        RuleFor(query => query.Search)
            .MaximumLength(CustomerGoodsLimits.MaxSearchLength)
            .WithMessage($"Der Suchtext darf höchstens {CustomerGoodsLimits.MaxSearchLength} Zeichen lang sein.");
        RuleFor(query => query.Page)
            .LessThanOrEqualTo(CustomerGoodsLimits.MaxPage)
            .WithMessage($"Die Seite darf höchstens {CustomerGoodsLimits.MaxPage} sein.");
    }
}

/// <summary>Ein Gut.</summary>
public sealed class GetCustomerGoodValidator : AbstractValidator<GetCustomerGood>
{
    public GetCustomerGoodValidator()
    {
        RuleFor(query => query.Id).NotEmpty().WithMessage("Das Gut ist ein Pflichtfeld.");
    }
}

/// <summary>Mehrere Güter nach Id: 1 bis 200 verschiedene.</summary>
public sealed class ListCustomerGoodsByIdsValidator : AbstractValidator<ListCustomerGoodsByIds>
{
    public ListCustomerGoodsByIdsValidator()
    {
        RuleFor(query => query.Ids)
            .NotNull()
            .Must(ids => ids is { Count: > 0 and <= CustomerGoodsLimits.MaxByIds } && ids.All(id => id != Guid.Empty) && ids.Distinct().Count() == ids.Count)
            .WithMessage($"Bitte 1 bis {CustomerGoodsLimits.MaxByIds} verschiedene Güter angeben.");
    }
}

/// <summary>«Neu» (R-KL-30); die Anzahl prüft der Handler (Regel <c>warehouse.goods.count_invalid</c>).</summary>
public sealed class CreateCustomerGoodsValidator : AbstractValidator<CreateCustomerGoods>
{
    public CreateCustomerGoodsValidator()
    {
        RuleFor(command => command.CustomerId).NotEmpty().WithMessage("Bitte einen Kunden wählen.");
    }
}

/// <summary>«Speichern» (R-KL-31): 1 bis 1000 verschiedene Güter.</summary>
public sealed class UpdateCustomerGoodsValidator : AbstractValidator<UpdateCustomerGoods>
{
    public UpdateCustomerGoodsValidator()
    {
        RuleFor(command => command.Rows)
            .NotNull()
            .Must(rows => rows is { Count: > 0 and <= CustomerGoodsLimits.MaxBatch })
            .WithMessage($"Bitte 1 bis {CustomerGoodsLimits.MaxBatch} Güter speichern.")
            .Must(rows => rows is null || rows.All(row => row is not null && row.Id != Guid.Empty))
            .WithMessage("Jede Zeile braucht ein Gut.")
            .Must(rows => rows is null || rows.Where(row => row is not null).Select(row => row.Id).Distinct().Count() == rows.Count(row => row is not null))
            .WithMessage("Ein Gut darf nur einmal vorkommen.");
    }
}

/// <summary>«Löschen» (R-KL-32).</summary>
public sealed class DeleteCustomerGoodsValidator : AbstractValidator<DeleteCustomerGoods>
{
    public DeleteCustomerGoodsValidator()
    {
        RuleFor(command => command.Goods).NotNull().Must(GoodsBatchValidation.IsValid).WithMessage(GoodsBatchValidation.Message);
    }
}

/// <summary>«Transfer» (R-KL-33).</summary>
public sealed class TransferCustomerGoodsValidator : AbstractValidator<TransferCustomerGoods>
{
    public TransferCustomerGoodsValidator()
    {
        RuleFor(command => command.Goods).NotNull().Must(GoodsBatchValidation.IsValid).WithMessage(GoodsBatchValidation.Message);
        RuleFor(command => command.TargetCustomerId).NotEmpty().WithMessage("Bitte den neuen Kunden wählen.");
    }
}

/// <summary>Güterliste (5.8).</summary>
public sealed class BuildGoodsListValidator : AbstractValidator<BuildGoodsList>
{
    public BuildGoodsListValidator()
    {
        RuleFor(query => query.CustomerId).NotEmpty().WithMessage("Bitte einen Kunden wählen.");
    }
}

/// <summary>Gemeinsame Prüfung der Auswahl von Löschen und Transfer.</summary>
internal static class GoodsBatchValidation
{
    public static readonly string Message =
        $"Bitte 1 bis {CustomerGoodsLimits.MaxBatch} verschiedene Güter wählen.";

    public static bool IsValid(IReadOnlyList<GoodVersion>? goods) =>
        goods is { Count: > 0 and <= CustomerGoodsLimits.MaxBatch }
        && goods.All(good => good is not null && good.GoodId != Guid.Empty)
        && goods.Select(good => good.GoodId).Distinct().Count() == goods.Count;
}
