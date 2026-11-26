using System.Globalization;
using FluentResults;
using Helios.Modules.Disposition.Application.Common;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Disposition.Domain.Rules;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Disposition.Application.Board;

/// <summary>Regelnamen, Grenzen und Fehler der Befehle der Tafel (Entwurf Disposition 8.3).</summary>
public static class BoardRules
{
    /// <summary>Das Datum einer gesperrten Etappe über Status 25 lässt sich nicht verschieben (5.2).</summary>
    public const string Locked = "disposition.board.locked";

    /// <summary>R-12: Etappe ab Status 30 (rückgemeldet, verrechnet).</summary>
    public const string Beyond = "disposition.board.beyond";

    /// <summary>R-13: jede Zuteilung braucht eine Funktion.</summary>
    public const string FunctionRequired = "disposition.board.function_required";

    /// <summary>R-14: höchstens ein Teamleiter je Etappe, nur Personen.</summary>
    public const string LeaderSingle = "disposition.board.leader_single";

    /// <summary>R-15: «Start» vor «Ende», im 15-Minuten-Raster.</summary>
    public const string TimeWindow = "disposition.board.time_window";

    /// <summary>R-19: Sperren verlangt mindestens eine Zuteilung und eine Depot-Zeit.</summary>
    public const string LockIncomplete = "disposition.board.lock_incomplete";

    /// <summary>R-25: dieselbe Ressource zweimal in derselben Etappe.</summary>
    public const string DuplicateResource = "disposition.board.duplicate_resource";

    /// <summary>R-24: Konflikte ohne Bestätigung, oder Konflikte, die sich nicht bestätigen lassen.</summary>
    public const string Conflicts = "disposition.board.conflicts";

    /// <summary>R-09: fremder Bereich.</summary>
    public const string DepartmentNotAllowed = DispositionPermissions.DepartmentNotAllowedRule;

    /// <summary>Schlüssel der Konfliktliste (<see cref="BoardConflictDto"/>) am Fehler <see cref="Conflicts"/>.</summary>
    public const string ConflictsMetadataKey = "conflicts";

    /// <summary>Schlüssel am Fehler <see cref="Conflicts"/>: <c>true</c>, wenn eine Bestätigung genügt (R-24).</summary>
    public const string CanAcceptMetadataKey = "canAccept";

    /// <summary>Grösste Zahl Etappen je Sammelbefehl.</summary>
    public const int MaxTasksPerCommand = 200;

    /// <summary>Grösste Dauer einer Etappe in der Tafel in Tagen (wie die Grenze des Auftrags für die Disposition).</summary>
    public const int MaxTaskDays = 92;

    public const string DateRequiredMessage = "Bitte ein Datum angeben.";
    public const string DateRangeMessage = "«Datum bis» liegt vor «Datum von», oder die Etappe dauert länger als 92 Tage.";
    public const string DepotTimesMessage = "Die Depot-Zeit braucht «von» und «bis».";
    public const string ResourceKindMessage = "Die Art der Ressource muss Mitarbeiter (1), Fahrzeug (2), Agenturmitarbeiter (3) oder Agenturfahrzeug (4) sein.";
    public const string ResourceRequiredMessage = "Bitte eine Ressource wählen.";
    public const string TasksMessage = "Es braucht 1 bis 200 Etappen, jede nur einmal.";

