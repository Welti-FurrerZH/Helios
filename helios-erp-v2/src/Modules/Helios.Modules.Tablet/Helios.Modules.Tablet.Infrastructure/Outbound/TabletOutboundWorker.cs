using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Outbound;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Domain.Abstractions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Tablet.Infrastructure.Outbound;

/// <summary>Was ein Schritt des Hintergrunddienstes getan hat.</summary>
public enum TabletOutboundTick
{
    /// <summary>Hauptschalter oder Richtung «Ausgang» ist aus, oder kein Mandant ist eingestellt.</summary>
    Disabled,

    /// <summary>Der Schritt ist für alle Mandanten erledigt (oder übersprungen, weil ein anderer Schritt lief).</summary>
    Completed,

    /// <summary>Der Schritt ist für mindestens einen Mandanten gescheitert; die übrigen sind erledigt.</summary>
    CompletedWithFailures,
}

/// <summary>
/// Hintergrunddienst <c>tablet-outbound</c> (Entwurf 5, 5.1, 5.4; ersetzt den Zeitgeber des
/// Windows-Dienstes <c>XS.mobileObjectsService</c>). Alle 60 Sekunden je Mandant über
/// <see cref="IBackgroundRunner"/> mit dem Systembenutzer <c>system:tablet-outbound</c> (nur
/// <c>tablet.transfer.run</c>): zuerst <see cref="ProcessOutboundQueue"/>, ab <c>NightlyTime</c>
/// (Schweizer Zeit) zusätzlich <see cref="RunNightlyTransfer"/> für den heutigen Tag. Je Mandant läuft
/// höchstens ein Schritt zugleich (<see cref="ITabletStepLock"/>); wer die Sperre nicht bekommt,
/// überspringt den Schritt.
/// </summary>
/// <remarks>
/// Ohne <c>Enabled</c> und <c>OutboundEnabled</c> tut der Dienst nichts. Gearbeitet wird nur für den
/// Mandanten aus <c>Helios:Tablet:TenantId</c> (Ordner, Dateinamen und <c>comp_id</c> gehören einer
/// Firma); ohne diese Einstellung läuft der Dienst nicht. Ins Protokoll kommen Anzahlen und
/// Fehlercodes, nie Namen, Pfade oder Inhalte.
/// </remarks>
public sealed class TabletOutboundWorker(
    IBackgroundRunner runner,
    TabletOptions options,
    IDateTimeProvider clock,
    ILogger<TabletOutboundWorker> logger) : BackgroundService
{
    /// <summary>Takt des Dienstes.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);

    /// <summary>Wartezeit nach dem Start des Hosts bis zum ersten Schritt.</summary>
    public static readonly TimeSpan StartDelay = TimeSpan.FromSeconds(30);

    /// <summary>Ein Schritt für alle Mandanten.</summary>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    public async Task<TabletOutboundTick> RunOnceAsync(CancellationToken cancellationToken)
    {
        if (!options.IsOutboundActive || !options.HasTenant)
        {
            return TabletOutboundTick.Disabled;
        }

        var now = clock.NowInSwitzerland;
        var today = DateOnly.FromDateTime(now.DateTime);
        var nightlyDue = TimeOnly.FromDateTime(now.DateTime) >= options.NightlyTime;
        try
        {
            await runner.RunForEachTenantAsync(
                TabletOutboundJob.Name,
                TabletOutboundJob.Permissions,
                (services, token) => IsConfiguredTenant(services, options) ? RunForTenantAsync(services, today, nightlyDue, token) : Task.CompletedTask,
                cancellationToken).ConfigureAwait(false);
            return TabletOutboundTick.Completed;
        }
        catch (BackgroundJobFailedException exception)
        {
            logger.LogWarning(
                "Tablet-Ausgang: für {FailedCount} von {TenantCount} Mandanten gescheitert ({ErrorTypes}).",
                exception.Failures.Count,
                exception.TenantCount,
                string.Join(", ", exception.Failures.Select(failure => failure.ErrorType).Distinct()));
            return TabletOutboundTick.CompletedWithFailures;
        }
    }

    /// <summary><c>true</c>, wenn der Scope dem eingestellten Mandanten gehört; die übrigen Firmen der Anmeldung bleiben unberührt.</summary>
    internal static bool IsConfiguredTenant(IServiceProvider services, TabletOptions options)
    {
        var tenant = services.GetRequiredService<ITenantContext>();
        return tenant.HasTenant && options.IsTenant(tenant.CurrentTenant.Value);
    }

    /// <summary>Die Arbeit für einen Mandanten (im Scope des Mandanten).</summary>
    internal static async Task RunForTenantAsync(IServiceProvider services, DateOnly today, bool nightlyDue, CancellationToken cancellationToken)
    {
        var stepLock = services.GetRequiredService<ITabletStepLock>();
        var lease = await stepLock.TryAcquireAsync(TabletOutboundJob.StepLockName, cancellationToken).ConfigureAwait(false);
        if (lease is null)
        {
            // Ein anderer Schritt (zweite Instanz) läuft für diesen Mandanten.
            return;
        }

        await using (lease.ConfigureAwait(false))
        {
            var sender = services.GetRequiredService<ISender>();
            var queue = await sender.Send(new ProcessOutboundQueue(), cancellationToken).ConfigureAwait(false);
            if (queue.IsFailed)
            {
                throw new InvalidOperationException($"Tablet-Ausgang: Warteschlange gescheitert ({Codes(queue.Errors)}).");
            }

            if (nightlyDue)
            {
                var nightly = await sender.Send(new RunNightlyTransfer(today), cancellationToken).ConfigureAwait(false);
                if (nightly.IsFailed)
                {
                    throw new InvalidOperationException($"Tablet-Ausgang: Abendlauf gescheitert ({Codes(nightly.Errors)}).");
                }
            }
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.IsOutboundActive)
        {
            logger.LogInformation("Tablet-Ausgang: Der Hintergrunddienst ist ausgeschaltet ({Section}:Enabled, OutboundEnabled).", TabletOptions.SectionName);
            return;
        }

        if (!options.HasTenant)
        {
            logger.LogWarning("Tablet-Ausgang: Kein Mandant eingestellt ({Section}:TenantId); der Hintergrunddienst läuft nicht.", TabletOptions.SectionName);
            return;
        }

        logger.LogInformation(
            "Tablet-Ausgang: Der Hintergrunddienst läuft alle {Seconds} Sekunden; Abendlauf ab {NightlyTime}{DryRun}.",
            (int)Interval.TotalSeconds,
            options.NightlyTime.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture),
            options.DryRun ? " (Probelauf)" : string.Empty);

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
                    logger.LogError("Tablet-Ausgang: Der Schritt ist gescheitert ({ErrorType}).", exception.GetType().FullName);
                }

                await Task.Delay(Interval, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Der Host wird beendet.
        }
    }

    private static string Codes(IEnumerable<FluentResults.IError> errors) =>
        string.Join(", ", errors.Select(error => error is Helios.Shared.Application.Errors.Error helios ? helios.Code : error.GetType().Name));
}
