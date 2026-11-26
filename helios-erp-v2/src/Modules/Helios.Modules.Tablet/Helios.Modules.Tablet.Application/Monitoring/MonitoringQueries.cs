using System.Globalization;
using FluentResults;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Modules.Tablet.Domain.Outbound;
using Helios.Modules.Tablet.Domain.Runs;
using Helios.Modules.Tablet.Domain.Transfers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Tablet.Application.Monitoring;

// Abfragen des Protokolls (Paket X5, Entwurf 5.6, 8.4): Läufe, Ereignisse, Hindateien, Rückdateien,
// Ereignisse einer Etappe für den Dialog «Transferstatus» und die Einstellungen. Alle verlangen
// «tablet.transfer.view»; jede Liste ist begrenzt und auf dem Server geblättert. Keine Abfrage liefert
// Inhalte von Dateien, Unterschriften, Stunden oder Zugangsdaten.

/// <summary>Grenzen der Seiten.</summary>
public static class TabletMonitoringLimits
{
    /// <summary>Vorgabe der Zeilen je Seite.</summary>
    public const int DefaultPageSize = 50;

    /// <summary>Höchstzahl der Zeilen je Seite.</summary>
    public const int MaxPageSize = 200;

    /// <summary>Höchstzahl der Zeilen des Dialogs «Transferstatus» (jüngste zuerst).</summary>
    public const int MaxTaskEvents = 200;

    /// <summary>So lange darf die Prüfung eines Ordners dauern; danach gilt er als nicht erreichbar.</summary>
    public static readonly TimeSpan FolderProbeTimeout = TimeSpan.FromSeconds(5);

    internal static Result CheckPage(int page, int pageSize)
    {
        if (page < 1)
        {
            return Result.Fail(new ValidationError("Page", "Die Seite beginnt bei 1.", page));
        }

        if (pageSize < 1 || pageSize > MaxPageSize)
        {
            return Result.Fail(new ValidationError("PageSize", string.Create(CultureInfo.InvariantCulture, $"Eine Seite hat 1 bis {MaxPageSize} Zeilen."), pageSize));
        }

        return Result.Ok();
    }

    internal static int Skip(int page, int pageSize) => (int)Math.Min(int.MaxValue, ((long)page - 1) * pageSize);
}

/// <summary>Läufe, jüngste zuerst (Route <c>GET runs</c>).</summary>
/// <param name="From">Erster Tag (Schweizer Zeit) des Beginns; leer ohne Grenze.</param>
/// <param name="To">Letzter Tag (Schweizer Zeit), einschliesslich; leer ohne Grenze.</param>
/// <param name="Kind">Nur diese Art (<c>TabletRunKinds</c>); leer alle.</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">Zeilen je Seite (1 bis 200).</param>
public sealed record ListTabletRuns(DateOnly? From, DateOnly? To, int? Kind, int Page = 1, int PageSize = TabletMonitoringLimits.DefaultPageSize)
    : IQuery<PagedResult<TabletRunDto>>;

/// <summary>Ein Lauf (Ergebnis eines Knopfs der Maske, Route <c>GET runs/{runId}</c>).</summary>
public sealed record GetTabletRun(Guid RunId) : IQuery<TabletRunDto>;

/// <summary>Ereignisse eines Laufs in der Reihenfolge des Geschehens (Route <c>GET runs/{runId}/events</c>).</summary>
public sealed record ListTabletRunEvents(Guid RunId, int Page = 1, int PageSize = TabletMonitoringLimits.DefaultPageSize)
    : IQuery<PagedResult<TabletEventDto>>;

/// <summary>Hindateien ohne Inhalt, jüngste zuerst (Route <c>GET outbound-files</c>).</summary>
/// <param name="State">Nur dieser Zustand (<c>TabletOutboundFileStates</c>); leer alle.</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">Zeilen je Seite (1 bis 200).</param>
public sealed record ListTabletOutboundFiles(int? State, int Page = 1, int PageSize = TabletMonitoringLimits.DefaultPageSize)
    : IQuery<PagedResult<TabletOutboundFileDto>>;

