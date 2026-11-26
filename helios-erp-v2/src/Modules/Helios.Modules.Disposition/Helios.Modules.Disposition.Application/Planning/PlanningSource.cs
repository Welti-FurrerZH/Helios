using FluentResults;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Disposition.Domain.Rules;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Disposition.Application.Planning;

/// <summary>Texte und Grenzen der Abfragen der Planung.</summary>
public static class PlanningRules
{
    /// <summary>Längster Zeitraum: 92 Tage zwischen «von» und «bis» (Grenze des Auftrags, R-35).</summary>
    public const int MaxRangeDays = PlanningGrid.MaxRangeDays;

    public const string DateRequiredMessage = "Bitte das Datum «von» angeben.";

    public const string RangeOrderMessage = "Das Datum «bis» liegt vor dem Datum «von».";

    public const string RangeTooLongMessage = "Der Zeitraum umfasst höchstens 92 Tage.";

    public const string DepartmentRequiredMessage = "Bitte einen Bereich wählen.";

    public const string OrderStatusMessage = "Der Auftragsstatus ist ungültig.";
}

/// <summary>Was die Planung aus dem Auftrag und den Stammdaten braucht, bevor gerechnet wird.</summary>
/// <param name="Tasks">Sichtbare Etappen: Dossier aktiv, Kopfstatus passend; mit Zeitfenster und Bedarf.</param>
/// <param name="LockedTasks">Gesperrte Etappen des Bereichs im Zeitraum, unabhängig vom Statusfilter: ihre Zuteilungen sind Abzüge.</param>
/// <param name="Functions">Alle Funktionen, auch nicht aktive (für Namen).</param>
/// <param name="Rows">Die Funktionen mit einer Zeile «Ressource».</param>
/// <param name="Dossiers">Dossiers der Etappen nach Id.</param>
internal sealed record PlanningSourceData(
    IReadOnlyList<PlanningTask> Tasks,
    IReadOnlyList<DispoTask> LockedTasks,
    IReadOnlyList<DispoFunction> Functions,
    IReadOnlyList<DispoFunction> Rows,
    IReadOnlyDictionary<Guid, DispoDossier> Dossiers);

/// <summary>
/// Liest die Etappen der Planung über die Ports (R-34; Original <c>usp_ORDE_Planning.sql:148-215</c>
/// und <c>:360-414</c>). Immer auf Bereich und Zeitraum begrenzt: Der Auftrag führt Hunderttausende
/// Etappen.
/// </summary>
internal static class PlanningSource
{
    public static async Task<Result<PlanningSourceData>> LoadAsync(
        DateOnly from,
        DateOnly to,
        Guid departmentId,
        int? orderStatus,
        IDispositionOrderGateway orders,
        IDispositionResourceDirectory resources,
        IDispositionItemFunctions itemFunctions,
        IDispositionNames names,
        CancellationToken cancellationToken)
    {
        if (to < from)
        {
            return Result.Fail(new ValidationError(nameof(GetPlanning.To), PlanningRules.RangeOrderMessage));
        }

        if (!PlanningGrid.IsValidRange(from, to))
        {
            return Result.Fail(new ValidationError(nameof(GetPlanning.To), PlanningRules.RangeTooLongMessage));
        }

        if (departmentId == Guid.Empty)
        {
            return Result.Fail(new ValidationError(nameof(GetPlanning.DepartmentId), PlanningRules.DepartmentRequiredMessage));
        }

        // Etappen mit «In Disposition anzeigen» des Dispositionsbereichs, deren Zeitraum den gewählten schneidet.
        var listed = await orders.ListTasksAsync(from, to, departmentId, cancellationToken).ConfigureAwait(false);
        if (listed.IsFailed)
        {
            return Result.Fail(listed.Errors);
        }

        var all = listed.Value;

        // Dossier aktiv; ohne Angabe zum Dossier gilt die Etappe als aktiv (Port IDispositionNames).
        var dossierIds = all.Select(task => task.DossierId).OfType<Guid>().Distinct().ToList();
        var dossiers = new Dictionary<Guid, DispoDossier>();
        if (dossierIds.Count > 0)
        {
            foreach (var dossier in await names.GetDossiersAsync(dossierIds, cancellationToken).ConfigureAwait(false))
            {
                dossiers.TryAdd(dossier.Id, dossier);
            }
        }

        var visible = all
            .Where(task => task.DossierId is not { } dossierId || !dossiers.TryGetValue(dossierId, out var dossier) || dossier.IsActive)
            .Where(task => PlanningCalculation.MatchesStatus(task, orderStatus))
            .ToList();

        var details = new Dictionary<Guid, DispoTaskDetail>();
        if (visible.Count > 0)
        {
            var read = await orders.GetTaskDetailsAsync(visible.Select(task => task.TaskId).ToList(), cancellationToken).ConfigureAwait(false);
            if (read.IsFailed)
            {
                return Result.Fail(read.Errors);
            }

            foreach (var detail in read.Value)
            {
                details.TryAdd(detail.TaskId, detail);
            }
        }

        var itemIds = details.Values.SelectMany(detail => detail.ServicePositions).Select(position => position.ItemId).Distinct().ToList();
        var functionsByItem = new Dictionary<Guid, DemandItemFunctions>();
        if (itemIds.Count > 0)
        {
            foreach (var entry in await itemFunctions.GetAsync(itemIds, cancellationToken).ConfigureAwait(false))
            {
                functionsByItem.TryAdd(entry.ItemId, new DemandItemFunctions(entry.ItemId, entry.EmployeeFunctionId, entry.VehicleFunctionId));
            }
        }

        var functions = await resources.ListFunctionsAsync(cancellationToken).ConfigureAwait(false);
        var vehicleFunctionIds = functions.Where(function => function.IsForVehicles).Select(function => function.Id).ToHashSet();

        var tasks = visible.Select(task =>
        {
            details.TryGetValue(task.TaskId, out var detail);
            var positions = (detail?.ServicePositions ?? []).Select(position => new DemandServicePosition(position.ItemId, position.Quantity)).ToList();
            var demand = DemandCalculator.Build(
                task.Requirements.Select(requirement => new DemandRequirement(requirement.FunctionId, requirement.LicenseTypeNumber, requirement.Quantity)),
                positions,
                positions.Select(position => functionsByItem.GetValueOrDefault(position.ItemId)).OfType<DemandItemFunctions>(),
                vehicleFunctionIds);
            return new PlanningTask(task, detail, PlanningCalculation.WindowOf(task), demand);
        }).ToList();

        var locked = all
            .Where(task => BoardTaskStates.From(task.Status, task.IsLocked, task.IsTemporarilyScheduled) is BoardTaskState.Scheduled or BoardTaskState.Beyond)
            .ToList();

        return Result.Ok(new PlanningSourceData(tasks, locked, functions, PlanningCalculation.FunctionRows(functions), dossiers));
    }
}
