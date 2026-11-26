using FluentResults;
using FluentValidation;
using Helios.Modules.Disposition.Application.Common;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Disposition.Domain.Rules;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Disposition.Application.Board;

// Befehle der Tafel (Entwurf Disposition 5 und 8.3). Die Disposition speichert selbst nichts: Jeder
// Befehl prüft Recht, Bereich, Regeln und Konflikte, liest dazu den heutigen Stand der Etappe über
// IBoardTaskLookup und ruft dann je Etappe genau einen Schreibaufruf des Auftrags
// (IDispositionOrderGateway.ApplyAsync; Vertrag S-1: erst prüfen und lesen, dann der fremde
// Schreibaufruf). Fehler des Auftrags gehen unverändert an die Oberfläche.

// ---------------------------------------------------------------------------
// Eine Etappe speichern
// ---------------------------------------------------------------------------

/// <summary>
/// Speichert den Stand einer Etappe aus dem Entwurf der Tafel: Schloss, «Tmp» oder frei, Datum,
/// Zeiten, Standort, «GS», Übertragung und alle Zuteilungen. Recht <c>disposition.board.edit</c>.
/// </summary>
/// <remarks>
/// Ablauf: Recht → Etappe lesen (Bereich R-09, Versionsmarke, Zustand R-12) → Regeln R-13 bis R-17,
/// R-19, R-20, R-25 → Konflikte R-22. Bei Konflikten ohne <paramref name="AcceptConflicts"/>, bei
/// «nicht aktiv» und bei <c>ConflictPolicy = Block</c> scheitert der Befehl mit
/// <c>disposition.board.conflicts</c> und der Liste; sonst speichert der Auftrag.
/// </remarks>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="Version">Versionsmarke der Etappe, auf der der Entwurf beruht.</param>
/// <param name="Change">Der Stand, der gelten soll.</param>
/// <param name="AcceptConflicts">«Trotzdem zuteilen»: Konflikte sind bestätigt.</param>
public sealed record SaveTaskScheduling(Guid TaskId, uint Version, BoardTaskChange Change, bool AcceptConflicts) : ICommand<TaskSchedulingSaved>;

/// <summary>Prüfungen einer Zuteilung aus der Oberfläche, die keine Geschäftsregel sind.</summary>
internal sealed class BoardResourceChangeValidator : AbstractValidator<BoardResourceChange>
{
    public BoardResourceChangeValidator()
    {
        RuleFor(resource => resource.ResourceKind).InclusiveBetween(DispoResourceKinds.Employee, DispoResourceKinds.AgencyVehicle).WithMessage(BoardRules.ResourceKindMessage);
        RuleFor(resource => resource.ResourceId).NotEmpty().WithMessage(BoardRules.ResourceRequiredMessage);
        RuleFor(resource => resource.SmsStatus).GreaterThanOrEqualTo(0);
    }
}

public sealed class SaveTaskSchedulingValidator : AbstractValidator<SaveTaskScheduling>
{
    public SaveTaskSchedulingValidator()
    {
        RuleFor(command => command.TaskId).NotEmpty();
        RuleFor(command => command.Change).NotNull();
        When(command => command.Change is not null, () =>
        {
            RuleFor(command => command.Change.Mode).IsInEnum();
            RuleFor(command => command.Change.DateFrom).NotEqual(default(DateOnly)).WithMessage(BoardRules.DateRequiredMessage);
            RuleFor(command => command.Change.DateTo)
                .Must((command, dateTo) => BoardValidation.IsRange(command.Change.DateFrom, dateTo))
                .WithMessage(BoardRules.DateRangeMessage);
            RuleFor(command => command.Change.DepotTimeTo)
                .Must((command, _) => command.Change.DepotTimeFrom.HasValue == command.Change.DepotTimeTo.HasValue)
                .WithMessage(BoardRules.DepotTimesMessage);
            RuleFor(command => command.Change.TransferStatus).GreaterThanOrEqualTo(0);
            RuleForEach(command => command.Change.Resources).SetValidator(new BoardResourceChangeValidator());
        });
    }
}

internal static class BoardValidation
{
    /// <summary>«Datum bis» fehlt oder liegt höchstens 92 Tage nach «Datum von».</summary>
    public static bool IsRange(DateOnly dateFrom, DateOnly? dateTo) =>
        dateTo is not { } end || (end >= dateFrom && end.DayNumber - dateFrom.DayNumber <= BoardRules.MaxTaskDays);
}

