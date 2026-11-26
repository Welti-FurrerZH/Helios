using FluentResults;
using FluentValidation;
using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Domain.Prices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Item.Application.Prices;

// ---------------------------------------------------------------------------
// Preis anlegen (ein Artikel in einer Periode)
// ---------------------------------------------------------------------------

public sealed record CreateItemPrice(Guid PeriodId, Guid ItemId, decimal Price) : ICommand<Guid>;

public sealed class CreateItemPriceValidator : AbstractValidator<CreateItemPrice>
{
    public CreateItemPriceValidator()
    {
        RuleFor(command => command.PeriodId).NotEmpty();
        RuleFor(command => command.ItemId).NotEmpty().WithMessage("Bitte einen Artikel wählen.");
        RuleFor(command => command.Price).ValidPrice();
    }
}

public sealed class CreateItemPriceHandler(
    IItemPriceRepository repository,
    IPriceListPeriodRepository periods,
    IItemRepository items,
    ICurrentUser currentUser)
    : ICommandHandler<CreateItemPrice, Guid>
{
    public async Task<Result<Guid>> Handle(CreateItemPrice command, CancellationToken cancellationToken)
    {
        var permission = ItemPriceSupport.EnsurePermission(currentUser, ItemPricePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var periodId = PriceListPeriodId.From(command.PeriodId);
        if (!await periods.ExistsAsync(periodId, cancellationToken))
        {
            return Result.Fail<Guid>(ItemPriceSupport.Rule(
                ItemPriceSupport.PeriodNotFoundRule, "Die Periode der Preisliste ist nicht (mehr) vorhanden."));
        }

        var itemId = ItemId.From(command.ItemId);
        if (!await items.ExistsAsync(itemId, cancellationToken))
        {
            return Result.Fail<Guid>(ItemPriceSupport.Rule(
                ItemPriceSupport.ItemNotFoundRule, "Der gewählte Artikel ist nicht (mehr) vorhanden."));
        }

        // Das Altsystem lässt denselben Artikel mehrfach in einer Periode zu; welcher Preis dann
        // gilt, ist Zufall (TOP 1 ohne Sortierung).
        var existing = await repository.ListByPeriodAsync(periodId, onlyActiveItems: false, cancellationToken);
        if (existing.Any(price => price.ItemId == itemId))
        {
            return Result.Fail<Guid>(ItemPriceSupport.Rule(
                ItemPriceSupport.DuplicateRule, "Der Artikel hat in dieser Periode bereits einen Preis."));
        }

        try
        {
            var price = ItemPrice.Create(ItemPriceId.New(), periodId, itemId, command.Price);

            await repository.AddAsync(price, cancellationToken);
            return Result.Ok(price.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Mehrere Artikel in eine Periode aufnehmen (Altsystem: Schaltfläche «Auswahl»)
// ---------------------------------------------------------------------------

/// <summary>
/// Nimmt Artikel mit einem Anfangspreis in die Periode auf. Artikel, die dort schon einen Preis
/// haben, werden übergangen. Liefert die Anzahl der aufgenommenen Artikel.
/// </summary>
public sealed record AddItemPrices(Guid PeriodId, IReadOnlyList<Guid> ItemIds, decimal Price) : ICommand<int>;

public sealed class AddItemPricesValidator : AbstractValidator<AddItemPrices>
{
    public AddItemPricesValidator()
    {
        RuleFor(command => command.PeriodId).NotEmpty();
        RuleFor(command => command.ItemIds)
            .NotEmpty().WithMessage("Bitte mindestens einen Artikel wählen.")
            .Must(ids => ids is null || ids.Count <= ItemPriceSupport.MaxItemsPerCall)
            .WithMessage($"Höchstens {ItemPriceSupport.MaxItemsPerCall} Artikel auf einmal.");
        RuleFor(command => command.Price).ValidPrice();
    }
}

public sealed class AddItemPricesHandler(
    IItemPriceRepository repository,
    IPriceListPeriodRepository periods,
    IItemRepository items,
    ICurrentUser currentUser)
    : ICommandHandler<AddItemPrices, int>
{
    public async Task<Result<int>> Handle(AddItemPrices command, CancellationToken cancellationToken)
    {
        var permission = ItemPriceSupport.EnsurePermission(currentUser, ItemPricePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var periodId = PriceListPeriodId.From(command.PeriodId);
        if (!await periods.ExistsAsync(periodId, cancellationToken))
        {
            return Result.Fail<int>(ItemPriceSupport.Rule(
                ItemPriceSupport.PeriodNotFoundRule, "Die Periode der Preisliste ist nicht (mehr) vorhanden."));
        }

        var wanted = (command.ItemIds ?? [])
            .Where(id => id != Guid.Empty)
            .Distinct()
            .Take(ItemPriceSupport.MaxItemsPerCall)
            .Select(ItemId.From)
            .ToList();

        var existing = (await repository.ListByPeriodAsync(periodId, onlyActiveItems: false, cancellationToken))
            .Select(price => price.ItemId)
            .ToHashSet();

        try
        {
            var added = new List<ItemPrice>();
            foreach (var itemId in wanted.Where(id => !existing.Contains(id)))
            {
                if (!await items.ExistsAsync(itemId, cancellationToken))
                {
                    return Result.Fail<int>(ItemPriceSupport.Rule(
                        ItemPriceSupport.ItemNotFoundRule, "Einer der gewählten Artikel ist nicht (mehr) vorhanden."));
                }

                added.Add(ItemPrice.Create(ItemPriceId.New(), periodId, itemId, command.Price));
            }

            if (added.Count > 0)
            {
                await repository.AddRangeAsync(added, cancellationToken);
            }

            return Result.Ok(added.Count);
        }
        catch (DomainException exception)
        {
            return Result.Fail<int>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Preise einer Periode in eine andere kopieren (Altsystem: Schaltfläche «Kopieren»,
// usp_ITEM_CopyPriceLists)
// ---------------------------------------------------------------------------

/// <summary>
/// Kopiert die Preise der aktiven Artikel der Quellperiode in die Zielperiode. Artikel, die im
/// Ziel schon einen Preis haben, werden übergangen. Liefert die Anzahl der kopierten Preise.
/// </summary>
/// <remarks>
/// Das Altsystem kopiert ohne Prüfung: Ein zweites Kopieren legt jeden Preis doppelt an
/// (<c>usp_ITEM_CopyPriceLists.sql:50</c>).
/// </remarks>
public sealed record CopyItemPrices(Guid SourcePeriodId, Guid TargetPeriodId) : ICommand<int>;

public sealed class CopyItemPricesValidator : AbstractValidator<CopyItemPrices>
{
    public CopyItemPricesValidator()
    {
        RuleFor(command => command.SourcePeriodId).NotEmpty();
        RuleFor(command => command.TargetPeriodId).NotEmpty();
    }
}

public sealed class CopyItemPricesHandler(
    IItemPriceRepository repository,
    IPriceListPeriodRepository periods,
    ICurrentUser currentUser)
    : ICommandHandler<CopyItemPrices, int>
{
    public async Task<Result<int>> Handle(CopyItemPrices command, CancellationToken cancellationToken)
    {
        var permission = ItemPriceSupport.EnsurePermission(currentUser, ItemPricePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (command.SourcePeriodId == command.TargetPeriodId)
        {
            return Result.Fail<int>(ItemPriceSupport.Rule(
                ItemPriceSupport.CopySamePeriodRule, "Quelle und Ziel der Kopie müssen verschiedene Perioden sein."));
        }

        var sourceId = PriceListPeriodId.From(command.SourcePeriodId);
        var targetId = PriceListPeriodId.From(command.TargetPeriodId);

        if (!await periods.ExistsAsync(sourceId, cancellationToken))
        {
            return Result.Fail<int>(ItemPriceSupport.PeriodNotFound(command.SourcePeriodId));
        }

        if (!await periods.ExistsAsync(targetId, cancellationToken))
        {
            return Result.Fail<int>(ItemPriceSupport.PeriodNotFound(command.TargetPeriodId));
        }

        var source = await repository.ListByPeriodAsync(sourceId, onlyActiveItems: true, cancellationToken);
        var inTarget = (await repository.ListByPeriodAsync(targetId, onlyActiveItems: false, cancellationToken))
            .Select(price => price.ItemId)
            .ToHashSet();

        try
        {
            var copies = new List<ItemPrice>();
            foreach (var price in source.OrderBy(entry => entry.Id.Value))
            {
                // Trägt die Quelle (übernommene Altdaten) einen Artikel doppelt, zählt der erste.
                if (inTarget.Add(price.ItemId))
                {
                    copies.Add(ItemPrice.Create(ItemPriceId.New(), targetId, price.ItemId, price.Price));
                }
            }

            if (copies.Count > 0)
            {
                await repository.AddRangeAsync(copies, cancellationToken);
            }

            return Result.Ok(copies.Count);
        }
        catch (DomainException exception)
        {
            return Result.Fail<int>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Preis ändern
// ---------------------------------------------------------------------------

public sealed record UpdateItemPrice(Guid Id, uint ExpectedVersion, decimal Price) : ICommand;

public sealed class UpdateItemPriceValidator : AbstractValidator<UpdateItemPrice>
{
    public UpdateItemPriceValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Price).ValidPrice();
    }
}

public sealed class UpdateItemPriceHandler(
    IItemPriceRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateItemPrice>
{
    public async Task<Result> Handle(UpdateItemPrice command, CancellationToken cancellationToken)
    {
        var permission = ItemPriceSupport.EnsurePermission(currentUser, ItemPricePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var price = await repository.GetByIdAsync(ItemPriceId.From(command.Id), cancellationToken);
        if (price is null)
        {
            return Result.Fail(ItemPriceSupport.PriceNotFound(command.Id));
        }

        if (price.Version != command.ExpectedVersion)
        {
            return Result.Fail(ItemPriceSupport.ChangedByAnotherUser("Der Preis"));
        }

        try
        {
            price.ChangePrice(command.Price);

            repository.Update(price);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Preis löschen (die Zeile bleibt als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeleteItemPrice(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteItemPriceValidator : AbstractValidator<DeleteItemPrice>
{
    public DeleteItemPriceValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteItemPriceHandler(
    IItemPriceRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteItemPrice>
{
    public async Task<Result> Handle(DeleteItemPrice command, CancellationToken cancellationToken)
    {
        var permission = ItemPriceSupport.EnsurePermission(currentUser, ItemPricePermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var price = await repository.GetByIdAsync(ItemPriceId.From(command.Id), cancellationToken);
        if (price is null)
        {
            return Result.Fail(ItemPriceSupport.PriceNotFound(command.Id));
        }

        if (price.Version != command.ExpectedVersion)
        {
            return Result.Fail(ItemPriceSupport.ChangedByAnotherUser("Der Preis"));
        }

        repository.Remove(price);
        return Result.Ok();
    }
}
