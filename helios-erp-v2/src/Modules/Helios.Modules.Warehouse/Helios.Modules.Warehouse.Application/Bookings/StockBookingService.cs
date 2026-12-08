using System.Globalization;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Bookings;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Warehouse.Application.Bookings;

/// <summary>
/// Der Buchungsweg des Lagers (Entwurf «Lager» 4.2, 5, 6.6; Gesamtplan 3.3): Einlagern, Auslagern, Umlagern,
/// Auslagern auf Auftrag und Rücknahme, für die Maske (<see cref="BookStock"/>), die Inventur und später den
/// Scanner. Speichert nicht selbst (VW-1): Der Befehl des Aufrufers speichert alles einmal.
/// </summary>
/// <remarks>
/// <para>
/// (a) Lesen und prüfen: Baum, Sichtbereich (ausser <see cref="StockBookingRequest.SkipScopeCheck"/>), Artikel,
/// Bestände der Orte, Positionen über P-L1. Jede Zeile wird nach R-L20 bis R-L22 geprüft; Zeilen derselben
/// Quelle sehen den Bestand, den die vorangehenden Zeilen übrig lassen. Ist eine Zeile ungültig, bucht der
/// Dienst nichts und meldet alle Fehler je Zeile (F-L03).
/// </para>
/// <para>
/// (b) Eigene Änderungen: Bestände (R-L23, leere Zeilen entfernt), Bewegungen (Umlagern ohne Auftrag mit Valuta
/// = Buchungstag, R-L24), Mietkonto über <see cref="IRentLedger"/> (Lieferung bei Auslagerung auf eine
/// Mietposition, Rücknahme). Lehnt das Mietkonto eine Zeile ab, verwirft der Dienst alle ungespeicherten
/// Änderungen des Lagers und meldet die Zeile (G-W02). Eine Rücknahme des Verkaufs wird nach R-L33 auf die
/// Verkaufspositionen verteilt; je Position entsteht eine eigene Bewegung, damit der Abgleich genau dasselbe
/// meldet; ein Rest ohne Position ändert nur Bestand und Journal und ergibt einen Hinweis.
/// </para>
/// <para>
/// (c) Nachmeldung an den Auftrag (<see cref="BookingOrderReport"/>). Scheitert sie, gilt die Buchung und der
/// Abgleich holt nach; nur wenn schon das Speichern der Buchung an einer gleichzeitigen Änderung scheitert
/// (Bewegungen verworfen), scheitert die Buchung mit <see cref="WarehouseErrors.ConcurrentChange"/>. Im selben
/// Scope wird nicht wiederholt (Auftrag Bau W3; Abweichung von R-L36).
/// </para>
/// </remarks>
public sealed class StockBookingService(
    IStockRepository stock,
    IWarehouseTreeReader trees,
    IWarehouseItemCatalog items,
    IWarehouseNames names,
    IWarehouseOrderGateway orders,
    IRentLedger rentLedger,
    IStockBookingSession session,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : IStockBookingService
{
    /// <summary>Status «verrechnet»: ab hier lehnt das Lager eine Auslagerung auf die Position ab (R-L28, F-L04).</summary>
    public const int InvoicedStatus = SalesReturnAllocation.InvoicedStatus;

    private const int SalesGroupType = 1;

    /// <inheritdoc />
    public async Task<Result<StockBookingResult>> BookAsync(
        StockBookingRequest request,
        StockMovementOrigin origin,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Enum.IsDefined(origin) || origin == StockMovementOrigin.Migration)
        {
            throw new ArgumentOutOfRangeException(nameof(origin), origin, "Die Übernahme bucht nicht über den Buchungsweg.");
        }

        if (CheckRequest(request, origin, clock.Today) is { } invalid)
        {
            return Result.Fail<StockBookingResult>(invalid);
        }

        // R-L35: dieselbe Buchung noch einmal ändert nichts und meldet das erste Ergebnis.
        if (await stock.BookingExistsAsync(request.BookingId, cancellationToken).ConfigureAwait(false))
        {
            var earlier = await stock.ListBookingAsync(request.BookingId, cancellationToken).ConfigureAwait(false);
            return Result.Ok(new StockBookingResult(
                request.BookingId,
                earlier.Count,
                [],
                [],
                earlier.All(movement => movement.OrderSync != SyncState.Pending),
                earlier.Select(movement => movement.Id.Value).ToList()));
        }

        var context = await LoadAsync(request, cancellationToken).ConfigureAwait(false);
        var (planned, issues) = Validate(request, context);
        if (issues.Count > 0)
        {
            return Result.Ok(Refused(request.BookingId, issues));
        }

        try
        {
            var warnings = new List<string>();
            var movements = Apply(request, origin, userId, context, planned, warnings);

            var rent = await RecordRentAsync(movements, context, warnings, cancellationToken).ConfigureAwait(false);
            if (rent.IsFailed)
            {
                session.DiscardUnsavedChanges();
                return Result.Fail<StockBookingResult>(rent.Errors);
            }

            if (rent.Value.Count > 0)
            {
                session.DiscardUnsavedChanges();
                return Result.Ok(Refused(request.BookingId, rent.Value));
            }

            return await ReportAsync(request.BookingId, movements, context, warnings, cancellationToken).ConfigureAwait(false);
        }
        catch (DomainException exception) when (exception is not ConcurrencyConflictException)
        {
            session.DiscardUnsavedChanges();
            return Result.Fail<StockBookingResult>(WarehouseErrors.FromException(exception));
        }
    }

    // ---- Anfrage -------------------------------------------------------------------------------

    private static BusinessRuleError? CheckRequest(StockBookingRequest request, StockMovementOrigin origin, DateOnly today)
    {
        if (request.BookingId == Guid.Empty)
        {
            return WarehouseErrors.Rule(BookingRuleNames.BookingIdRequired, "Die Buchung braucht eine Id.");
        }

        if (!Enum.IsDefined(request.Mode))
        {
            return WarehouseErrors.Rule(BookingRuleNames.ModeInvalid, "Unbekannter Reiter der Buchung.");
        }

        if (request.Lines is null || request.Lines.Count is 0 or > BookingLimits.MaxLines || request.Lines.Any(line => line is null))
        {
            return WarehouseErrors.Rule(BookingRuleNames.LinesInvalid, $"Eine Buchung hat 1 bis {BookingLimits.MaxLines} Zeilen.");
        }

        if (request.Lines.Any(line => line.LineNumber < 1) || request.Lines.Select(line => line.LineNumber).Distinct().Count() != request.Lines.Count)
        {
            return WarehouseErrors.Rule(BookingRuleNames.LineNumberInvalid, "Die Zeilennummern beginnen bei 1 und sind eindeutig.");
        }

        // Plausibilität der Valuta (Maske, Scanner): Sie steuert Journal und Mietperioden; ein Tippfehler im Jahr
        // verschöbe sie ohne Hinweis. Die Inventur bucht mit dem Datum der Inventur (R-L44), Umlagern mit heute (R-L24).
        if (origin != StockMovementOrigin.Inventory
            && request.Mode != BookingMode.Move
            && (request.ValueDate < today.AddDays(-BookingLimits.MaxValueDateDaysBack) || request.ValueDate > today.AddDays(BookingLimits.MaxValueDateDaysAhead)))
        {
            return WarehouseErrors.Rule(
                BookingRuleNames.ValueDateOutOfRange,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Die Valuta liegt höchstens {BookingLimits.MaxValueDateDaysBack} Tage zurück und höchstens {BookingLimits.MaxValueDateDaysAhead} Tage voraus."));
        }

        return null;
    }

    private static StockBookingResult Refused(Guid bookingId, IReadOnlyList<BookingIssue> issues) =>
        new(bookingId, 0, issues.OrderBy(issue => issue.LineNumber).ToList(), [], true, []);

    // ---- (a) Lesen -----------------------------------------------------------------------------

    private async Task<BookingContext> LoadAsync(StockBookingRequest request, CancellationToken cancellationToken)
    {
        var tree = await trees.LoadAsync(cancellationToken).ConfigureAwait(false);
        var scope = request.SkipScopeCheck
            ? null
            : await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);

        var itemIds = request.Lines.Select(line => line.ItemId).Where(id => id != Guid.Empty).Distinct().ToList();
        var known = itemIds.Count == 0 || !items.IsAvailable
            ? []
            : await items.GetManyAsync(itemIds, BookingLimits.Language, cancellationToken).ConfigureAwait(false);

        var locationIds = request.Lines
            .SelectMany(line => new[] { Uses(request.Mode, source: true) ? line.SourceLocationId : null, Uses(request.Mode, source: false) ? line.TargetLocationId : null })
            .OfType<Guid>()
            .Where(id => id != Guid.Empty)
            .Distinct()
            .Select(StorageLocationId.From)
            .ToList();
        var balances = locationIds.Count == 0
            ? []
            : await stock.ListAtAsync(locationIds, cancellationToken).ConfigureAwait(false);

        var context = new BookingContext(tree, scope, known.GroupBy(item => item.Id).ToDictionary(group => group.Key, group => group.First()), balances);
        if (request.Mode == BookingMode.Move || !orders.IsAvailable)
        {
            return context;
        }

        var positionIds = request.Lines
            .Select(line => line.PositionId)
            .OfType<Guid>()
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList();
        if (positionIds.Count > 0)
        {
            foreach (var position in await orders.GetPositionsAsync(positionIds, cancellationToken).ConfigureAwait(false))
            {
                context.Positions[position.PositionId] = position;
            }
        }

        if (request.Mode == BookingMode.Store)
        {
            var taskIds = request.Lines
                .Select(line => NonEmpty(line.TaskId)
                    ?? (NonEmpty(line.PositionId) is { } position && context.Positions.TryGetValue(position, out var row) ? row.TaskId : null))
                .OfType<Guid>()
                .Distinct()
                .ToList();
            foreach (var taskId in taskIds)
            {
                var listed = await orders.ListReturnPositionsAsync(taskId, cancellationToken).ConfigureAwait(false);
                context.TaskPositions[taskId] = listed;
                if (listed.IsSuccess && listed.Value.Count == 0)
                {
                    // Ohne vorgeschlagene Positionen sagt nur der Arbeitsschritt selbst, zu welchem Auftrag er gehört.
                    context.Tasks[taskId] = await orders.GetTaskAsync(taskId, cancellationToken).ConfigureAwait(false);
                }
            }
        }

        return context;
    }

    private static bool Uses(BookingMode mode, bool source) =>
        source ? mode is BookingMode.Remove or BookingMode.Move : mode is BookingMode.Store or BookingMode.Move;

    // ---- Prüfen --------------------------------------------------------------------------------

    private (IReadOnlyList<PlannedLine> Planned, IReadOnlyList<BookingIssue> Issues) Validate(StockBookingRequest request, BookingContext context)
    {
        var planned = new List<PlannedLine>();
        var issues = new List<BookingIssue>();
        foreach (var line in request.Lines.OrderBy(line => line.LineNumber))
        {
            var lineIssues = new List<BookingIssue>();
            void Add(string rule, string message) => lineIssues.Add(new BookingIssue(line.LineNumber, rule, message));

            var sourceId = Uses(request.Mode, source: true) ? NonEmpty(line.SourceLocationId) : null;
            var targetId = Uses(request.Mode, source: false) ? NonEmpty(line.TargetLocationId) : null;
            var source = sourceId is { } s ? context.Tree.Find(StorageLocationId.From(s)) : null;
            var target = targetId is { } t ? context.Tree.Find(StorageLocationId.From(t)) : null;
            var itemId = NonEmpty(line.ItemId);

            var facts = new BookingLineFacts(
                line.LineNumber,
                request.Mode,
                itemId,
                line.Quantity,
                line.Description,
                KindOf(sourceId, source),
                IsUsable(context, source),
                source is not null && itemId is { } item ? context.Available(source.Id, item) : 0m,
                KindOf(targetId, target),
                IsUsable(context, target),
                sourceId is not null && sourceId == targetId);
            lineIssues.AddRange(BookingLineRules.Validate(facts));

            WarehouseItem? catalogItem = null;
            if (itemId is { } id && !context.Items.TryGetValue(id, out catalogItem))
            {
                Add(WarehouseRuleNames.BookingItemUnavailable, "Der Artikel ist nicht bekannt oder nicht verfügbar.");
            }

            var reference = CheckOrder(request, line, catalogItem, context, Add);
            if (lineIssues.Count > 0 || catalogItem is null)
            {
                issues.AddRange(lineIssues);
                continue;
            }

            if (source is not null)
            {
                context.Consume(source.Id, catalogItem.Id, line.Quantity);
            }

            if (target is not null)
            {
                context.Supply(target.Id, catalogItem.Id, line.Quantity);
            }

            var isReturn = request.Mode == BookingMode.Store && (request.IsReturn || reference.OrderId is not null);
            var shares = isReturn && reference.OrderId is not null && catalogItem.GroupTypeNumber == SalesGroupType
                ? AllocateSalesReturn(line, catalogItem, reference, context)
                : null;
            planned.Add(new PlannedLine(line, catalogItem, source, target, reference, isReturn, shares));
        }

        return (planned, issues);
    }

    private static StorageLocationKind? KindOf(Guid? id, LocationNode? node) =>
        id is null ? null : node?.Kind ?? StorageLocationKind.Warehouse; // unbekannter Ort: keine Fach-Art → «ungültig»

    private static bool IsUsable(BookingContext context, LocationNode? node) =>
        node is not null
        && node.IsStockLocation
        && context.Tree.IsInWarehouse(node.Id)
        && (context.Scope is null || context.Scope.CanSee(context.Tree, node.Id));

    /// <summary>Prüft den Auftragsbezug einer Zeile (R-L24, R-L28, R-L30, R-L31) und liefert den Bezug der Bewegung.</summary>
    private OrderReference CheckOrder(
        StockBookingRequest request,
        StockBookingLineInput line,
        WarehouseItem? item,
        BookingContext context,
        Action<string, string> add)
    {
        var orderId = NonEmpty(line.OrderId);
        var taskId = NonEmpty(line.TaskId);
        var positionId = NonEmpty(line.PositionId);
        if (request.Mode == BookingMode.Move || (orderId is null && taskId is null && positionId is null))
        {
            // R-L24: Umlagern ohne Auftrag; ein mitgegebener Bezug fällt weg.
            return OrderReference.None;
        }

        if (!orders.IsAvailable)
        {
            add(BookingRuleNames.OrderUnavailable, "Der Auftrag ist nicht angeschlossen; es sind nur Buchungen ohne Auftrag möglich.");
            return OrderReference.None;
        }

        WarehousePosition? position = null;
        if (positionId is { } id)
        {
            if (!context.Positions.TryGetValue(id, out position))
            {
                add(BookingRuleNames.PositionUnknown, "Die Auftragsposition gibt es nicht.");
                return OrderReference.None;
            }

            if (position.IsDeleted)
            {
                add(BookingRuleNames.PositionClosed, "Die Auftragsposition ist gelöscht.");
                return OrderReference.None;
            }

            if (orderId is not null && orderId != position.OrderId)
            {
                add(BookingRuleNames.PositionMismatch, "Auftrag und Auftragsposition passen nicht zusammen.");
                return OrderReference.None;
            }
        }

        if (request.Mode == BookingMode.Remove)
        {
            if (position is null)
            {
                add(BookingRuleNames.PositionRequired, "Auslagern auf Auftrag braucht die Auftragsposition («aus Auftrag übernehmen»).");
                return OrderReference.None;
            }

            if (taskId is not null && taskId != position.TaskId)
            {
                add(BookingRuleNames.PositionMismatch, "Arbeitsschritt und Auftragsposition passen nicht zusammen.");
                return OrderReference.None;
            }

            if (position.Status >= InvoicedStatus)
            {
                // F-L04: Das Original setzte auch eine verrechnete Position auf 21.
                add(BookingRuleNames.PositionClosed, "Die Auftragsposition ist verrechnet; auf sie wird nicht mehr ausgelagert.");
                return OrderReference.None;
            }

            if (item is not null
                && item.Id != position.ItemId
                && PriceLineKinds.FromItemGroup(item.GroupTypeNumber, item.IsWarehouseRent) != PriceLineKinds.FromItemGroup(position.GroupTypeNumber, position.IsWarehouseRent))
            {
                add(BookingRuleNames.SubstituteKindMismatch, "Ein Ersatzartikel muss derselben Art angehören wie die Auftragsposition.");
                return OrderReference.None;
            }

            return new OrderReference(position.OrderId, position.TaskId, position.PositionId, position.CustomerId);
        }

        // Einlagern mit Auftrag = Rücknahme (R-L31, R-L34). Der Auftrag gilt nur über Arbeitsschritt oder Position
        // (P-L1); eine Zeile mit nur der Id des Auftrags liesse eine ungeprüfte Id in Bewegung, Journal und Mietkonto.
        taskId ??= position?.TaskId;
        orderId ??= position?.OrderId;
        if (taskId is null)
        {
            add(BookingRuleNames.TaskUnknown, "Eine Rücknahme braucht Auftrag und Arbeitsschritt («Artikel einlagern»).");
            return OrderReference.None;
        }

        IReadOnlyList<WarehousePosition> taskPositions = [];
        Guid? taskCustomerId = null;
        if (taskId is { } task && context.TaskPositions.TryGetValue(task, out var listed))
        {
            if (listed.IsFailed)
            {
                if (listed.Errors.Any(error => error is NotFoundError))
                {
                    add(BookingRuleNames.TaskUnknown, "Den Arbeitsschritt gibt es nicht.");
                }
                else
                {
                    add(BookingRuleNames.OrderUnavailable, "Die Positionen des Arbeitsschritts lassen sich nicht lesen.");
                }

                return OrderReference.None;
            }

            taskPositions = listed.Value;
            if (taskPositions.Count == 0)
            {
                // Arbeitsschritt ohne vorgeschlagene Positionen: Der übergebene Auftrag wird gegen den Arbeitsschritt
                // geprüft (P-L1); sonst käme eine ungeprüfte Auftrags-Id in Bewegung, Journal und Mietkonto.
                if (!context.Tasks.TryGetValue(task, out var known) || known is null)
                {
                    add(BookingRuleNames.TaskUnknown, "Den Arbeitsschritt gibt es nicht.");
                    return OrderReference.None;
                }

                if (known.IsDeleted)
                {
                    add(BookingRuleNames.OrderDeleted, "Der Auftrag ist gelöscht.");
                    return OrderReference.None;
                }

                orderId ??= known.OrderId;
                if (orderId != known.OrderId)
                {
                    add(BookingRuleNames.PositionMismatch, "Auftrag und Arbeitsschritt passen nicht zusammen.");
                    return OrderReference.None;
                }

                taskCustomerId = known.CustomerId;
            }
            else
            {
                orderId ??= taskPositions[0].OrderId;
                if (taskPositions.Any(row => row.OrderId != orderId))
                {
                    add(BookingRuleNames.PositionMismatch, "Auftrag und Arbeitsschritt passen nicht zusammen.");
                    return OrderReference.None;
                }
            }
        }

        if (orderId is null)
        {
            add(BookingRuleNames.TaskUnknown, "Eine Rücknahme braucht Auftrag und Arbeitsschritt («Artikel einlagern»).");
            return OrderReference.None;
        }

        var customerId = position?.CustomerId
            ?? taskPositions.Select(row => row.CustomerId).FirstOrDefault(customer => customer is not null)
            ?? taskCustomerId;
        return new OrderReference(orderId, taskId, positionId, customerId, taskPositions);
    }

    /// <summary>
    /// R-L33 Verkauf: Die Rücknahme mindert die gelieferte Menge der Verkaufspositionen mit diesem Artikel nach
    /// Etappennummer, je höchstens bis 0, ohne verrechnete (F-L08: einmal, an der richtigen Position). Mehrere
    /// Zeilen derselben Buchung sehen, was die vorangehenden schon gemindert haben.
    /// </summary>
    private static ReturnAllocation AllocateSalesReturn(
        StockBookingLineInput line,
        WarehouseItem item,
        OrderReference reference,
        BookingContext context)
    {
        var candidates = reference.TaskPositions
            .Where(row => !row.IsDeleted && row.ItemId == item.Id && row.GroupTypeNumber == SalesGroupType)
            .Select(row => new ReturnCandidate(row.PositionId, row.TaskNumber, context.Delivered(row), row.Status))
            .ToList();
        var allocation = SalesReturnAllocation.Allocate(line.Quantity, candidates);
        foreach (var (positionId, delta) in allocation.Deltas)
        {
            context.DeliveredById[positionId] = context.DeliveredById[positionId] + delta;
        }

        return allocation;
    }

    // ---- (b) Eigene Änderungen ---------------------------------------------------------------------

    private List<BookedMovement> Apply(
        StockBookingRequest request,
        StockMovementOrigin origin,
        Guid? userId,
        BookingContext context,
        IReadOnlyList<PlannedLine> planned,
        List<string> warnings)
    {
        var now = clock.UtcNow;
        var kind = request.Mode switch
        {
            BookingMode.Store => StockMovementKind.Inbound,
            BookingMode.Remove => StockMovementKind.Outbound,
            _ => StockMovementKind.Transfer,
        };

        // R-L24: Umlagern mit Valuta = Buchungstag.
        var valueDate = request.Mode == BookingMode.Move ? clock.Today : request.ValueDate;
        var movements = new List<BookedMovement>();
        var lineNumber = 0;
        foreach (var line in planned)
        {
            var reference = line.Reference;
            StockMovement Record(Guid? positionId, decimal quantity, bool needsOrderSync)
            {
                var draft = new StockMovementDraft(
                    request.BookingId,
                    ++lineNumber,
                    kind,
                    line.Item.Id,
                    quantity,
                    line.Source?.Id,
                    line.Source is null ? string.Empty : context.Tree.PathOf(line.Source.Id),
                    line.Target?.Id,
                    line.Target is null ? string.Empty : context.Tree.PathOf(line.Target.Id),
                    valueDate,
                    userId,
                    reference.CustomerId,
                    reference.OrderId,
                    reference.TaskId,
                    positionId,
                    line.IsReturn,
                    origin,
                    request.InventoryRunId,
                    line.Input.Description,
                    needsOrderSync);
                var movement = StockMovement.Record(StockMovementId.New(), draft, now);
                stock.Add(movement);
                movements.Add(new BookedMovement(movement, line.Input.LineNumber));
                return movement;
            }

            if (line.SalesShares is { } shares)
            {
                foreach (var (positionId, delta) in shares.Deltas)
                {
                    Record(positionId, -delta, needsOrderSync: true);
                }

                if (shares.Unallocated > 0m)
                {
                    Record(reference.PositionId, shares.Unallocated, needsOrderSync: false);
                    warnings.Add(string.Create(
                        CultureInfo.InvariantCulture,
                        $"Zeile {line.Input.LineNumber}: {WarehouseValues.FormatQuantity(shares.Unallocated)} bereits verrechnet oder nicht geliefert; die gelieferte Menge des Auftrags bleibt dafür unverändert."));
                }
            }
            else
            {
                var needsOrderSync = kind == StockMovementKind.Outbound && reference.PositionId is not null;
                Record(reference.PositionId, line.Input.Quantity, needsOrderSync);
            }

            if (line.Source is not null)
            {
                context.Balance(line.Source.Id, line.Item.Id)!.Remove(line.Input.Quantity);
            }

            if (line.Target is not null)
            {
                if (context.Balance(line.Target.Id, line.Item.Id) is { } balance)
                {
                    balance.Add(line.Input.Quantity);
                }
                else
                {
                    // R-L23: neue Bestandszeile mit «Bestand seit» = jetzt.
                    var opened = StockBalance.Open(StockBalanceId.New(), line.Target.Id, line.Item.Id, line.Input.Quantity, now);
                    stock.Add(opened);
                    context.Track(opened);
                }
            }
        }

        // R-L23, F-L05: Eine Zeile wird erst bei 0 entfernt – am Ende, damit eine spätere Zeile derselben
        // Buchung dieselbe Bestandszeile wieder auffüllen kann.
        foreach (var balance in context.TouchedBalances().Where(balance => balance.IsEmpty))
        {
            stock.Remove(balance);
        }

        return movements;
    }

    private async Task<Result<IReadOnlyList<BookingIssue>>> RecordRentAsync(
        IReadOnlyList<BookedMovement> movements,
        BookingContext context,
        List<string> warnings,
        CancellationToken cancellationToken)
    {
        var relevant = movements.Where(entry => IsRentMovement(entry.Movement, context.Items[entry.Movement.ItemId])).ToList();
        if (relevant.Count == 0)
        {
            return Result.Ok<IReadOnlyList<BookingIssue>>([]);
        }

        var input = relevant
            .Select(entry => new RentLedgerMovement(
                entry.Movement.Id.Value,
                entry.Movement.IsReturn,
                entry.Movement.OrderId!.Value,
                entry.Movement.TaskId,
                entry.Movement.PositionId,
                entry.Movement.ItemId,
                entry.Movement.Quantity,
                entry.Movement.ValueDate,
                entry.Movement.Text))
            .ToList();
        var outcome = await rentLedger.RecordAsync(input, cancellationToken).ConfigureAwait(false);
        if (outcome.IsFailed)
        {
            return Result.Fail<IReadOnlyList<BookingIssue>>(outcome.Errors);
        }

        var lines = relevant.ToDictionary(entry => entry.Movement.Id.Value, entry => entry.InputLine);
        IReadOnlyList<BookingIssue> rejected = outcome.Value
            .Where(answer => answer.Rule is { Length: > 0 })
            .Select(answer => new BookingIssue(
                lines.GetValueOrDefault(answer.MovementId),
                BookingRuleNames.RentRejected,
                $"Das Mietkonto lehnt die Zeile ab ({answer.Rule}); es wurde nichts gebucht."))
            .DistinctBy(issue => (issue.LineNumber, issue.Message))
            .ToList();

        // R-03: Eine Rücknahme ohne offene Mietmenge bucht Bestand und Journal; das Mietkonto übergeht sie. Ohne
        // Hinweis bliebe unbemerkt, dass das Mietkonto unverändert ist.
        var returns = relevant.Where(entry => entry.Movement.IsReturn).ToDictionary(entry => entry.Movement.Id.Value, entry => entry.InputLine);
        foreach (var line in outcome.Value
            .Where(answer => !answer.Applied && answer.Rule is null && returns.ContainsKey(answer.MovementId))
            .Select(answer => returns[answer.MovementId])
            .Distinct()
            .Order())
        {
            warnings.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"Zeile {line}: Im Mietkonto ist keine Menge offen; Bestand und Journal sind gebucht, das Mietkonto bleibt unverändert."));
        }

        // Valuta vor «fakturiert bis» der Mietposition: gebucht wird trotzdem (Vorausfakturierung, C-093), aber die
        // Miete dieser Zeit steht schon auf einer Rechnung. Ohne Hinweis bliebe das bis zur nächsten Rechnung unbemerkt.
        var valueDates = relevant.ToDictionary(entry => entry.Movement.Id.Value, entry => entry.Movement.ValueDate);
        foreach (var hint in outcome.Value
            .Where(answer => answer.Applied && answer.BilledThrough is not null && lines.ContainsKey(answer.MovementId))
            .Select(answer => (Line: lines[answer.MovementId], ValueDate: valueDates[answer.MovementId], BilledThrough: answer.BilledThrough!.Value))
            .GroupBy(entry => (entry.Line, entry.ValueDate))
            .Select(group => (group.Key.Line, group.Key.ValueDate, BilledThrough: group.Max(entry => entry.BilledThrough)))
            .OrderBy(entry => entry.Line))
        {
            warnings.Add(BilledThroughWarning(hint.Line, hint.ValueDate, hint.BilledThrough));
        }

        return Result.Ok(rejected);
    }

    /// <summary>Hinweis zu einer Lieferung oder Rücknahme mit Valuta vor «fakturiert bis» der Mietposition.</summary>
    internal static string BilledThroughWarning(int line, DateOnly valueDate, DateOnly billedThrough) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"Zeile {line}: Die Valuta {valueDate:dd.MM.yyyy} liegt vor «fakturiert bis» {billedThrough:dd.MM.yyyy} der Mietposition. Die Miete bis zu diesem Datum ist bereits fakturiert; bitte die Rechnung prüfen und wenn nötig berichtigen. Die Buchung ist gespeichert.");

    /// <summary>
    /// Was das Mietkonto angeht (R-L28, R-L33; ME R-01): Lieferung auf eine Position der Gruppenart 3 ohne
    /// Lagermiete oder 9; Rücknahme eines solchen Artikels mit Auftrag. Das Mietkonto entscheidet selbst noch einmal.
    /// </summary>
    private static bool IsRentMovement(StockMovement movement, WarehouseItem item) =>
        movement.OrderId is not null
        && movement.Kind switch
        {
            StockMovementKind.Outbound => RentLineRules.BelongsToRentAccount(item.GroupTypeNumber, item.IsWarehouseRent, movement.PositionId),
            StockMovementKind.Inbound => movement.IsReturn
                && item.GroupTypeNumber is RentLineRules.RentGroupType or RentLineRules.HelperGroupType
                && !item.IsWarehouseRent,
            _ => false,
        };

    // ---- (c) Nachmeldung -----------------------------------------------------------------------

    private async Task<Result<StockBookingResult>> ReportAsync(
        Guid bookingId,
        IReadOnlyList<BookedMovement> movements,
        BookingContext context,
        List<string> warnings,
        CancellationToken cancellationToken)
    {
        var pending = movements.Select(entry => entry.Movement).Where(movement => movement.OrderSync == SyncState.Pending).ToList();
        if (pending.Count > 0)
        {
            var positionItems = context.Positions.Values.ToDictionary(position => position.PositionId, position => position.ItemId);
            var (plan, _) = BookingOrderReport.Plan(pending, positionItems);
            var outcome = await BookingOrderReport.ReportAsync(orders, plan, isolateFailures: false, cancellationToken).ConfigureAwait(false);
            if (outcome.FailedAtFirstCall && session.StateOf(movements[0].Movement) == MovementSaveState.Discarded)
            {
                // Schon das Speichern der Buchung (in der Klammer der Nachmeldung) ist gescheitert: nichts gebucht.
                // Annahme: Die Befehlsklammer speichert den Lagerkontext vor dem Auftragskontext (Program.cs:
                // AddWarehouseInfrastructure vor AddOrderInfrastructure; geprüft in WarehouseSaveOrderTests). Nur dann
                // ist der Auftrag ungespeichert, wenn das Lager am Konflikt scheitert; umgekehrt wäre die Position
                // geliefert, die Bewegungen verworfen, und eine Wiederholung mit derselben BookingId lieferte doppelt.
                return Result.Fail<StockBookingResult>(WarehouseErrors.ConcurrentChange());
            }

            var lines = movements.ToDictionary(entry => entry.Movement.Id, entry => entry.InputLine);
            foreach (var (item, rule) in outcome.Rejections)
            {
                foreach (var line in item.Movements.Select(movement => lines[movement.Id]).Distinct())
                {
                    warnings.Add(string.Create(
                        CultureInfo.InvariantCulture,
                        $"Zeile {line}: Der Auftrag hat die Meldung abgelehnt ({rule}); Bestand und Journal sind gebucht."));
                }
            }

            if (outcome.Failed > 0)
            {
                warnings.Add(outcome.Conflict
                    ? "Die Meldung an den Auftrag ist an einer gleichzeitigen Änderung gescheitert; der Abgleich holt sie nach. Die Buchung ist gespeichert."
                    : "Die Meldung an den Auftrag ist gescheitert; der Abgleich holt sie nach. Die Buchung ist gespeichert.");
            }
        }

        return Result.Ok(new StockBookingResult(
            bookingId,
            movements.Count,
            [],
            warnings,
            movements.All(entry => entry.Movement.OrderSync != SyncState.Pending),
            movements.Select(entry => entry.Movement.Id.Value).ToList()));
    }

    private static Guid? NonEmpty(Guid? value) => value is { } id && id != Guid.Empty ? id : null;

    // ---- Zwischenstand ---------------------------------------------------------------------------

    /// <summary>Bezug einer Bewegung zum Auftrag.</summary>
    private sealed record OrderReference(
        Guid? OrderId,
        Guid? TaskId,
        Guid? PositionId,
        Guid? CustomerId,
        IReadOnlyList<WarehousePosition> TaskPositions)
    {
        public static readonly OrderReference None = new(null, null, null, null, []);

        public OrderReference(Guid? orderId, Guid? taskId, Guid? positionId, Guid? customerId)
            : this(orderId, taskId, positionId, customerId, [])
        {
        }
    }

    /// <summary>Eine gültige Zeile, bereit zum Buchen.</summary>
    private sealed record PlannedLine(
        StockBookingLineInput Input,
        WarehouseItem Item,
        LocationNode? Source,
        LocationNode? Target,
        OrderReference Reference,
        bool IsReturn,
        ReturnAllocation? SalesShares);

    /// <summary>Eine Bewegung und die Zeile der Anfrage, aus der sie stammt.</summary>
    private sealed record BookedMovement(StockMovement Movement, int InputLine);

    /// <summary>Gelesener Stand und die Mengen, wie die geprüften Zeilen sie verändern.</summary>
    private sealed class BookingContext
    {
        private readonly Dictionary<(StorageLocationId Location, Guid Item), StockBalance> _balances = [];
        private readonly Dictionary<(StorageLocationId Location, Guid Item), decimal> _available = [];
        private readonly HashSet<StockBalance> _touched = [];

        public BookingContext(LocationTree tree, WarehouseScope? scope, Dictionary<Guid, WarehouseItem> items, IReadOnlyList<StockBalance> balances)
        {
            Tree = tree;
            Scope = scope;
            Items = items;
            foreach (var balance in balances)
            {
                _balances[(balance.LocationId, balance.ItemId)] = balance;
                _available[(balance.LocationId, balance.ItemId)] = balance.Quantity;
            }
        }

        public LocationTree Tree { get; }

        public WarehouseScope? Scope { get; }

        public Dictionary<Guid, WarehouseItem> Items { get; }

        public Dictionary<Guid, WarehousePosition> Positions { get; } = [];

        public Dictionary<Guid, Result<IReadOnlyList<WarehousePosition>>> TaskPositions { get; } = [];

        /// <summary>Arbeitsschritte ohne vorgeschlagene Positionen (<c>null</c> = unbekannt).</summary>
        public Dictionary<Guid, WarehouseTaskRef?> Tasks { get; } = [];

        public Dictionary<Guid, decimal> DeliveredById { get; } = [];

        public decimal Available(StorageLocationId location, Guid item) => _available.GetValueOrDefault((location, item));

        public void Consume(StorageLocationId location, Guid item, decimal quantity) =>
            _available[(location, item)] = Available(location, item) - quantity;

        public void Supply(StorageLocationId location, Guid item, decimal quantity) =>
            _available[(location, item)] = Available(location, item) + quantity;

        public decimal Delivered(WarehousePosition position)
        {
            if (!DeliveredById.TryGetValue(position.PositionId, out var delivered))
            {
                delivered = position.DeliveredQuantity;
                DeliveredById[position.PositionId] = delivered;
            }

            return delivered;
        }

        public StockBalance? Balance(StorageLocationId location, Guid item)
        {
            var balance = _balances.GetValueOrDefault((location, item));
            if (balance is not null)
            {
                _touched.Add(balance);
            }

            return balance;
        }

        public void Track(StockBalance balance)
        {
            _balances[(balance.LocationId, balance.ItemId)] = balance;
            _touched.Add(balance);
        }

        public IReadOnlyList<StockBalance> TouchedBalances() => _touched.ToList();
    }
}
