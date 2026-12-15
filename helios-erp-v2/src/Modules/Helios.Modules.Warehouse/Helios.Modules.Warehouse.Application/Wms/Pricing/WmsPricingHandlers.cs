using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Wms.Pricing;

/// <summary>Das Preismodell eines Lagerkunden mit Distanzen, Kategorien und Auftragsarten.</summary>
public sealed class GetWmsPriceModelHandler(
    IWmsPricingStore pricing,
    IWmsClientReadStore clients,
    IWmsItemReadStore items,
    ICurrentUser currentUser) : IQueryHandler<GetWmsPriceModel, WmsPriceModelDto>
{
    public async Task<Result<WmsPriceModelDto>> Handle(GetWmsPriceModel query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.PriceModelsView);
        if (access.IsFailed)
        {
            return Result.Fail<WmsPriceModelDto>(access.Errors);
        }

        var client = await clients.FindAsync(query.ClientId, cancellationToken).ConfigureAwait(false);
        if (client is null || client.IsDeleted)
        {
            return Result.Fail<WmsPriceModelDto>(WmsClientSupport.NotFound(query.ClientId));
        }

        var model = await pricing.FindModelAsync(query.ClientId, cancellationToken).ConfigureAwait(false);
        var distances = await pricing.ListDistancesAsync(query.ClientId, cancellationToken).ConfigureAwait(false);
        var categories = await items.ListCategoriesAsync(query.ClientId, null, WmsItemLimits.MaxMasterDataRows, cancellationToken).ConfigureAwait(false);
        var lineTypes = await pricing.ListLineTypesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Ok(WmsPricingMapping.ToDto(client, model, distances, categories, lineTypes));
    }
}

/// <summary>
/// Speichert das Preismodell als Ganzes (WR-70): Stufen, Stufengruppen, Distanzen und Preise der Eingabe ersetzen die
/// bisherigen. Kategorien müssen zum Lagerkunden gehören, Auftragsarten bekannt sein; die Distanz des Lagerkunden lässt
/// sich nicht entfernen.
/// </summary>
public sealed class SaveWmsPriceModelHandler(
    IWmsPriceModelRepository models,
    IWmsClientReadStore clients,
    IWmsItemReadStore items,
    IWmsPricingStore pricing,
    ICurrentUser currentUser) : ICommandHandler<SaveWmsPriceModel, Guid>
{
    public async Task<Result<Guid>> Handle(SaveWmsPriceModel command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.PriceModelsEdit);
        if (access.IsFailed)
        {
            return Result.Fail<Guid>(access.Errors);
        }

        var client = await clients.FindAsync(command.ClientId, cancellationToken).ConfigureAwait(false);
        if (client is null || client.IsDeleted)
        {
            return Result.Fail<Guid>(WmsClientSupport.NotFound(command.ClientId));
        }

        var model = await models.GetByClientAsync(client.Id, cancellationToken).ConfigureAwait(false);
        if (model is null ? command.ExpectedVersion is not null : command.ExpectedVersion != model.Version)
        {
            return Result.Fail<Guid>(WmsClientSupport.Changed());
        }

        var input = command.Input;
        var distances = await models.ListDistancesAsync(client.Id, cancellationToken).ConfigureAwait(false);
        var lineTypes = await pricing.ListLineTypesAsync(cancellationToken).ConfigureAwait(false);
        var categoryIds = input.Prices.Select(price => price.CategoryId).Distinct().ToList();
        var known = await items.MasterDataAsync([], categoryIds, [], cancellationToken).ConfigureAwait(false);
        var check = WmsPriceModelPlan.Check(input, model, distances, lineTypes.Select(type => type.Number).ToHashSet(), client.Id, known);
        if (check.IsFailed)
        {
            return Result.Fail<Guid>(check.Errors);
        }

        var removed = WmsPriceModelPlan.RemovedDistances(input, distances);
        if (client.DefaultDistanceId is { } fixedDistance && removed.Exists(distance => distance.Id == fixedDistance))
        {
            return Result.Fail<Guid>(WarehouseErrors.Rule(
                WmsPricingRuleNames.DistanceInUse,
                "Die Distanz ist die Vorgabe des Lagerkunden und lässt sich nicht entfernen."));
        }

        try
        {
            var target = model ?? WmsPriceModel.Create(WmsPriceModelId.New(), client.Id, input.Description);
            var distanceIds = await SyncDistancesAsync(input, distances, removed, target, client.Id, cancellationToken).ConfigureAwait(false);
            var stepIds = WmsPriceModelPlan.SyncSteps(input, target);
            WmsPriceModelPlan.SyncStepGroups(input, target, stepIds);
            WmsPriceModelPlan.SyncPrices(input, target, distanceIds, stepIds);
            target.Describe(input.Description);
            if (model is null)
            {
                models.Add(target);
            }
            else
            {
                models.Update(target);
            }

            return Result.Ok(target.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(WarehouseErrors.FromException(exception));
        }
    }

    private async Task<Dictionary<string, WmsPriceDistanceId>> SyncDistancesAsync(
        WmsPriceModelInput input,
        IReadOnlyList<WmsPriceDistance> existing,
        IReadOnlyList<WmsPriceDistance> removed,
        WmsPriceModel model,
        WmsClientId clientId,
        CancellationToken ct)
    {
        foreach (var distance in removed)
        {
            foreach (var price in model.Prices.Where(price => price.DistanceId == distance.Id).ToList())
            {
                model.RemovePrice(price.CategoryId, price.DistanceId, price.StepId);
            }

            var tracked = await models.GetDistanceAsync(distance.Id, ct).ConfigureAwait(false);
            if (tracked is not null)
            {
                models.RemoveDistance(tracked);
            }
        }

        var ids = new Dictionary<string, WmsPriceDistanceId>(StringComparer.Ordinal);
        foreach (var distance in input.Distances)
        {
            if (distance.Id is { } id)
            {
                var current = existing.First(row => row.Id.Value == id);
                if (WmsPriceModelPlan.DistanceChanged(current, distance))
                {
                    var tracked = await models.GetDistanceAsync(current.Id, ct).ConfigureAwait(false)
                        ?? throw new BusinessRuleViolationException(Clients.WmsClientRuleNames.DistanceNotOfClient, "Die Distanz wurde gleichzeitig entfernt.");
                    tracked.Update(distance.Description, distance.KmFrom, distance.KmTo, distance.ShowInPortal);
                }

                ids[distance.Key.Trim()] = current.Id;
            }
            else
            {
                var created = WmsPriceDistance.Create(
                    WmsPriceDistanceId.New(), clientId, distance.Description, distance.KmFrom, distance.KmTo, distance.ShowInPortal);
                models.AddDistance(created);
                ids[distance.Key.Trim()] = created.Id;
            }
        }

        return ids;
    }
}

