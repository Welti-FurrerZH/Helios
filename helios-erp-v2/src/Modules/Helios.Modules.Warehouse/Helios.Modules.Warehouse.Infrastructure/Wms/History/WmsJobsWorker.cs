using System.Globalization;
using Helios.Modules.Warehouse.Application.Rental.Jobs;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.History;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Domain.Abstractions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.History;

/// <summary>
/// Ein Abgleich, den <see cref="WmsJobsWorker"/> alle <c>SyncIntervalMinutes</c> je Mandant startet (z. B.
/// <c>SyncWmsTaskStatuses</c> von WA, WR-61). Wer einen Abgleich anbietet, registriert ihn als Singleton.
/// </summary>
public interface IWmsIntervalJob
{
    /// <summary>
    /// Name des Laufs: Buchstaben, Ziffern, «.», «-» und «_» (<see cref="IBackgroundRunner"/>); der Systembenutzer heisst
    /// dann z. B. <c>system:wms-task-sync</c>.
    /// </summary>
    string Name { get; }

    /// <summary>Rechte des Systembenutzers.</summary>
    IReadOnlyList<string> Permissions { get; }

    /// <summary>Ein Durchgang für den Mandanten des Bereichs; wirft bei einem Fehler.</summary>
    Task RunAsync(IServiceProvider services, CancellationToken cancellationToken);
}

/// <summary>Was ein Schritt des Dienstes getan hat.</summary>
public enum WmsJobTick
{
    /// <summary>Ausgeschaltet.</summary>
    Disabled,

    /// <summary>Nicht fällig.</summary>
    NotDue,

    /// <summary>Wartet nach einem Fehler.</summary>
    Waiting,

    /// <summary>Für alle Mandanten erledigt.</summary>
    Completed,

    /// <summary>Für mindestens einen Mandanten gescheitert.</summary>
    CompletedWithFailures,
}