    /// <summary>Fehler einer Geschäftsregel mit ihrem Namen.</summary>
    public static BusinessRuleError Rule(string rule, string message)
    {
        var error = new BusinessRuleError(message);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, rule);
        return error;
    }

    /// <summary>Fehler <see cref="Conflicts"/> mit der Liste der Konflikte.</summary>
    /// <param name="conflicts">Die gefundenen Konflikte.</param>
    /// <param name="canAccept">Eine Bestätigung («trotzdem zuteilen») genügt.</param>
    public static BusinessRuleError ConflictsError(IReadOnlyList<BoardConflictDto> conflicts, bool canAccept)
    {
        ArgumentNullException.ThrowIfNull(conflicts);
        var count = conflicts.Count == 1 ? "einen Konflikt" : string.Create(CultureInfo.InvariantCulture, $"{conflicts.Count} Konflikte");
        var error = Rule(
            Conflicts,
            canAccept
                ? $"Die Zuteilung hat {count}. Bitte bestätigen Sie, dass Sie trotzdem zuteilen wollen."
                : $"Die Zuteilung hat {count}, die sich nicht bestätigen lassen: {string.Join(" ", conflicts.Select(conflict => conflict.Text))}");
        error.WithMetadata(ConflictsMetadataKey, conflicts);
        error.WithMetadata(CanAcceptMetadataKey, canAccept);
        return error;
    }

    /// <summary>Die Etappe wurde seit dem Laden der Tafel geändert (Versionsmarke).</summary>
    public static ConflictError Stale(DispoTask task)
    {
        ArgumentNullException.ThrowIfNull(task);
        return new ConflictError($"Die Etappe {BoardText.TaskLabel(task.OrderNumber, task.TaskNumber)} wurde inzwischen von jemand anderem geändert. Bitte die Tafel neu laden und die Änderung wiederholen.");
    }

    /// <summary>R-12.</summary>
    public static BusinessRuleError BeyondError(DispoTask task)
    {
        ArgumentNullException.ThrowIfNull(task);
        return Rule(
            Beyond,
            string.Create(CultureInfo.InvariantCulture, $"Die Etappe {BoardText.TaskLabel(task.OrderNumber, task.TaskNumber)} ist rückgemeldet oder verrechnet (Status {task.Status}) und lässt sich in der Disposition nicht mehr ändern."));
    }
}

/// <summary>Schreibweisen der Tafel.</summary>
public static class BoardText
{
    private const int OrderBlockSize = 100_000;

    /// <summary>Auftragsnummer wie in der Oberfläche (<c>formatOrderNumber</c>): «300-00001»; leer ohne Nummer.</summary>
    public static string OrderNumber(int number) =>
        number <= 0
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture, $"{number / OrderBlockSize}-{number % OrderBlockSize:00000}");

    /// <summary>«Nr.-Etappe» wie im Zeilenkopf der Tafel: «300-00001-2».</summary>
    public static string TaskLabel(int orderNumber, int taskNumber) =>
        string.Create(CultureInfo.InvariantCulture, $"{OrderNumber(orderNumber)}-{taskNumber}");

    public static string Date(DateOnly date) => date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    public static string Time(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>« von 08:00 bis 12:00» oder « (ganzer Tag)».</summary>
    public static string Span(TimeOnly? from, TimeOnly? to) =>
        from is { } start && to is { } end ? $" von {Time(start)} bis {Time(end)}" : " (ganzer Tag)";
}

/// <summary>Bereichsregel der Tafel (R-09) für Abfragen und Befehle.</summary>
internal static class BoardAccess
{
    /// <summary>Bereich des Benutzers; <c>null</c> für Administratoren (nicht nötig) und ohne Angabe.</summary>
    public static async Task<Guid?> UserDepartmentAsync(IDispositionNames names, ICurrentUser currentUser, CancellationToken cancellationToken)
    {
        if (DispositionPermissions.IsAdministrator(currentUser) || currentUser.Id is not { } userId)
        {
            return null;
        }

        var user = await names.GetUserAsync(userId.Value, cancellationToken).ConfigureAwait(false);
        return user?.DepartmentId;
    }

    /// <summary>
    /// Erfolg, wenn der Benutzer in diesem Bereich disponieren darf. Ohne angeschlossene
    /// Systemverwaltung ist der Bereich des Benutzers nicht bekannt; dann entscheidet allein das Recht
    /// der Maske.
    /// </summary>
    public static Result EnsureDepartment(IDispositionNames names, ICurrentUser currentUser, Guid? requestedDepartmentId, Guid? userDepartmentId) =>
        names.IsAvailable
            ? DispositionPermissions.EnsureDepartment(currentUser, requestedDepartmentId ?? Guid.Empty, userDepartmentId)
            : Result.Ok();
}

