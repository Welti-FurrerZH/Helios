using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Application.Wms.Portal.Notifications;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Domain.Abstractions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Portal.Notifications;

/// <summary>
/// Versanddienst der Portal-Mails (Entwurf «WMS-Portal» 5.11; Muster <c>OfferFollowUpWorker</c>): alle
/// <c>Notifications:IntervalSeconds</c> Sekunden startet er <see cref="RunPortalNotifications"/> für jeden Mandanten über
/// <see cref="IBackgroundRunner"/> mit dem Systembenutzer <c>system:wms-portal-mail</c>. Ausgeschaltet über
/// <c>Helios:Warehouse:Wms:Portal:Notifications:Enabled = false</c>; ohne Angabe läuft er ausserhalb der Entwicklung und
/// ist in der Entwicklung aus (<see cref="ResolveEnabled"/>). Ins Protokoll kommen Anzahlen und Fehlertypen, nie Adressen
/// oder Inhalte.
/// </summary>
public sealed class PortalNotificationWorker(
    IBackgroundRunner runner,
    PortalSettings settings,
    IDateTimeProvider clock,
    ILogger<PortalNotificationWorker> logger) : BackgroundService
{
    /// <summary>Wartezeit nach dem Start des Hosts bis zum ersten Lauf.</summary>
    public static readonly TimeSpan StartDelay = TimeSpan.FromMinutes(1);

    /// <summary>Kürzester Abstand der Läufe.</summary>
    public const int MinimumIntervalSeconds = 10;

    /// <summary>Längster Abstand der Läufe.</summary>
    public const int MaximumIntervalSeconds = 3_600;

    /// <summary>Der Dienst läuft (ohne Angabe: aus; <see cref="ResolveEnabled"/> setzt die Vorgabe beim Start).</summary>
    public bool IsEnabled => settings.Notifications.Enabled ?? false;

    /// <summary>Abstand der Läufe nach der Einstellung, begrenzt auf 10 Sekunden bis eine Stunde.</summary>
    public TimeSpan Interval =>
        TimeSpan.FromSeconds(Math.Clamp(settings.Notifications.IntervalSeconds, MinimumIntervalSeconds, MaximumIntervalSeconds));

    /// <summary>Höchstens so viele Mails je Mandant und Lauf (Einstellung <c>BatchSize</c>, 1 bis 200).</summary>
    public int BatchSize => Math.Clamp(settings.Notifications.BatchSize, 1, PortalNotificationLimits.MaxTake);

    /// <summary>
    /// Vorgabe wie <c>OfferFollowUpSettings</c>: Ohne Eintrag <c>Notifications:Enabled</c> läuft der Dienst ausserhalb der
    /// Entwicklung und ist in der Entwicklung aus.
    /// </summary>
    public static PortalSettings ResolveEnabled(PortalSettings settings, bool isDevelopment)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Notifications ??= new PortalNotificationSettings();
        settings.Notifications.Enabled ??= !isDevelopment;
        return settings;
    }

    /// <summary>Ein Lauf für alle Mandanten; scheitert ein Mandant, laufen die übrigen weiter.</summary>
    /// <returns>Anzahl gesendeter Mails (0, wenn der Dienst aus ist).</returns>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        if (!IsEnabled)
        {
            return 0;
        }

        var sent = 0;
        try
        {
            await runner.RunForEachTenantAsync(
                PortalNotificationPermissions.JobName,
                PortalNotificationPermissions.JobPermissions.ToList(),
                async (services, token) => sent += await RunForTenantAsync(services, token).ConfigureAwait(false),
                cancellationToken).ConfigureAwait(false);
        }
        catch (BackgroundJobFailedException exception)
        {
            logger.LogWarning(
                "Portal-Mails {Now}: Lauf für {FailedCount} von {TenantCount} Mandanten gescheitert.",
                clock.UtcNow,
                exception.Failures.Count,
                exception.TenantCount);
        }

        return sent;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!IsEnabled)
        {
            logger.LogInformation("Portal-Mails: Der Versanddienst ist ausgeschaltet ({Section}:Notifications:Enabled).", PortalSettings.SectionName);
            return;
        }

        logger.LogInformation("Portal-Mails: Der Versanddienst läuft alle {Seconds} Sekunden, höchstens {BatchSize} Mails je Mandant.", Interval.TotalSeconds, BatchSize);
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
                    logger.LogError("Portal-Mails: Der Lauf ist gescheitert ({ErrorType}).", exception.GetType().FullName);
                }

                await Task.Delay(Interval, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Der Host wird beendet.
        }
    }

    private async Task<int> RunForTenantAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var sender = services.GetRequiredService<ISender>();
        var result = await sender.Send(new RunPortalNotifications(BatchSize), cancellationToken).ConfigureAwait(false);
        if (result.IsFailed)
        {
            // Nur die Codes: Meldungen können Inhalte tragen.
            var codes = string.Join(", ", result.Errors.Select(error => error is Helios.Shared.Application.Errors.Error helios ? helios.Code : error.GetType().Name));
            throw new InvalidOperationException($"Portal-Mails: Der Lauf ist gescheitert ({codes}).");
        }

        return result.Value;
    }
}
