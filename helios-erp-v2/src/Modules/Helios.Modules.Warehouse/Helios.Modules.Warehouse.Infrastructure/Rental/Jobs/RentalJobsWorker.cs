using FluentResults;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Jobs;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Domain.Abstractions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Warehouse.Infrastructure.Rental.Jobs;

/// <summary>Was ein Schritt des Hintergrunddienstes für einen Nachtlauf getan hat.</summary>
public enum RentalJobTick
{
    /// <summary>Der Lauf ist ausgeschaltet.</summary>
    Disabled,

    /// <summary>Nicht im Zeitfenster oder für den Tag schon erledigt.</summary>
    NotDue,

    /// <summary>Der letzte Versuch ist gescheitert; der nächste folgt nach <see cref="RentalJobsWorker.RetryDelay"/>.</summary>
    Waiting,

    /// <summary>Der Lauf ist für alle Mandanten erledigt.</summary>
    Completed,

    /// <summary>Der Lauf ist für mindestens einen Mandanten gescheitert; er wird im Zeitfenster wiederholt.</summary>
    CompletedWithFailures,
}

/// <summary>
/// Hintergrunddienst der Nachtläufe des Mietkontos (Entwurf «Mietkonto» 2.5, 8.5, 8.7; ersetzt die Jobs des
/// SQL-Agent): «Anzeigekopien nachführen» (00:30), «Mietkonto automatisch schliessen» (01:00) und «Mietverlauf
/// sichern» (05:00), je Mandant über <see cref="IBackgroundRunner"/> mit den Systembenutzern
/// <c>system:rent-refresh</c>, <c>system:rent-auto-close</c>, <c>system:rent-history</c>.
/// </summary>
/// <remarks>
/// <para>
/// Jede Minute prüft der Dienst je Lauf, ob er fällig ist (<see cref="RentJobSchedule"/>: zur eingestellten
/// Uhrzeit Schweizer Zeit, nachgeholt innerhalb von drei Stunden). Ist ein Lauf für alle Mandanten erledigt,
/// gilt der Tag als erledigt; scheitert er für einen Mandanten, versucht der Dienst es nach
/// <see cref="RetryDelay"/> erneut, solange das Zeitfenster offen ist (die Läufe sind wiederholbar).
/// </para>
/// <para>
/// Ausgeschaltet über <c>Helios:Warehouse:Rental:&lt;Lauf&gt;:Enabled = false</c>. Ins Protokoll kommen Anzahlen und
/// Fehlercodes, nie Namen oder Inhalte.
/// </para>
/// </remarks>
public sealed class RentalJobsWorker(
    IBackgroundRunner runner,
    RentalSettings settings,
    IDateTimeProvider clock,
    ILogger<RentalJobsWorker> logger) : BackgroundService
{
    /// <summary>Wartezeit nach dem Start des Hosts bis zum ersten Schritt.</summary>
    public static readonly TimeSpan StartDelay = TimeSpan.FromMinutes(1);

    /// <summary>Abstand der Schritte.</summary>
    public static readonly TimeSpan TickInterval = TimeSpan.FromMinutes(1);

    /// <summary>Wartezeit nach einem gescheiterten Versuch.</summary>
    public static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(15);

    private readonly Dictionary<string, JobState> _states = [];

    /// <summary>Die Läufe in der Reihenfolge eines Schritts: erst die Kopien, dann schliessen, dann der Verlauf.</summary>
    private IReadOnlyList<JobDefinition> Jobs =>
    [
        new(RentalPermissions.RefreshJob, settings.Refresh, _ => new RefreshRentLineReferences()),
        new(RentalPermissions.AutoCloseJob, settings.AutoClose, day => new RunRentAutoClose(day)),
        new(RentalPermissions.HistoryJob, settings.History, day => new RecordRentHistory(day)),
    ];

    /// <summary>Ein Schritt: startet jeden fälligen Lauf für alle Mandanten.</summary>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    /// <returns>Je Lauf (Name des Systembenutzers) das Ergebnis des Schritts.</returns>
    public async Task<IReadOnlyDictionary<string, RentalJobTick>> RunOnceAsync(CancellationToken cancellationToken)
    {
        var ticks = new Dictionary<string, RentalJobTick>();
        foreach (var job in Jobs)
        {
            ticks[job.Name] = await RunJobAsync(job, cancellationToken).ConfigureAwait(false);
        }

        return ticks;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.Refresh.Enabled && !settings.AutoClose.Enabled && !settings.History.Enabled)
        {
            logger.LogInformation("Mietkonto: Die Nachtläufe sind ausgeschaltet ({Section}).", RentalSettings.SectionName);
            return;
        }

        logger.LogInformation(
            "Mietkonto: Nachtläufe Anzeigekopien {Refresh} ({RefreshEnabled}), automatisch schliessen {AutoClose} ({AutoCloseEnabled}), Mietverlauf {History} ({HistoryEnabled}).",
            settings.Refresh.Time,
            settings.Refresh.Enabled,
            settings.AutoClose.Time,
            settings.AutoClose.Enabled,
            settings.History.Time,
            settings.History.Enabled);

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
                    logger.LogError("Mietkonto: Ein Schritt der Nachtläufe ist gescheitert ({ErrorType}).", exception.GetType().FullName);
                }

                await Task.Delay(TickInterval, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Der Host wird beendet.
        }
    }

    private async Task<RentalJobTick> RunJobAsync(JobDefinition job, CancellationToken cancellationToken)
    {
        if (!job.Settings.Enabled)
        {
            return RentalJobTick.Disabled;
        }

        var now = clock.NowInSwitzerland.DateTime;
        if (!_states.TryGetValue(job.Name, out var state))
        {
            state = new JobState();
            _states[job.Name] = state;
        }

        if (RentJobSchedule.DueDate(now, job.Settings.Time, state.LastRunDate) is not { } day)
        {
            return RentalJobTick.NotDue;
        }

        if (state.RetryAfter is { } retryAfter && now < retryAfter)
        {
            return RentalJobTick.Waiting;
        }

        try
        {
            await runner.RunForEachTenantAsync(
                job.Name,
                RentalJobPermissions.JobPermissions,
                (services, token) => RunForTenantAsync(services, job, day, token),
                cancellationToken).ConfigureAwait(false);
            state.LastRunDate = day;
            state.RetryAfter = null;
            return RentalJobTick.Completed;
        }
        catch (BackgroundJobFailedException exception)
        {
            state.RetryAfter = now + RetryDelay;
            logger.LogWarning(
                "Mietkonto {Job} {Day}: für {FailedCount} von {TenantCount} Mandanten gescheitert; nächster Versuch nach {RetryDelay}.",
                job.Name,
                day,
                exception.Failures.Count,
                exception.TenantCount,
                RetryDelay);
            return RentalJobTick.CompletedWithFailures;
        }
    }

    private async Task RunForTenantAsync(IServiceProvider services, JobDefinition job, DateOnly day, CancellationToken cancellationToken)
    {
        var sender = services.GetRequiredService<ISender>();
        var result = await sender.Send(job.Command(day), cancellationToken).ConfigureAwait(false);
        if (result.IsFailed)
        {
            // Nur die Codes: Meldungen können Inhalte tragen.
            var codes = string.Join(", ", result.Errors.Select(error => error is Helios.Shared.Application.Errors.Error helios ? helios.Code : error.GetType().Name));
            throw new InvalidOperationException($"Mietkonto {job.Name}: Der Lauf ist gescheitert ({codes}).");
        }

        var counts = result.Value;
        logger.LogInformation(
            "Mietkonto {Job} {Day}: {Processed} geprüft, {Changed} geändert, {Failed} gescheitert.",
            job.Name,
            day,
            counts.Processed,
            counts.Changed,
            counts.Failed);
    }

    private sealed record JobDefinition(string Name, RentJobSettings Settings, Func<DateOnly, IRequest<Result<RentJobResultDto>>> Command);

    private sealed class JobState
    {
        public DateOnly? LastRunDate { get; set; }

        public DateTime? RetryAfter { get; set; }
    }
}
