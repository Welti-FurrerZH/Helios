using FluentResults;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Common.Ports;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Runs;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Tablet.Application.Outbound;

/// <summary>«Transfer manuell» (5.2): Recht <c>tablet.transfer.send</c> (die Tafel prüft zusätzlich ihr Recht zum Ändern).</summary>
public sealed class TransferTaskNowHandler(TabletOutboundEngine engine, ICurrentUser currentUser)
    : ICommandHandler<TransferTaskNow, TaskTransferResultDto>
{
    public async Task<Result<TaskTransferResultDto>> Handle(TransferTaskNow command, CancellationToken cancellationToken)
    {
        var ready = Merge(
            TabletOutboundEngine.EnsureAccess(currentUser, TabletPermissions.Send, TabletPermissions.Run),
            engine.EnsureOutboundActive(),
            engine.EnsureOrderPorts());
        if (ready.IsFailed)
        {
            return Result.Fail<TaskTransferResultDto>(ready.Errors);
        }

        var loaded = await engine.LoadTaskAsync(command.TaskId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<TaskTransferResultDto>(loaded.Errors);
        }

        if (loaded.Value is not { } task)
        {
            return Result.Fail<TaskTransferResultDto>(new NotFoundError("Etappe", command.TaskId));
        }

        var run = await engine.StartRunAsync(TabletRunKinds.OrderSingle, TabletRunTriggers.User, null, currentUser.Id?.Value, cancellationToken);
        var outcome = await engine.SendTaskAsync(run, task, acceptInPortal: false, cancellationToken);
        engine.FinishRun(run, outcome.Message, outcome.Result == OutboundTaskResult.Failed);
        return Result.Ok(outcome.ToDto());
    }

    /// <summary>Erster Fehler der Reihe nach (Anmeldung vor Schalter vor Ports).</summary>
    internal static Result Merge(params Result[] results) => results.FirstOrDefault(result => result.IsFailed) ?? Result.Ok();
}

/// <summary>
/// «Neu senden» (5.4): Status 5 → 1, dann wie «Transfer manuell». Im Probelauf bleibt der Status
/// unverändert; die Etappe wird mit Status 1 oder 5 in den Probeordner geschrieben.
/// </summary>
public sealed class ResendTaskHandler(
    TabletOutboundEngine engine,
    ITabletOrderWriter orderWriter,
    ITabletTaskTransferRepository transfers,
    ICurrentUser currentUser)
    : ICommandHandler<ResendTask, TaskTransferResultDto>
{
    public async Task<Result<TaskTransferResultDto>> Handle(ResendTask command, CancellationToken cancellationToken)
    {
        var ready = TransferTaskNowHandler.Merge(
            TabletOutboundEngine.EnsureAccess(currentUser, TabletPermissions.Send),
            engine.EnsureOutboundActive(),
            engine.EnsureOrderPorts());
        if (ready.IsFailed)
        {
            return Result.Fail<TaskTransferResultDto>(ready.Errors);
        }

        var loaded = await engine.LoadTaskAsync(command.TaskId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<TaskTransferResultDto>(loaded.Errors);
        }

        if (loaded.Value is not { } task)
        {
            return Result.Fail<TaskTransferResultDto>(new NotFoundError("Etappe", command.TaskId));
        }

        var dryRun = engine.Options.DryRun;
        var transfer = await transfers.FindByTaskAsync(task.TaskId, cancellationToken);
        if (!dryRun && task.TransferStatus == TabletTransferStatuses.InPortal && transfer?.IsPending != true)
        {
            var reset = await orderWriter.SetTransferStatusAsync(
                [new TabletStatusChange(task.TaskId, [TabletTransferStatuses.InPortal], TabletTransferStatuses.Marked)],
                cancellationToken);
            if (reset.IsFailed)
            {
                return Result.Fail<TaskTransferResultDto>(reset.Errors);
            }

            task = task with { TransferStatus = TabletTransferStatuses.Marked };
        }

        var run = await engine.StartRunAsync(TabletRunKinds.OrderSingle, TabletRunTriggers.User, null, currentUser.Id?.Value, cancellationToken);
        var outcome = await engine.SendTaskAsync(run, task, acceptInPortal: dryRun, cancellationToken);
        engine.FinishRun(run, outcome.Message, outcome.Result == OutboundTaskResult.Failed);
        return Result.Ok(outcome.ToDto());
    }
}