/// <summary>Rückdateien ohne Positionen, jüngste zuerst (Route <c>GET return-messages</c>).</summary>
/// <param name="State">Nur dieser Zustand (<c>TabletInboundStates</c>); leer alle.</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">Zeilen je Seite (1 bis 200).</param>
public sealed record ListTabletReturnMessages(int? State, int Page = 1, int PageSize = TabletMonitoringLimits.DefaultPageSize)
    : IQuery<PagedResult<TabletReturnMessageDto>>;

/// <summary>
/// Ereignisse einer Etappe, jüngste zuerst, höchstens 200 (Route <c>GET tasks/{taskId}/events</c>; Dialog
/// «Transferstatus» der Tafel über den Port <c>IMobileTransferLog</c> der Disposition).
/// </summary>
public sealed record ListTaskTransferEvents(Guid TaskId) : IQuery<IReadOnlyList<TaskTransferEventDto>>;

/// <summary>Schalter, Zeiten und ob die Ordner erreichbar sind (Route <c>GET settings</c>).</summary>
public sealed record GetTabletSettings : IQuery<TabletSettingsDto>;

/// <summary>Abbildungen auf die Lesemodelle.</summary>
internal static class TabletMonitoringMapping
{
    public static TabletRunDto Run(TabletRun run) => new(
        run.Id,
        run.RunNumber,
        run.Kind,
        TabletLabels.RunKind(run.Kind),
        run.Trigger,
        TabletLabels.RunTrigger(run.Trigger),
        run.BusinessDate,
        run.State,
        TabletLabels.RunState(run.State),
        run.StartedAt,
        run.FinishedAt,
        run.RequestedByUserId,
        run.Remarks);

    public static TabletEventDto Event(TabletTransferEvent entry) => new(
        entry.Id,
        entry.RunId,
        entry.OccurredAt,
        entry.Kind,
        TabletLabels.EventKind(entry.Kind),
        entry.TaskId,
        entry.ExternalOrderId ?? string.Empty,
        entry.Text,
        entry.Rule,
        TabletLabels.Rule(entry.Rule));

    public static TabletOutboundFileDto File(TabletOutboundFileSummary file, IReadOnlyDictionary<Guid, int> runNumbers) => new(
        file.Id,
        file.RunId,
        runNumbers.TryGetValue(file.RunId, out var number) ? number : null,
        file.FileKind,
        TabletLabels.FileKind(file.FileKind),
        file.FileNumber,
        file.FileName,
        file.ElementCount,
        file.SizeBytes,
        file.IsDryRun,
        file.State,
        TabletLabels.OutboundFileState(file.State),
        file.CreatedAt.UtcDateTime,
        file.WrittenAt,
        file.PickedUpAt,
        file.LastSeenName,
        file.ErrorText,
        file.State is TabletOutboundFileStates.Written or TabletOutboundFileStates.Stuck);

    public static TabletReturnMessageDto Message(TabletInboundMessageSummary message, IReadOnlyDictionary<Guid, int> runNumbers) => new(
        message.Id,
        message.RunId,
        runNumbers.TryGetValue(message.RunId, out var number) ? number : null,
        message.FileName,
        message.ExternalOrderId,
        message.TaskId,
        message.State,
        TabletLabels.InboundState(message.State),
        message.Attempts,
        message.ReceivedAt,
        message.BookedAt,
        TabletLabels.SplitRules(message.Warnings).Select(rule => new TabletRuleDto(rule, TabletLabels.Rule(rule))).ToList(),
        message.LastError,
        message.State is TabletInboundStates.Read or TabletInboundStates.Failed);

    /// <summary>Zeile des Dialogs «Transferstatus»: der Grund nur, wenn ein Regelname vorliegt.</summary>
    public static TaskTransferEventDto TaskEvent(TabletTransferEvent entry, IReadOnlyDictionary<Guid, int> runNumbers) => new(
        runNumbers.TryGetValue(entry.RunId, out var number) ? number : 0,
        entry.ExternalOrderId ?? string.Empty,
        entry.OccurredAt,
        entry.Text,
        TabletLabels.EventKind(entry.Kind),
        TabletLabels.Rule(entry.Rule));
}

