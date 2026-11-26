using System.Globalization;
using FluentResults;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Disposition.Domain.Rules;

namespace Helios.Modules.Disposition.Application.Board;

/// <summary>Was ein Befehl der Tafel dem Auftrag übergibt, und was vorher auf Konflikte zu prüfen ist.</summary>
/// <param name="Scheduling">Die Angaben für <see cref="IDispositionOrderGateway.ApplyAsync"/>.</param>
/// <param name="Candidates">Die Zuteilungen nach dem Speichern, mit Zeitraum und Fenster (R-22).</param>
/// <param name="Existing">Ressourcen, die der Etappe heute schon zugeteilt sind.</param>
internal sealed record BoardSchedulingPlan(
    DispoScheduling Scheduling,
    IReadOnlyList<ConflictCandidate> Candidates,
    IReadOnlySet<(int Kind, Guid Id)> Existing);

/// <summary>
/// Die Regeln der Befehle der Tafel als reine Funktionen (Entwurf Disposition 4.2, 5.2, 5.3): aus
/// dem heutigen Stand der Etappe und der Eingabe entsteht, was der Auftrag speichern soll, oder die
/// Ablehnung mit ihrem Regelnamen. Gelesen und geschrieben wird hier nichts.
/// </summary>
internal static class BoardScheduling
{
    /// <summary>Die Etappe ist schon im gewünschten Zustand (Sammelbefehl).</summary>
    public const string StateUnchanged = "disposition.board.state_unchanged";

    /// <summary>Übertragungsstatus «abgeschlossen»: ab hier ändert die Tafel ihn nicht mehr (R-20).</summary>
    public const int TransferFinished = 54;

    /// <summary>Höchster SMS-Status, bis zu dem sich das SMS-Kennzeichen umschalten lässt (R-20).</summary>
    public const int SmsSwitchable = 1;

