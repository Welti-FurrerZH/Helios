using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Application.Calculation;

/// <summary>
/// Was ein Befehl im selben Speichervorgang neu angelegt hat und die Datenbank deshalb noch nicht
/// liefert. Gelöschte Zeilen braucht es nicht: Sie tragen die Löschmarke schon vor dem Speichern.
/// </summary>
/// <param name="AddedTasks">Neue Etappen.</param>
/// <param name="AddedPositions">Neue Positionen.</param>
public sealed record OrderRecalculationChanges(IReadOnlyCollection<OrderTask> AddedTasks, IReadOnlyCollection<OrderPosition> AddedPositions)
{
    /// <summary>Nichts Neues angelegt.</summary>
    public static OrderRecalculationChanges None { get; } = new([], []);

    /// <summary>Nur neue Positionen.</summary>
    public static OrderRecalculationChanges WithPositions(IReadOnlyCollection<OrderPosition> positions) => new([], positions);
}

/// <summary>
/// Rechnet einen Auftrag neu (Umsetzung von <see cref="IOrderRecalculator"/>, Entwurf 8.2/8.3):
/// liest Hauswährung, Etappen, Positionen und Summenzeile und lässt <see cref="OrderRecalculation"/>
/// mit <see cref="PriceCalculator"/> rechnen. Speichert nicht selbst; das tut die Klammer des
/// Befehls, der rechnen lässt (<c>UnitOfWorkBehavior</c>).
/// </summary>
/// <remarks>
/// <para>
/// Gezählt werden alle nicht gelöschten Positionen aller nicht gelöschten Etappen, auch der Etappen
/// mit «Optionen» (R-10; Schalter <see cref="PricingOptions.OptionStagesCountInTotal"/>, Reg. C-038).
/// Positionen disponierter Etappen werden mitgerechnet (die Neuberechnung nach einer Änderung am Kopf
/// betrifft alle), Positionen mit Rechnung nicht (<see cref="OrderRecalculation.IsInvoiced"/>).
/// </para>
/// <para>
/// Eingetragen ist eine Umsetzung je Anfrage (Scoped), unter <see cref="IOrderRecalculator"/> und
/// unter dieser Klasse dieselbe. Fehlt die Summenzeile, legt sie die erste Rechnung an; eine zweite
/// Rechnung im selben Befehl benutzt dieselbe Zeile.
/// </para>
/// </remarks>
public sealed class OrderRecalculator(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderTotalsRepository totals,
    ICurrencyRates currencyRates,
    PricingOptions options,
    IDateTimeProvider clock) : IOrderRecalculator
{
    private readonly Dictionary<OrderEntryId, OrderTotals> _addedTotals = [];

    /// <inheritdoc />
    public async Task RecalculateAsync(OrderEntryId orderId, CancellationToken cancellationToken)
    {
        var order = await orders.GetByIdAsync(orderId, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return;
        }

        await RecalculateAsync(order, OrderRecalculationChanges.None, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Rechnet den Auftrag mit seinen gespeicherten und den im selben Befehl neu angelegten Etappen und
    /// Positionen neu: Die Befehle dieses Pakets übergeben ihre neuen Zeilen selbst.
    /// </summary>
    /// <param name="order">Der Auftrag, wie er jetzt gilt.</param>
    /// <param name="changes">Neue, noch nicht gespeicherte Etappen und Positionen.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    /// <returns>Das Ergebnis des Rechenkerns.</returns>
    public async Task<PriceCalculation> RecalculateAsync(OrderEntry order, OrderRecalculationChanges changes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(changes);

        var homeCurrencyIsChf = await HomeCurrencyIsChfAsync(cancellationToken).ConfigureAwait(false);
        var inputs = await OrderCalculationInputs.LoadAsync(tasks, positions, order.Id, changes, cancellationToken).ConfigureAwait(false);

        var (row, isNew) = await TotalsOfAsync(order.Id, cancellationToken).ConfigureAwait(false);
        var prices = OrderRecalculation.Recalculate(
            OrderPricingTerms.Of(order),
            homeCurrencyIsChf,
            inputs.Positions,
            inputs.IsOptionTask,
            row,
            options,
            clock.UtcNow);

        foreach (var position in inputs.Positions)
        {
            positions.Update(position);
        }

        if (isNew)
        {
            await totals.AddAsync(row, cancellationToken).ConfigureAwait(false);
            _addedTotals[order.Id] = row;
        }
        else
        {
            totals.Update(row);
        }

        return prices;
    }

    /// <summary>
    /// Hauswährung CHF? Unbekannt gilt als CHF (<see cref="OrderPricingMapping.HomeCurrencyIsChf"/>);
    /// ohne angeschlossene Finanzen meldet die Ersatz-Umsetzung CHF.
    /// </summary>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    public async Task<bool> HomeCurrencyIsChfAsync(CancellationToken cancellationToken)
    {
        var home = await currencyRates.GetBaseCurrencyAsync(cancellationToken).ConfigureAwait(false);
        return OrderPricingMapping.HomeCurrencyIsChf(home);
    }

    private async Task<(OrderTotals Row, bool IsNew)> TotalsOfAsync(OrderEntryId orderId, CancellationToken cancellationToken)
    {
        if (_addedTotals.TryGetValue(orderId, out var added))
        {
            return (added, false);
        }

        var row = await totals.GetByIdAsync(orderId, cancellationToken).ConfigureAwait(false);
        return row is null ? (OrderTotals.Create(orderId), true) : (row, false);
    }
}

/// <summary>Die zählenden Etappen und Positionen eines Auftrags in fester Reihenfolge.</summary>
public sealed class OrderCalculationInputs
{
    private readonly HashSet<OrderTaskId> _optionTasks;

    /// <summary>Legt die Eingaben fest.</summary>
    /// <param name="tasks">Nicht gelöschte Etappen nach «Datum von», Nummer und Id.</param>
    /// <param name="positions">Nicht gelöschte Positionen dieser Etappen nach Etappe, Reihenfolge der Erfassung und Id.</param>
    public OrderCalculationInputs(IReadOnlyList<OrderTask> tasks, IReadOnlyList<OrderPosition> positions)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        ArgumentNullException.ThrowIfNull(positions);
        Tasks = tasks;
        Positions = positions;
        _optionTasks = tasks.Where(task => task.IsOption).Select(task => task.Id).ToHashSet();
    }

    /// <summary>Nicht gelöschte Etappen nach «Datum von», Nummer und Id.</summary>
    public IReadOnlyList<OrderTask> Tasks { get; }

    /// <summary>Nicht gelöschte Positionen dieser Etappen nach Etappe, Reihenfolge der Erfassung und Id.</summary>
    public IReadOnlyList<OrderPosition> Positions { get; }

    /// <summary>Trägt die Etappe «Optionen»?</summary>
    public bool IsOptionTask(OrderTaskId taskId) => _optionTasks.Contains(taskId);

    /// <summary>
    /// Liest Etappen und Positionen und ergänzt die im selben Befehl neu angelegten. Was die
    /// Löschmarke trägt (auch noch nicht gespeichert), fehlt, ebenso Positionen gelöschter Etappen.
    /// </summary>
    public static async Task<OrderCalculationInputs> LoadAsync(
        IOrderTaskRepository tasks,
        IOrderPositionRepository positions,
        OrderEntryId orderId,
        OrderRecalculationChanges changes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        ArgumentNullException.ThrowIfNull(positions);
        ArgumentNullException.ThrowIfNull(changes);

        var storedTasks = await tasks.ListByOrderAsync(orderId, cancellationToken).ConfigureAwait(false);
        var storedPositions = await positions.ListByOrderAsync(orderId, cancellationToken).ConfigureAwait(false);

        var orderTasks = Merge(storedTasks, changes.AddedTasks.Where(task => task.OrderId == orderId), task => task.Id.Value)
            .Where(task => !task.IsDeleted)
            .OrderBy(task => task.DateFrom)
            .ThenBy(task => task.Number)
            .ThenBy(task => task.Id.Value)
            .ToList();

        var taskIndex = new Dictionary<OrderTaskId, int>();
        for (var index = 0; index < orderTasks.Count; index++)
        {
            taskIndex[orderTasks[index].Id] = index;
        }

        var orderPositions = Merge(storedPositions, changes.AddedPositions.Where(position => position.OrderId == orderId), position => position.Id.Value)
            .Where(position => !position.IsDeleted && taskIndex.ContainsKey(position.TaskId))
            .OrderBy(position => taskIndex[position.TaskId])
            .ThenBy(position => position.Sequence)
            .ThenBy(position => position.Id.Value)
            .ToList();

        return new OrderCalculationInputs(orderTasks, orderPositions);
    }

    private static IEnumerable<T> Merge<T>(IEnumerable<T> stored, IEnumerable<T> added, Func<T, Guid> key)
    {
        var seen = new HashSet<Guid>();
        foreach (var entry in stored.Concat(added))
        {
            if (seen.Add(key(entry)))
            {
                yield return entry;
            }
        }
    }
}