/// <summary>Knöpfe «Mitarbeiter», «Fahrzeug», «Artikel» der Maske (5.3) mit Ergebnismeldung.</summary>
public sealed class SendMasterDataHandler(TabletOutboundEngine engine, ICurrentUser currentUser)
    : ICommandHandler<SendMasterData, Guid>
{
    public async Task<Result<Guid>> Handle(SendMasterData command, CancellationToken cancellationToken)
    {
        var ready = TransferTaskNowHandler.Merge(
            TabletOutboundEngine.EnsureAccess(currentUser, TabletPermissions.Send, TabletPermissions.Run),
            engine.EnsureOutboundActive(),
            engine.EnsureListPort(command.FileKind));
        if (ready.IsFailed)
        {
            return Result.Fail<Guid>(ready.Errors);
        }

        var run = await engine.StartRunAsync(TabletRunKinds.MasterData, TabletRunTriggers.User, null, currentUser.Id?.Value, cancellationToken);
        var outcome = await engine.WriteListAsync(run, command.FileKind, cancellationToken);
        if (outcome.IsFailed)
        {
            engine.FailRun(run, $"{OutboundText.ListName(command.FileKind)}: Die Daten konnten nicht gelesen werden.");
            await engine.SaveAsync(cancellationToken);
            return Result.Fail<Guid>(outcome.Errors);
        }

        if (!outcome.Value.Written)
        {
            engine.FailRun(run, outcome.Value.Message);
            await engine.SaveAsync(cancellationToken);
            return Result.Fail<Guid>(TabletErrors.Rule(outcome.Value.Rule ?? TabletOutboundRules.WriteFailed, outcome.Value.Message));
        }

        engine.FinishRun(run, outcome.Value.Message, withErrors: false);
        return Result.Ok(run.Id);
    }
}

/// <summary>Ein Schritt der Warteschlange (5.2, 5.4); nur der Hintergrunddienst.</summary>
public sealed class ProcessOutboundQueueHandler(TabletOutboundEngine engine, ICurrentUser currentUser)
    : ICommandHandler<ProcessOutboundQueue, int>
{
    public async Task<Result<int>> Handle(ProcessOutboundQueue command, CancellationToken cancellationToken)
    {
        var ready = TransferTaskNowHandler.Merge(
            TabletOutboundEngine.EnsureAccess(currentUser, TabletPermissions.Run),
            engine.EnsureOutboundActive());
        if (ready.IsFailed)
        {
            return Result.Fail<int>(ready.Errors);
        }

        return await engine.ProcessQueueAsync(cancellationToken);
    }
}

/// <summary>«Zurückziehen» einer Hindatei (5.4).</summary>
public sealed class WithdrawOutboundFileHandler(TabletOutboundEngine engine, ICurrentUser currentUser)
    : ICommandHandler<WithdrawOutboundFile>
{
    public async Task<Result> Handle(WithdrawOutboundFile command, CancellationToken cancellationToken)
    {
        var access = TabletOutboundEngine.EnsureAccess(currentUser, TabletPermissions.Send);
        if (access.IsFailed)
        {
            return access;
        }

        if (!engine.Options.Enabled)
        {
            return Result.Fail(TabletErrors.Rule(TabletRules.TransferDisabled, "Die Übertragung an das Tablet ist ausgeschaltet."));
        }

        // Gelöscht wird im Ordner der eingestellten Firma, also nur für sie.
        var tenant = engine.EnsureTenant();
        if (tenant.IsFailed)
        {
            return tenant;
        }

        return await engine.WithdrawAsync(command.FileId, cancellationToken);
    }
}

