using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Warehouse.Application.Wms.Pricing;

/// <summary>
/// Preisregel des Preismodells (WR-71, WR-72) über <see cref="WmsPriceRules"/>. Behebt F-WK-28: die Distanz ist die des
/// Lagerkunden bzw. der Wahl (nicht fest 1), die Schrittkosten zählen nur Etappen des Lagerkunden, ohne globale Tabelle.
/// </summary>
public sealed class WmsPriceCalculator(
    IWmsPricingStore pricing,
    IWmsClientReadStore clients,
    IWmsItemReadStore items,
    IWmsOrderGateway orders) : IWmsPriceCalculator
{
    /// <summary>Kurzname des Ports der Aufträge (Fehler «nicht verfügbar»).</summary>
    public const string OrderGatewayName = "wms_order_gateway";

    public async Task<Result<IReadOnlyList<WmsPriceLine>>> CalculateAsync(Guid clientId, WmsPriceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var positions = request.Positions ?? [];
        if (positions.Count > WmsPricingLimits.MaxItems)
        {
            return Result.Fail<IReadOnlyList<WmsPriceLine>>(WarehouseErrors.Rule(
                WmsPricingRuleNames.TooManyPositions, $"Höchstens {WmsPricingLimits.MaxItems} Positionen je Berechnung."));
        }

        if (positions.Select(position => position.Position).Distinct().Count() != positions.Count)
        {
            return Result.Fail<IReadOnlyList<WmsPriceLine>>(WarehouseErrors.Rule(
                WmsPricingRuleNames.PositionTwice, "Jede Positions-Nummer darf nur einmal vorkommen."));
        }

        if (positions.Any(position => position.Quantity <= 0m || position.Quantity > WmsValues.MaxQuantity))
        {
            return Result.Fail<IReadOnlyList<WmsPriceLine>>(WarehouseErrors.Rule(
                WmsPricingRuleNames.QuantityInvalid, "Die Menge jeder Position muss grösser als 0 sein."));
        }

        var context = await LoadAsync(clientId, positions.Select(position => position.ItemId).ToList(), cancellationToken).ConfigureAwait(false);
        if (context is null)
        {
            return Result.Fail<IReadOnlyList<WmsPriceLine>>(new NotFoundError("Lagerkunde", clientId));
        }

        var foreign = positions.FirstOrDefault(position => !context.Categories.ContainsKey(position.ItemId));
        if (foreign is not null)
        {
            return Result.Fail<IReadOnlyList<WmsPriceLine>>(WarehouseErrors.Rule(
                WmsRuleNames.ItemWrongClient, $"Der Artikel der Position {foreign.Position} gehört nicht zu diesem Lagerkunden."));
        }

        var lines = positions
            .Select(position =>
            {
                var price = WmsPriceRules.Price(new PriceFacts(
                    context.Categories[position.ItemId], position.OrderTypeNumber, context.DefaultDistanceId, context.Model));
                return new WmsPriceLine(position.Position, position.ItemId, price, Math.Round(price * position.Quantity, 2, MidpointRounding.AwayFromZero));
            })
            .ToList();
        return Result.Ok<IReadOnlyList<WmsPriceLine>>(lines);
    }

    public async Task<IReadOnlyList<WmsItemPrice>> ListItemPricesAsync(Guid clientId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        var context = await LoadAsync(clientId, [.. itemIds.Take(WmsPricingLimits.MaxItems)], cancellationToken).ConfigureAwait(false);
        if (context is null || context.Categories.Count == 0)
        {
            return [];
        }

        var lineTypes = await pricing.ListLineTypesAsync(cancellationToken).ConfigureAwait(false);
        var priced = context.Model.StepGroups.Select(group => group.LineTypeNumber).Distinct().Order().ToList();
        var result = new List<WmsItemPrice>();
        foreach (var itemId in itemIds.Where(context.Categories.ContainsKey).Distinct())
        {
            foreach (var distance in context.Distances.Where(distance => distance.ShowInPortal))
            {
                foreach (var lineType in priced)
                {
                    var price = WmsPriceRules.Price(new PriceFacts(context.Categories[itemId], lineType, distance.Id.Value, context.Model));
                    var name = lineTypes.FirstOrDefault(type => type.Number == lineType)?.Name
                        ?? lineType.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    result.Add(new WmsItemPrice(itemId, distance.Description, name, price));
                }
            }
        }

        return result;
    }

    public async Task<Result<IReadOnlyList<WmsStepCost>>> StepCostsAsync(
        Guid clientId,
        DateOnly from,
        DateOnly to,
        Guid? distanceId,
        CancellationToken cancellationToken)
    {
        if (to < from || to.DayNumber - from.DayNumber + 1 > WmsPricingLimits.MaxStepCostDays)
        {
            return Result.Fail<IReadOnlyList<WmsStepCost>>(WarehouseErrors.Rule(
                WmsPricingRuleNames.PeriodInvalid,
                $"Der Zeitraum umfasst 1 bis {WmsPricingLimits.MaxStepCostDays} Tage; «bis» liegt nicht vor «von»."));
        }

        var client = await clients.FindAsync(clientId, cancellationToken).ConfigureAwait(false);
        if (client is null || client.IsDeleted)
        {
            return Result.Fail<IReadOnlyList<WmsStepCost>>(new NotFoundError("Lagerkunde", clientId));
        }

        var model = await pricing.FindModelAsync(clientId, cancellationToken).ConfigureAwait(false);
        var distances = await pricing.ListDistancesAsync(clientId, cancellationToken).ConfigureAwait(false);
        if (distanceId is { } chosen && chosen != Guid.Empty && distances.All(distance => distance.Id.Value != chosen))
        {
            return Result.Fail<IReadOnlyList<WmsStepCost>>(WarehouseErrors.Rule(
                WmsClientRuleNames.DistanceNotOfClient, "Die Distanz gehört nicht zum Preismodell dieses Lagerkunden."));
        }

        if (model is null || model.StepGroups.Count == 0)
        {
            return Result.Ok<IReadOnlyList<WmsStepCost>>([]);
        }

        if (!orders.IsAvailable)
        {
            return Result.Fail<IReadOnlyList<WmsStepCost>>(IntegrationErrors.Unavailable(OrderGatewayName));
        }

        // Die WMS-Aufträge tragen kein Datum; den Zeitraum kennt nur der Auftrag (Port, je 200 Aufträge ein Aufruf).
        // Ein Auftrag über der Grenze wird nicht still weggelassen: sonst wären die Schrittkosten ohne Hinweis zu tief.
        var orderIds = await pricing.ListOrderIdsAsync(clientId, WmsPricingLimits.MaxOrders + 1, cancellationToken).ConfigureAwait(false);
        if (orderIds.Count > WmsPricingLimits.MaxOrders)
        {
            return Result.Fail<IReadOnlyList<WmsStepCost>>(WarehouseErrors.Rule(
                WmsPricingRuleNames.TooManyOrders,
                $"Der Lagerkunde hat mehr als {WmsPricingLimits.MaxOrders} WMS-Aufträge; die Schrittkosten lassen sich nicht vollständig berechnen."));
        }

        var taskIds = new List<Guid>();
        foreach (var chunk in orderIds.Distinct().Chunk(WmsClientLimits.MaxChunk))
        {
            taskIds.AddRange(await orders.ListTaskIdsAsync(chunk, from, to, true, cancellationToken).ConfigureAwait(false));
            if (taskIds.Count > WmsPricingLimits.MaxTasks)
            {
                return Result.Fail<IReadOnlyList<WmsStepCost>>(WarehouseErrors.Rule(
                    WmsPricingRuleNames.PeriodInvalid, $"Mehr als {WmsPricingLimits.MaxTasks} Etappen im Zeitraum; bitte kürzen."));
            }
        }

        var lines = await pricing.ListStepCostLinesAsync(taskIds, cancellationToken).ConfigureAwait(false);
        var facts = Facts(model, distances);
        var defaultDistance = distanceId is { } picked && picked != Guid.Empty ? picked : client.DefaultDistanceId?.Value;
        var rows = WmsPriceRules.StepCost(
            [.. lines.Select(line => new StepCostLineFact(line.TaskId, line.LineId, line.CategoryId, line.LineTypeNumber, line.Quantity, line.DeliveredQuantity))],
            facts,
            defaultDistance);
        var steps = model.Steps.ToDictionary(step => step.Id.Value);
        return Result.Ok<IReadOnlyList<WmsStepCost>>([.. rows.Select(row =>
        {
            var step = steps.GetValueOrDefault(row.StepId);
            return new WmsStepCost(row.TaskId, row.StepId, step?.Description ?? string.Empty, step?.SortOrder ?? 0, step?.LineTypeNumber ?? 0, row.Amount);
        })]);
    }

    /// <summary>Das Preismodell und die Distanzen als reine Daten.</summary>
    internal static PriceModelFacts Facts(WmsPriceModel? model, IReadOnlyList<WmsPriceDistance> distances) =>
        new(
            [.. distances.Select(distance => new PriceDistanceFact(distance.Id.Value, distance.KmFrom))],
            model is null ? [] : [.. model.StepGroups.Select(group => new PriceStepGroupFact(group.LineTypeNumber, group.StepId.Value))],
            model is null ? [] : [.. model.Prices.Select(price => new PriceEntryFact(price.CategoryId.Value, price.DistanceId.Value, price.StepId.Value, price.Price))]);

    private async Task<PriceContext?> LoadAsync(Guid clientId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct)
    {
        var client = await clients.FindAsync(clientId, ct).ConfigureAwait(false);
        if (client is null || client.IsDeleted)
        {
            return null;
        }

        var model = await pricing.FindModelAsync(clientId, ct).ConfigureAwait(false);
        var distances = await pricing.ListDistancesAsync(clientId, ct).ConfigureAwait(false);
        var found = await items.ListByIdsAsync(itemIds, ct).ConfigureAwait(false);
        var categories = found
            .Where(item => item.ClientId == client.Id)
            .ToDictionary(item => item.Id.Value, item => item.CategoryId?.Value);
        return new PriceContext(client.DefaultDistanceId?.Value, Facts(model, distances), distances, categories);
    }

    private sealed record PriceContext(
        Guid? DefaultDistanceId,
        PriceModelFacts Model,
        IReadOnlyList<WmsPriceDistance> Distances,
        IReadOnlyDictionary<Guid, Guid?> Categories);
}

