using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Pricing;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Orders;

/// <summary>Kundenartikel-Zeile mit ihren Seriennummern.</summary>
public sealed record WmsTaskLineDto(WmsTaskLineView Line, IReadOnlyList<string> SerialNumbers);

/// <summary>Etappe eines Lagerauftrags: Kopf über den Port, Lagerkunde, Sperre, Zeilen mit Seriennummern.</summary>
public sealed record WmsTaskDto(WmsTaskView Task, IReadOnlyList<WmsTaskLineDto> Lines);

/// <summary>Schrittkosten einer Etappe und Stufe (WR-72; die Pivotierung macht die Liste, Teil 2).</summary>
public sealed record WmsStepCostRowDto(
    Guid TaskId,
    int OrderNumber,
    int TaskNumber,
    DateOnly DateFrom,
    string OrderTitle,
    Guid StepId,
    string StepDescription,
    int StepSortOrder,
    int LineTypeNumber,
    decimal Amount);

/// <summary>Eine Etappe mit Zeilen und Seriennummern (WR-50).</summary>
public sealed record GetWmsTask(Guid TaskId) : IQuery<WmsTaskDto>;

/// <summary>Daten des Lieferscheins WMS (WR-60).</summary>
public sealed record GetDeliveryNoteData(Guid TaskId, string? Language = null) : IQuery<WmsDeliveryNoteData>;

/// <summary>Schrittkosten des Lagerkunden im Zeitraum (WR-72; höchstens 366 Tage).</summary>
public sealed record ListStepCosts(Guid ClientId, DateOnly From, DateOnly To) : IQuery<IReadOnlyList<WmsStepCostRowDto>>;

public sealed class GetWmsTaskValidator : AbstractValidator<GetWmsTask>
{
    public GetWmsTaskValidator() => RuleFor(query => query.TaskId).NotEmpty();
}

public sealed class GetDeliveryNoteDataValidator : AbstractValidator<GetDeliveryNoteData>
{
    public GetDeliveryNoteDataValidator()
    {
        RuleFor(query => query.TaskId).NotEmpty();
        RuleFor(query => query.Language).MaximumLength(5);
    }
}

public sealed class ListStepCostsValidator : AbstractValidator<ListStepCosts>
{
    public ListStepCostsValidator()
    {
        RuleFor(query => query.ClientId).NotEmpty();
        RuleFor(query => query.To)
            .Must((query, to) => to >= query.From && to.DayNumber - query.From.DayNumber + 1 <= WmsPricingLimits.MaxStepCostDays)
            .WithMessage($"Der Zeitraum umfasst 1 bis {WmsPricingLimits.MaxStepCostDays} Tage.");
    }
}

/// <summary>
/// Bestand und Reservierung je Kundenartikel für «Verfügbar» der Kundenartikel-Zeilen (WR-M42), wie das Original sie
/// rechnet: <c>usp_ORDE_GetOrderDetail.sql:81</c> nimmt <c>udf_ITEM_GetItemStockQty</c> (XS_WMS_DATA_Welti), nicht die
/// Gesamtmenge der Maske «Artikel» (<c>usp_ITEM_GetItem.sql:117</c>, <c>udf_ITEM_GetItemStockQtyTotal</c>, alle Orte).
/// Mengenartikel zählen nur den Bestand unter einem Lagerhaus ohne «Reparatur» (<c>udf_ITEM_GetItemStockQty.sql:37-52</c>:
/// <c>INNER JOIN tblWarehouse W</c>, <c>W.IsRepair = 0</c>; «Reparatur» trägt nur das Lagerhaus, die oberste Ebene), also
/// weder unter einem Reparaturlager noch in Containern und Liftvans «nicht im Lager»; anders als die feste Kette des
/// Originals (<c>:40-46</c>) in jeder Tiefe unter dem Lagerhaus. Artikel mit Seriennummern zählen alle Orte (dort zählt das
/// Original die Seriennummern im Zustand 1 und 2 ohne Lagerfilter, <c>:54-65</c>; in Helios bucht jede Seriennummer ihren
/// Bestand mit). Reservierung nach WR-62 wie <see cref="IWmsItemReadStore.StockAsync"/>. Umsetzung in der Infrastruktur
/// (<c>Wms/Items/WmsStockFigures.cs</c>): Blöcke zu 200 Artikeln, je Block begrenzt und über Indizes.
/// </summary>
public interface IWmsAvailableStock
{
    /// <summary>Die Zahlen je Kundenartikel; Artikel ohne Bestand und Reservierung fehlen (= 0).</summary>
    Task<IReadOnlyDictionary<Guid, WmsItemStock>> GetAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);
}