/// <summary>Was eine Konfliktprüfung wissen muss.</summary>
/// <param name="TaskId">Die Etappe; ihre eigenen Zuteilungen zählen nicht als Konflikt.</param>
/// <param name="DepartmentId">Dispositionsbereich der Etappe (für die Agentur-Ressourcen); leer = unbekannt.</param>
/// <param name="Candidates">Die geplanten Zuteilungen mit Zeitraum und Fenster.</param>
/// <param name="Existing">Ressourcen, die der Etappe schon zugeteilt sind: Für sie gilt «nicht aktiv» nicht (R-22 e trifft nur neue Zuteilungen).</param>
internal sealed record BoardConflictRequest(
    Guid TaskId,
    Guid? DepartmentId,
    IReadOnlyList<ConflictCandidate> Candidates,
    IReadOnlySet<(int Kind, Guid Id)> Existing);

/// <summary>Ein Konflikt mit seiner Art (für R-24) und seiner Darstellung.</summary>
internal sealed record BoardConflictFinding(BoardConflictKind Kind, BoardConflictDto Dto);

/// <summary>
/// Prüft geplante Zuteilungen gegen Ausfälle, andere Zuteilungen, Gültigkeit der Agentur-Ressourcen
/// und «nicht aktiv» (R-22) und schreibt die Meldungen. Was dafür aus den Ports gelesen wird, liest
/// ein Befehl höchstens einmal je Zeitraum (der Sammelbefehl prüft viele Etappen desselben Tages).
/// </summary>
internal sealed class BoardConflictChecker(IDispositionOrderGateway orders, IDispositionResourceDirectory resources)
{
    private readonly Dictionary<(DateOnly From, DateOnly To), IReadOnlyList<DispoAbsence>> _absences = [];
    private readonly Dictionary<(DateOnly From, DateOnly To), IReadOnlyList<DispoBusy>> _busy = [];
    private readonly Dictionary<(Guid Department, DateOnly From, DateOnly To), IReadOnlyList<DispoAgencyResource>> _agency = [];
    private readonly Dictionary<Guid, IReadOnlyList<DispoStaff>> _staff = [];
    private readonly Dictionary<Guid, IReadOnlyList<DispoVehicle>> _vehicles = [];
    private readonly Dictionary<Guid, DispoTaskDetail> _details = [];
    private IReadOnlyList<DispoStaff>? _allStaff;
    private IReadOnlyList<DispoVehicle>? _allVehicles;

    public async Task<Result<IReadOnlyList<BoardConflictFinding>>> CheckAsync(BoardConflictRequest request, CancellationToken cancellationToken)
    {
        if (request.Candidates.Count == 0)
        {
            return Result.Ok<IReadOnlyList<BoardConflictFinding>>([]);
        }

        var from = request.Candidates.Min(candidate => candidate.DateFrom);
        var to = request.Candidates.Max(candidate => candidate.DateTo < candidate.DateFrom ? candidate.DateFrom : candidate.DateTo);
        var keys = request.Candidates.Select(candidate => (candidate.ResourceKind, candidate.ResourceId)).ToHashSet();

        var absences = (await AbsencesAsync(from, to, cancellationToken).ConfigureAwait(false))
            .Where(absence => keys.Contains((absence.ResourceKind, absence.ResourceId)))
            .Select(absence => new ConflictAbsence(absence.ResourceKind, absence.ResourceId, absence.Date, absence.TimeFrom, absence.TimeTo));

        var busyRead = await BusyAsync(from, to, cancellationToken).ConfigureAwait(false);
        if (busyRead.IsFailed)
        {
            return Result.Fail<IReadOnlyList<BoardConflictFinding>>(busyRead.Errors);
        }

        var busy = busyRead.Value
            .Where(entry => keys.Contains((entry.ResourceKind, entry.ResourceId)))
            .Select(entry => new ConflictBusy(entry.OrderTaskId, entry.ResourceKind, entry.ResourceId, entry.DateFrom, entry.DateTo, entry.TimeFrom, entry.TimeTo, !entry.IsScheduled));

        var names = new Dictionary<(int Kind, Guid Id), string>();
        var inactive = new List<ConflictResource>();
        var periods = new List<ConflictAgencyPeriod>();
        await ReadStaffAsync(request, names, inactive, cancellationToken).ConfigureAwait(false);
        await ReadVehiclesAsync(request, names, inactive, cancellationToken).ConfigureAwait(false);
        await ReadAgencyAsync(request, from, to, names, inactive, periods, cancellationToken).ConfigureAwait(false);

        var found = BoardConflicts.Check(request.TaskId, request.Candidates, absences, busy, periods, inactive);
        if (found.Count == 0)
        {
            return Result.Ok<IReadOnlyList<BoardConflictFinding>>([]);
        }

        var labels = await TaskLabelsAsync(found.Where(conflict => conflict.OtherTaskId is not null).Select(conflict => conflict.OtherTaskId!.Value), cancellationToken)
            .ConfigureAwait(false);
        IReadOnlyList<BoardConflictFinding> result = found
            .Select(conflict => new BoardConflictFinding(conflict.Kind, ToDto(conflict, names, labels)))
            .ToList();
        return Result.Ok(result);
    }

