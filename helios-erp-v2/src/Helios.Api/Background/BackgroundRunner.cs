using System.Collections.Frozen;
using System.Diagnostics;
using FluentResults;
using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using MediatR;

namespace Helios.Api.Background;

/// <summary>
/// Führt die Arbeit eines Hintergrunddienstes für jeden Mandanten aus (Vorarbeit V-09, siehe
/// <see cref="IBackgroundRunner"/>).
/// </summary>
/// <remarks>
/// <para>
/// Die Mandanten sind die Firmen, in denen die Anmeldung erlaubt ist (<see cref="GetLoginCompanies"/>
/// der Systemverwaltung; die Abfrage braucht keine Anmeldung). Für jeden legt der Runner einen
/// eigenen Scope aus der Wurzel an, nie aus dem Scope des Aufrufers: Dienste wie DbContext und
/// Änderungsverfolgung gehören so genau einem Mandanten. Im Scope meldet er den
/// <see cref="SystemUser"/> an, setzt den Mandanten mit <see cref="ITenantContext.BeginScope"/> und
/// prüft vor der Arbeit, dass der Host beides wirklich so auflöst.
/// </para>
/// <para>
/// Ins Protokoll kommen Dienst, Mandant, Dauer und der Typ eines Fehlers, nie die Meldung einer
/// Ausnahme, weil sie Inhalte tragen kann.
/// </para>
/// </remarks>
internal sealed class BackgroundRunner(IServiceScopeFactory scopeFactory, ILogger<BackgroundRunner> logger) : IBackgroundRunner
{
    /// <summary>Höchstlänge eines Dienstnamens; zusammen mit <c>system:</c> passt er in jedes Änderungsfeld (100 Zeichen).</summary>
    public const int JobNameMaxLength = 64;

    /// <inheritdoc />
    public async Task RunForEachTenantAsync(
        string jobName,
        IReadOnlyCollection<string> permissions,
        Func<IServiceProvider, CancellationToken, Task> work,
        CancellationToken cancellationToken)
    {
        ValidateJobName(jobName);
        var granted = FreezePermissions(permissions);
        ArgumentNullException.ThrowIfNull(work);
        cancellationToken.ThrowIfCancellationRequested();

        var tenants = await ListTenantsAsync(jobName, cancellationToken).ConfigureAwait(false);
        logger.LogInformation("Hintergrunddienst {JobName}: Lauf für {TenantCount} Mandanten beginnt.", jobName, tenants.Count);

        var failures = new List<BackgroundTenantFailure>();
        var done = 0;
        foreach (var tenantId in tenants)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                await RunForTenantAsync(jobName, granted, tenantId, work, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                logger.LogInformation(
                    "Hintergrunddienst {JobName}: abgebrochen nach {DoneCount} von {TenantCount} Mandanten.",
                    jobName,
                    done,
                    tenants.Count);
                throw;
            }
            catch (Exception exception) when (exception is not HostSetupException)
            {
                var errorType = exception.GetType().FullName ?? exception.GetType().Name;
                failures.Add(new BackgroundTenantFailure(tenantId, errorType, exception));
                logger.LogError(
                    "Hintergrunddienst {JobName}: Mandant {TenantId} gescheitert ({ErrorType}).",
                    jobName,
                    tenantId.Value,
                    errorType);
            }

            done++;
        }

        if (failures.Count > 0)
        {
            logger.LogWarning(
                "Hintergrunddienst {JobName}: {FailedCount} von {TenantCount} Mandanten gescheitert.",
                jobName,
                failures.Count,
                tenants.Count);
            throw new BackgroundJobFailedException(jobName, tenants.Count, failures);
        }