    /// <summary><see cref="SaveTaskScheduling"/>: der Stand aus dem Entwurf der Oberfläche.</summary>
    public static Result<BoardSchedulingPlan> Plan(DispoTask task, BoardTaskChange change)
    {
        var state = BoardTaskStates.From(task.Status, task.IsLocked, task.IsTemporarilyScheduled);
        if (!BoardTaskStates.CanEdit(state))
        {
            return Result.Fail<BoardSchedulingPlan>(BoardRules.BeyondError(task));
        }

        // «Datum bis» am selben Tag wie «Datum von» ist dasselbe wie kein «Datum bis».
        var dateTo = change.DateTo == change.DateFrom && task.DateTo is null ? null : change.DateTo;
        var moved = change.DateFrom != task.DateFrom || dateTo != task.DateTo;
        var oldTime = BoardMapping.DepotTimeOf(task);
        var newTime = new TimeRange(change.DepotTimeFrom, change.DepotTimeTo);
        var timeChanged = oldTime != newTime || task.CustomerTimeFrom != change.CustomerTimeFrom || task.CustomerTimeTo != change.CustomerTimeTo;
        var transferStatus = task.TransferStatus >= TransferFinished ? task.TransferStatus : change.TransferStatus;
        var existing = Existing(task);

        // R-17: Eine Zeit- oder Tagesänderung an einer freien Etappe setzt «Tmp»; der Auftrag speichert
        // Datum und Zeiten beim Freigeben nicht.
        var mode = change.Mode == BoardTaskMode.Reset && (moved || timeChanged) ? BoardTaskMode.Temporary : change.Mode;
        if (mode == BoardTaskMode.Reset)
        {
            return Result.Ok(new BoardSchedulingPlan(
                new DispoScheduling
                {
                    Mode = DispoSchedulingMode.Reset,
                    TransferStatus = transferStatus,
                    IsOpportunitySlip = change.IsOpportunitySlip,
                },
                [],
                existing));
        }

        if (moved && state == BoardTaskState.Scheduled && task.Status > BoardTaskStates.ScheduledStatus)
        {
            return Result.Fail<BoardSchedulingPlan>(BoardRules.Rule(
                BoardRules.Locked,
                string.Create(CultureInfo.InvariantCulture, $"Die Etappe {Label(task)} hat den Status {task.Status}; ihr Datum lässt sich nicht mehr verschieben.")));
        }

        var resources = (change.Resources ?? []).Where(resource => resource is not null).ToList();
        var rules = CheckResources(
            task,
            mode,
            resources.Select(resource => (resource.ResourceKind, resource.ResourceId, resource.FunctionId, resource.IsLeader)).ToList(),
            change.DepotTimeFrom);
        if (rules.IsFailed)
        {
            return Result.Fail<BoardSchedulingPlan>(rules.Errors);
        }

        // R-15
        if (resources.Any(resource => !TaskTimeShift.IsValidAssignmentTime(new TimeRange(resource.TimeFrom, resource.TimeTo))))
        {
            return Result.Fail<BoardSchedulingPlan>(BoardRules.Rule(
                BoardRules.TimeWindow,
                "Die Zeit einer Zuteilung braucht «Start» und «Ende» im 15-Minuten-Raster, und «Start» liegt vor «Ende»."));
        }

        var previous = task.Assignments.ToLookup(BoardMapping.KeyOf);
        var taskWindow = BoardMapping.WindowOf(change.DepotTimeFrom, change.DepotTimeTo, change.CustomerTimeFrom, change.CustomerTimeTo);
        var lastDay = dateTo ?? change.DateFrom;
        var scheduled = new List<DispoScheduledResource>(resources.Count);
        var candidates = new List<ConflictCandidate>(resources.Count);
        foreach (var resource in resources)
        {
            var before = previous[(resource.ResourceKind, resource.ResourceId)].FirstOrDefault();

            // R-16: Zuteilungen, die bisher genau die Zeit der Etappe trugen, folgen der Etappe.
            var time = TaskTimeShift.Apply(oldTime, newTime, new TimeRange(resource.TimeFrom, resource.TimeTo));
            var own = !time.IsEmpty && time != newTime;
            scheduled.Add(new DispoScheduledResource
            {
                ResourceKind = resource.ResourceKind,
                ResourceId = resource.ResourceId,
                FunctionId = resource.FunctionId,
                TimeFrom = own ? time.From : null,
                TimeTo = own ? time.To : null,
                IsLeader = resource.IsLeader,
                IsBroken = resource.IsNotified,
                SmsStatus = SmsStatus(before, resource.SmsStatus),

                // Ohne Angabe bleiben Bemerkung und Mobilnummer, wie der Auftrag sie führt (G-1).
                SmsRemarks = resource.SmsRemarks ?? before?.SmsRemarks,
                Mobile = resource.Mobile ?? before?.Mobile,
                LocationId = resource.LocationId,
            });

            var window = own ? time : taskWindow;
            candidates.Add(new ConflictCandidate(resource.ResourceKind, resource.ResourceId, change.DateFrom, lastDay, window.From, window.To));
        }

        return Result.Ok(new BoardSchedulingPlan(
            new DispoScheduling
            {
                Mode = (DispoSchedulingMode)(int)mode,
                DateFrom = change.DateFrom,
                DateTo = dateTo,
                DepotTimeFrom = change.DepotTimeFrom,
                DepotTimeTo = change.DepotTimeTo,
                CustomerTimeFrom = change.CustomerTimeFrom,
                CustomerTimeTo = change.CustomerTimeTo,
                DispoLocationId = change.DispoLocationId,
                TransferStatus = transferStatus,
                IsOpportunitySlip = change.IsOpportunitySlip,
                Resources = scheduled,
            },
            candidates,
            existing));
    }

