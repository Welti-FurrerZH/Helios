using FluentResults;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Tablet.Application.Monitoring;
using MediatR;

namespace Helios.Api.Integration.Tablet.Disposition;

/// <summary>
/// Adapter des Ports <see cref="IMobileTransferLog"/> der Disposition (Dialog «Transferstatus», Entwurf XOR
/// 5.6): ruft <see cref="ListTaskTransferEvents"/> des Moduls Tablet und übernimmt die Zeilen Feld für Feld.
/// Keine Fachregel; Fehler (z. B. fehlendes Recht <c>tablet.transfer.view</c>) kommen unverändert zurück.
/// </summary>
internal sealed class MobileTransferLogAdapter(ISender sender) : IMobileTransferLog
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<MobileTransferLogRow>>> ListAsync(Guid taskId, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ListTaskTransferEvents(taskId), cancellationToken);
        if (result.IsFailed)
        {
            return Result.Fail<IReadOnlyList<MobileTransferLogRow>>(result.Errors);
        }

        return Result.Ok<IReadOnlyList<MobileTransferLogRow>>(result.Value
            .Select(row => new MobileTransferLogRow(row.RunNumber, row.OrderNumber, row.OccurredAt, row.Remarks, row.Kind, row.Error))
            .ToList());
    }
}