/// <summary>Regelnamen der Preisberechnung, die der Kern nicht führt.</summary>
public static class WmsPricingRuleNames
{
    /// <summary>Zu viele Positionen bzw. Kundenartikel.</summary>
    public const string TooManyPositions = "wms.pricing.too_many_positions";

    /// <summary>Eine Positions-Nummer kommt doppelt vor.</summary>
    public const string PositionTwice = "wms.pricing.position_twice";

    /// <summary>Menge nicht grösser als 0.</summary>
    public const string QuantityInvalid = "wms.pricing.quantity_invalid";

    /// <summary>Zeitraum der Schrittkosten ungültig oder zu lang.</summary>
    public const string PeriodInvalid = "wms.pricing.period_invalid";

    /// <summary>Der Lagerkunde hat mehr WMS-Aufträge, als die Schrittkosten-Rechnung liest.</summary>
    public const string TooManyOrders = "wms.pricing.too_many_orders";

    /// <summary>Ein Schlüssel der Eingabe fehlt, ist doppelt oder unbekannt.</summary>
    public const string KeyInvalid = "wms.pricing.key_invalid";

    /// <summary>Unbekannte Auftragsart.</summary>
    public const string LineTypeUnknown = "wms.pricing.line_type_unknown";

    /// <summary>Kategorie gehört nicht zum Lagerkunden.</summary>
    public const string CategoryNotOfClient = "wms.pricing.category_not_of_client";

    /// <summary>Die Distanz ist die Vorgabe des Lagerkunden und lässt sich nicht entfernen.</summary>
    public const string DistanceInUse = "wms.pricing.distance_in_use";
}
