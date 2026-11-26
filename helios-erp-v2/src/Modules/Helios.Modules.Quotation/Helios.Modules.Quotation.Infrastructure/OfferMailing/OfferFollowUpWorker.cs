using Helios.Modules.Quotation.Application.OfferMailing;
using Helios.Modules.Quotation.Domain.OfferMailing;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Domain.Abstractions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Quotation.Infrastructure.OfferMailing;

/// <summary>Was ein Schritt des Hintergrunddienstes getan hat.</summary>
public enum OfferFollowUpTick
{
    /// <summary>Der Dienst ist ausgeschaltet.</summary>
    Disabled,

    /// <summary>Wochenende oder ausserhalb des Versandfensters: kein Lauf.</summary>
    OutsideWindow,

    /// <summary>Der Lauf ist für alle Mandanten erledigt.</summary>
    Completed,

    /// <summary>Der Lauf ist für mindestens einen Mandanten gescheitert; die übrigen sind erledigt.</summary>
    CompletedWithFailures,
}

/// <summary>
/// Hintergrunddienst des automatischen Nachfassens (Entwurf «Offerte» 5.9 und 8.5; ersetzt den
/// Dienst <c>XS2.QuotationRecalcService</c>). Montag bis Freitag im Versandfenster startet er alle
/// <c>IntervalMinutes</c> Minuten <see cref="RunOfferFollowUp"/> für jeden Mandanten, über
/// <see cref="IBackgroundRunner"/> mit dem Systembenutzer <c>system:offer-follow-up</c>.
/// </summary>
/// <remarks>
/// <para>
/// Fällig wird eine Offerte einmal: Danach steht sie auf Status 2. Die weiteren Läufe des Tages
/// senden offene Mails erneut und fassen Offerten nach, die inzwischen fällig wurden (z. B. weil
/// die Kundenadresse eine E-Mail erhielt). So ist der Dienst «täglich» im Sinn des Originals, ohne
/// eine Uhrzeit festzulegen.
/// </para>
/// <para>
/// Ausgeschaltet über <c>Helios:Quotation:FollowUp:Enabled = false</c>; ohne Angabe läuft er
/// ausserhalb der Entwicklung und ist in der Entwicklung aus. Ins Protokoll kommen Anzahlen und der
/// Typ eines Fehlers, nie Adressen oder Inhalte.
/// </para>
/// </remarks>
public sealed class OfferFollowUpWorker(
    IBackgroundRunner runner,
    OfferFollowUpSettings settings,
    IDateTimeProvider clock,
    ILogger<OfferFollowUpWorker> logger) : BackgroundService
{
    /// <summary>Wartezeit nach dem Start des Hosts bis zum ersten Schritt.</summary>
    public static readonly TimeSpan StartDelay = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Ein Schritt: prüft Einstellung, Werktag und Versandfenster (Schweizer Zeit) und startet dann
    /// den Lauf für alle Mandanten. Scheitert ein Mandant, laufen die übrigen weiter.
    /// </summary>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    /// <returns>Was der Schritt getan hat.</returns>
    public async Task<OfferFollowUpTick> RunOnceAsync(CancellationToken cancellationToken)
    {
        if (!settings.Enabled)
        {
            return OfferFollowUpTick.Disabled;
        }

        var now = clock.NowInSwitzerland;
        var today = DateOnly.FromDateTime(now.DateTime);
        if (!OfferFollowUpRules.IsWorkday(today)
            || !OfferFollowUpRules.IsInWindow(TimeOnly.FromDateTime(now.DateTime), settings.WindowFrom, settings.WindowTo))
        {
            return OfferFollowUpTick.OutsideWindow;
        }

        try
        {
            await runner.RunForEachTenantAsync(
                OfferMailPermissions.FollowUpJobName,
                OfferMailPermissions.FollowUpJobPermissions,
                (services, token) => RunForTenantAsync(services, today, token),
                cancellationToken).ConfigureAwait(false);
            return OfferFollowUpTick.Completed;
        }
        catch (BackgroundJobFailedException exception)
        {
            logger.LogWarning(
                "Nachfassen {Today}: für {FailedCount} von {TenantCount} Mandanten gescheitert.",
                today,
                exception.Failures.Count,
                exception.TenantCount);
            return OfferFollowUpTick.CompletedWithFailures;
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.Enabled)
        {
            logger.LogInformation("Nachfassen: Der Hintergrunddienst ist ausgeschaltet ({Section}:Enabled).", OfferFollowUpSettings.SectionName);
            return;
        }

        logger.LogInformation(
            "Nachfassen: Der Hintergrunddienst läuft Montag bis Freitag von {WindowFrom} bis {WindowTo} alle {IntervalMinutes} Minuten.",
            settings.WindowFrom,
            settings.WindowTo,
            settings.IntervalMinutes);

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
                    logger.LogError("Nachfassen: Der Lauf ist gescheitert ({ErrorType}).", exception.GetType().FullName);
                }

                await Task.Delay(TimeSpan.FromMinutes(settings.IntervalMinutes), stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Der Host wird beendet.
        }
    }

    private async Task RunForTenantAsync(IServiceProvider services, DateOnly today, CancellationToken cancellationToken)
    {
        var sender = services.GetRequiredService<ISender>();
        var result = await sender.Send(new RunOfferFollowUp(today, DryRun: false), cancellationToken).ConfigureAwait(false);
        if (result.IsFailed)
        {
            // Nur die Codes: Meldungen können Inhalte tragen.
            var codes = string.Join(", ", result.Errors.Select(error => error is Helios.Shared.Application.Errors.Error helios ? helios.Code : error.GetType().Name));
            throw new InvalidOperationException($"Nachfassen: Der Lauf ist gescheitert ({codes}).");
        }

        var run = result.Value;
        logger.LogInformation(
            "Nachfassen {Today}: {FollowedUp} nachgefasst, {SendFailed} mit offenem Versand, {Retried} erneut gesendet, {Failed} gescheitert.",
            today,
            run.Count(OfferFollowUpOutcomes.FollowedUp),
            run.Count(OfferFollowUpOutcomes.SendFailed),
            run.Count(OfferFollowUpOutcomes.Retried),
            run.Count(OfferFollowUpOutcomes.Failed));
    }
}
