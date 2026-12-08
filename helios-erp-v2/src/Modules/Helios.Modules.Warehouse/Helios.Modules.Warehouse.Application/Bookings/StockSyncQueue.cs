using FluentResults;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Bookings;

/// <summary>Stand der Warteschlange des Abgleichs (nur Anzahlen).</summary>
/// <param name="Open">Alle Bewegungen mit offener Nachmeldung.</param>
/// <param name="Retrying">Davon mit mindestens einem gescheiterten Versuch, die der Abgleich weiter versucht.</param>
/// <param name="Stalled">
/// Davon stehen geblieben: <see cref="StockSyncRules.MaxAttempts"/> gescheiterte Versuche; der Abgleich meldet sie
/// nur noch von Hand (<see cref="SyncWarehouseMovements.IncludeWaiting"/>).
/// </param>
public sealed record SyncBacklog(int Open, int Retrying, int Stalled)
{
    /// <summary>
    /// Die Gründe der Bewegungen mit mindestens einem gescheiterten Versuch, die häufigsten zuerst (höchstens
    /// <see cref="BookingLimits.MaxSyncReasons"/>). Nur <see cref="GetWarehouseSyncBacklog"/> füllt sie.
    /// </summary>
    public IReadOnlyList<SyncBacklogReason> Reasons { get; init; } = [];
}

/// <summary>Offene Nachmeldungen mit demselben Grund des letzten Fehlschlags.</summary>
/// <param name="Reason">
/// Regelname oder Fehlercode (<see cref="StockMovement.SyncNote"/>); mit dem Vorsatz
/// <see cref="StockSyncRules.UnexpectedPrefix"/> eine Ausnahme oder ein unbekannter Fehler aus dem Auftrag; leer,
/// wenn der Grund nicht bekannt ist (der Aufruf ist mit anderen Meldungen zusammen gescheitert).
/// </param>
/// <param name="Count">Bewegungen mit diesem Grund.</param>
/// <param name="Stalled">Davon stehen geblieben.</param>
public sealed record SyncBacklogReason(string Reason, int Count, int Stalled);

/// <summary>
/// Warteschlange des Abgleichs (Nachzug zu Lager-Welle W3): die Bewegungen mit offener Nachmeldung an den Auftrag
/// in der Reihenfolge, in der der Abgleich sie versucht. Umsetzung in der Infrastruktur
/// (<c>Infrastructure/Bookings/StockSyncQueue.cs</c>), eingetragen in <c>AddWarehouseBookings()</c>.
/// </summary>
public interface IStockSyncQueue
{
    /// <summary>
    /// Die fälligen offenen Bewegungen (<see cref="StockSyncRules.IsDue"/>), verfolgt: zuerst die mit den wenigsten
    /// gescheiterten Versuchen, darin die ältesten, eine Buchung beisammen (<paramref name="take"/> 1 bis 500).
    /// </summary>
    /// <param name="take">Höchstens so viele Bewegungen.</param>
    /// <param name="now">Jetzt; daran misst sich der Abstand seit dem letzten Fehlschlag.</param>
    /// <param name="includeWaiting">Auch Bewegungen, die noch warten oder stehen geblieben sind (Abgleich von Hand).</param>
    /// <param name="ct">Abbruchsignal.</param>
    Task<IReadOnlyList<StockMovement>> ListDueAsync(int take, DateTimeOffset now, bool includeWaiting, CancellationToken ct = default);

    /// <summary>Zählt die offenen Nachmeldungen nach ihrem Stand (ohne <see cref="SyncBacklog.Reasons"/>).</summary>
    Task<SyncBacklog> CountAsync(CancellationToken ct = default);

    /// <summary>
    /// Zählt die offenen Nachmeldungen mit mindestens einem gescheiterten Versuch je Grund des letzten Fehlschlags:
    /// die häufigsten zuerst, höchstens <see cref="BookingLimits.MaxSyncReasons"/>.
    /// </summary>
    Task<IReadOnlyList<SyncBacklogReason>> ListReasonsAsync(CancellationToken ct = default);

    /// <summary>
    /// Speichert die Änderungen an den Bewegungen (Stand, Zähler, Grund) sofort, ohne auf die Klammer des Befehls zu
    /// warten. Nur nach einem unerwartet gescheiterten Aufruf an den Auftrag: Seine Reste können die Klammer erneut
    /// scheitern lassen, und ohne gespeicherten Fehlschlag bräche jeder Lauf an derselben Bewegung ab.
    /// </summary>
    Task SaveAsync(CancellationToken ct = default);
}

/// <summary>
/// Stand der Warteschlange des Abgleichs: wie viele Nachmeldungen offen sind, wie viele davon wiederholt werden und
/// wie viele nach <see cref="StockSyncRules.MaxAttempts"/> Versuchen stehen geblieben sind, dazu die Gründe der
/// gescheiterten Versuche mit ihrer Anzahl (<see cref="SyncBacklog.Reasons"/>). Für Administrator und den
/// Systembenutzer des Abgleichs.
/// </summary>
public sealed record GetWarehouseSyncBacklog : IQuery<SyncBacklog>;

/// <summary>Zählt über <see cref="IStockSyncQueue"/> (Index der Warteschlange, nur offene Nachmeldungen).</summary>
public sealed class GetWarehouseSyncBacklogHandler(IStockSyncQueue queue, ICurrentUser currentUser)
    : IQueryHandler<GetWarehouseSyncBacklog, SyncBacklog>
{
    /// <inheritdoc />
    public async Task<Result<SyncBacklog>> Handle(GetWarehouseSyncBacklog request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehouseSyncPermissions.Check(currentUser);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var backlog = await queue.CountAsync(cancellationToken).ConfigureAwait(false);
        if (backlog.Retrying + backlog.Stalled == 0)
        {
            return Result.Ok(backlog);
        }

        return Result.Ok(backlog with { Reasons = await queue.ListReasonsAsync(cancellationToken).ConfigureAwait(false) });
    }
}
