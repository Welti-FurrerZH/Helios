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
/// <param name="Failed">Bewegungen, die offen bleiben.</param>
public sealed record SyncResult(int Orders, int Rejected, int Failed);

/// <summary>
/// Meldet Bewegungen mit offener Nachmeldung (<c>OrderSync</c> = 1) dem Auftrag erneut (Entwurf «Lager» 5:
/// Hintergrunddienst alle 15 Minuten, Administrator von Hand). Die Meldungen entstehen aus den Bewegungen wie
/// bei der Buchung; der Auftrag erkennt schon erfasste über die Id der Bewegung.
/// </summary>
/// <param name="Take">Höchstens so viele offene Bewegungen, die ältesten zuerst (1 bis 500).</param>
public sealed record SyncWarehouseMovements(int Take = BookingLimits.MaxSyncTake) : ICommand<SyncResult>;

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
/// Liest die ältesten offenen Bewegungen (Index <c>order_sync</c>, <c>booked_at</c>, gefiltert auf 1) und meldet
/// sie in Aufrufen zu 200. Ein voller Block lässt die letzte Buchung für den nächsten Lauf, damit zusammengefasste
/// Zeilen einer Position nie getrennt gemeldet werden (R-L29). Bewegungen ohne meldbaren Bezug werden mit
/// <see cref="BookingRuleNames.NotReportable"/> abgelehnt, damit sie die Warteschlange nicht blockieren. Eine
/// Meldung, an der der ganze Aufruf scheitert, isoliert <see cref="BookingOrderReport"/> (Teilen des Aufrufs),
/// damit sie die späteren Buchungen nicht auf Dauer blockiert.
/// </summary>
public sealed class SyncWarehouseMovementsHandler(
    IStockRepository stock,
    IWarehouseOrderGateway orders,
    ICurrentUser currentUser)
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

        var pending = await stock.ListPendingSyncAsync(request.Take, cancellationToken).ConfigureAwait(false);
        if (pending.Count == 0)
        {
            return Result.Ok(new SyncResult(0, 0, 0));
        }

        if (!orders.IsAvailable)
        {
            return Result.Ok(new SyncResult(0, 0, pending.Count));
        }

        var batch = WithoutCutBooking(pending, request.Take);
        var (items, unreportable) = BookingOrderReport.Plan(batch, null);
        foreach (var movement in unreportable)
        {
            movement.MarkOrderSync(SyncState.Rejected, BookingRuleNames.NotReportable);
        }

        var outcome = await BookingOrderReport.ReportAsync(orders, items, isolateFailures: true, cancellationToken).ConfigureAwait(false);
        return Result.Ok(new SyncResult(outcome.Done, outcome.Rejected + unreportable.Count, outcome.Failed));
    }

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
