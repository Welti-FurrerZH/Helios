using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Bookings;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Bookings;

// Befehle der Lagerbuchungen (Entwurf «Lager» 8.4 «L3»; Gesamtplan 4.4 LB): Buchen aus der Maske und der
// Abgleich der offenen Nachmeldungen an den Auftrag.

// ---------------------------------------------------------------------------
// Buchen
// ---------------------------------------------------------------------------

/// <summary>
/// Eine Buchung aus dem Reiter «Artikel-Lagerung» (Knopf mit dem Titel des Unterreiters): alle Zeilen
/// oder keine (R-L20). Wiederholt mit derselben <paramref name="BookingId"/> ändert sie nichts (R-L35).
/// </summary>
/// <param name="BookingId">Id des Vorgangs; die Maske behält sie, bis die Buchung gelingt.</param>
/// <param name="Mode">Unterreiter.</param>
/// <param name="ValueDate">Valuta; leer = heute (R-L26). Beim Umlagern gilt der Buchungstag (R-L24).</param>
/// <param name="IsReturn">Schalter «Mietartikel Rücknahme» (nur Einlagern, R-L34).</param>
/// <param name="Lines">1 bis 200 Zeilen.</param>
public sealed record BookStock(
    Guid BookingId,
    BookingMode Mode,
    DateOnly? ValueDate,
    bool IsReturn,
    IReadOnlyList<StockBookingLineInput> Lines)
    : ICommand<StockBookingResult>;

/// <summary>Prüft die Form der Anfrage; die Regeln je Zeile meldet der Buchungsweg als <see cref="BookingIssue"/>.</summary>
public sealed class BookStockValidator : AbstractValidator<BookStock>
{
    /// <summary>Regeln.</summary>
    public BookStockValidator()
    {
        RuleFor(command => command.BookingId).NotEmpty();
        RuleFor(command => command.Mode).IsInEnum();
        RuleFor(command => command.Lines)
            .NotNull()
            .Must(lines => lines is { Count: > 0 and <= BookingLimits.MaxLines })
            .WithMessage($"Eine Buchung hat 1 bis {BookingLimits.MaxLines} Zeilen.");
        When(command => command.Lines is not null, () =>
        {
            RuleForEach(command => command.Lines).NotNull().ChildRules(line =>
            {
                line.RuleFor(row => row.LineNumber).GreaterThan(0);
                line.RuleFor(row => row.Description).MaximumLength(WarehouseValues.MovementTextMaxLength);
            });
            RuleFor(command => command.Lines)
                .Must(lines => lines.Where(line => line is not null).Select(line => line.LineNumber).Distinct().Count() == lines.Count)
                .WithMessage("Die Zeilennummern sind eindeutig.");
        });
    }
}

/// <summary>Bucht über <see cref="IStockBookingService"/> mit Herkunft «Maske» und dem Sichtbereich des Benutzers.</summary>
public sealed class BookStockHandler(
    IStockBookingService bookings,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<BookStock, StockBookingResult>
{
    /// <inheritdoc />
    public async Task<Result<StockBookingResult>> Handle(BookStock request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WarehousePermissions.StockEdit);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var booking = new StockBookingRequest(
            request.BookingId,
            request.Mode,
            request.ValueDate ?? clock.Today,
            request.Mode == BookingMode.Store && request.IsReturn,
            request.Lines,
            null,
            SkipScopeCheck: false);
        return await bookings.BookAsync(booking, StockMovementOrigin.Mask, currentUser.Id?.Value, cancellationToken).ConfigureAwait(false);
    }
}

// ---------------------------------------------------------------------------
// Abgleich
// ---------------------------------------------------------------------------

/// <summary>Ergebnis eines Abgleichs (nur Anzahlen; (Gesamtplan) ohne <c>Rent</c>).</summary>
/// <param name="Orders">Bewegungen, die der Auftrag jetzt angewendet hat oder schon kannte.</param>
/// <param name="Rejected">Bewegungen, die der Auftrag abgelehnt hat (Stand 3 mit Regelname).</param>
/// <param name="Failed">Bewegungen dieses Laufs, die offen bleiben.</param>
/// <param name="Stalled">
/// Alle Bewegungen, die nach <see cref="StockSyncRules.MaxAttempts"/> gescheiterten Versuchen stehen geblieben sind
/// (nicht nur die dieses Laufs); der Hintergrunddienst schreibt sie mit ihren Gründen ins Protokoll.
/// </param>
/// <param name="Unexpected">
/// Grund, wenn in diesem Lauf ein Aufruf an den Auftrag unerwartet gescheitert ist (Ausnahme oder unbekannter Fehler;
/// Code mit dem Vorsatz <see cref="StockSyncRules.UnexpectedPrefix"/>, nie ein Text); sonst leer. Der Lauf hat
/// danach nichts mehr gesendet.
/// </param>
public sealed record SyncResult(int Orders, int Rejected, int Failed, int Stalled = 0, string? Unexpected = null);