public sealed class SaveTaskSchedulingHandler(
    IDispositionOrderGateway orders,
    IBoardTaskLookup lookup,
    IDispositionResourceDirectory resources,
    IDispositionNames names,
    DispositionOptions options,
    ICurrentUser currentUser)
    : ICommandHandler<SaveTaskScheduling, TaskSchedulingSaved>
{
    public async Task<Result<TaskSchedulingSaved>> Handle(SaveTaskScheduling command, CancellationToken cancellationToken)
    {
        var permission = DispositionPermissions.EnsurePermission(currentUser, DispositionPermissions.BoardEdit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var read = await lookup.GetTasksAsync([command.TaskId], cancellationToken);
        if (read.IsFailed)
        {
            return Result.Fail<TaskSchedulingSaved>(read.Errors);
        }

        var task = read.Value.FirstOrDefault(entry => entry.TaskId == command.TaskId);
        if (task is null)
        {
            return Result.Fail<TaskSchedulingSaved>(new NotFoundError("Etappe", command.TaskId));
        }

        var userDepartment = await BoardAccess.UserDepartmentAsync(names, currentUser, cancellationToken);
        var allowed = BoardAccess.EnsureDepartment(names, currentUser, task.SchedulingDepartmentId, userDepartment);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        if (task.Version != command.Version)
        {
            return Result.Fail<TaskSchedulingSaved>(BoardRules.Stale(task));
        }

        var plan = BoardScheduling.Plan(task, command.Change);
        if (plan.IsFailed)
        {
            return Result.Fail<TaskSchedulingSaved>(plan.Errors);
        }

        var checker = new BoardConflictChecker(orders, resources);
        var found = await checker.CheckAsync(
            new BoardConflictRequest(task.TaskId, task.SchedulingDepartmentId, plan.Value.Candidates, plan.Value.Existing),
            cancellationToken);
        if (found.IsFailed)
        {
            return Result.Fail<TaskSchedulingSaved>(found.Errors);
        }

        // R-24: (a) bis (d) warnen und verlangen eine Bestätigung; (e) und die Einstellung «Block» lehnen ab.
        var conflicts = found.Value.Select(finding => finding.Dto).ToList();
        var blockAll = options.ConflictPolicy == DispositionConflictPolicy.Block;
        var blocked = found.Value.Any(finding => BoardConflicts.IsBlocking(finding.Kind, blockAll));
        if (conflicts.Count > 0 && (blocked || !command.AcceptConflicts))
        {
            return Result.Fail<TaskSchedulingSaved>(BoardRules.ConflictsError(conflicts, canAccept: !blocked));
        }

        var applied = await orders.ApplyAsync(task.TaskId, command.Version, plan.Value.Scheduling, cancellationToken);
        return applied.IsFailed
            ? Result.Fail<TaskSchedulingSaved>(applied.Errors)
            : Result.Ok(new TaskSchedulingSaved(conflicts));
    }
}

// ---------------------------------------------------------------------------
// Mehrere Etappen sperren, vorläufig disponieren oder freigeben
// ---------------------------------------------------------------------------

/// <summary>
/// «Auftrag disponieren» (<see cref="BoardTaskMode.Locked"/>) und «Auftragsstatus zurücksetzen»
/// (<see cref="BoardTaskMode.Reset"/>) für mehrere gewählte Etappen, mit ihrem gespeicherten Stand
/// (Entwurf 5.2; Original <c>xsSchedulingManager.cs:1455-1567</c>, F-06). Je Etappe ein eigener
/// Aufruf des Auftrags und ein Ergebnis; Etappen, die die Vorbedingung nicht erfüllen, werden mit
/// ihrem Grund gemeldet, die übrigen sind gespeichert. Recht <c>disposition.board.edit</c>.
/// </summary>
/// <remarks>
/// Konflikte (R-22) lassen sich hier nicht bestätigen: Eine Etappe mit Konflikten bleibt, wie sie
/// ist, und wird mit den Konflikten gemeldet; sie lässt sich einzeln speichern und bestätigen.
/// Scheitert der Auftrag an einer Etappe aus einem anderen Grund als einer veralteten Versionsmarke,
/// bricht der Befehl mit diesem Fehler ab (die vorher bearbeiteten Etappen sind gespeichert): Der
/// Auftrag könnte die Etappe schon teilweise geändert haben, und ein weiterer Aufruf würde das
/// mitspeichern.
/// </remarks>
/// <param name="Tasks">Die gewählten Etappen mit ihren Versionsmarken, höchstens 200.</param>
/// <param name="Mode">Sperren, vorläufig disponieren oder freigeben.</param>
public sealed record SetTasksState(IReadOnlyList<BoardTaskRef> Tasks, BoardTaskMode Mode) : ICommand<IReadOnlyList<TaskStateResult>>;

public sealed class SetTasksStateValidator : AbstractValidator<SetTasksState>
{
    public SetTasksStateValidator()
    {
        RuleFor(command => command.Mode).IsInEnum();
        RuleFor(command => command.Tasks)
            .Must(tasks => tasks is { Count: > 0 and <= BoardRules.MaxTasksPerCommand }
                && tasks.All(task => task is not null && task.TaskId != Guid.Empty)
                && tasks.Select(task => task.TaskId).Distinct().Count() == tasks.Count)
            .WithMessage(BoardRules.TasksMessage);
    }
}

public sealed class SetTasksStateHandler(
    IDispositionOrderGateway orders,
    IBoardTaskLookup lookup,
    IDispositionResourceDirectory resources,
    IDispositionNames names,
    ICurrentUser currentUser)
    : ICommandHandler<SetTasksState, IReadOnlyList<TaskStateResult>>
{
    public async Task<Result<IReadOnlyList<TaskStateResult>>> Handle(SetTasksState command, CancellationToken cancellationToken)
    {
        var permission = DispositionPermissions.EnsurePermission(currentUser, DispositionPermissions.BoardEdit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var read = await lookup.GetTasksAsync(command.Tasks.Select(task => task.TaskId).ToList(), cancellationToken);
        if (read.IsFailed)
        {
            return Result.Fail<IReadOnlyList<TaskStateResult>>(read.Errors);
        }

        var tasksById = new Dictionary<Guid, DispoTask>();
        foreach (var entry in read.Value)
        {
            tasksById[entry.TaskId] = entry;
        }

        var userDepartment = await BoardAccess.UserDepartmentAsync(names, currentUser, cancellationToken);
        var checker = new BoardConflictChecker(orders, resources);
        var results = new List<TaskStateResult>(command.Tasks.Count);
        foreach (var reference in command.Tasks)
        {
            if (!tasksById.TryGetValue(reference.TaskId, out var task))
            {
                results.Add(new TaskStateResult(reference.TaskId, false, "Die Etappe gibt es nicht (mehr)."));
                continue;
            }

            var prepared = await PrepareAsync(task, reference, command.Mode, userDepartment, checker, cancellationToken);
            if (prepared.IsFailed)
            {
                results.Add(new TaskStateResult(reference.TaskId, false, MessageOf(prepared)));
                continue;
            }

            var applied = await orders.ApplyAsync(task.TaskId, reference.Version, prepared.Value.Scheduling, cancellationToken);
            if (applied.IsSuccess)
            {
                results.Add(new TaskStateResult(reference.TaskId, true, null));
            }
            else if (applied.HasError<ConflictError>())
            {
                // Veraltete Versionsmarke: Der Auftrag prüft sie vor jeder Änderung; die übrigen Etappen gehen weiter.
                results.Add(new TaskStateResult(reference.TaskId, false, MessageOf(applied)));
            }
            else
            {
                return Result.Fail<IReadOnlyList<TaskStateResult>>(applied.Errors);
            }
        }

        return Result.Ok<IReadOnlyList<TaskStateResult>>(results);
    }

    // Alles, was vor dem Schreibaufruf geprüft wird; Erfolg liefert, was der Auftrag speichern soll.
    private async Task<Result<BoardSchedulingPlan>> PrepareAsync(
        DispoTask task,
        BoardTaskRef reference,
        BoardTaskMode mode,
        Guid? userDepartment,
        BoardConflictChecker checker,
        CancellationToken cancellationToken)
    {
        var allowed = BoardAccess.EnsureDepartment(names, currentUser, task.SchedulingDepartmentId, userDepartment);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        if (task.Version != reference.Version)
        {
            return Result.Fail<BoardSchedulingPlan>(BoardRules.Stale(task));
        }

        var plan = BoardScheduling.PlanState(task, mode);
        if (plan.IsFailed)
        {
            return plan;
        }

        var found = await checker.CheckAsync(
            new BoardConflictRequest(task.TaskId, task.SchedulingDepartmentId, plan.Value.Candidates, plan.Value.Existing),
            cancellationToken);
        if (found.IsFailed)
        {
            return Result.Fail<BoardSchedulingPlan>(found.Errors);
        }

        if (found.Value.Count > 0)
        {
            var texts = string.Join(" ", found.Value.Select(finding => finding.Dto.Text));
            return Result.Fail<BoardSchedulingPlan>(BoardRules.Rule(
                BoardRules.Conflicts,
                $"Die Etappe {BoardText.TaskLabel(task.OrderNumber, task.TaskNumber)} hat Konflikte: {texts} Bitte die Etappe einzeln speichern und die Konflikte bestätigen."));
        }

        return plan;
    }

    private static string MessageOf(IResultBase result) =>
        result.Errors.Count > 0 ? result.Errors[0].Message : "Die Etappe liess sich nicht ändern.";
}

// ---------------------------------------------------------------------------
// Konflikte prüfen, ohne zu speichern
// ---------------------------------------------------------------------------

/// <summary>
/// Die Konflikte der geplanten Zuteilungen einer Etappe (R-22), ohne zu speichern: für die
/// Warnzeichen je Zuteilung in der Detailspalte und den Dialog «trotzdem zuteilen». Recht
/// <c>disposition.board.view</c>.
/// </summary>
/// <param name="TaskId">Die Etappe; ihre eigenen Zuteilungen zählen nicht.</param>
/// <param name="DateFrom">«Datum von» der Etappe im Entwurf.</param>
/// <param name="DateTo">«Datum bis» der Etappe im Entwurf.</param>
/// <param name="Resources">Die geplanten Zuteilungen; ohne «Start» und «Ende» gilt die gespeicherte Zeit der Etappe.</param>
public sealed record CheckBoardConflicts(Guid TaskId, DateOnly DateFrom, DateOnly? DateTo, IReadOnlyList<BoardResourceChange> Resources)
    : IQuery<IReadOnlyList<BoardConflictDto>>;

public sealed class CheckBoardConflictsValidator : AbstractValidator<CheckBoardConflicts>
{
    public CheckBoardConflictsValidator()
    {
        RuleFor(query => query.TaskId).NotEmpty();
        RuleFor(query => query.DateFrom).NotEqual(default(DateOnly)).WithMessage(BoardRules.DateRequiredMessage);
        RuleFor(query => query.DateTo).Must((query, dateTo) => BoardValidation.IsRange(query.DateFrom, dateTo)).WithMessage(BoardRules.DateRangeMessage);
        RuleForEach(query => query.Resources).SetValidator(new BoardResourceChangeValidator());
    }
}

public sealed class CheckBoardConflictsHandler(
    IDispositionOrderGateway orders,
    IBoardTaskLookup lookup,
    IDispositionResourceDirectory resources,
    IDispositionNames names,
    ICurrentUser currentUser)
    : IQueryHandler<CheckBoardConflicts, IReadOnlyList<BoardConflictDto>>
{
    public async Task<Result<IReadOnlyList<BoardConflictDto>>> Handle(CheckBoardConflicts query, CancellationToken cancellationToken)
    {
        var permission = DispositionPermissions.EnsurePermission(currentUser, DispositionPermissions.BoardView);
        if (permission.IsFailed)
        {
            return permission;
        }

        var userDepartment = await BoardAccess.UserDepartmentAsync(names, currentUser, cancellationToken);

        // Ohne angeschlossenen Auftrag gibt es den Stand der Etappe nicht: Dann zählt jede Zuteilung
        // als neu, und der Bereich ist der des Benutzers.
        DispoTask? task = null;
        if (lookup.IsAvailable)
        {
            var read = await lookup.GetTasksAsync([query.TaskId], cancellationToken);
            if (read.IsFailed)
            {
                return Result.Fail<IReadOnlyList<BoardConflictDto>>(read.Errors);
            }

            task = read.Value.FirstOrDefault(entry => entry.TaskId == query.TaskId);
            if (task is null)
            {
                return Result.Fail<IReadOnlyList<BoardConflictDto>>(new NotFoundError("Etappe", query.TaskId));
            }

            var allowed = BoardAccess.EnsureDepartment(names, currentUser, task.SchedulingDepartmentId, userDepartment);
            if (allowed.IsFailed)
            {
                return allowed;
            }
        }

        var taskWindow = task is null
            ? TimeRange.None
            : BoardMapping.WindowOf(task.DepotTimeFrom, task.DepotTimeTo, task.CustomerTimeFrom, task.CustomerTimeTo);
        var lastDay = query.DateTo ?? query.DateFrom;
        var candidates = (query.Resources ?? [])
            .Where(resource => resource is not null)
            .DistinctBy(resource => (resource.ResourceKind, resource.ResourceId))
            .Select(resource =>
            {
                var own = new TimeRange(resource.TimeFrom, resource.TimeTo);
                var window = own.Window is not null ? own : taskWindow;
                return new ConflictCandidate(resource.ResourceKind, resource.ResourceId, query.DateFrom, lastDay, window.From, window.To);
            })
            .ToList();
        IReadOnlySet<(int Kind, Guid Id)> existing = task is null
            ? new HashSet<(int Kind, Guid Id)>()
            : task.Assignments.Select(BoardMapping.KeyOf).ToHashSet();

        var found = await new BoardConflictChecker(orders, resources).CheckAsync(
            new BoardConflictRequest(query.TaskId, task?.SchedulingDepartmentId ?? userDepartment, candidates, existing),
            cancellationToken);
        if (found.IsFailed)
        {
            return Result.Fail<IReadOnlyList<BoardConflictDto>>(found.Errors);
        }

        IReadOnlyList<BoardConflictDto> result = found.Value.Select(finding => finding.Dto).ToList();
        return Result.Ok(result);
    }
}