/// <summary>
/// Abendlauf (5.1). Erster Aufruf des Tages: Lauf «Stammdaten» (Fahrzeuge, Mitarbeiter, Artikel in der
/// Reihenfolge der Ablage), dann «automatisch schliessen» (XR-14). Spätere Aufrufe: Lauf «Aufträge
/// (Abend)», sobald die Listen abgeholt sind oder <c>MasterDataLeadMinutes</c> vergangen sind.
/// </summary>
public sealed class RunNightlyTransferHandler(
    TabletOutboundEngine engine,
    ITabletOrderSource orderSource,
    ITabletRunRepository runs,
    ICurrentUser currentUser)
    : ICommandHandler<RunNightlyTransfer, Guid>
{
    /// <summary>
    /// Reihenfolge der Listen wie in der Ablage (Erhebung: Datei-Nr. Fahrzeuge vor Mitarbeiter vor
    /// Artikel); die Gebäudeliste entfällt (9.1).
    /// </summary>
    public static IReadOnlyList<int> ListOrder { get; } = [TabletFileKinds.Vehicles, TabletFileKinds.Users, TabletFileKinds.Items];

    public async Task<Result<Guid>> Handle(RunNightlyTransfer command, CancellationToken cancellationToken)
    {
        var ready = TransferTaskNowHandler.Merge(
            TabletOutboundEngine.EnsureAccess(currentUser, TabletPermissions.Run),
            engine.EnsureOutboundActive(),
            engine.EnsureOrderPorts(),
            engine.EnsureListPort(TabletFileKinds.Users),
            engine.EnsureListPort(TabletFileKinds.Items));
        if (ready.IsFailed)
        {
            return Result.Fail<Guid>(ready.Errors);
        }

        var date = command.BusinessDate;
        var master = await runs.FindScheduledAsync(TabletRunKinds.MasterData, date, cancellationToken);
        if (master is null)
        {
            return Result.Ok(await StartNightAsync(date, cancellationToken));
        }

        var nightly = await runs.FindScheduledAsync(TabletRunKinds.OrdersNightly, date, cancellationToken);
        if (nightly is not null)
        {
            return Result.Ok(nightly.Id);
        }

        if (!await engine.AreListsSettledAsync(master, cancellationToken))
        {
            return Result.Ok(master.Id);
        }

        return await SendOrdersAsync(date, cancellationToken);
    }

    private async Task<Guid> StartNightAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var master = await engine.StartRunAsync(TabletRunKinds.MasterData, TabletRunTriggers.Schedule, date, null, cancellationToken);
        var parts = new List<string>();
        var errors = false;
        string? blocked = null;
        foreach (var kind in ListOrder)
        {
            var label = OutboundText.ListName(kind);
            var list = await engine.WriteListAsync(master, kind, cancellationToken);
            if (list.IsFailed)
            {
                errors = true;
                parts.Add($"{label}: Daten nicht lesbar");
            }
            else if (!list.Value.Written)
            {
                errors = true;
                if (list.Value.Rule is TabletRules.TransferForeignWriter or TabletOutboundRules.FolderUnreachable)
                {
                    blocked ??= list.Value.Rule;
                }

                parts.Add($"{label}: nicht geschrieben");
            }
            else
            {
                parts.Add($"{label} {OutboundText.Count(list.Value.Elements)}");
            }
        }

        var remarks = $"{Prefix(date)}: {string.Join(", ", parts)}";
        if (blocked is not null)
        {
            engine.FailRun(master, $"{remarks}; {BlockLabel(blocked)}");
        }
        else
        {
            engine.FinishRun(master, remarks, errors);
        }

        // 5.1 Schritt 3: vor der Auswahl der Aufträge (XR-14).
        var autoClose = await engine.StartRunAsync(TabletRunKinds.AutoClose, TabletRunTriggers.Schedule, date, null, cancellationToken);
        var closed = await engine.AutoCloseAsync(autoClose, date, cancellationToken);
        if (closed.IsFailed)
        {
            engine.FailRun(autoClose, $"{Prefix(date)}: Automatisch schliessen gescheitert.");
        }
        else
        {
            engine.FinishRun(
                autoClose,
                engine.Options.DryRun
                    ? $"Probelauf {OutboundText.Date(date)}: würden automatisch geschlossen {OutboundText.Count(closed.Value)}."
                    : $"{Prefix(date)}: automatisch geschlossen {OutboundText.Count(closed.Value)}.",
                withErrors: false);
        }

        await engine.SaveAsync(cancellationToken);
        return master.Id;
    }

    private async Task<Result<Guid>> SendOrdersAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var nightly = await engine.StartRunAsync(TabletRunKinds.OrdersNightly, TabletRunTriggers.Schedule, date, null, cancellationToken);
        var marked = await orderSource.ListMarkedTaskIdsAsync(cancellationToken);
        if (marked.IsFailed)
        {
            engine.FailRun(nightly, $"{Prefix(date)}: Die markierten Etappen konnten nicht gelesen werden.");
            await engine.SaveAsync(cancellationToken);
            return Result.Fail<Guid>(marked.Errors);
        }

        if (!engine.Options.DryRun && await engine.CheckOutboundFolderAsync(cancellationToken) is { } block)
        {
            engine.FailRun(nightly, $"{Prefix(date)}: {BlockLabel(block.Rule)}; keine Etappe gesendet.");
            await engine.SaveAsync(cancellationToken);
            return Result.Ok(nightly.Id);
        }

        var tally = new Dictionary<OutboundTaskResult, int>();
        var rules = new Dictionary<string, int>(StringComparer.Ordinal);
        var unreadable = 0;
        foreach (var chunk in marked.Value.Where(id => id != Guid.Empty).Distinct().Chunk(TabletOutboundEngine.ChunkSize))
        {
            var sources = await orderSource.GetTasksAsync(chunk, cancellationToken);
            if (sources.IsFailed)
            {
                unreadable += chunk.Length;
                continue;
            }

            foreach (var task in sources.Value)
            {
                var outcome = await engine.SendTaskAsync(nightly, task, acceptInPortal: false, cancellationToken);
                tally[outcome.Result] = tally.GetValueOrDefault(outcome.Result) + 1;
                if (outcome.Rule is { } rule && outcome.Result == OutboundTaskResult.NotSent)
                {
                    rules[rule] = rules.GetValueOrDefault(rule) + 1;
                }
            }
        }

        var failed = tally.GetValueOrDefault(OutboundTaskResult.Failed) + unreadable;
        engine.FinishRun(nightly, Summary(date, tally, rules, failed), failed > 0);
        return Result.Ok(nightly.Id);
    }

    private string Prefix(DateOnly date) => $"{(engine.Options.DryRun ? "Probelauf" : "Abendlauf")} {OutboundText.Date(date)}";

    private string Summary(DateOnly date, Dictionary<OutboundTaskResult, int> tally, Dictionary<string, int> rules, int failed)
    {
        var parts = new List<string>
        {
            $"gesendet {OutboundText.Count(tally.GetValueOrDefault(OutboundTaskResult.Sent) + tally.GetValueOrDefault(OutboundTaskResult.DryRun))}",
        };
        if (tally.GetValueOrDefault(OutboundTaskResult.Deferred) is > 0 and var deferred)
        {
            parts.Add($"warten auf die Mitarbeiterliste {OutboundText.Count(deferred)}");
        }

        foreach (var (rule, count) in rules.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            parts.Add($"{RuleLabel(rule)} {OutboundText.Count(count)}");
        }

        if (failed > 0)
        {
            parts.Add($"Fehler {OutboundText.Count(failed)}");
        }

        return $"{Prefix(date)}: {string.Join(", ", parts)}";
    }

    private static string RuleLabel(string rule) => rule switch
    {
        TabletRules.TransferNoLeader => "ohne Teamleiter",
        TabletRules.TransferNotScheduled => "nicht sendbar",
        TabletRules.TransferNotMarked => "nicht mehr markiert",
        TabletRules.TransferPending => "schon unterwegs",
        TabletRules.TransferFinished => "abgeschlossen",
        TabletRules.TransferForeignWriter => "wegen fremder Datei nicht gesendet",
        TabletOutboundRules.FolderUnreachable => "Ordner nicht erreichbar",
        TabletOutboundRules.OrderIdTaken => "Kennung schon vergeben",
        _ => "nicht gesendet (" + rule + ")",
    };

    private static string BlockLabel(string rule) => rule == TabletOutboundRules.FolderUnreachable
        ? "Ordner «Dispo2XOR» nicht erreichbar"
        : "fremde Datei im Ordner «Dispo2XOR»";
}
