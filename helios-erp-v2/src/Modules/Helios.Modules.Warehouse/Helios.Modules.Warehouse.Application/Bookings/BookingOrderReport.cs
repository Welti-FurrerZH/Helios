using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Warehouse.Application.Bookings;

/// <summary>Eine Nachmeldung an den Auftrag und die Bewegungen, deren Stand sie setzt.</summary>
/// <param name="Delivery">Die Meldung (P-L1).</param>
/// <param name="Movements">Die Bewegungen; bei zusammengefassten Zeilen derselben Position mehrere (R-L29).</param>
internal sealed record OrderReportItem(WarehouseDelivery Delivery, IReadOnlyList<StockMovement> Movements);

/// <summary>Ergebnis der Nachmeldung (Ablauf 3.3, Schritt c).</summary>
/// <param name="Done">Bewegungen, die der Auftrag angewendet hat oder schon kannte.</param>
/// <param name="Rejected">Bewegungen, die der Auftrag abgelehnt hat.</param>
/// <param name="Failed">Bewegungen, die offen bleiben (der Abgleich holt sie nach).</param>
/// <param name="Rejections">Die abgelehnten Meldungen mit Regelname.</param>
/// <param name="Errors">Fehler des gescheiterten Aufrufs; leer, wenn alle Aufrufe gelangen.</param>
/// <param name="FailedAtFirstCall">Schon der erste Aufruf ist gescheitert.</param>
internal sealed record OrderReportOutcome(
    int Done,
    int Rejected,
    int Failed,
    IReadOnlyList<(OrderReportItem Item, string Rule)> Rejections,
    IReadOnlyList<IError> Errors,
    bool FailedAtFirstCall)
{
    /// <summary>Ein Aufruf ist an einer gleichzeitigen Änderung gescheitert.</summary>
    public bool Conflict => Errors.Any(error => error is ConflictError);
}

/// <summary>
/// Nachmeldung von Bewegungen an den Auftrag (Entwurf «Lager» 5, Gesamtplan 3.3 Schritt c), gemeinsam für die
/// Buchung und den Abgleich: Beide bilden aus denselben Bewegungen dieselben Meldungen mit derselben Id, so
/// erkennt der Auftrag eine Wiederholung (V S-3).
/// </summary>
/// <remarks>
/// <para>
/// Auslagerungen auf eine Position fasst <see cref="IssueConsolidation"/> je Buchung, Position und Artikel
/// zusammen (R-L29); die Meldung trägt die Id der Bewegung mit der kleinsten Zeilennummer und die Summe der
/// Mengen. Rücknahmen des Verkaufs stehen schon je Position in einer eigenen Bewegung (R-L33) und werden mit
/// negativer Menge gemeldet.
/// </para>
/// <para>
/// Gemeldet wird in Aufrufen zu höchstens 200 (Vertrag K-6). Jeder Aufruf ist ein Befehl über <c>ISender</c> und
/// speichert alle Kontexte (V S-2). Scheitert ein Aufruf bei der Buchung, wird im selben Scope nicht wiederholt und
/// kein weiterer gesendet (Auftrag Bau W3): Die Bewegungen bleiben offen, der Abgleich meldet sie in einem eigenen
/// Scope erneut.
/// </para>
/// <para>
/// Der Abgleich isoliert eine Meldung, an der der ganze Aufruf scheitert (Preisermittlung, Katalog des
/// Ersatzartikels, Geschäftsregel oder Prüfung im Auftrag), damit sie die übrigen nicht auf Dauer blockiert: Der
/// Aufruf wird geteilt, bis sie allein steht. Das ist kein Wiederholen nach einem Konflikt: Ein gescheiterter
/// Befehl des Auftrags speichert nichts und verwirft seine Änderungen, der Scope bleibt sauber. Nach einem Konflikt
/// (<see cref="ConflictError"/>) oder einem Fehler, der alle Meldungen betrifft (Anmeldung, Rechte), sendet auch
/// der Abgleich nichts mehr. Scheitert die Meldung allein an einer Prüfung oder Geschäftsregel, geht sie mit deren
/// Namen auf «abgelehnt», sofern der Auftrag im selben Lauf etwas anderes beantwortet hat; sonst (fehlender
/// Anschluss, oder alles scheitert) bleibt sie offen.
/// </para>
/// </remarks>
internal static class BookingOrderReport
{
    /// <summary>Bildet die Meldungen der offenen Bewegungen.</summary>
    /// <param name="movements">Bewegungen; nur die offenen (<see cref="SyncState.Pending"/>) zählen.</param>
    /// <param name="positionItems">Artikel der Positionen, wenn bekannt; sonst nennt die Meldung den Artikel der Bewegung als Ersatz, und der Auftrag vergleicht selbst.</param>
    /// <returns>Die Meldungen und die offenen Bewegungen ohne meldbaren Bezug.</returns>
    public static (IReadOnlyList<OrderReportItem> Items, IReadOnlyList<StockMovement> Unreportable) Plan(
        IReadOnlyList<StockMovement> movements,
        IReadOnlyDictionary<Guid, Guid>? positionItems)
    {
        ArgumentNullException.ThrowIfNull(movements);
        var items = new List<(int Order, OrderReportItem Item)>();
        var unreportable = new List<StockMovement>();
        var bookingOrder = 0;
        foreach (var booking in movements.Where(movement => movement.OrderSync == SyncState.Pending).GroupBy(movement => movement.BookingId))
        {
            var lines = booking.OrderBy(movement => movement.LineNumber).ToList();
            var issues = lines.Where(movement => movement.Kind == StockMovementKind.Outbound && movement.PositionId is not null).ToList();
            var byLine = issues.ToDictionary(movement => movement.LineNumber);
            var issueLines = issues
                .Select(movement => new IssueLine(
                    movement.LineNumber,
                    movement.PositionId!.Value,
                    positionItems is not null && positionItems.TryGetValue(movement.PositionId.Value, out var positionItem) ? positionItem : Guid.Empty,
                    movement.ItemId,
                    movement.Quantity))
                .ToList();
            foreach (var issue in IssueConsolidation.Consolidate(issueLines))
            {
                var grouped = issue.LineNumbers.Select(number => byLine[number]).ToList();
                var delivery = new WarehouseDelivery(grouped[0].Id.Value, issue.PositionId, issue.Quantity, issue.SubstituteItemId);
                items.Add((bookingOrder * 100_000 + grouped[0].LineNumber, new OrderReportItem(delivery, grouped)));
            }

            foreach (var movement in lines.Where(movement => !byLine.ContainsKey(movement.LineNumber)))
            {
                if (movement is { Kind: StockMovementKind.Inbound, IsReturn: true, PositionId: { } positionId })
                {
                    var delivery = new WarehouseDelivery(movement.Id.Value, positionId, -movement.Quantity, null);
                    items.Add((bookingOrder * 100_000 + movement.LineNumber, new OrderReportItem(delivery, [movement])));
                }
                else
                {
                    unreportable.Add(movement);
                }
            }

            bookingOrder++;
        }

        return (items.OrderBy(entry => entry.Order).Select(entry => entry.Item).ToList(), unreportable);
    }