    private static BoardConflictDto ToDto(
        BoardConflict conflict,
        Dictionary<(int Kind, Guid Id), string> names,
        Dictionary<Guid, string> labels)
    {
        var name = names.TryGetValue((conflict.ResourceKind, conflict.ResourceId), out var known) && known.Length > 0
            ? known
            : DispoResourceKinds.IsVehicle(conflict.ResourceKind) ? "Fahrzeug" : "Mitarbeiter";
        var date = BoardText.Date(conflict.Date);
        var text = conflict.Kind switch
        {
            BoardConflictKind.AbsenceFullDay => $"{name}: Ausfall am {date} (ganzer Tag).",
            BoardConflictKind.Absence => $"{name}: Ausfall am {date}{BoardText.Span(conflict.TimeFrom, conflict.TimeTo)}.",
            BoardConflictKind.Assignment => AssignmentText(conflict, name, date, labels),
            BoardConflictKind.AgencyPeriod => $"{name}: am {date} ausserhalb des Gültigkeitszeitraums der Agentur-Ressource.",
            _ => $"{name} ist nicht aktiv und lässt sich nicht zuteilen.",
        };

        return new BoardConflictDto(
            conflict.ResourceKind,
            conflict.ResourceId,
            BoardConflicts.Code(conflict.Kind),
            conflict.Date,
            conflict.TimeFrom,
            conflict.TimeTo,
            conflict.OtherTaskId,
            text);
    }

    private static string AssignmentText(BoardConflict conflict, string name, string date, Dictionary<Guid, string> labels)
    {
        var what = conflict.IsWish ? "Wunsch" : "Einsatz";
        var where = conflict.OtherTaskId is { } other && labels.TryGetValue(other, out var label) && label.Length > 0
            ? $" in Auftrag {label}"
            : " in einem anderen Auftrag";
        return $"{name}: {what}{where} am {date}{BoardText.Span(conflict.TimeFrom, conflict.TimeTo)}.";
    }

    private async Task<IReadOnlyList<DispoAbsence>> AbsencesAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        if (!_absences.TryGetValue((from, to), out var absences))
        {
            absences = await resources.ListAbsencesAsync(from, to, cancellationToken).ConfigureAwait(false);
            _absences[(from, to)] = absences;
        }

