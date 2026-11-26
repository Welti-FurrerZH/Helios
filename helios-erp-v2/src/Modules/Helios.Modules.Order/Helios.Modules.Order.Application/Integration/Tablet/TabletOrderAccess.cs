using FluentResults;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.Integration.Tablet;

// Angebote des Auftrags an die Schnittstelle zum Tablet «XOR Mobile» (Entwurf XOR 6.2, Paket X2).
// Ohne Route, nur über ISender (Adapter im Host unter Integration/Tablet/):
//
//   var marked  = await sender.Send(new ListTabletMarkedTasks(), cancellationToken);
//   var exports = await sender.Send(new GetTabletTaskExports(taskIds), cancellationToken);   // höchstens 200 Ids
//   var state   = await sender.Send(new FindTabletTask(orderNumber, taskNumber), cancellationToken);
//   var old     = await sender.Send(new ListTabletAutoCloseTasks(upTo), cancellationToken);
//   var changed = await sender.Send(new SetTaskTransferStatus(changes), cancellationToken);
//   var booked  = await sender.Send(new ApplyTabletReturn(input), cancellationToken);          // Feedback/Integration/
//
// Alle verlangen das Recht «tablet.transfer.send» (Benutzer) oder «tablet.transfer.run» (Dienste
// system:tablet-outbound und system:tablet-inbound): Personalnummern, Namen und Stunden sind heikel.

/// <summary>Rechte und Grenzen der Angebote an die Schnittstelle zum Tablet.</summary>
public static class TabletOrderAccess
{
    /// <summary>
    /// Recht «Senden» der Schnittstelle. Der Auftrag verweist nicht auf das Modul Tablet; das Recht ist
    /// dort mit demselben Text definiert (Entwurf XOR 5.6).
    /// </summary>
    public const string SendPermission = "tablet.transfer.send";

    /// <summary>Recht der Hintergrunddienste der Schnittstelle (nur Systembenutzer; Entwurf XOR 5.6).</summary>
    public const string RunPermission = "tablet.transfer.run";

    /// <summary>Grösste Zahl Etappen je Aufruf (Vertrag K-6).</summary>
    public const int MaxTaskIds = 200;

    /// <summary>
    /// Grösste Zahl Etappen einer Auswahl (markierte, automatisch zu schliessende). Im Betrieb sind es
    /// wenige Dutzend; die Grenze schützt vor einem Lauf über einen alten, nie bereinigten Bestand.
    /// </summary>
    public const int MaxSelectedTasks = 5000;

    public const string TaskIdsMessage = "Es sind höchstens 200 Etappen je Aufruf erlaubt, keine davon leer.";

    /// <summary>Angemeldet und eines der beiden Rechte der Schnittstelle.</summary>
    public static Result Ensure(ICurrentUser currentUser)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail(new UnauthorizedError());
        }

        return currentUser.HasPermission(SendPermission) || currentUser.HasPermission(RunPermission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(SendPermission));
    }

    /// <summary>Höchstens <see cref="MaxTaskIds"/> Ids, keine leer.</summary>
    public static bool AreTaskIds(IReadOnlyList<Guid>? ids) =>
        ids is { Count: <= MaxTaskIds } && ids.All(id => id != Guid.Empty);
}