    /// <summary>Meldet die Meldungen und setzt den Stand der Bewegungen (2 erledigt, 3 abgelehnt).</summary>
    /// <param name="orders">Port zum Auftrag (P-L1).</param>
    /// <param name="items">Die Meldungen aus <see cref="Plan"/>.</param>
    /// <param name="isolateFailures">
    /// Nur der Abgleich: Ein Aufruf, der nicht an einer gleichzeitigen Änderung scheitert, wird geteilt, bis die
    /// scheiternde Meldung allein steht; die übrigen werden gemeldet (siehe Klasse).
    /// </param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    public static async Task<OrderReportOutcome> ReportAsync(
        IWarehouseOrderGateway orders,
        IReadOnlyList<OrderReportItem> items,
        bool isolateFailures,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(orders);
        ArgumentNullException.ThrowIfNull(items);
        var run = new ReportRun(orders, isolateFailures ? BookingLimits.MaxIsolationCalls : 0, cancellationToken);
        foreach (var chunk in items.Chunk(BookingLimits.MaxIdsPerCall))
        {
            var stop = await run.ReportAsync(chunk).ConfigureAwait(false);
            if (stop is not null)
            {
                return run.Outcome(items, stop);
            }
        }

        return run.Outcome(items, null);
    }

    /// <summary>
    /// Ein Fehler, der nur eine einzelne Meldung betreffen kann (Prüfung, Geschäftsregel, nicht gefunden,
    /// Anschluss eines Ports wie der Katalog des Ersatzartikels): Der Abgleich teilt den Aufruf. Konflikt,
    /// Anmeldung, Rechte und Unbekanntes betreffen alle; dann wird nichts mehr gesendet.
    /// </summary>
    internal static bool IsIsolable(IReadOnlyList<IError> errors) =>
        errors.Count > 0 && errors.All(error => error is ValidationError or BusinessRuleError or NotFoundError);

    /// <summary>
    /// Regelname, mit dem eine allein scheiternde Meldung auf «abgelehnt» geht: nur bei einer Prüfung oder einer
    /// Geschäftsregel (dieselbe Meldung scheitert immer wieder), nie bei einem fehlenden Anschluss
    /// (<see cref="ErrorCodes.BusinessRule.ResourceUnavailable"/>). <c>null</c> = die Bewegung bleibt offen.
    /// </summary>
    internal static string? PermanentRule(IReadOnlyList<IError> errors)
    {
        if (errors.Count == 0
            || !errors.All(error => error is ValidationError or BusinessRuleError { Code: not ErrorCodes.BusinessRule.ResourceUnavailable }))
        {
            return null;
        }

        var first = errors[0];
        return first.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) && rule is string { Length: > 0 } name
            ? name
            : ((Helios.Shared.Application.Errors.Error)first).Code;
    }

    /// <summary>Zähler und Stand eines Laufs der Nachmeldung.</summary>
    private sealed class ReportRun(IWarehouseOrderGateway orders, int isolationBudget, CancellationToken cancellationToken)
    {
        private readonly List<(OrderReportItem Item, string Rule)> _rejections = [];
        private readonly List<(OrderReportItem Item, string Rule)> _failedAlone = [];
        private readonly bool _isolate = isolationBudget > 0;
        private int _budget = isolationBudget;
        private int _calls;
        private int _answered;
        private int _done;
        private int _rejected;
        private bool _stoppedAtFirstCall;

        /// <summary>Meldet einen Abschnitt; liefert die Fehler, die den Lauf beenden, sonst <c>null</c>.</summary>
        public async Task<IReadOnlyList<IError>?> ReportAsync(OrderReportItem[] chunk)
        {
            var result = await SendAsync(chunk).ConfigureAwait(false);
            if (result.IsSuccess)
            {
                Apply(chunk, result.Value);
                return null;
            }

            if (!_isolate || !IsIsolable(result.Errors))
            {
                _stoppedAtFirstCall = _calls == 1;
                return result.Errors;
            }

            return await IsolateAsync(chunk, result.Errors).ConfigureAwait(false);
        }

        /// <summary>
        /// Teilt eine gescheiterte Gruppe in zwei Hälften und meldet sie getrennt, bis die scheiternde Meldung allein
        /// steht (höchstens <see cref="BookingLimits.MaxIsolationCalls"/> Aufrufe je Lauf; was danach offen ist, holt
        /// der nächste Lauf). Ein Konflikt oder ein Fehler, der alle betrifft, beendet den Lauf.
        /// </summary>
        private async Task<IReadOnlyList<IError>?> IsolateAsync(OrderReportItem[] group, IReadOnlyList<IError> errors)
        {
            if (group.Length == 1)
            {
                if (PermanentRule(errors) is { } rule)
                {
                    _failedAlone.Add((group[0], rule));
                }

                return null;
            }

            var half = group.Length / 2;
            foreach (var part in new[] { group[..half], group[half..] })
            {
                if (_budget == 0)
                {
                    return null;
                }

                _budget--;
                var result = await SendAsync(part).ConfigureAwait(false);
                if (result.IsSuccess)
                {
                    Apply(part, result.Value);
                    continue;
                }

                if (!IsIsolable(result.Errors))
                {
                    return result.Errors;
                }

                if (await IsolateAsync(part, result.Errors).ConfigureAwait(false) is { } stop)
                {
                    return stop;
                }
            }

            return null;
        }

        private async Task<Result<IReadOnlyList<WarehouseDeliveryResult>>> SendAsync(OrderReportItem[] group)
        {
            _calls++;
            return await orders.RecordDeliveriesAsync(group.Select(item => item.Delivery).ToList(), cancellationToken).ConfigureAwait(false);
        }

        private void Apply(OrderReportItem[] group, IReadOnlyList<WarehouseDeliveryResult> results)
        {
            var answers = results
                .GroupBy(answer => answer.MovementId)
                .ToDictionary(answer => answer.Key, answer => answer.First());
            foreach (var item in group)
            {
                if (!answers.TryGetValue(item.Delivery.MovementId, out var answer))
                {
                    continue;
                }

                _answered++;
                if (answer.Rule is { Length: > 0 } rule)
                {
                    Reject(item, rule);
                }
                else
                {
                    foreach (var movement in item.Movements)
                    {
                        movement.MarkOrderSync(SyncState.Done);
                    }

                    _done += item.Movements.Count;
                }
            }
        }

        private void Reject(OrderReportItem item, string rule)
        {
            foreach (var movement in item.Movements)
            {
                movement.MarkOrderSync(SyncState.Rejected, rule);
            }

            _rejected += item.Movements.Count;
            _rejections.Add((item, rule));
        }

        /// <summary>
        /// Schluss des Laufs. Allein scheiternde Meldungen mit Regelname gehen erst auf «abgelehnt», wenn der Auftrag
        /// in diesem Lauf mindestens eine andere Meldung beantwortet hat: Scheitert alles, liegt es am Auftrag und
        /// nicht an der Meldung; dann bleibt alles offen.
        /// </summary>
        public OrderReportOutcome Outcome(IReadOnlyList<OrderReportItem> items, IReadOnlyList<IError>? stop)
        {
            if (_answered > 0)
            {
                foreach (var (item, rule) in _failedAlone)
                {
                    Reject(item, rule);
                }
            }

            var total = items.Sum(item => item.Movements.Count);
            return new OrderReportOutcome(
                _done,
                _rejected,
                total - _done - _rejected,
                _rejections,
                stop ?? [],
                stop is not null && _stoppedAtFirstCall);
        }
    }
}