        logger.LogInformation("Hintergrunddienst {JobName}: Lauf für {TenantCount} Mandanten beendet.", jobName, tenants.Count);
    }

    private async Task<IReadOnlyList<TenantId>> ListTenantsAsync(string jobName, CancellationToken cancellationToken)
    {
        // Ein Scope ohne Sitzung und ohne Systembenutzer: die Abfrage ist anonym.
        await using var scope = scopeFactory.CreateAsyncScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var result = await sender.Send(new GetLoginCompanies(), cancellationToken).ConfigureAwait(false);
        if (result.IsFailed)
        {
            logger.LogError(
                "Hintergrunddienst {JobName}: Die Liste der Mandanten ist nicht verfügbar ({ErrorCodes}).",
                jobName,
                string.Join(", ", result.Errors.Select(ErrorCode)));
            throw new InvalidOperationException($"Hintergrunddienst «{jobName}»: Die Liste der Mandanten ist nicht verfügbar.");
        }

        return [.. result.Value
            .Select(company => TenantId.From(company.Id))
            .Where(tenantId => !tenantId.IsEmpty)
            .Distinct()];
    }

    private async Task RunForTenantAsync(
        string jobName,
        FrozenSet<string> permissions,
        TenantId tenantId,
        Func<IServiceProvider, CancellationToken, Task> work,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var systemUser = new SystemUser(jobName, tenantId, permissions);
        services.GetRequiredService<SystemUserSlot>().SignIn(systemUser);
        var tenantContext = services.GetRequiredService<ITenantContext>();
        using var tenantScope = tenantContext.BeginScope(tenantId);
        EnsureHostResolves(services, systemUser, tenantContext, tenantId);

        using var logScope = logger.BeginScope(new Dictionary<string, object>
        {
            ["BackgroundJob"] = jobName,
            ["TenantId"] = tenantId.Value,
        });

        var started = Stopwatch.GetTimestamp();
        await work(services, cancellationToken).ConfigureAwait(false);
        logger.LogInformation(
            "Hintergrunddienst {JobName}: Mandant {TenantId} erledigt in {ElapsedMilliseconds} ms.",
            jobName,
            tenantId.Value,
            (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }

    /// <summary>
    /// Der Host muss den Systembenutzer und den Mandanten auch so auflösen. Sonst stünde
    /// <c>AddHeliosBackground</c> vor <c>AddSystemAdminApi</c> oder <c>AddSharedInfrastructure</c>,
    /// und die Arbeit liefe ohne Anmeldung oder im falschen Mandanten.
    /// </summary>
    private static void EnsureHostResolves(IServiceProvider services, SystemUser systemUser, ITenantContext tenantContext, TenantId tenantId)
    {
        var currentUser = services.GetRequiredService<ICurrentUser>();
        if (currentUser is not HostCurrentUser
            || !currentUser.IsAuthenticated
            || currentUser.UserName != systemUser.UserName
            || currentUser.TenantId != tenantId
            || !tenantContext.HasTenant
            || tenantContext.CurrentTenant != tenantId)
        {
            throw new HostSetupException(
                "Der Host löst den Systembenutzer nicht auf: AddHeliosBackground muss nach AddSharedInfrastructure und AddSystemAdminApi aufgerufen werden.");
        }
    }

    private static void ValidateJobName(string jobName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobName);
        var valid = jobName.Length <= JobNameMaxLength
            && char.IsAsciiLetterOrDigit(jobName[0])
            && jobName.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_');
        if (!valid)
        {
            throw new ArgumentException(
                $"Der Name eines Hintergrunddienstes besteht aus Buchstaben, Ziffern, «.», «-» und «_», beginnt mit einem Buchstaben oder einer Ziffer und hat höchstens {JobNameMaxLength} Zeichen.",
                nameof(jobName));
        }
    }

    private static FrozenSet<string> FreezePermissions(IReadOnlyCollection<string> permissions)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        if (permissions.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("Ein Recht des Systembenutzers ist leer.", nameof(permissions));
        }

        return permissions.ToFrozenSet(StringComparer.Ordinal);
    }

    private static string ErrorCode(IError error) =>
        error is Helios.Shared.Application.Errors.Error helios ? helios.Code : error.GetType().Name;

    /// <summary>Fehler der Einrichtung des Hosts: betrifft alle Mandanten und bricht den Lauf ab.</summary>
    private sealed class HostSetupException(string message) : InvalidOperationException(message);
}