        return absences;
    }

    private async Task<Result<IReadOnlyList<DispoBusy>>> BusyAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        if (_busy.TryGetValue((from, to), out var busy))
        {
            return Result.Ok(busy);
        }

        var read = await orders.ListBusyAsync(from, to, cancellationToken).ConfigureAwait(false);
        if (read.IsSuccess)
        {
            _busy[(from, to)] = read.Value;
        }

        return read;
    }

    // Mitarbeiter: zuerst der Bereich der Etappe; fehlt einer (Partnerbereich, fremder Bereich), alle.
    // «Nicht aktiv» gilt nur für Ressourcen, die das Modul Mitarbeiter als nicht aktiv meldet: Eine
    // Ressource, die es gerade nicht liefert, sperrt das Speichern nicht.
    private async Task ReadStaffAsync(
        BoardConflictRequest request,
        Dictionary<(int Kind, Guid Id), string> names,
        List<ConflictResource> inactive,
        CancellationToken cancellationToken)
    {
        var wanted = request.Candidates.Where(candidate => candidate.ResourceKind == DispoResourceKinds.Employee).Select(candidate => candidate.ResourceId).ToHashSet();
        if (wanted.Count == 0 || !resources.IsAvailable)
        {
            return;
        }

        var known = new Dictionary<Guid, DispoStaff>();
        if (request.DepartmentId is { } departmentId)
        {
            if (!_staff.TryGetValue(departmentId, out var own))
            {
                own = await resources.ListStaffAsync([departmentId], cancellationToken).ConfigureAwait(false);
                _staff[departmentId] = own;
            }

            foreach (var entry in own)
            {
                known[entry.Id] = entry;
            }
        }

        if (wanted.Any(id => !known.ContainsKey(id)))
        {
            _allStaff ??= await resources.ListStaffAsync([], cancellationToken).ConfigureAwait(false);
            foreach (var entry in _allStaff)
            {
                known[entry.Id] = entry;
            }
        }

        foreach (var id in wanted)
        {
            var key = (DispoResourceKinds.Employee, id);
            var found = known.GetValueOrDefault(id);
            names[key] = found?.DisplayName ?? string.Empty;
            if (found is { IsActive: false } && !request.Existing.Contains(key))
            {
                inactive.Add(new ConflictResource(DispoResourceKinds.Employee, id));
            }
        }
    }

    private async Task ReadVehiclesAsync(
        BoardConflictRequest request,
        Dictionary<(int Kind, Guid Id), string> names,
        List<ConflictResource> inactive,
        CancellationToken cancellationToken)
    {
        var wanted = request.Candidates.Where(candidate => candidate.ResourceKind == DispoResourceKinds.Vehicle).Select(candidate => candidate.ResourceId).ToHashSet();
        if (wanted.Count == 0 || !resources.IsAvailable)
        {
            return;
        }

        var known = new Dictionary<Guid, DispoVehicle>();
        if (request.DepartmentId is { } departmentId)
        {
            if (!_vehicles.TryGetValue(departmentId, out var own))
            {
                own = await resources.ListVehiclesAsync([departmentId], cancellationToken).ConfigureAwait(false);
                _vehicles[departmentId] = own;
            }

            foreach (var entry in own)
            {
                known[entry.Id] = entry;
            }
        }

        if (wanted.Any(id => !known.ContainsKey(id)))
        {
            _allVehicles ??= await resources.ListVehiclesAsync([], cancellationToken).ConfigureAwait(false);
            foreach (var entry in _allVehicles)
            {
                known[entry.Id] = entry;
            }
        }

        foreach (var id in wanted)
        {
            var key = (DispoResourceKinds.Vehicle, id);
            var found = known.GetValueOrDefault(id);
            names[key] = found?.DisplayName ?? string.Empty;
            if (found is { IsActive: false } && !request.Existing.Contains(key))
            {
                inactive.Add(new ConflictResource(DispoResourceKinds.Vehicle, id));
            }
        }
    }

    // Agentur-Ressourcen des Bereichs der Etappe mit ihren Gültigkeitszeiträumen (R-22 d). Ohne
    // bekannten Bereich oder ohne Modul Mitarbeiter lässt sich die Gültigkeit nicht prüfen: Dann gilt
    // die Ressource als gültig, statt bei jeder Zuteilung falsch zu warnen.
    private async Task ReadAgencyAsync(
        BoardConflictRequest request,
        DateOnly from,
        DateOnly to,
        Dictionary<(int Kind, Guid Id), string> names,
        List<ConflictResource> inactive,
        List<ConflictAgencyPeriod> periods,
        CancellationToken cancellationToken)
    {
        var wanted = request.Candidates.Where(candidate => DispoResourceKinds.IsAgency(candidate.ResourceKind)).ToList();
        if (wanted.Count == 0)
        {
            return;
        }

        if (request.DepartmentId is not { } departmentId || !resources.IsAvailable)
        {
            periods.AddRange(wanted.Select(candidate => new ConflictAgencyPeriod(candidate.ResourceKind, candidate.ResourceId, from, to)));
            return;
        }

        if (!_agency.TryGetValue((departmentId, from, to), out var listed))
        {
            listed = await resources.ListAgencyResourcesAsync(departmentId, from, to, cancellationToken).ConfigureAwait(false);
            _agency[(departmentId, from, to)] = listed;
        }

        var known = listed.ToLookup(entry => (entry.ResourceKind, entry.Id));
        foreach (var key in wanted.Select(candidate => (candidate.ResourceKind, candidate.ResourceId)).Distinct())
        {
            var found = known[key].FirstOrDefault();
            names[key] = found?.Name ?? string.Empty;
            if (found is null)
            {
                continue;
            }

            periods.AddRange(found.Periods.Select(period => new ConflictAgencyPeriod(key.ResourceKind, key.ResourceId, period.DateFrom, period.DateTo)));
            if (!found.IsActive && !request.Existing.Contains(key))
            {
                inactive.Add(new ConflictResource(key.ResourceKind, key.ResourceId));
            }
        }
    }

    // «Nr.-Etappe» der anderen Etappen für die Meldung; scheitert das Lesen, bleibt die Meldung ohne Nummer.
    private async Task<Dictionary<Guid, string>> TaskLabelsAsync(IEnumerable<Guid> taskIds, CancellationToken cancellationToken)
    {
        var wanted = taskIds.Distinct().ToList();
        var missing = wanted.Where(id => !_details.ContainsKey(id)).ToList();
        if (missing.Count > 0)
        {
            var read = await orders.GetTaskDetailsAsync(missing, cancellationToken).ConfigureAwait(false);
            if (read.IsSuccess)
            {
                foreach (var detail in read.Value)
                {
                    _details[detail.TaskId] = detail;
                }
            }
        }

        return wanted
            .Where(_details.ContainsKey)
            .ToDictionary(id => id, id => BoardText.TaskLabel(_details[id].OrderNumber, _details[id].TaskNumber));
    }
}

