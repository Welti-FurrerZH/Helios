using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Domain.Wms;

namespace Helios.Modules.Warehouse.Application.Wms.Pricing;

/// <summary>
/// Prüft und überträgt die Eingabe des Preismodells (WR-70) auf das Aggregat. Rein: liest nichts, speichert nichts.
/// </summary>
internal static class WmsPriceModelPlan
{
    /// <summary>Schlüssel, Ids, Auftragsarten, Kategorien und Verweise der Eingabe.</summary>
    public static Result Check(
        WmsPriceModelInput input,
        WmsPriceModel? model,
        IReadOnlyList<WmsPriceDistance> distances,
        IReadOnlySet<int> lineTypes,
        WmsClientId clientId,
        WmsItemMasterDataSet known)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Steps.Count > WmsPricingLimits.MaxParts
            || input.Distances.Count > WmsPricingLimits.MaxParts
            || input.StepGroups.Count > WmsPricingLimits.MaxParts
            || input.Prices.Count > WmsPricingLimits.MaxPrices)
        {
            return Fail(WmsPricingRuleNames.KeyInvalid, "Das Preismodell hat zu viele Stufen, Distanzen, Stufengruppen oder Preise.");
        }

        var stepKeys = Keys(input.Steps.Select(step => step.Key));
        if (stepKeys is null)
        {
            return Fail(WmsPricingRuleNames.KeyInvalid, "Jede Stufe braucht einen eigenen Schlüssel.");
        }

        var distanceKeys = Keys(input.Distances.Select(distance => distance.Key));
        if (distanceKeys is null)
        {
            return Fail(WmsPricingRuleNames.KeyInvalid, "Jede Distanz braucht einen eigenen Schlüssel.");
        }

        var stepIds = input.Steps.Where(step => step.Id is not null).Select(step => step.Id!.Value).ToList();
        var modelSteps = model?.Steps.Select(step => step.Id.Value).ToHashSet() ?? [];
        if (stepIds.Distinct().Count() != stepIds.Count || stepIds.Any(id => !modelSteps.Contains(id)))
        {
            return Fail(WmsRuleNames.PriceStepUnknown, "Eine Stufe gehört nicht zu diesem Preismodell.");
        }

        var distanceIds = input.Distances.Where(distance => distance.Id is not null).Select(distance => distance.Id!.Value).ToList();
        var clientDistances = distances.Select(distance => distance.Id.Value).ToHashSet();
        if (distanceIds.Distinct().Count() != distanceIds.Count || distanceIds.Any(id => !clientDistances.Contains(id)))
        {
            return Fail(Clients.WmsClientRuleNames.DistanceNotOfClient, "Eine Distanz gehört nicht zu diesem Lagerkunden.");
        }

        var unknownType = input.Steps.Select(step => step.LineTypeNumber)
            .Concat(input.StepGroups.Select(group => group.LineTypeNumber))
            .FirstOrDefault(number => !LineTypeKnown(number, lineTypes), int.MinValue);
        if (unknownType != int.MinValue)
        {
            return Fail(WmsPricingRuleNames.LineTypeUnknown, $"Die Auftragsart {unknownType} ist unbekannt.");
        }

        var groups = input.StepGroups.Select(group => (group.LineTypeNumber, Key: (group.StepKey ?? string.Empty).Trim())).ToList();
        if (groups.Any(group => !stepKeys.Contains(group.Key)) || groups.Distinct().Count() != groups.Count)
        {
            return Fail(WmsPricingRuleNames.KeyInvalid, "Eine Stufengruppe verweist auf eine unbekannte Stufe oder kommt doppelt vor.");
        }

        var prices = input.Prices
            .Select(price => (price.CategoryId, Distance: (price.DistanceKey ?? string.Empty).Trim(), Step: (price.StepKey ?? string.Empty).Trim()))
            .ToList();
        if (prices.Any(price => !distanceKeys.Contains(price.Distance) || !stepKeys.Contains(price.Step)) || prices.Distinct().Count() != prices.Count)
        {
            return Fail(WmsPricingRuleNames.KeyInvalid, "Ein Preis verweist auf eine unbekannte Distanz oder Stufe oder kommt doppelt vor.");
        }

        if (input.Prices.Any(price => price.Price < 0m))
        {
            return Fail(WmsRuleNames.PriceNegative, "Ein Preis ist nie negativ.");
        }

        foreach (var categoryId in input.Prices.Select(price => price.CategoryId).Distinct())
        {
            if (!known.Categories.TryGetValue(categoryId, out var category) || category.ClientId != clientId)
            {
                return Fail(WmsPricingRuleNames.CategoryNotOfClient, "Eine Kategorie der Preise gehört nicht zu diesem Lagerkunden.");
            }
        }

        return Result.Ok();
    }

    /// <summary>Stufen: fehlende entfernen (mit Stufengruppen und Preisen), bestehende ändern, neue anlegen.</summary>
    public static Dictionary<string, WmsPriceStepId> SyncSteps(WmsPriceModelInput input, WmsPriceModel model)
    {
        var wanted = input.Steps.Where(step => step.Id is not null).Select(step => step.Id!.Value).ToHashSet();
        foreach (var step in model.Steps.Where(step => !wanted.Contains(step.Id.Value)).ToList())
        {
            model.RemoveStep(step.Id);
        }

        var ids = new Dictionary<string, WmsPriceStepId>(StringComparer.Ordinal);
        foreach (var step in input.Steps)
        {
            if (step.Id is { } id)
            {
                var stepId = WmsPriceStepId.From(id);
                var current = model.Steps.First(row => row.Id == stepId);
                if (current.LineTypeNumber != step.LineTypeNumber || current.Description != (step.Description ?? string.Empty).Trim() || current.SortOrder != step.SortOrder)
                {
                    model.UpdateStep(stepId, step.LineTypeNumber, step.Description ?? string.Empty, step.SortOrder);
                }

                ids[step.Key.Trim()] = stepId;
            }
            else
            {
                ids[step.Key.Trim()] = model.AddStep(WmsPriceStepId.New(), step.LineTypeNumber, step.Description ?? string.Empty, step.SortOrder).Id;
            }
        }

        return ids;
    }

    /// <summary>
    /// Stufengruppen: je (Auftragsart, Stufe) eine; fehlende entfernen, neue anlegen, bestehende behalten. Ändert die
    /// Eingabe nur die Bezeichnung einer bestehenden Gruppe, wird die Gruppe ersetzt (die Oberstufe bleibt): der Kern
    /// kennt kein Ändern einer Stufengruppe.
    /// </summary>
    public static void SyncStepGroups(WmsPriceModelInput input, WmsPriceModel model, IReadOnlyDictionary<string, WmsPriceStepId> stepIds)
    {
        var wanted = input.StepGroups
            .Select(group => (group.LineTypeNumber, StepId: stepIds[(group.StepKey ?? string.Empty).Trim()], Description: (group.Description ?? string.Empty).Trim()))
            .ToList();
        var keep = new HashSet<(int, WmsPriceStepId)>();
        foreach (var group in model.StepGroups.ToList())
        {
            var key = (group.LineTypeNumber, group.StepId);
            var index = wanted.FindIndex(entry => entry.LineTypeNumber == key.LineTypeNumber && entry.StepId == key.StepId);
            if (index < 0 || !keep.Add(key))
            {
                model.RemoveStepGroup(group.Id);
                continue;
            }

            var description = wanted[index].Description;
            if (!string.Equals(group.Description, description, StringComparison.Ordinal))
            {
                model.RemoveStepGroup(group.Id);
                model.AddStepGroup(group.LineTypeNumber, group.StepId, group.ParentStepId, description);
            }
        }

        foreach (var entry in wanted.Where(entry => !keep.Contains((entry.LineTypeNumber, entry.StepId))))
        {
            model.AddStepGroup(entry.LineTypeNumber, entry.StepId, null, entry.Description);
        }
    }

    /// <summary>Preise: fehlende entfernen, geänderte und neue setzen.</summary>
    public static void SyncPrices(
        WmsPriceModelInput input,
        WmsPriceModel model,
        IReadOnlyDictionary<string, WmsPriceDistanceId> distanceIds,
        IReadOnlyDictionary<string, WmsPriceStepId> stepIds)
    {
        var wanted = input.Prices.ToDictionary(
            price => (Category: WmsItemCategoryId.From(price.CategoryId), Distance: distanceIds[price.DistanceKey.Trim()], Step: stepIds[price.StepKey.Trim()]),
            price => price.Price);
        foreach (var price in model.Prices.ToList())
        {
            if (!wanted.ContainsKey((price.CategoryId, price.DistanceId, price.StepId)))
            {
                model.RemovePrice(price.CategoryId, price.DistanceId, price.StepId);
            }
        }

        foreach (var (key, amount) in wanted)
        {
            var current = model.Prices.FirstOrDefault(price => price.CategoryId == key.Category && price.DistanceId == key.Distance && price.StepId == key.Step);
            if (current is null || current.Price != amount)
            {
                model.SetPrice(key.Category, key.Distance, key.Step, amount);
            }
        }
    }

    /// <summary>Distanzen des Lagerkunden, die in der Eingabe fehlen.</summary>
    public static List<WmsPriceDistance> RemovedDistances(WmsPriceModelInput input, IReadOnlyList<WmsPriceDistance> distances)
    {
        var wanted = input.Distances.Where(distance => distance.Id is not null).Select(distance => distance.Id!.Value).ToHashSet();
        return [.. distances.Where(distance => !wanted.Contains(distance.Id.Value))];
    }

    /// <summary>Die Eingabe ändert die Distanz.</summary>
    public static bool DistanceChanged(WmsPriceDistance current, WmsPriceDistanceInput input) =>
        current.Description != (input.Description ?? string.Empty).Trim()
        || current.KmFrom != input.KmFrom
        || current.KmTo != input.KmTo
        || current.ShowInPortal != input.ShowInPortal;

    private static bool LineTypeKnown(int number, IReadOnlySet<int> lineTypes) =>
        lineTypes.Count == 0 ? number > 0 : lineTypes.Contains(number);

    private static HashSet<string>? Keys(IEnumerable<string?> keys)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        foreach (var key in keys)
        {
            var trimmed = (key ?? string.Empty).Trim();
            if (trimmed.Length == 0 || trimmed.Length > WmsPricingLimits.MaxKeyLength || !result.Add(trimmed))
            {
                return null;
            }
        }

        return result;
    }

    private static Result Fail(string rule, string message) => Result.Fail(WarehouseErrors.Rule(rule, message));
}