/// <summary>
/// Meldet Bewegungen mit offener Nachmeldung (<c>OrderSync</c> = 1) dem Auftrag erneut (Entwurf «Lager» 5:
/// Hintergrunddienst alle 15 Minuten, Administrator von Hand). Die Meldungen entstehen aus den Bewegungen wie
/// bei der Buchung; der Auftrag erkennt schon erfasste über die Id der Bewegung.
/// </summary>
/// <param name="Take">Höchstens so viele offene Bewegungen (1 bis 500): die mit den wenigsten Versuchen zuerst, darin die ältesten.</param>
/// <param name="IncludeWaiting">
/// Auch Bewegungen, die nach einem Fehlschlag noch warten oder nach <see cref="StockSyncRules.MaxAttempts"/>
/// Versuchen stehen geblieben sind. Die Vorgabe <c>true</c> ist der Aufruf von Hand (Route «sync»): Wer den Abgleich
/// selbst auslöst, will jetzt erneut melden. Der Hintergrunddienst setzt <c>false</c> und hält die Abstände ein.
/// </param>
public sealed record SyncWarehouseMovements(int Take = BookingLimits.MaxSyncTake, bool IncludeWaiting = true) : ICommand<SyncResult>;

/// <summary>Prüft die Anfrage.</summary>
public sealed class SyncWarehouseMovementsValidator : AbstractValidator<SyncWarehouseMovements>
{
    /// <summary>Regeln.</summary>
    public SyncWarehouseMovementsValidator() =>
        RuleFor(command => command.Take).InclusiveBetween(1, BookingLimits.MaxSyncTake);
}

/// <summary>Rechte des Abgleichs: Administrator oder der Systembenutzer <c>system:warehouse-sync</c>.</summary>
public static class WarehouseSyncPermissions
{
    /// <summary>Name des Laufs (Systembenutzer <c>system:warehouse-sync</c>).</summary>
    public const string JobName = "warehouse-sync";

    /// <summary>Darf den Abgleich ausführen. Gehört zu keiner Maske und wird keiner Rolle gegeben.</summary>
    public const string Run = "warehouse.stock.sync.run";

    /// <summary>Die Rechte des Systembenutzers.</summary>
    public static IReadOnlyCollection<string> JobPermissions { get; } = [Run];

    /// <summary>Administrator oder Systembenutzer des Abgleichs.</summary>
    public static Result Check(ICurrentUser currentUser)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail(new UnauthorizedError());
        }

        return currentUser.HasPermission(WarehousePermissions.Administrator) || currentUser.HasPermission(Run)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(WarehousePermissions.Administrator));
    }
}

