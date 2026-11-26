using FluentResults;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Application.Papers;
using MediatR;

namespace Helios.Api.Integration.Disposition;

/// <summary>
/// Adapter des Ports <see cref="IDispositionAgencyAssignments"/> (Agentur Bestellung → Auftrag;
/// Entwurf Disposition 8.2, Geschäftskern-Vertrag M-4): <see cref="ListAgencyAssignments"/>,
/// <see cref="LinkAssignmentsToAgencyOrder"/> und <see cref="BuildOrderPaper"/> über MediatR. Er
/// übersetzt Feld für Feld und reicht jeden Fehler des Auftrags unverändert durch; eine Fachregel
/// enthält er nicht.
/// </summary>
internal sealed class DispositionAgencyAssignmentsAdapter(ISender sender) : IDispositionAgencyAssignments
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<DispoAgencyAssignment>>> ListAsync(DateOnly from, DateOnly to, Guid? departmentId, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ListAgencyAssignments(from, to, departmentId), cancellationToken);
        if (result.IsFailed)
        {
            return Result.Fail<IReadOnlyList<DispoAgencyAssignment>>(result.Errors);
        }

        IReadOnlyList<DispoAgencyAssignment> assignments = result.Value.Select(DispositionOrderMapping.ToDispo).ToList();
        return Result.Ok(assignments);
    }

    /// <inheritdoc />
    public async Task<Result> LinkAsync(IReadOnlyCollection<Guid> assignmentIds, Guid? agencyOrderId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(assignmentIds);

        // Der Auftrag nimmt 1 bis 200 Ids je Aufruf; ohne Ids geschieht nichts. Der Befehl ist
        // wiederholbar (Vertrag S-3): Bricht ein Paket ab, lässt sich der ganze Aufruf wiederholen.
        foreach (var chunk in DispositionOrderMapping.InChunks(assignmentIds))
        {
            var result = await sender.Send(new LinkAssignmentsToAgencyOrder(chunk, agencyOrderId), cancellationToken);
            if (result.IsFailed)
            {
                return result;
            }
        }

        return Result.Ok();
    }

    /// <inheritdoc />
    public async Task<Result<DispoPaper>> BuildPaperAsync(Guid orderId, Guid taskId, DispoPaperKind kind, CancellationToken cancellationToken)
    {
        var paperKind = kind switch
        {
            DispoPaperKind.OrderSlip => OrderPaperKind.OrderSlip,
            DispoPaperKind.DeliveryNote => OrderPaperKind.DeliveryNote,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unbekanntes Arbeitspapier."),
        };

        // Als Mail-Anhang: Der Druck wird nicht vermerkt, kein Status ändert sich.
        var result = await sender.Send(new BuildOrderPaper(orderId, taskId, paperKind, MarkPrinted: false), cancellationToken);
        return result.IsFailed
            ? Result.Fail<DispoPaper>(result.Errors)
            : Result.Ok(new DispoPaper(result.Value.Content, result.Value.FileName));
    }
}