/// <summary>
/// WR-50 mit «Verfügbar» je Zeile (WR-M42, Nachzug W6): Bestand des Kundenartikels nach <see cref="IWmsAvailableStock"/>
/// (Mengenartikel nur unter Lagerhäusern ohne «Reparatur») minus Reservierung (WR-62, wie
/// <c>IWmsDeskReader.GetReservedAsync</c>) plus der eigene offene Rest der Zeile. So zählt nur die Reservierung der
/// anderen Zeilen wie im Original
/// (<c>usp_ORDE_GetOrderDetail.sql:81</c>, <c>udf_ITEM_GetItemReservedOrder</c> ohne die eigene Zeile). Die Maske
/// «Artikel» zeigt dagegen den Bestand aller Orte wie ihr Original (<see cref="IWmsItemReadStore.StockAsync"/>).
/// </summary>
public sealed class GetWmsTaskHandler(
    IWmsTaskDirectory directory,
    IWmsSerialReader serials,
    IWmsClientDirectory clients,
    IWmsAvailableStock availableStock,
    ICurrentUser currentUser)
    : IQueryHandler<GetWmsTask, WmsTaskDto>
{
    public async Task<Result<WmsTaskDto>> Handle(GetWmsTask request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.OrdersView);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var task = await directory.GetTaskAsync(request.TaskId, cancellationToken).ConfigureAwait(false);
        if (task is null)
        {
            return Result.Fail<WmsTaskDto>(WmsErrors.NotFound("Etappe", request.TaskId));
        }

        var visible = await WmsOrderAccess.EnsureVisibleAsync(clients, task.ClientId, cancellationToken).ConfigureAwait(false);
        if (visible.IsFailed)
        {
            return visible;
        }

        var lines = await directory.ListLinesAsync(request.TaskId, null, cancellationToken).ConfigureAwait(false);
        IReadOnlyDictionary<Guid, WmsItemStock> stock = lines.Count == 0
            ? new Dictionary<Guid, WmsItemStock>()
            : await availableStock.GetAsync(lines.Select(line => line.ItemId).Distinct().ToList(), cancellationToken).ConfigureAwait(false);
        var numbers = await WmsLineSerials.ByLineAsync(serials, lines.Select(line => line.LineId).ToList(), cancellationToken).ConfigureAwait(false);
        return Result.Ok(new WmsTaskDto(
            task,
            lines
                .Select(line => new WmsTaskLineDto(
                    line with { Available = WmsLineAvailability.Available(line, stock.GetValueOrDefault(line.ItemId)) },
                    numbers.GetValueOrDefault(line.LineId) ?? []))
                .ToList()));
    }
}

/// <summary>«Verfügbar» einer Kundenartikel-Zeile (WR-M42; Nachzug W6).</summary>
internal static class WmsLineAvailability
{
    /// <summary>
    /// Eigener offener Rest der Zeile, den die Reservierung des Artikels (WR-62) enthält: max(0, Menge − geliefert) bei
    /// Auftragsart 1 (Auslagern) im Stand unter 25, sonst 0.
    /// </summary>
    public static decimal OwnReserved(WmsTaskLineView line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.LineTypeNumber == WmsLineTypes.Issue && line.State < WmsProcessingState.Completed && line.Quantity > line.DeliveredQuantity
            ? line.Quantity - line.DeliveredQuantity
            : 0m;
    }

    /// <summary>
    /// Bestand − Reservierung + eigener offener Rest = Bestand minus Reservierung der anderen Zeilen (nie unter 0
    /// reserviert, falls die Reservierung die eigene Zeile nicht enthält).
    /// </summary>
    public static decimal Available(WmsTaskLineView line, WmsItemStock stock) =>
        stock.InStock - Math.Max(0m, stock.Reserved - OwnReserved(line));
}

