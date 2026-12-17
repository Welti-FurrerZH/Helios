using System.Globalization;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Pricing;
using Helios.Modules.Warehouse.Application.Wms.Reports;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Reports.Lists;

/// <summary>
/// L01 «Abrechnungsliste» (WR-M81; <c>usp_WMS_ORDE_GetOrderStepsCost</c>, Mappe <c>XS_Lager\Abrechnungsliste.xlsx</c>):
/// Etappen des Lagerkunden im Zeitraum mit «in Disposition anzeigen», je Prozessschritt des Preismodells die Menge, dazu
/// der Betrag. Den Betrag rechnet Teil 1 (<see cref="IWmsPriceCalculator.StepCostsAsync"/>), die Mengen dieselbe
/// Preisregel (<see cref="WmsReportRules.StepQuantities"/>). Eine Zeile je Etappe (das Original vervielfachte die Zeilen
/// über die Hilfstabellen und summierte den Betrag je Auftrag, FW-22).
/// </summary>
internal sealed class L01BillingReport(
    IWmsReportStore store,
    IWmsTaskDirectory tasks,
    IWmsPricingStore pricing,
    IWmsPriceCalculator calculator,
    WmsReportSettings settings)
    : WmsReportBase(settings)
{
    /// <inheritdoc />
    public override WmsReportKind Kind => WmsReportKind.Billing;

    /// <inheritdoc />
    protected override async Task<Result<WmsReportTable>> BuildAsync(WmsReportFilter filter, int maxRows, CancellationToken cancellationToken)
    {
        var clientId = ClientOf(filter);
        var from = filter.From.GetValueOrDefault();
        var to = filter.To.GetValueOrDefault();
        var client = (await store.ClientsAsync([clientId], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        if (client is null)
        {
            return Result.Fail<WmsReportTable>(new NotFoundError("Lagerkunde", clientId));
        }

        var costs = await calculator.StepCostsAsync(clientId, from, to, filter.DistanceId, cancellationToken).ConfigureAwait(false);
        if (costs.IsFailed)
        {
            return costs.ToResult<WmsReportTable>();
        }

        var taskById = (await tasks.ListTasksAsync(clientId, from, to, true, cancellationToken).ConfigureAwait(false))
            .Where(task => !task.IsDeleted)
            .GroupBy(task => task.TaskId)
            .ToDictionary(group => group.Key, group => group.First());
        var missing = costs.Value.Select(cost => cost.TaskId).Where(id => !taskById.ContainsKey(id)).Distinct().ToList();
        if (missing.Count > 0)
        {
            foreach (var (id, task) in await WmsReportTasks.GetAsync(tasks, missing, cancellationToken).ConfigureAwait(false))
            {
                taskById[id] = task;
            }
        }

        if (taskById.Count > maxRows)
        {
            return TooMany();
        }

        var model = await pricing.FindModelAsync(clientId, cancellationToken).ConfigureAwait(false);
        var distances = await pricing.ListDistancesAsync(clientId, cancellationToken).ConfigureAwait(false);
        var steps = model?.Steps ?? [];
        var lines = taskById.Count == 0
            ? []
            : await pricing.ListStepCostLinesAsync([.. taskById.Keys], cancellationToken).ConfigureAwait(false);
        var facts = Facts(model, distances);
        var distanceId = filter.DistanceId ?? client.DefaultDistanceId;
        var quantities = WmsReportRules.StepQuantities(
            [.. lines.Select(line => new StepCostLineFact(line.TaskId, line.LineId, line.CategoryId, line.LineTypeNumber, line.Quantity, line.DeliveredQuantity))],
            facts,
            distanceId);
        var amounts = costs.Value.GroupBy(cost => cost.TaskId).ToDictionary(group => group.Key, group => group.Sum(cost => cost.Amount));

        var fixedColumns = Definition.Columns;
        var stepColumns = steps
            .Select(step => new WmsReportColumnDto(
                WmsReportColumnKeys.StepPrefix + step.Id.Value.ToString("N", CultureInfo.InvariantCulture),
                string.IsNullOrWhiteSpace(step.Description) ? "Schritt" : step.Description.Trim(),
                WmsReportValueKind.Decimal,
                14))
            .ToList();
        var columns = new List<WmsReportColumnDto>(fixedColumns.Count + stepColumns.Count);
        columns.AddRange(fixedColumns.Take(3));
        columns.AddRange(stepColumns);
        columns.AddRange(fixedColumns.Skip(3));

        var rows = new List<IReadOnlyList<object?>>(taskById.Count);
        var stepTotals = new decimal[steps.Count];
        var amountTotal = 0m;
        foreach (var task in taskById.Values.OrderBy(task => task.DateFrom).ThenBy(task => task.OrderNumber).ThenBy(task => task.TaskNumber))
        {
            var row = new List<object?>(columns.Count)
            {
                WmsReportRules.OrderTask(task.OrderNumber, task.TaskNumber),
                task.OrderTitle,
                task.FirstDeliveryAddressName,
            };
            for (var index = 0; index < steps.Count; index++)
            {
                var quantity = quantities.GetValueOrDefault((task.TaskId, steps[index].Id.Value));
                stepTotals[index] += quantity;
                row.Add(quantity);
            }

            var amount = amounts.GetValueOrDefault(task.TaskId);
            amountTotal += amount;
            row.Add(task.DateFrom);
            row.Add(amount);
            rows.Add(row);
        }

        var totals = new List<object?> { null, null, null };
        totals.AddRange(stepTotals.Cast<object?>());
        totals.Add(null);
        totals.Add(amountTotal);
        return Result.Ok(new WmsReportTable(columns, rows, totals, []));
    }

    /// <summary>Preismodell und Distanzen als reine Daten (wie <c>WmsPriceCalculator.Facts</c> von Teil 1).</summary>
    internal static PriceModelFacts Facts(WmsPriceModel? model, IReadOnlyList<WmsPriceDistance> distances) =>
        new(
            [.. distances.Select(distance => new PriceDistanceFact(distance.Id.Value, distance.KmFrom))],
            model is null ? [] : [.. model.StepGroups.Select(group => new PriceStepGroupFact(group.LineTypeNumber, group.StepId.Value))],
            model is null ? [] : [.. model.Prices.Select(price => new PriceEntryFact(price.CategoryId.Value, price.DistanceId.Value, price.StepId.Value, price.Price))]);
}
