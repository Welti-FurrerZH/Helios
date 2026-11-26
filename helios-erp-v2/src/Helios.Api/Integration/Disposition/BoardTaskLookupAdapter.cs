using FluentResults;
using Helios.Modules.Disposition.Application.Board;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Order.Application.Integration.Board;
using MediatR;

namespace Helios.Api.Integration.Disposition;

/// <summary>
/// Adapter des Ports <see cref="IBoardTaskLookup"/> (Tafel → Auftrag; Ergänzung zu Entwurf
/// Disposition 8.2, Geschäftskern-Vertrag M-4): liest Etappen nach Ids über
/// <see cref="ListSchedulableTasksByIds"/>, ein Aufruf für alle Ids, über 200 Ids in Paketen (K-6).
/// Er übersetzt mit derselben Abbildung wie <see cref="DispositionOrderGatewayAdapter"/> und reicht
/// jeden Fehler des Auftrags unverändert durch. Eine Fachregel enthält er nicht.
/// </summary>
internal sealed class BoardTaskLookupAdapter(ISender sender) : IBoardTaskLookup
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<DispoTask>>> GetTasksAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(taskIds);

        // Jede nicht leere Id einmal, in der Reihenfolge der Anfrage; ohne Ids keine Abfrage.
        var tasks = new List<DispoTask>(taskIds.Count);
        foreach (var chunk in DispositionOrderMapping.InChunks(taskIds))
        {
            var result = await sender.Send(new ListSchedulableTasksByIds(chunk), cancellationToken);
            if (result.IsFailed)
            {
                return Result.Fail<IReadOnlyList<DispoTask>>(result.Errors);
            }

            tasks.AddRange(result.Value.Select(DispositionOrderMapping.ToDispo));
        }

        return Result.Ok<IReadOnlyList<DispoTask>>(tasks);
    }
}