public sealed class GetDeliveryNoteDataHandler(
    IWmsDeliveryNoteData deliveryNotes,
    IWmsOrderReader reader,
    IWmsClientDirectory clients,
    ICurrentUser currentUser)
    : IQueryHandler<GetDeliveryNoteData, WmsDeliveryNoteData>
{
    public async Task<Result<WmsDeliveryNoteData>> Handle(GetDeliveryNoteData request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.OrdersView);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var part = (await reader.GetTaskPartsAsync([request.TaskId], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        if (part is null)
        {
            return Result.Fail<WmsDeliveryNoteData>(WmsErrors.NotFound("Etappe", request.TaskId));
        }

        var visible = await WmsOrderAccess.EnsureVisibleAsync(clients, part.ClientId, cancellationToken).ConfigureAwait(false);
        return visible.IsFailed
            ? visible
            : await deliveryNotes.GetAsync(request.TaskId, request.Language ?? WmsValues.DefaultLanguage, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// WR-72 über <see cref="IWmsPriceCalculator.StepCostsAsync"/> (WS; Filter auf den Lagerkunden und Distanz des Lagerkunden,
/// F-WK-28), ergänzt um Auftrags- und Etappennummer.
/// </summary>
public sealed class ListStepCostsHandler(
    IWmsPriceCalculator calculator,
    IWmsTaskDirectory directory,
    IWmsClientDirectory clients,
    ICurrentUser currentUser)
    : IQueryHandler<ListStepCosts, IReadOnlyList<WmsStepCostRowDto>>
{
    public async Task<Result<IReadOnlyList<WmsStepCostRowDto>>> Handle(ListStepCosts request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!currentUser.HasPermission(WmsPermissions.PriceModelsView) && !currentUser.HasPermission(WmsPermissions.ReportsView))
        {
            return WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.PriceModelsView);
        }

        var visible = await WmsOrderAccess.EnsureVisibleAsync(clients, request.ClientId, cancellationToken).ConfigureAwait(false);
        if (visible.IsFailed)
        {
            return visible;
        }

        var costs = await calculator.StepCostsAsync(request.ClientId, request.From, request.To, null, cancellationToken).ConfigureAwait(false);
        if (costs.IsFailed)
        {
            return costs.ToResult<IReadOnlyList<WmsStepCostRowDto>>();
        }

        var tasks = new Dictionary<Guid, WmsTaskView>();
        foreach (var chunk in costs.Value.Select(cost => cost.TaskId).Distinct().Chunk(WmsOrderLimits.MaxPortIds))
        {
            foreach (var task in await directory.GetTasksAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                tasks[task.TaskId] = task;
            }
        }

        return Result.Ok<IReadOnlyList<WmsStepCostRowDto>>(costs.Value
            .Select(cost =>
            {
                var task = tasks.GetValueOrDefault(cost.TaskId);
                return new WmsStepCostRowDto(
                    cost.TaskId,
                    task?.OrderNumber ?? 0,
                    task?.TaskNumber ?? 0,
                    task?.DateFrom ?? default,
                    task?.OrderTitle ?? string.Empty,
                    cost.StepId,
                    cost.StepDescription,
                    cost.StepSortOrder,
                    cost.LineTypeNumber,
                    cost.Amount);
            })
            .OrderBy(row => row.DateFrom)
            .ThenBy(row => row.OrderNumber)
            .ThenBy(row => row.TaskNumber)
            .ThenBy(row => row.StepSortOrder)
            .ToList());
    }
}

/// <summary>Seriennummern je Kundenartikel-Zeile über <see cref="IWmsSerialReader.ListByLinesAsync"/> (je 500 Zeilen).</summary>
internal static class WmsLineSerials
{
    /// <summary>Höchstens so viele Zeilen je Aufruf des Lesers.</summary>
    public const int Chunk = 500;

    public static async Task<Dictionary<Guid, IReadOnlyList<string>>> ByLineAsync(
        IWmsSerialReader serials,
        IReadOnlyList<Guid> lineIds,
        CancellationToken cancellationToken)
    {
        var rows = new List<WmsSerialRowDto>();
        foreach (var chunk in lineIds.Distinct().Chunk(Chunk))
        {
            rows.AddRange(await serials.ListByLinesAsync(chunk, cancellationToken).ConfigureAwait(false));
        }

        return rows
            .Where(row => row.OrderLineId is not null)
            .GroupBy(row => row.OrderLineId!.Value)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<string>)group.Select(row => row.Number).OrderBy(number => number, StringComparer.Ordinal).ToList());
    }
}
