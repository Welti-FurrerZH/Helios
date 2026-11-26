using FluentResults;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Disposition.Application.Board;

/// <summary>
/// Port Disposition → Auftrag: der heutige Stand einzelner Etappen nach Id (Geschäftskern-Vertrag
/// M-2, M-5). <see cref="IDispositionOrderGateway"/> liest Etappen nur nach Zeitraum; die Befehle der
/// Tafel kennen aber nur die Id der Etappe (<see cref="BoardTaskRef"/>) und müssen vor dem Schreiben
/// Bereich, Status, Datum und Zuteilungen lesen, auch wenn die Etappe gerade auf einen anderen Tag
/// verschoben wird oder noch keine Zeit hat.
/// </summary>
/// <remarks>
/// Der Adapter des Hosts ruft <c>ListSchedulableTasksByIds</c> des Auftrags (Datei
/// <c>…Order.Application/Integration/Board/SchedulingBoardQueries.cs</c>, höchstens 200 Ids je
/// Aufruf) und bildet mit derselben Abbildung ab wie <see cref="IDispositionOrderGateway.ListTasksAsync"/>.
/// </remarks>
public interface IBoardTaskLookup
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Die genannten Etappen mit Bedarf und Zuteilungen; unbekannte und gelöschte fehlen. Der Adapter
    /// teilt über 200 Ids selbst auf.
    /// </summary>
    /// <param name="taskIds">Die gesuchten Etappen; doppelte schaden nicht.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<IReadOnlyList<DispoTask>>> GetTasksAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung, solange der Auftrag nicht angeschlossen ist (M-5): Ohne den Stand der Etappe
/// lässt sich nichts speichern; das Lesen scheitert mit <c>integration.board_task_lookup.unavailable</c>.
/// </summary>
public sealed class UnavailableBoardTaskLookup : IBoardTaskLookup
{
    /// <summary>Kurzname des Ports im Regelnamen des Fehlers.</summary>
    public const string PortName = "board_task_lookup";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<DispoTask>>> GetTasksAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<IReadOnlyList<DispoTask>>(IntegrationErrors.Unavailable(PortName)));
}
