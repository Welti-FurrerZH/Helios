using FluentResults;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Outbound;
using MediatR;

namespace Helios.Api.Integration.Tablet.Disposition;

/// <summary>
/// Adapter des Ports <see cref="IMobilePaperTransfer"/> der Disposition («Transfer manuell», Entwurf XOR 5.6,
/// 6.3): ruft <see cref="TransferTaskNow"/> des Moduls Tablet. Erfolg nur, wenn die Datei im Ordner
/// «Dispo2XOR» liegt (<see cref="TaskTransferResultDto.Sent"/>); sonst (Ablehnung, Probelauf, wartet auf die
/// Mitarbeiterliste, Schreibfehler) ein Fehler der Geschäftsregel mit dem Text des Moduls als Grund, damit
/// die Tafel nie «erfolgreich übermittelt!» meldet, wenn nichts gesendet wurde.
/// </summary>
/// <remarks>
/// Keine Fachregel: Ob gesendet werden darf, entscheidet das Modul Tablet; ist die Schnittstelle
/// ausgeschaltet, meldet <see cref="TransferTaskNow"/> das als Grund (<c>tablet.transfer.disabled</c>).
/// Verfügbar wie jeder Adapter (Muster 4), die Knöpfe stehen wie im Original immer an ihrem Ort.
/// </remarks>
internal sealed class MobilePaperTransferAdapter(ISender sender) : IMobilePaperTransfer
{
    /// <summary>Regelname, wenn das Modul Tablet nicht gesendet und keinen eigenen Regelnamen genannt hat.</summary>
    public const string NotSentRule = "tablet.transfer.not_sent";

    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    /// <remarks>Das Modul Tablet sendet immer an den Teamleiter; <paramref name="assignmentId"/> bleibt unbeachtet.</remarks>
    public async Task<Result> SendAsync(Guid taskId, Guid? assignmentId, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new TransferTaskNow(taskId), cancellationToken);
        if (result.IsFailed)
        {
            return Result.Fail(result.Errors);
        }

        var outcome = result.Value;
        if (outcome.Sent)
        {
            return Result.Ok();
        }

        var reason = string.IsNullOrWhiteSpace(outcome.Message)
            ? $"{outcome.ExternalOrderId} wurde nicht übermittelt."
            : outcome.Message;
        return Result.Fail(TabletErrors.Rule(string.IsNullOrWhiteSpace(outcome.Rule) ? NotSentRule : outcome.Rule, reason));
    }
}
