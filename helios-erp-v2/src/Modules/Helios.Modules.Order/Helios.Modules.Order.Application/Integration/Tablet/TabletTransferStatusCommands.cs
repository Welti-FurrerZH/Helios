using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Application.Integration.Tablet;

/// <summary>Eine gewünschte Änderung des Übertragungsstatus einer Etappe.</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="OnlyIfIn">
/// Gesetzt wird nur, wenn der heutige Wert in dieser Liste liegt (z. B. «nur 1 → 5», XR-12); leer oder
/// <c>null</c> = immer (z. B. 54 nach dem Verbuchen, XR-26).
/// </param>
/// <param name="NewStatus">Neuer Übertragungsstatus: 0, 1, 5, 9, 10, 50 oder 54.</param>
public sealed record TaskTransferStatusChange(Guid TaskId, IReadOnlyList<int>? OnlyIfIn, int NewStatus);

/// <summary>
/// Setzt den Übertragungsstatus von höchstens 200 Etappen (Entwurf XOR 6.2; XR-12, XR-14, XR-26).
/// Eine Etappe, die es nicht (mehr) gibt oder deren heutiger Wert nicht in <c>OnlyIfIn</c> liegt,
/// bleibt, wie sie ist; sie zählt nicht als Fehler. Liefert die Zahl der geänderten Etappen. Eine
/// Klammer: scheitert eine Änderung, wird keine gespeichert.
/// </summary>
/// <param name="Changes">1 bis 200 Änderungen, je Etappe höchstens eine.</param>
public sealed record SetTaskTransferStatus(IReadOnlyList<TaskTransferStatusChange> Changes) : ICommand<int>;

public sealed class SetTaskTransferStatusValidator : AbstractValidator<SetTaskTransferStatus>
{
    public SetTaskTransferStatusValidator()
    {
        RuleFor(command => command.Changes)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Bitte mindestens eine Änderung angeben.")
            .Must(changes => changes.Count is >= 1 and <= TabletOrderAccess.MaxTaskIds)
            .WithMessage("Es sind 1 bis 200 Änderungen je Aufruf erlaubt.")
            .Must(changes => changes.All(change => change is not null && change.TaskId != Guid.Empty))
            .WithMessage("Eine Änderung nennt keine Etappe.")
            .Must(changes => changes.Select(change => change.TaskId).Distinct().Count() == changes.Count)
            .WithMessage("Eine Etappe ist mehrfach enthalten.")
            .Must(changes => changes.All(change =>
                TabletTaskRules.IsTransferStatus(change.NewStatus)
                && (change.OnlyIfIn ?? []).All(TabletTaskRules.IsTransferStatus)))
            .WithMessage("Ein Übertragungsstatus ist ungültig (erlaubt sind 0, 1, 5, 9, 10, 50 und 54).");
    }
}

public sealed class SetTaskTransferStatusHandler(
    IOrderTabletStore store,
    IOrderTaskRepository tasks,
    ICurrentUser currentUser)
    : ICommandHandler<SetTaskTransferStatus, int>
{
    public async Task<Result<int>> Handle(SetTaskTransferStatus command, CancellationToken cancellationToken)
    {
        var access = TabletOrderAccess.Ensure(currentUser);
        if (access.IsFailed)
        {
            return access;
        }

        var loaded = (await store.LoadTasksAsync(command.Changes.Select(change => change.TaskId).ToList(), cancellationToken))
            .Where(task => !task.IsDeleted)
            .ToDictionary(task => task.Id.Value);

        var changed = 0;
        try
        {
            foreach (var change in command.Changes)
            {
                if (!loaded.TryGetValue(change.TaskId, out var task)
                    || task.TransferStatus == change.NewStatus
                    || (change.OnlyIfIn is { Count: > 0 } allowed && !allowed.Contains(task.TransferStatus)))
                {
                    continue;
                }

                task.SetTransferStatus(change.NewStatus);
                tasks.Update(task);
                changed++;
            }
        }
        catch (DomainException exception)
        {
            return Result.Fail<int>(BusinessRuleError.FromException(exception));
        }

        return Result.Ok(changed);
    }
}