/// <summary>
/// Liest die fälligen offenen Bewegungen aus der Warteschlange (<see cref="IStockSyncQueue"/>) und meldet sie in
/// Aufrufen zu 200. Ein voller Block lässt die letzte Buchung für den nächsten Lauf, damit zusammengefasste Zeilen
/// einer Position nie getrennt gemeldet werden (R-L29). Bewegungen ohne meldbaren Bezug werden mit
/// <see cref="BookingRuleNames.NotReportable"/> abgelehnt, damit sie die Warteschlange nicht blockieren. Eine
/// Meldung, an der der ganze Aufruf scheitert, isoliert <see cref="BookingOrderReport"/> (Teilen des Aufrufs).
/// </summary>
/// <remarks>
/// <para>
/// Versuchszähler (Nachzug zu Lager-Welle W3): Vorübergehend scheiternde Bewegungen blockieren die übrigen nicht.
/// Der Lauf meldet zuerst die neuen Bewegungen (kein Fehlschlag), dann die Wiederholungen; jeder Abschnitt hat
/// seine eigenen <see cref="BookingLimits.MaxIsolationCalls"/> Aufrufe zum Isolieren. Nach dem Lauf erhält jede neue
/// Bewegung, deren Aufruf gescheitert ist und die offen bleibt, einen Fehlschlag; sie wartet dann mit wachsendem
/// Abstand (<see cref="StockSyncRules.DelayAfter"/>) und rückt hinter die neuen.
/// </para>
/// <para>
/// Eine Wiederholung erhält einen weiteren Fehlschlag nur, wenn sie allein gesendet wurde und gescheitert ist (ihr
/// eigenes Ergebnis). Scheitert sie nur zusammen mit anderen und reichen die Aufrufe zum Isolieren nicht, bleibt ihr
/// Zähler stehen; im nächsten Lauf sind die allein gescheiterten hinter ihr, und sie kommt an die Reihe. So bleibt
/// keine gesunde Bewegung wegen fremder Fehler stehen.
/// </para>
/// <para>
/// Nach <see cref="StockSyncRules.MaxAttempts"/> Fehlschlägen bleibt eine Bewegung stehen: Der Lauf nimmt sie nur
/// noch von Hand (<see cref="SyncWarehouseMovements.IncludeWaiting"/>); <see cref="SyncResult.Stalled"/> und
/// <see cref="GetWarehouseSyncBacklog"/> zählen sie. Kein Fehlschlag zählt, wenn der Auftrag nicht angeschlossen ist
/// oder ein Fehler den Lauf für alle beendet (Konflikt, Anmeldung, Rechte): Das liegt nicht an der Bewegung.
/// </para>
/// <para>
/// Grund (Nachbesserung): Jeder Fehlschlag, der das eigene Ergebnis einer Meldung ist, schreibt seinen Code (Regelname
/// oder Fehlercode) in <see cref="StockMovement.SyncNote"/>; <see cref="GetWarehouseSyncBacklog"/> zählt je Grund. So
/// ist auch bei einer stehen gebliebenen Bewegung ablesbar, woran sie scheitert.
/// </para>
/// <para>
/// Unerwartete Fehler (Nachbesserung): Scheitert ein Aufruf mit einer Ausnahme oder einem unbekannten Fehler, sendet
/// der Lauf nichts mehr (<see cref="BookingOrderReport"/>). Stand die Meldung allein, zählt ihr Fehlschlag; standen
/// mehrere im Aufruf, zählt er nur den neuen, und alle erhalten den Grund als Verdacht
/// (<see cref="StockSyncRules.IsUnexpected"/>). Bewegungen unter Verdacht meldet jeder Lauf am Schluss je allein: Die
/// gesunden gehen durch, die scheiternde erhält ihren Fehlschlag, rückt nach hinten und bleibt nach
/// <see cref="StockSyncRules.MaxAttempts"/> Versuchen stehen. Zähler und Grund werden in diesem Fall sofort
/// gespeichert (<see cref="IStockSyncQueue.SaveAsync"/>), weil die Klammer des Befehls an den Resten des
/// gescheiterten Aufrufs erneut scheitern kann.
/// </para>
/// </remarks>
public sealed class SyncWarehouseMovementsHandler(
    IStockSyncQueue queue,
    IWarehouseOrderGateway orders,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<SyncWarehouseMovements, SyncResult>
{
    /// <inheritdoc />
    public async Task<Result<SyncResult>> Handle(SyncWarehouseMovements request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehouseSyncPermissions.Check(currentUser);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var now = clock.UtcNow;
        var pending = await queue.ListDueAsync(request.Take, now, request.IncludeWaiting, cancellationToken).ConfigureAwait(false);
        var backlog = await queue.CountAsync(cancellationToken).ConfigureAwait(false);
        if (pending.Count == 0)
        {
            return Result.Ok(new SyncResult(0, 0, 0, backlog.Stalled));
        }

        if (!orders.IsAvailable)
        {
            return Result.Ok(new SyncResult(0, 0, pending.Count, backlog.Stalled));
        }

        var batch = WithoutCutBooking(pending, request.Take);
        var stalledBefore = batch.Count(IsStalled);
        var (items, unreportable) = BookingOrderReport.Plan(batch, null);
        foreach (var movement in unreportable)
        {
            movement.MarkOrderSync(SyncState.Rejected, BookingRuleNames.NotReportable);
        }

        // Neue zuerst, dann die Wiederholungen (die Warteschlange liefert sie schon in dieser Reihenfolge); am
        // Schluss, je in einem eigenen Aufruf, die Bewegungen unter Verdacht eines unerwarteten Fehlers. Unter ihnen
        // geht die am längsten nicht versuchte voraus: Eine, die weiter scheitert und den Lauf beendet, steht beim
        // nächsten Mal hinten (wichtig für den Aufruf von Hand, der auch stehen gebliebene nimmt).
        var suspects = items.Where(IsSuspect).OrderBy(LastAttempt).ToList();
        var fresh = items.Where(item => IsFresh(item) && !IsSuspect(item)).ToList();
        var retries = items.Where(item => !IsFresh(item) && !IsSuspect(item)).ToList();
        var phases = new List<IReadOnlyList<OrderReportItem>>(2 + suspects.Count) { fresh, retries };
        phases.AddRange(suspects.Select(item => (IReadOnlyList<OrderReportItem>)[item]));
        var outcome = await BookingOrderReport.ReportPhasesAsync(orders, phases, isolateFailures: true, cancellationToken).ConfigureAwait(false);

        var wasFresh = fresh.ToHashSet(ReferenceEqualityComparer.Instance);
        var counted = new HashSet<OrderReportItem>(ReferenceEqualityComparer.Instance);
        if (outcome.Unexpected is { } unexpected)
        {
            // Allein gemeldet ist es das eigene Ergebnis der Meldung. Standen mehrere im Aufruf, ist offen, an welcher
            // es lag: Neue erhalten wie bei jedem gescheiterten Aufruf einen Fehlschlag, Wiederholungen nur den Verdacht.
            var single = unexpected.Items.Count == 1;
            foreach (var item in unexpected.Items.Where(IsOpen))
            {
                counted.Add(item);
                foreach (var movement in item.Movements)
                {
                    if (single || wasFresh.Contains(item))
                    {
                        movement.RecordSyncFailure(now, unexpected.Code);
                    }
                    else
                    {
                        movement.NoteSyncSuspicion(unexpected.Code);
                    }
                }
            }
        }

        var alone = outcome.FailedAlone.ToHashSet(ReferenceEqualityComparer.Instance);
        foreach (var item in outcome.FailedInCall.Where(item => !counted.Contains(item) && (wasFresh.Contains(item) || alone.Contains(item))).ToList())
        {
            // Den Grund kennt nur, wer allein gescheitert ist; der Fehler eines gemeinsamen Aufrufs kann von einer anderen Meldung stammen.
            var reason = alone.Contains(item) ? outcome.FailureCodes.GetValueOrDefault(item) : null;
            foreach (var movement in item.Movements)
            {
                movement.RecordSyncFailure(now, reason);
            }
        }

        if (outcome.Unexpected is not null)
        {
            await queue.SaveAsync(cancellationToken).ConfigureAwait(false);
        }

        // Die Zählung stammt von vor dem Lauf; die Bewegungen des Laufs zählen mit ihrem neuen Stand.
        var stalled = Math.Max(0, backlog.Stalled - stalledBefore + batch.Count(IsStalled));
        return Result.Ok(new SyncResult(outcome.Done, outcome.Rejected + unreportable.Count, outcome.Failed, stalled, outcome.Unexpected?.Code));
    }

    private static bool IsFresh(OrderReportItem item) => item.Movements.All(movement => movement.SyncAttempts == 0);

    /// <summary>Der letzte Fehlschlag einer Bewegung der Meldung war unerwartet: Sie wird allein gemeldet.</summary>
    private static bool IsSuspect(OrderReportItem item) => item.Movements.Any(movement => StockSyncRules.IsUnexpected(movement.SyncNote));

    private static bool IsOpen(OrderReportItem item) => item.Movements.All(movement => movement.OrderSync == SyncState.Pending);

    private static DateTimeOffset LastAttempt(OrderReportItem item) =>
        item.Movements.Max(movement => movement.LastSyncAttemptAt ?? DateTimeOffset.MinValue);

    private static bool IsStalled(StockMovement movement) =>
        movement.OrderSync == SyncState.Pending && StockSyncRules.IsStalled(movement.SyncAttempts);

    /// <summary>Ein voller Block kann eine Buchung abschneiden; ihre Bewegungen folgen dann im nächsten Lauf ganz.</summary>
    internal static IReadOnlyList<StockMovement> WithoutCutBooking(IReadOnlyList<StockMovement> pending, int take)
    {
        if (pending.Count < take)
        {
            return pending;
        }

        var last = pending[^1].BookingId;
        var rest = pending.Where(movement => movement.BookingId != last).ToList();
        return rest.Count == 0 ? pending : rest;
    }
}