public sealed class ListTabletRunsHandler(ITabletRunRepository runs, IDateTimeProvider clock, ICurrentUser currentUser)
    : IQueryHandler<ListTabletRuns, PagedResult<TabletRunDto>>
{
    public async Task<Result<PagedResult<TabletRunDto>>> Handle(ListTabletRuns query, CancellationToken cancellationToken)
    {
        var permission = TabletErrors.EnsurePermission(currentUser, TabletPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var page = TabletMonitoringLimits.CheckPage(query.Page, query.PageSize);
        if (page.IsFailed)
        {
            return page;
        }

        if (query.Kind is { } kind && !TabletRunKinds.IsValid(kind))
        {
            return Result.Fail(new ValidationError(nameof(query.Kind), "Unbekannte Art des Laufs.", kind));
        }

        if (query.From is { } first && query.To is { } last && last < first)
        {
            return Result.Fail(new ValidationError(nameof(query.To), "«bis» liegt vor «von».", last));
        }

        // Tage in Schweizer Zeit; «bis» gilt einschliesslich.
        var filter = new TabletRunFilter(
            query.From is { } from ? SwissStart(from) : null,
            query.To is { } to && to < DateOnly.MaxValue ? SwissStart(to.AddDays(1)) : null,
            query.Kind);
        var found = await runs.ListAsync(filter, TabletMonitoringLimits.Skip(query.Page, query.PageSize), query.PageSize, cancellationToken);
        return Result.Ok(PagedResult<TabletRunDto>.Create(found.Items.Select(TabletMonitoringMapping.Run).ToList(), query.Page, query.PageSize, found.Total));
    }

    private DateTime SwissStart(DateOnly day) =>
        TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), clock.SwissTimeZone);
}

