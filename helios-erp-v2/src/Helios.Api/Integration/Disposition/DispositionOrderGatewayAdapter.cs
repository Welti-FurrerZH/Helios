using FluentResults;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Order.Application.Assignments;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Application.Integration.Board;
using MediatR;

namespace Helios.Api.Integration.Disposition;

/// <summary>
/// Adapter des Ports <see cref="IDispositionOrderGateway"/> (Disposition → Auftrag; Entwurf
/// Disposition 8.2, Geschäftskern-Vertrag M-4): spricht das Modul Aufträge nur über MediatR an
/// (<see cref="ListSchedulableTasks"/>, <see cref="ListUntimedSchedulableTasks"/>,
/// <see cref="GetSchedulingTaskDetails"/>, <see cref="ListBusyResources"/>,
/// <see cref="ApplyScheduling"/>), übersetzt die Datensätze Feld für Feld und reicht jeden Fehler des
/// Auftrags unverändert durch. Eine Fachregel enthält er nicht.
/// </summary>
/// <remarks>
/// <see cref="ApplyScheduling"/> läuft beim Auftrag mit seiner eigenen Speicherklammer (Vertrag 1.2).
/// <see cref="ListBusyResources"/> verlangt das Leserecht der Maske «Auftrag»; fehlt es dem
/// Benutzer, kommt der Fehler des Auftrags unverändert zurück.
/// </remarks>
internal sealed class DispositionOrderGatewayAdapter(ISender sender) : IDispositionOrderGateway
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<DispoTask>>> ListTasksAsync(DateOnly from, DateOnly to, Guid? departmentId, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ListSchedulableTasks(from, to, departmentId), cancellationToken);
        if (result.IsFailed)
        {
            return Result.Fail<IReadOnlyList<DispoTask>>(result.Errors);
        }

        IReadOnlyList<DispoTask> tasks = result.Value.Select(DispositionOrderMapping.ToDispo).ToList();
        return Result.Ok(tasks);
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<DispoTask>>> ListUntimedTasksAsync(DateOnly upTo, Guid? departmentId, int limit, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ListUntimedSchedulableTasks(upTo, departmentId, limit), cancellationToken);
        if (result.IsFailed)
        {
            return Result.Fail<IReadOnlyList<DispoTask>>(result.Errors);
        }

        IReadOnlyList<DispoTask> tasks = result.Value.Select(DispositionOrderMapping.ToDispo).ToList();
        return Result.Ok(tasks);
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<DispoTaskDetail>>> GetTaskDetailsAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(taskIds);

        // Ein Aufruf für alle Ids; über 200 Ids in Paketen (Vertrag K-6). Ohne Ids keine Abfrage.
        var details = new List<DispoTaskDetail>(taskIds.Count);
        foreach (var chunk in DispositionOrderMapping.InChunks(taskIds))
        {
            var result = await sender.Send(new GetSchedulingTaskDetails(chunk), cancellationToken);
            if (result.IsFailed)
            {
                return Result.Fail<IReadOnlyList<DispoTaskDetail>>(result.Errors);
            }

            details.AddRange(result.Value.Select(DispositionOrderMapping.ToDispo));
        }

        return Result.Ok<IReadOnlyList<DispoTaskDetail>>(details);
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<DispoBusy>>> ListBusyAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ListBusyResources(from, to), cancellationToken);
        if (result.IsFailed)
        {
            return Result.Fail<IReadOnlyList<DispoBusy>>(result.Errors);
        }

        IReadOnlyList<DispoBusy> busy = result.Value.Select(DispositionOrderMapping.ToDispo).ToList();
        return Result.Ok(busy);
    }

    /// <inheritdoc />
    public Task<Result> ApplyAsync(Guid taskId, uint? expectedVersion, DispoScheduling scheduling, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scheduling);
        return sender.Send(new ApplyScheduling(taskId, expectedVersion, scheduling.ToOrder()), cancellationToken);
    }
}