/// <summary>Abbildungen zwischen dem Stand des Auftrags und den Datensätzen der Tafel.</summary>
internal static class BoardMapping
{
    /// <summary>«Start» und «Ende» einer Zuteilung: Depot-Zeit, ohne Depot-Zeit die Kundenzeit (R-02).</summary>
    public static TimeRange TimeOf(DispoAssignment assignment) =>
        new(assignment.DepotTimeFrom ?? assignment.CustomerTimeFrom, assignment.DepotTimeTo ?? assignment.CustomerTimeTo);

    /// <summary>Depot-Zeit der Etappe: die Zeit, die neue Zuteilungen erhalten (R-11).</summary>
    public static TimeRange DepotTimeOf(DispoTask task) => new(task.DepotTimeFrom, task.DepotTimeTo);

    /// <summary>Fenster für Balken und Belegung: Depot-Zeit, ohne Depot-Zeit die Kundenzeit (R-02).</summary>
    public static TimeRange WindowOf(TimeOnly? depotFrom, TimeOnly? depotTo, TimeOnly? customerFrom, TimeOnly? customerTo) =>
        depotFrom is not null || depotTo is not null ? new TimeRange(depotFrom, depotTo) : new TimeRange(customerFrom, customerTo);

    public static (int Kind, Guid Id) KeyOf(DispoAssignment assignment) => (assignment.ResourceKind, assignment.ResourceId);

    /// <summary>
    /// Eine bestehende Zuteilung unverändert als Angabe für den Auftrag (Sammelbefehl): alle Felder
    /// bleiben, die Zeit nur, wenn sie von der Etappe abweicht (sonst folgt sie der Etappe).
    /// </summary>
    public static DispoScheduledResource Keep(DispoAssignment assignment, TimeRange taskTime)
    {
        var time = TimeOf(assignment);
        var own = time != taskTime && time.Window is not null;
        return new DispoScheduledResource
        {
            ResourceKind = assignment.ResourceKind,
            ResourceId = assignment.ResourceId,
            FunctionId = assignment.FunctionId,
            TimeFrom = own ? time.From : null,
            TimeTo = own ? time.To : null,
            IsLeader = assignment.IsLeader,
            IsBroken = assignment.IsBroken,
            SmsStatus = assignment.SmsStatus,
            SmsRemarks = assignment.SmsRemarks,
            Mobile = assignment.Mobile,
            LocationId = assignment.LocationId,
            AgencyOrderId = assignment.AgencyOrderId,
        };
    }

    /// <summary>Übertragungsstatus nach «zurücksetzen»: die Markierung 1 fällt, was schon übertragen ist, bleibt (R-20).</summary>
    public static int TransferStatusAfterReset(int current) => current > 1 ? current : 0;
}