public sealed class GetTabletRunHandler(ITabletRunRepository runs, ICurrentUser currentUser)
    : IQueryHandler<GetTabletRun, TabletRunDto>
{
    public async Task<Result<TabletRunDto>> Handle(GetTabletRun query, CancellationToken cancellationToken)
    {
        var permission = TabletErrors.EnsurePermission(currentUser, TabletPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var run = await runs.FindAsync(query.RunId, cancellationToken);
        return run is null
            ? Result.Fail(new NotFoundError("Den Lauf gibt es nicht."))
            : Result.Ok(TabletMonitoringMapping.Run(run));
    }
}

public sealed class ListTabletRunEventsHandler(ITabletEventRepository events, ICurrentUser currentUser)
    : IQueryHandler<ListTabletRunEvents, PagedResult<TabletEventDto>>
{
    public async Task<Result<PagedResult<TabletEventDto>>> Handle(ListTabletRunEvents query, CancellationToken cancellationToken)
    {
        var permission = TabletErrors.EnsurePermission(currentUser, TabletPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var page = TabletMonitoringLimits.CheckPage(query.Page, query.PageSize);
        if (page.IsFailed)
        {
            return page;
        }

        var found = await events.ListByRunAsync(query.RunId, TabletMonitoringLimits.Skip(query.Page, query.PageSize), query.PageSize, cancellationToken);
        return Result.Ok(PagedResult<TabletEventDto>.Create(found.Items.Select(TabletMonitoringMapping.Event).ToList(), query.Page, query.PageSize, found.Total));
    }
}

public sealed class ListTabletOutboundFilesHandler(ITabletOutboundFileRepository files, ITabletRunRepository runs, ICurrentUser currentUser)
    : IQueryHandler<ListTabletOutboundFiles, PagedResult<TabletOutboundFileDto>>
{
    public async Task<Result<PagedResult<TabletOutboundFileDto>>> Handle(ListTabletOutboundFiles query, CancellationToken cancellationToken)
    {
        var permission = TabletErrors.EnsurePermission(currentUser, TabletPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var page = TabletMonitoringLimits.CheckPage(query.Page, query.PageSize);
        if (page.IsFailed)
        {
            return page;
        }

        if (query.State is { } state && !TabletOutboundFileStates.IsValid(state))
        {
            return Result.Fail(new ValidationError(nameof(query.State), "Unbekannter Zustand der Hindatei.", state));
        }

        IReadOnlyList<int>? states = query.State is { } only ? [only] : null;
        var found = await files.ListSummariesAsync(states, TabletMonitoringLimits.Skip(query.Page, query.PageSize), query.PageSize, cancellationToken);
        var runNumbers = await runs.GetRunNumbersAsync(found.Items.Select(file => file.RunId).Distinct().ToList(), cancellationToken);
        return Result.Ok(PagedResult<TabletOutboundFileDto>.Create(
            found.Items.Select(file => TabletMonitoringMapping.File(file, runNumbers)).ToList(), query.Page, query.PageSize, found.Total));
    }
}

public sealed class ListTabletReturnMessagesHandler(ITabletInboundRepository messages, ITabletRunRepository runs, ICurrentUser currentUser)
    : IQueryHandler<ListTabletReturnMessages, PagedResult<TabletReturnMessageDto>>
{
    public async Task<Result<PagedResult<TabletReturnMessageDto>>> Handle(ListTabletReturnMessages query, CancellationToken cancellationToken)
    {
        var permission = TabletErrors.EnsurePermission(currentUser, TabletPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var page = TabletMonitoringLimits.CheckPage(query.Page, query.PageSize);
        if (page.IsFailed)
        {
            return page;
        }

        if (query.State is { } state && !TabletInboundStates.IsValid(state))
        {
            return Result.Fail(new ValidationError(nameof(query.State), "Unbekannter Zustand der Rückdatei.", state));
        }

        IReadOnlyList<int>? states = query.State is { } only ? [only] : null;
        var found = await messages.ListSummariesAsync(states, TabletMonitoringLimits.Skip(query.Page, query.PageSize), query.PageSize, cancellationToken);
        var runNumbers = await runs.GetRunNumbersAsync(found.Items.Select(message => message.RunId).Distinct().ToList(), cancellationToken);
        return Result.Ok(PagedResult<TabletReturnMessageDto>.Create(
            found.Items.Select(message => TabletMonitoringMapping.Message(message, runNumbers)).ToList(), query.Page, query.PageSize, found.Total));
    }
}

public sealed class ListTaskTransferEventsHandler(ITabletEventRepository events, ITabletRunRepository runs, ICurrentUser currentUser)
    : IQueryHandler<ListTaskTransferEvents, IReadOnlyList<TaskTransferEventDto>>
{
    public async Task<Result<IReadOnlyList<TaskTransferEventDto>>> Handle(ListTaskTransferEvents query, CancellationToken cancellationToken)
    {
        var permission = TabletErrors.EnsurePermission(currentUser, TabletPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (query.TaskId == Guid.Empty)
        {
            return Result.Fail(new ValidationError(nameof(query.TaskId), "Die Etappe fehlt."));
        }

        var found = await events.ListByTaskAsync(query.TaskId, TabletMonitoringLimits.MaxTaskEvents, cancellationToken);
        var runNumbers = await runs.GetRunNumbersAsync(found.Select(entry => entry.RunId).Distinct().ToList(), cancellationToken);
        return Result.Ok<IReadOnlyList<TaskTransferEventDto>>(found
            .OrderByDescending(entry => entry.OccurredAt)
            .Select(entry => TabletMonitoringMapping.TaskEvent(entry, runNumbers))
            .ToList());
    }
}

public sealed class GetTabletSettingsHandler(TabletOptions options, ITabletFolder folder, ICurrentUser currentUser)
    : IQueryHandler<GetTabletSettings, TabletSettingsDto>
{
    // Reihenfolge und Bezeichnungen der Ordner in der Maske.
    private static readonly (TabletFolderKind Kind, string Label)[] Folders =
    [
        (TabletFolderKind.Outbound, "Dispo2XOR"),
        (TabletFolderKind.Inbound, "XOR2Dispo"),
        (TabletFolderKind.Archive, "Archiv"),
        (TabletFolderKind.Error, "Fehlerordner"),
        (TabletFolderKind.DryRun, "Probeordner"),
        (TabletFolderKind.CompareOutbound, "Vergleich Dispo2XOR"),
        (TabletFolderKind.CompareInbound, "Vergleich XOR2Dispo"),
    ];

    public async Task<Result<TabletSettingsDto>> Handle(GetTabletSettings query, CancellationToken cancellationToken)
    {
        var permission = TabletErrors.EnsurePermission(currentUser, TabletPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var admin = currentUser.HasPermission(TabletPermissions.Admin);

        // Ohne Hauptschalter rührt Helios die Ablage nicht an, auch nicht lesend (7.2).
        var probes = Folders
            .Select(entry => (entry.Kind, entry.Label, Path: PathOf(entry.Kind)))
            .Select(entry => (entry.Kind, entry.Label, entry.Path, Probe: options.Enabled && !string.IsNullOrWhiteSpace(entry.Path)
                ? ProbeAsync(entry.Kind, cancellationToken)
                : Task.FromResult<bool?>(null)))
            .ToList();
        await Task.WhenAll(probes.Select(entry => entry.Probe));

        var folders = probes
            .Select(entry => new TabletFolderStatusDto(
                entry.Kind.ToString(),
                entry.Label,
                !string.IsNullOrWhiteSpace(entry.Path),
                entry.Probe.Result,
                admin && !string.IsNullOrWhiteSpace(entry.Path) ? entry.Path : null))
            .ToList();

        return Result.Ok(new TabletSettingsDto
        {
            Enabled = options.Enabled,
            OutboundEnabled = options.OutboundEnabled,
            InboundEnabled = options.InboundEnabled,
            DryRun = options.DryRun,
            OutboundActive = options.IsOutboundActive,
            InboundActive = options.IsInboundActive,
            NightlyTime = options.NightlyTime.ToString("HH:mm", CultureInfo.InvariantCulture),
            MasterDataLeadMinutes = options.MasterDataLeadMinutes,
            InboundIntervalSeconds = options.InboundIntervalSeconds,
            StuckAfterMinutes = options.StuckAfterMinutes,
            AutoCloseAfterMonths = options.AutoCloseAfterMonths,
            RaiseStatusOnReturn = options.RaiseStatusOnReturn,
            MaxInboundAttempts = options.MaxInboundAttempts,
            KeepContentDays = options.KeepContentDays,
            Folders = folders,
            ShowsAdministration = admin,
            CompanyFileKey = admin ? options.CompanyFileKey : null,
            PortalCompanyId = admin ? options.PortalCompanyId : null,
            HasShareAccount = admin ? options.HasShareAccount : null,
            DocumentBaseUrl = admin ? options.DocumentBaseUrl : null,
        });
    }

    private string PathOf(TabletFolderKind kind) => kind switch
    {
        TabletFolderKind.Outbound => options.OutboundFolder,
        TabletFolderKind.Inbound => options.InboundFolder,
        TabletFolderKind.Archive => options.ArchiveFolder,
        TabletFolderKind.Error => options.ErrorFolder,
        TabletFolderKind.DryRun => options.DryRunFolder,
        TabletFolderKind.CompareOutbound => Sub(options.CompareFolder, "Dispo2XOR"),
        TabletFolderKind.CompareInbound => Sub(options.CompareFolder, "XOR2Dispo"),
        _ => string.Empty,
    };

    private static string Sub(string root, string name) =>
        string.IsNullOrWhiteSpace(root) ? string.Empty : Path.Combine(root, name);

    /// <summary>
    /// Liest den Ordner (nur die Namen) mit einer Frist. Jeder Fehler gilt als «nicht erreichbar»; die
    /// Meldung wird nicht weitergegeben, weil sie Pfade oder Kontonamen enthalten kann.
    /// </summary>
    private async Task<bool?> ProbeAsync(TabletFolderKind kind, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TabletMonitoringLimits.FolderProbeTimeout);
        Task<IReadOnlyList<TabletFolderEntry>> listing;
        try
        {
            listing = folder.ListAsync(kind, timeout.Token);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or PlatformNotSupportedException or ArgumentException)
        {
            return false;
        }

        // Ein Netzpfad kann länger hängen, als die Frist erlaubt; dann wird nicht weiter gewartet.
        var finished = await Task.WhenAny(listing, Task.Delay(TabletMonitoringLimits.FolderProbeTimeout, CancellationToken.None));
        if (finished != listing)
        {
            _ = listing.ContinueWith(
                static task =>
                {
                    _ = task.Exception;
                },
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default);
            return false;
        }

        if (listing.IsCanceled)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return false;
        }

        if (listing.IsFaulted)
        {
            _ = listing.Exception;
            return false;
        }

        return true;
    }
}