/// <summary>
/// Hintergrunddienst des WMS (Entwurf «WMS-Kern» 8.5; Muster <c>RentalJobsWorker</c>): Nachtlauf
/// <see cref="RunWmsStockHistory"/> um <c>HistoryTime</c> (Ortszeit Zürich, nachgeholt innerhalb von drei Stunden,
/// Wiederholung nach 15 Minuten) und alle <c>SyncIntervalMinutes</c> die registrierten <see cref="IWmsIntervalJob"/>.
/// Ins Protokoll kommen Anzahlen und Fehlercodes, nie Inhalte.
/// </summary>
public sealed class WmsJobsWorker(
    IBackgroundRunner runner,
    WmsSettings settings,
    IEnumerable<IWmsIntervalJob> intervalJobs,
    IDateTimeProvider clock,
    ILogger<WmsJobsWorker> logger) : BackgroundService
{
    /// <summary>Name des Systembenutzers des Nachtlaufs.</summary>
    public const string HistoryJobName = "wms-stock-history";

    /// <summary>Wartezeit nach dem Start des Hosts.</summary>
    public static readonly TimeSpan StartDelay = TimeSpan.FromMinutes(1);

    /// <summary>Abstand der Schritte.</summary>
    public static readonly TimeSpan TickInterval = TimeSpan.FromMinutes(1);

    /// <summary>Wartezeit nach einem gescheiterten Nachtlauf.</summary>
    public static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(15);

    private readonly List<IWmsIntervalJob> _intervalJobs = intervalJobs.ToList();
    private DateOnly? _lastHistoryDate;
    private DateTime? _historyRetryAfter;
    private DateTime? _nextIntervalRun;

    /// <summary>Die Uhrzeit des Nachtlaufs (<c>HH:mm</c>); ungültig → 23:00.</summary>
    public static TimeOnly ParseTime(string? text) =>
        TimeOnly.TryParseExact(text?.Trim(), ["HH:mm", "H:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time
            : new TimeOnly(23, 0);

    /// <summary>Ein Schritt: Nachtlauf, falls fällig, und die Abgleiche, falls fällig.</summary>
    public async Task<(WmsJobTick History, WmsJobTick Interval)> RunOnceAsync(CancellationToken cancellationToken)
    {
        var history = await RunHistoryAsync(cancellationToken).ConfigureAwait(false);
        var interval = await RunIntervalJobsAsync(cancellationToken).ConfigureAwait(false);
        return (history, interval);
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.HistoryEnabled && (_intervalJobs.Count == 0 || settings.SyncIntervalMinutes <= 0))
        {
            logger.LogInformation("WMS: Nachtlauf und Abgleiche sind ausgeschaltet ({Section}).", WmsSettings.SectionName);
            return;
        }

        logger.LogInformation(
            "WMS: Nachtlauf {Time} ({Enabled}), {Count} Abgleiche alle {Minutes} Minuten.",
            ParseTime(settings.HistoryTime),
            settings.HistoryEnabled,
            _intervalJobs.Count,
            settings.SyncIntervalMinutes);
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
                    logger.LogError("WMS: Ein Schritt des Hintergrunddiensts ist gescheitert ({ErrorType}).", exception.GetType().FullName);
                }

                await Task.Delay(TickInterval, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Der Host wird beendet.
        }
    }

    private async Task<WmsJobTick> RunHistoryAsync(CancellationToken cancellationToken)
    {
        if (!settings.HistoryEnabled)
        {
            return WmsJobTick.Disabled;
        }

        var now = clock.NowInSwitzerland.DateTime;
        if (RentJobSchedule.DueDate(now, ParseTime(settings.HistoryTime), _lastHistoryDate) is not { } day)
        {
            return WmsJobTick.NotDue;
        }

        if (_historyRetryAfter is { } retryAfter && now < retryAfter)
        {
            return WmsJobTick.Waiting;
        }

        try
        {
            await runner.RunForEachTenantAsync(
                HistoryJobName,
                WmsHistoryRules.JobPermissions,
                (services, token) => RunHistoryForTenantAsync(services, day, token),
                cancellationToken).ConfigureAwait(false);
            _lastHistoryDate = day;
            _historyRetryAfter = null;
            return WmsJobTick.Completed;
        }
        catch (BackgroundJobFailedException exception)
        {
            _historyRetryAfter = now + RetryDelay;
            logger.LogWarning(
                "WMS-Nachtlauf {Day}: für {FailedCount} von {TenantCount} Mandanten gescheitert; nächster Versuch nach {RetryDelay}.",
                day,
                exception.Failures.Count,
                exception.TenantCount,
                RetryDelay);
            return WmsJobTick.CompletedWithFailures;
        }
    }

    private async Task RunHistoryForTenantAsync(IServiceProvider services, DateOnly day, CancellationToken cancellationToken)
    {
        var sender = services.GetRequiredService<ISender>();
        var result = await sender.Send(new RunWmsStockHistory(day), cancellationToken).ConfigureAwait(false);
        if (result.IsFailed)
        {
            var codes = string.Join(", ", result.Errors.Select(error => error is Helios.Shared.Application.Errors.Error helios ? helios.Code : error.GetType().Name));
            throw new InvalidOperationException($"WMS-Nachtlauf: gescheitert ({codes}).");
        }

        logger.LogInformation("WMS-Nachtlauf {Day}: {Count} Lagerkunden.", day, result.Value);
    }

    private async Task<WmsJobTick> RunIntervalJobsAsync(CancellationToken cancellationToken)
    {
        if (_intervalJobs.Count == 0 || settings.SyncIntervalMinutes <= 0)
        {
            return WmsJobTick.Disabled;
        }

        var now = clock.NowInSwitzerland.DateTime;
        if (_nextIntervalRun is { } next && now < next)
        {
            return WmsJobTick.NotDue;
        }

        _nextIntervalRun = now.AddMinutes(settings.SyncIntervalMinutes);
        var tick = WmsJobTick.Completed;
        foreach (var job in _intervalJobs)
        {
            try
            {
                await runner.RunForEachTenantAsync(job.Name, job.Permissions, job.RunAsync, cancellationToken).ConfigureAwait(false);
            }
            catch (BackgroundJobFailedException exception)
            {
                tick = WmsJobTick.CompletedWithFailures;
                logger.LogWarning(
                    "WMS-Abgleich {Job}: für {FailedCount} von {TenantCount} Mandanten gescheitert.",
                    job.Name,
                    exception.Failures.Count,
                    exception.TenantCount);
            }
        }

        return tick;
    }
}
