using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Inbound;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Domain.Abstractions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using HeliosError = Helios.Shared.Application.Errors.Error;

namespace Helios.Modules.Tablet.Infrastructure.Inbound;

/// <summary>Was ein Schritt des Dienstes getan hat.</summary>
public enum TabletInboundTick
{
    /// <summary>Hauptschalter oder Richtung aus.</summary>
    Disabled,

    /// <summary>Probelauf: «XOR2Dispo» wird nicht berührt (7.2).</summary>
    DryRun,

    /// <summary>Für alle Mandanten erledigt.</summary>
    Completed,

    /// <summary>Für mindestens einen Mandanten gescheitert; die übrigen sind erledigt.</summary>
    CompletedWithFailures,
}

/// <summary>
/// Hintergrunddienst <c>tablet-inbound</c> (Entwurf 5, 5.5): alle <c>InboundIntervalSeconds</c> je Mandant
/// über <see cref="IBackgroundRunner"/> mit dem Systembenutzer <c>system:tablet-inbound</c> (Recht
/// <c>tablet.transfer.run</c>). Je Mandant höchstens ein Schritt zugleich (Sperre der Datenbank); wer sie
/// nicht bekommt, überspringt. Ein Schritt: <see cref="ReceiveReturnFiles"/>, dann je wartende Rückdatei
/// <see cref="BookReturnMessage"/>. Scheitert eine Verbuchung im Auftrag, endet der Schritt: Der Scope
/// mit möglichen halben Änderungen wird verworfen, der nächste Schritt beginnt mit einem neuen.
/// </summary>
/// <remarks>
/// Ins Protokoll kommen Anzahlen, Codes und Typen von Fehlern, nie Namen, Stunden, Pfade oder Inhalte.
/// Ohne angeschlossene Ports (Auftrag, Mitarbeiter, Artikel) tut der Dienst nichts. Gelesen wird nur
/// für den Mandanten aus <c>Helios:Tablet:TenantId</c> (der Ordner «XOR2Dispo» gehört einer Firma);
/// ohne diese Einstellung läuft der Dienst nicht.
/// </remarks>
public sealed class TabletInboundWorker(IBackgroundRunner runner, TabletOptions options, ILogger<TabletInboundWorker> logger) : BackgroundService
{
    /// <summary>Wartezeit nach dem Start des Hosts bis zum ersten Schritt.</summary>
    public static readonly TimeSpan StartDelay = TimeSpan.FromMinutes(1);

    /// <summary>Ein Schritt für alle Mandanten.</summary>
    public async Task<TabletInboundTick> RunOnceAsync(CancellationToken cancellationToken)
    {
        if (!options.IsInboundActive)
        {
            return TabletInboundTick.Disabled;
        }

        if (options.DryRun)
        {
            return TabletInboundTick.DryRun;
        }

        try
        {
            await runner.RunForEachTenantAsync(
                TabletInboundRules.JobName,
                TabletInboundRules.JobPermissions,
                (services, token) => IsConfiguredTenant(services) ? RunForTenantAsync(services, token) : Task.CompletedTask,
                cancellationToken).ConfigureAwait(false);
            return TabletInboundTick.Completed;
        }
        catch (BackgroundJobFailedException exception)
        {
            logger.LogWarning(
                "Tablet-Eingang: für {FailedCount} von {TenantCount} Mandanten gescheitert.",
                exception.Failures.Count,
                exception.TenantCount);
            return TabletInboundTick.CompletedWithFailures;
        }
    }

    /// <summary><c>true</c>, wenn der Scope dem eingestellten Mandanten gehört; ohne Einstellung nie.</summary>
    internal bool IsConfiguredTenant(IServiceProvider services)
    {
        var tenant = services.GetRequiredService<ITenantContext>();
        return tenant.HasTenant && options.IsTenant(tenant.CurrentTenant.Value);
    }

    /// <summary>Der Schritt eines Mandanten (im Scope des Mandanten).</summary>
    internal async Task RunForTenantAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var booker = services.GetRequiredService<TabletReturnBooker>();
        if (booker.MissingPort is { } port)
        {
            logger.LogWarning("Tablet-Eingang: Port {Port} ist nicht angeschlossen; nichts gelesen.", port);
            return;
        }

        var lease = await services.GetRequiredService<ITabletStepLock>()
            .TryAcquireAsync(TabletInboundRules.StepLockName, cancellationToken)
            .ConfigureAwait(false);
        if (lease is null)
        {
            logger.LogInformation("Tablet-Eingang: Ein anderer Schritt läuft; übersprungen.");
            return;
        }

        await using (lease.ConfigureAwait(false))
        {
            var sender = services.GetRequiredService<ISender>();
            var received = await sender.Send(new ReceiveReturnFiles(), cancellationToken).ConfigureAwait(false);
            if (received.IsFailed)
            {
                logger.LogWarning("Tablet-Eingang: Einlesen gescheitert ({ErrorCodes}).", Codes(received.Errors));
            }

            var pending = await services.GetRequiredService<ITabletInboundQueue>()
                .ListPendingAsync(options.MaxInboundAttempts, TabletInboundRules.MaxBookingsPerStep, cancellationToken)
                .ConfigureAwait(false);
            int booked = 0, failed = 0;
            foreach (var messageId in pending)
            {
                var result = await sender.Send(new BookReturnMessage(messageId), cancellationToken).ConfigureAwait(false);
                if (result.IsFailed)
                {
                    logger.LogWarning("Tablet-Eingang: Verbuchung gescheitert ({ErrorCodes}); der Schritt endet.", Codes(result.Errors));
                    failed++;
                    break;
                }

                if (result.Value.Booked)
                {
                    booked++;
                }
                else if (result.Value.State == TabletInboundStates.Failed)
                {
                    failed++;
                }
            }

            if (received.IsSuccess && (received.Value > 0 || pending.Count > 0))
            {
                logger.LogInformation(
                    "Tablet-Eingang: {Received} Rückdateien eingelesen, {Booked} verbucht, {Failed} mit Fehler, {Pending} wartend.",
                    received.Value,
                    booked,
                    failed,
                    pending.Count);
            }
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.IsInboundActive)
        {
            logger.LogInformation("Tablet-Eingang: ausgeschaltet ({Section}:Enabled, InboundEnabled).", TabletOptions.SectionName);
            return;
        }

        if (options.DryRun)
        {
            logger.LogInformation("Tablet-Eingang: Probelauf; Rückdateien werden nicht gelesen (Vergleich V4 über den Vergleichsordner).");
            return;
        }

        if (!options.HasTenant)
        {
            logger.LogWarning("Tablet-Eingang: Kein Mandant eingestellt ({Section}:TenantId); der Dienst läuft nicht.", TabletOptions.SectionName);
            return;
        }

        logger.LogInformation("Tablet-Eingang: Der Dienst liest alle {IntervalSeconds} Sekunden.", options.InboundIntervalSeconds);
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
                    // Ein Fehler der Einrichtung (z. B. Liste der Mandanten) beendet den Dienst nicht.
                    logger.LogError("Tablet-Eingang: Der Schritt ist gescheitert ({ErrorType}).", exception.GetType().FullName);
                }

                await Task.Delay(TimeSpan.FromSeconds(options.InboundIntervalSeconds), stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Der Host wird beendet.
        }
    }

    private static string Codes(IEnumerable<FluentResults.IError> errors) =>
        string.Join(", ", errors.Select(error => error is HeliosError helios ? helios.Code : error.GetType().Name));
}
