using System.Globalization;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Abstractions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Warehouse.Infrastructure.Bookings;

/// <summary>Was ein Schritt des Abgleichs getan hat.</summary>
public enum WarehouseSyncTick
{
    /// <summary>Der Abgleich ist ausgeschaltet.</summary>
    Disabled,

    /// <summary>Für alle Mandanten gelaufen.</summary>
    Completed,

    /// <summary>Für mindestens einen Mandanten gescheitert; der nächste Schritt versucht es wieder.</summary>
    CompletedWithFailures,
}

/// <summary>
/// Hintergrunddienst des Abgleichs (Entwurf «Lager» 5; Muster <c>OfferFollowUpWorker</c>): alle
/// <see cref="WarehouseSettings.SyncIntervalMinutes"/> Minuten je Mandant <see cref="SyncWarehouseMovements"/> über
/// <see cref="IBackgroundRunner"/> mit dem Systembenutzer <c>system:warehouse-sync</c>. Jeder Mandant läuft in
/// einem eigenen Scope; so meldet der Abgleich nie im Scope der gescheiterten Buchung.
/// </summary>
/// <remarks>
/// Ausgeschaltet über <c>Helios:Warehouse:SyncEnabled = false</c>. Ins Protokoll kommen Anzahlen und Fehlercodes, nie
/// Inhalte: Stehen gebliebene Bewegungen meldet jeder Lauf als Warnung mit der Anzahl je Grund
/// (<see cref="GetWarehouseSyncBacklog"/>), einen unerwartet gescheiterten Aufruf mit seinem Code.
/// </remarks>
public sealed class WarehouseSyncWorker(
    IBackgroundRunner runner,
    WarehouseSettings settings,
    ILogger<WarehouseSyncWorker> logger) : BackgroundService
{
    /// <summary>Wartezeit nach dem Start des Hosts bis zum ersten Schritt.</summary>
    public static readonly TimeSpan StartDelay = TimeSpan.FromMinutes(1);

    /// <summary>Im Protokoll: Der Grund eines Fehlschlags ist nicht bekannt.</summary>
    public const string UnknownReason = "nicht bekannt";

    /// <summary>Ein Schritt: der Abgleich für alle Mandanten.</summary>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    public async Task<WarehouseSyncTick> RunOnceAsync(CancellationToken cancellationToken)
    {
        if (!settings.SyncEnabled)
        {
            return WarehouseSyncTick.Disabled;
        }

        try
        {
            await runner.RunForEachTenantAsync(
                WarehouseSyncPermissions.JobName,
                WarehouseSyncPermissions.JobPermissions,
                RunForTenantAsync,
                cancellationToken).ConfigureAwait(false);
            return WarehouseSyncTick.Completed;
        }
        catch (BackgroundJobFailedException exception)
        {
            logger.LogWarning(
                "Lager-Abgleich: für {FailedCount} von {TenantCount} Mandanten gescheitert.",
                exception.Failures.Count,
                exception.TenantCount);
            return WarehouseSyncTick.CompletedWithFailures;
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.SyncEnabled)
        {
            logger.LogInformation("Lager-Abgleich: Der Hintergrunddienst ist ausgeschaltet ({Section}:SyncEnabled).", WarehouseSettings.SectionName);
            return;
        }

        var interval = TimeSpan.FromMinutes(Math.Clamp(settings.SyncIntervalMinutes, WarehouseSettings.MinSyncIntervalMinutes, WarehouseSettings.MaxSyncIntervalMinutes));
        logger.LogInformation("Lager-Abgleich: Der Hintergrunddienst läuft alle {IntervalMinutes} Minuten.", interval.TotalMinutes);
        try
        {
            await Task.Delay(StartDelay, stoppingToken).ConfigureAwait(false);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await RunOnceAsync(stoppingToken).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // Ein Fehler der Einrichtung (z. B. Liste der Mandanten nicht verfügbar) beendet den Dienst nicht.
                    logger.LogError("Lager-Abgleich: Der Lauf ist gescheitert ({ErrorType}).", exception.GetType().FullName);
                }

                await Task.Delay(interval, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Der Host wird beendet.
        }
    }

    private async Task RunForTenantAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var sender = services.GetRequiredService<ISender>();
        // Der Dienst hält die Abstände nach Fehlschlägen ein; wartende und stehen gebliebene nimmt nur der Aufruf von Hand.
        var result = await sender.Send(new SyncWarehouseMovements(IncludeWaiting: false), cancellationToken).ConfigureAwait(false);
        if (result.IsFailed)
        {
            // Nur die Codes: Meldungen können Inhalte tragen.
            var codes = string.Join(", ", result.Errors.Select(error => error is Helios.Shared.Application.Errors.Error helios ? helios.Code : error.GetType().Name));
            throw new InvalidOperationException($"Lager-Abgleich: Der Lauf ist gescheitert ({codes}).");
        }

        var counts = result.Value;
        if (counts.Orders + counts.Rejected + counts.Failed > 0)
        {
            logger.LogInformation(
                "Lager-Abgleich: {Orders} gemeldet, {Rejected} abgelehnt, {Failed} offen.",
                counts.Orders,
                counts.Rejected,
                counts.Failed);
        }

        if (counts.Unexpected is { Length: > 0 } unexpected)
        {
            // Der Befehl hat die Ausnahme aufgefangen, den Fehlschlag gezählt und nichts mehr gesendet.
            logger.LogWarning(
                "Lager-Abgleich: Ein Aufruf an den Auftrag ist unerwartet gescheitert ({Reason}); die betroffenen Bewegungen werden künftig einzeln gemeldet.",
                unexpected);
        }

        if (counts.Stalled > 0)
        {
            // Stehen gebliebene Bewegungen meldet jeder Lauf, bis jemand sie von Hand erneut meldet oder klärt.
            logger.LogWarning(
                "Lager-Abgleich: {Stalled} Bewegungen sind nach {MaxAttempts} gescheiterten Versuchen stehen geblieben und werden nicht mehr von selbst gemeldet. Gründe: {Reasons}.",
                counts.Stalled,
                StockSyncRules.MaxAttempts,
                await StalledReasonsAsync(sender, cancellationToken).ConfigureAwait(false));
        }
    }

    /// <summary>
    /// Die Gründe der stehen gebliebenen Bewegungen mit Anzahl, z. B. «order.warehouse.price_missing (2)»: nur
    /// Regelnamen und Fehlercodes (<see cref="StockSyncRules.ReasonCode"/>), nie Inhalte.
    /// </summary>
    private static async Task<string> StalledReasonsAsync(ISender sender, CancellationToken cancellationToken)
    {
        var backlog = await sender.Send(new GetWarehouseSyncBacklog(), cancellationToken).ConfigureAwait(false);
        if (backlog is not { IsSuccess: true })
        {
            return UnknownReason;
        }

        var reasons = backlog.Value.Reasons
            .Where(reason => reason.Stalled > 0)
            .Select(reason => (Code: StockSyncRules.ReasonCode(reason.Reason), reason.Stalled))
            .Select(reason => string.Create(CultureInfo.InvariantCulture, $"{(reason.Code.Length == 0 ? UnknownReason : reason.Code)} ({reason.Stalled})"))
            .ToList();
        return reasons.Count == 0 ? UnknownReason : string.Join(", ", reasons);
    }
}