    /// <summary>
    /// <see cref="SetTasksState"/>: «Auftrag disponieren», «Tmp» und «Auftragsstatus zurücksetzen» mit
    /// dem gespeicherten Stand der Etappe. Datum, Zeiten, Standort, «GS» und alle Felder der
    /// Zuteilungen bleiben; nur Sperre, «Tmp» und der Stand der Zuteilungen wechseln.
    /// </summary>
    public static Result<BoardSchedulingPlan> PlanState(DispoTask task, BoardTaskMode mode)
    {
        var state = BoardTaskStates.From(task.Status, task.IsLocked, task.IsTemporarilyScheduled);
        if (!BoardTaskStates.CanEdit(state))
        {
            return Result.Fail<BoardSchedulingPlan>(BoardRules.BeyondError(task));
        }

        var existing = Existing(task);
        if (mode == BoardTaskMode.Reset)
        {
            if (state == BoardTaskState.Open)
            {
                return Result.Fail<BoardSchedulingPlan>(BoardRules.Rule(StateUnchanged, $"Die Etappe {Label(task)} ist nicht disponiert."));
            }

            return Result.Ok(new BoardSchedulingPlan(
                new DispoScheduling
                {
                    Mode = DispoSchedulingMode.Reset,
                    TransferStatus = BoardMapping.TransferStatusAfterReset(task.TransferStatus),
                    IsOpportunitySlip = task.IsOpportunitySlip,
                },
                [],
                existing));
        }

        if (mode == BoardTaskMode.Locked && state == BoardTaskState.Scheduled)
        {
            return Result.Fail<BoardSchedulingPlan>(BoardRules.Rule(StateUnchanged, $"Die Etappe {Label(task)} ist schon disponiert."));
        }

        if (mode == BoardTaskMode.Temporary && state == BoardTaskState.Temporary)
        {
            return Result.Fail<BoardSchedulingPlan>(BoardRules.Rule(StateUnchanged, $"Die Etappe {Label(task)} ist schon vorläufig disponiert."));
        }

        var rules = CheckResources(
            task,
            mode,
            task.Assignments.Select(assignment => (assignment.ResourceKind, assignment.ResourceId, assignment.FunctionId, assignment.IsLeader)).ToList(),
            task.DepotTimeFrom);
        if (rules.IsFailed)
        {
            return Result.Fail<BoardSchedulingPlan>(rules.Errors);
        }

        var depotTime = BoardMapping.DepotTimeOf(task);
        var taskWindow = BoardMapping.WindowOf(task.DepotTimeFrom, task.DepotTimeTo, task.CustomerTimeFrom, task.CustomerTimeTo);
        var lastDay = task.DateTo ?? task.DateFrom;
        var kept = task.Assignments.Select(assignment => BoardMapping.Keep(assignment, depotTime)).ToList();
        var candidates = kept
            .Select(resource =>
            {
                var window = resource.TimeFrom is not null ? new TimeRange(resource.TimeFrom, resource.TimeTo) : taskWindow;
                return new ConflictCandidate(resource.ResourceKind, resource.ResourceId, task.DateFrom, lastDay, window.From, window.To);
            })
            .ToList();

        return Result.Ok(new BoardSchedulingPlan(
            new DispoScheduling
            {
                Mode = (DispoSchedulingMode)(int)mode,

                // Ohne «Datum von» bleiben Datum und Zeiten der Etappe.
                DispoLocationId = task.DispoLocationId,
                TransferStatus = mode == BoardTaskMode.Locked ? Math.Max(task.TransferStatus, 1) : task.TransferStatus,
                IsOpportunitySlip = task.IsOpportunitySlip,
                Resources = kept,
            },
            candidates,
            existing));
    }

    /// <summary>R-20: Das SMS-Kennzeichen wechselt nur zwischen 0 und 1; ein höherer Status (gesendet, beantwortet) bleibt.</summary>
    internal static int SmsStatus(DispoAssignment? before, int wanted)
    {
        var current = before?.SmsStatus ?? 0;
        if (current > SmsSwitchable)
        {
            return current;
        }

        return wanted is >= 0 and <= SmsSwitchable ? wanted : current;
    }

    private static HashSet<(int Kind, Guid Id)> Existing(DispoTask task) => task.Assignments.Select(BoardMapping.KeyOf).ToHashSet();

    private static string Label(DispoTask task) => BoardText.TaskLabel(task.OrderNumber, task.TaskNumber);

    // R-25, R-13, R-14, R-19 für die Zuteilungen, die gespeichert werden sollen.
    private static Result CheckResources(
        DispoTask task,
        BoardTaskMode mode,
        IReadOnlyList<(int Kind, Guid Id, Guid? FunctionId, bool IsLeader)> resources,
        TimeOnly? depotTimeFrom)
    {
        if (resources.Select(resource => (resource.Kind, resource.Id)).Distinct().Count() != resources.Count)
        {
            return Result.Fail(BoardRules.Rule(
                BoardRules.DuplicateResource,
                $"In der Etappe {Label(task)} ist eine Ressource mehrfach zugeteilt. Jede Ressource darf nur einmal vorkommen."));
        }

        if (resources.Any(resource => resource.FunctionId is null || resource.FunctionId == Guid.Empty))
        {
            return Result.Fail(BoardRules.Rule(
                BoardRules.FunctionRequired,
                $"In der Etappe {Label(task)} fehlt bei einer Zuteilung die Funktion. Bitte je Zuteilung eine Funktion wählen."));
        }

        var leaders = resources.Where(resource => resource.IsLeader).ToList();
        if (leaders.Count > 1 || leaders.Exists(leader => !DispoResourceKinds.IsPerson(leader.Kind)))
        {
            return Result.Fail(BoardRules.Rule(
                BoardRules.LeaderSingle,
                $"Die Etappe {Label(task)} hat höchstens einen Teamleiter, und Teamleiter ist eine Person."));
        }

        if (mode == BoardTaskMode.Locked && (resources.Count == 0 || depotTimeFrom is null))
        {
            return Result.Fail(BoardRules.Rule(
                BoardRules.LockIncomplete,
                $"Die Etappe {Label(task)} lässt sich erst sperren, wenn sie eine Depot-Zeit und mindestens eine Zuteilung hat."));
        }

        return Result.Ok();
    }
}