/// <summary>Preis je Kundenartikel des Lagerkunden für eine Auftragsart (WR-71); nur Anmeldung.</summary>
public sealed class CalculateWmsPricesHandler(
    IWmsPricingStore pricing,
    IWmsClientReadStore clients,
    IWmsItemReadStore items,
    ICurrentUser currentUser) : IQueryHandler<CalculateWmsPrices, IReadOnlyList<WmsItemPriceDto>>
{
    public async Task<Result<IReadOnlyList<WmsItemPriceDto>>> Handle(CalculateWmsPrices query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = WarehousePermissions.EnsureSignedIn(currentUser);
        if (access.IsFailed)
        {
            return Result.Fail<IReadOnlyList<WmsItemPriceDto>>(access.Errors);
        }

        var client = await clients.FindAsync(query.ClientId, cancellationToken).ConfigureAwait(false);
        if (client is null || client.IsDeleted)
        {
            return Result.Fail<IReadOnlyList<WmsItemPriceDto>>(WmsClientSupport.NotFound(query.ClientId));
        }

        var model = await pricing.FindModelAsync(query.ClientId, cancellationToken).ConfigureAwait(false);
        var distances = await pricing.ListDistancesAsync(query.ClientId, cancellationToken).ConfigureAwait(false);
        var facts = WmsPriceCalculator.Facts(model, distances);
        var distance = Domain.Wms.Rules.WmsPriceRules.Distance(client.DefaultDistanceId?.Value, facts.Distances);
        var found = await items.ListByIdsAsync([.. query.ItemIds.Distinct()], cancellationToken).ConfigureAwait(false);
        var byId = found.Where(item => item.ClientId == client.Id).ToDictionary(item => item.Id.Value);
        var result = query.ItemIds
            .Distinct()
            .Where(byId.ContainsKey)
            .Select(itemId => new WmsItemPriceDto(
                itemId,
                query.LineTypeNumber,
                distance,
                Domain.Wms.Rules.WmsPriceRules.Price(new Domain.Wms.Rules.PriceFacts(
                    byId[itemId].CategoryId?.Value, query.LineTypeNumber, client.DefaultDistanceId?.Value, facts))))
            .ToList();
        return Result.Ok<IReadOnlyList<WmsItemPriceDto>>(result);
    }
}

/// <summary>Abbildung des Preismodells auf das DTO.</summary>
internal static class WmsPricingMapping
{
    public static WmsPriceModelDto ToDto(
        WmsClient client,
        WmsPriceModel? model,
        IReadOnlyList<WmsPriceDistance> distances,
        IReadOnlyList<WmsItemCategory> categories,
        IReadOnlyList<WmsLineType> lineTypes) =>
        new(
            client.Id.Value,
            model?.Id.Value,
            model?.Version,
            model?.Description ?? string.Empty,
            client.DefaultDistanceId?.Value,
            model is null ? [] : [.. model.Steps.Select(step => new WmsPriceStepDto(step.Id.Value, step.LineTypeNumber, step.Description, step.SortOrder))],
            model is null
                ? []
                : [.. model.StepGroups
                    .OrderBy(group => group.LineTypeNumber)
                    .ThenBy(group => group.Id)
                    .Select(group => new WmsPriceStepGroupDto(group.Id, group.LineTypeNumber, group.StepId.Value, group.Description))],
            [.. distances.Select(distance => new WmsPriceDistanceDto(
                distance.Id.Value, distance.Description, distance.KmFrom, distance.KmTo, distance.ShowInPortal))],
            model is null
                ? []
                : [.. model.Prices.Select(price => new WmsPriceEntryDto(price.CategoryId.Value, price.DistanceId.Value, price.StepId.Value, price.Price))],
            [.. categories.Select(category => new WmsPriceCategoryDto(category.Id.Value, category.Number, category.Name))],
            [.. lineTypes.Select(type => new WmsLineTypeDto(type.Number, type.Letter, type.Name))]);
}
