using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Rental.Transfers;

/// <summary>
/// Schritt 1 (Entwurf Mietkonto 5, R-63): plant den Transfer, ohne fremden Schreibaufruf. Berichtigt F-13:
/// anderer Bereich, gesperrtes oder nicht offenes Ziel und Ziel = Quelle werden mit Meldung abgelehnt (Original:
/// «0 Artikel …» bzw. Transfer in ein abgeschlossenes Dossier); ein Quellauftrag ohne offene Mietposition
/// erhält keinen neuen Auftrag; nur offene Positionen ziehen um (Original: auch zurückgegebene).
/// </summary>
/// <remarks>
/// Ein nicht abgeschlossener Transfer derselben Quelle (V S-3): Besteht der neue Auftrag eines nicht erledigten
/// Schritts im Ziel-Dossier (gelesen aus dem Auftrag, nicht aus dem Zustand des Schritts) oder ist der Transfer
/// «in Arbeit» (<see cref="RentTransferRules.RunningGrace"/>), liefert der Befehl beim selben Ziel dessen Id (die
/// Oberfläche setzt ihn fort) und lehnt ein anderes Ziel ab. Sonst (kein neuer Auftrag angelegt, oder er ist
/// inzwischen gelöscht) wird er ersetzt (Soft Delete) und mit dem heutigen Stand neu geplant, auch beim selben
/// Ziel. Je Quellauftrag zieht ein Schritt höchstens <see cref="RentTransferRules.MaxPositionsPerOrder"/>
/// Positionen um (Grenze von <c>TransferRentalOrder</c>). Rechte: Ausführen und Ansehen der Maske, dazu Auftrag
/// und Dossier ändern (die Antwort zeigt den Stand des Transfers).
/// </remarks>
public sealed class TransferRentItemsHandler(
    IRentTransferRepository transfers,
    IRentAccountRepository accounts,
    IRentAccountLineRepository lines,
    IRentTransferReadStore store,
    IRentOrderDirectory orders,
    IRentDossierDirectory dossiers,
    IWarehouseNames names,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<TransferRentItems, Guid>
{
    public async Task<Result<Guid>> Handle(TransferRentItems command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = RentTransferRules.EnsureRunPermissions(currentUser);
        if (access.IsFailed)
        {
            return Result.Fail<Guid>(access.Errors);
        }

        if (command.SourceDossierId == command.TargetDossierId)
        {
            return Result.Fail<Guid>(RentalErrors.TransferSameDossier());
        }

        var ports = RentTransferRules.EnsurePorts(names, orders, dossiers);
        if (ports.IsFailed)
        {
            return Result.Fail<Guid>(ports.Errors);
        }

        // (a) Lesen: Dossiers (Bereich, offen, gesperrt).
        var found = await names.GetDossiersAsync([command.SourceDossierId, command.TargetDossierId], cancellationToken);
        var source = found.FirstOrDefault(dossier => dossier.Id == command.SourceDossierId && !dossier.IsDeleted);
        if (source is null)
        {
            return Result.Fail<Guid>(RentTransferRules.SourceNotFound());
        }

        var target = found.FirstOrDefault(dossier => dossier.Id == command.TargetDossierId && !dossier.IsDeleted);
        if (target is null)
        {
            return Result.Fail<Guid>(RentTransferRules.TargetNotFound());
        }

        if (source.DepartmentId != target.DepartmentId)
        {
            return Result.Fail<Guid>(RentalErrors.TransferDepartmentMismatch());
        }

        if (RentTransferRules.IsLockedTarget(target))
        {
            return Result.Fail<Guid>(RentalErrors.TransferTargetLocked());
        }

        var unfinished = await ResolveUnfinishedAsync(source.Id, target.Id, cancellationToken);
        if (unfinished.IsFailed || unfinished.Value is not null)
        {
            return unfinished.IsFailed ? Result.Fail<Guid>(unfinished.Errors) : Result.Ok(unfinished.Value!.Value);
        }

        var candidates = await OpenLinesAsync(source.Id, cancellationToken);
        if (candidates.Count == 0)
        {
            return Result.Fail<Guid>(RentalErrors.TransferNothingOpen());
        }

        var byOrder = candidates
            .GroupBy(line => line.OrderId)
            .OrderBy(group => group.Min(line => line.OrderNumber))
            .ThenBy(group => group.Key)
            .ToList();
        foreach (var group in byOrder)
        {
            var count = group.Select(line => line.PositionId).Distinct().Count();
            if (count > RentTransferRules.MaxPositionsPerOrder)
            {
                return Result.Fail<Guid>(RentTransferRules.TooManyPositions(group.First().OrderNumber, count));
            }
        }

        // R-67: die Checkliste des Quellauftrags (bevorzugt seine Verknüpfung mit der Quelle).
        var checklists = await dossiers.GetOrderChecklistsAsync([.. byOrder.Select(group => group.Key)], cancellationToken);
        var checklistOf = checklists
            .Where(row => row.ChecklistId is not null)
            .GroupBy(row => row.OrderId)
            .ToDictionary(
                group => group.Key,
                group => (group.FirstOrDefault(row => row.DossierId == source.Id) ?? group.First()).ChecklistId);

        var steps = byOrder
            .Select(group => new RentTransferStepPlan(
                group.Key,
                Guid.CreateVersion7(),
                [.. group.Select(line => line.Id)],
                [.. group.Select(line => line.PositionId!.Value).Distinct()],
                checklistOf.GetValueOrDefault(group.Key)))
            .ToList();

        // (c) Eigene Änderungen: nur der Plan.
        try
        {
            var transfer = RentTransfer.Plan(source.Id, target.Id, steps);
            await transfers.AddAsync(transfer, cancellationToken);
            return Result.Ok(transfer.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(RentalErrors.FromException(exception));
        }
    }

    /// <summary>
    /// Offene, übertragbare Positionen der Aufträge der Quelle (R-63): Konto «Miete», Auftragsposition
    /// vorhanden, nicht gelöscht und im selben Auftrag (sonst schlüge <c>TransferRentalOrder</c> fehl).
    /// </summary>
    private async Task<List<RentAccountLine>> OpenLinesAsync(Guid sourceDossierId, CancellationToken cancellationToken)
    {
        var orderIds = await orders.ListOrderIdsOfDossierAsync(sourceDossierId, cancellationToken);
        if (orderIds.Count == 0)
        {
            return [];
        }

        var candidates = (await lines.ListByOrdersAsync(orderIds, openOnly: true, cancellationToken))
            .Where(RentTransferRules.IsTransferable)
            .ToList();
        if (candidates.Count == 0)
        {
            return candidates;
        }

        var rentAccounts = (await accounts.ListAsync([.. candidates.Select(line => line.AccountId).Distinct()], cancellationToken))
            .Where(account => account.Kind == RentAccountKind.Rent)
            .Select(account => account.Id)
            .ToHashSet();
        candidates = [.. candidates.Where(line => rentAccounts.Contains(line.AccountId))];
        if (candidates.Count == 0)
        {
            return candidates;
        }

        var positions = (await orders.GetPositionsAsync([.. candidates.Select(line => line.PositionId!.Value).Distinct()], cancellationToken))
            .Where(position => !position.IsDeleted)
            .GroupBy(position => position.PositionId)
            .ToDictionary(group => group.Key, group => group.First().OrderId);
        return [.. candidates.Where(line => positions.TryGetValue(line.PositionId!.Value, out var orderId) && orderId == line.OrderId)];
    }

    /// <summary>
    /// Ein nicht abgeschlossener Transfer derselben Quelle: dessen Id, Ablehnung oder ersetzt (<c>null</c>). Ob ein
    /// neuer Auftrag besteht, liest der Befehl aus dem Auftrag (eine Abfrage je Ziel-Dossier, nur lesend, vor
    /// jeder eigenen Änderung des Plans): Der verschachtelte Befehl des Auftrags speichert den neuen Auftrag auch
    /// dann, wenn die Speicherung von «Fortsetzen» danach scheitert (der Schritt bleibt «Open»), und ein neuer
    /// Auftrag kann inzwischen gelöscht sein (der Schritt bleibt «OrderCreated»).
    /// </summary>
    private async Task<Result<Guid?>> ResolveUnfinishedAsync(Guid sourceDossierId, Guid targetDossierId, CancellationToken cancellationToken)
    {
        var ordersOfTarget = new Dictionary<Guid, HashSet<Guid>>();
        foreach (var id in await store.ListUnfinishedTransferIdsAsync(sourceDossierId, cancellationToken))
        {
            var existing = await transfers.GetWithStepsAsync(RentTransferId.From(id), cancellationToken);
            if (existing is null || existing.IsDeleted || existing.State == RentTransferState.Completed)
            {
                continue;
            }

            if (!ordersOfTarget.TryGetValue(existing.TargetDossierId, out var live))
            {
                live = [.. await orders.ListOrderIdsOfDossierAsync(existing.TargetDossierId, cancellationToken)];
                ordersOfTarget[existing.TargetDossierId] = live;
            }

            var hasOpenOrder = existing.Steps.Any(step => step.State != RentTransferStepState.Done && live.Contains(step.NewOrderId));
            if (!hasOpenOrder && !RentTransferRules.IsRunning(existing, clock.UtcNow))
            {
                // Kein neuer Auftrag offen (nie angelegt oder inzwischen gelöscht) und nicht in Arbeit: ersetzt und
                // mit dem heutigen Stand neu geplant, auch beim selben Ziel; erledigte Schritte bleiben gültig.
                transfers.Remove(existing);
                continue;
            }

            if (existing.TargetDossierId == targetDossierId)
            {
                return Result.Ok<Guid?>(existing.Id.Value);
            }

            var other = (await names.GetDossiersAsync([existing.TargetDossierId], cancellationToken))
                .FirstOrDefault(dossier => dossier.Id == existing.TargetDossierId);
            return Result.Fail<Guid?>(RentTransferRules.Unfinished(other?.Number));
        }

        return Result.Ok<Guid?>(null);
    }
}

/// <summary>
/// Schritte 2a bis 2c (Entwurf Mietkonto 5, R-64 bis R-68): genau ein Quellauftrag je Aufruf. Reihenfolge
/// nach V S-1: (a) lesen, (b) fremd schreiben (<c>TransferRentalOrder</c>, <c>EnsureDossierOrderLink</c>,
/// beide wiederholbar), (c) eigene Änderungen (Positionen umhängen, Schritt erledigt, am Ende «Completed» mit
/// Meldung). Vor (b) liegen keine eigenen Änderungen offen.
/// </summary>
/// <remarks>
/// Abweichung von Entwurf 5: Scheitert 2a oder 2b, speichert der Befehl die Unterbrechung über
/// <see cref="IRentTransferProtocol"/> (nur das Lager) und meldet den Fehler des fremden Befehls, statt Erfolg
/// mit «Interrupted». Ein Erfolg liesse die Klammer auch die liegengebliebenen Änderungen des gescheiterten
/// fremden Befehls speichern (z. B. ein halb angelegter Auftrag nach einer Regelverletzung). Die Oberfläche
/// liest danach den Stand (<c>GetRentTransfer</c>) und bietet «Fortsetzen». Ist im Quellauftrag von den
/// geplanten Positionen keine mehr offen und besteht der neue Auftrag noch nicht, gilt der Entwurf: Erfolg mit
/// «Interrupted» und Grund (nur dieser Weg meldet Erfolg mit «Interrupted»; ein neuer «Transfer» plant neu).
/// Besteht der neue Auftrag schon (2a lief, die Speicherung danach scheiterte), wird der Schritt nachgeholt.
/// Positionen, deren Auftragsposition umgezogen ist, folgen ihr, auch wenn sie nicht im Plan standen;
/// geschlossene Positionen derselben Auftragsposition folgen ihr ebenfalls, wie im Original
/// (<see cref="RentAccountLine.FollowMovedPosition"/>), zählen aber nicht als umgezogen.
/// </remarks>
public sealed class ResumeRentTransferHandler(
    IRentTransferRepository transfers,
    IRentAccountLineRepository lines,
    IRentOrderDirectory orders,
    IRentDossierDirectory dossiers,
    IWarehouseNames names,
    IRentTransferProtocol protocol,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<ResumeRentTransfer, RentTransferDto>
{
    public async Task<Result<RentTransferDto>> Handle(ResumeRentTransfer command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = RentTransferRules.EnsureRunPermissions(currentUser);
        if (access.IsFailed)
        {
            return Result.Fail<RentTransferDto>(access.Errors);
        }

        var ports = RentTransferRules.EnsurePorts(names, orders, dossiers);
        if (ports.IsFailed)
        {
            return Result.Fail<RentTransferDto>(ports.Errors);
        }

        var transfer = await transfers.GetWithStepsAsync(RentTransferId.From(command.TransferId), cancellationToken);
        if (transfer is null || transfer.IsDeleted)
        {
            return Result.Fail<RentTransferDto>(RentalErrors.TransferNotFound(command.TransferId));
        }

        if (transfer.State == RentTransferState.Completed)
        {
            return Result.Ok(RentTransferRules.ToDto(transfer));
        }

        var step = transfer.NextOpenStep;
        if (step is null)
        {
            return await CompleteAsync(transfer, cancellationToken);
        }

        var stepCount = transfer.Steps.Count;
        var wasOpen = step.State == RentTransferStepState.Open;
        var wasLinked = step.State == RentTransferStepState.Linked;

        // (a) Lesen: die offenen Positionen des Quellauftrags.
        var open = await lines.ListByOrdersAsync([step.SourceOrderId], openOnly: true, cancellationToken);
        IReadOnlyList<Guid> positionIds = step.PositionIds;
        if (wasOpen)
        {
            var planned = step.LineIds.ToHashSet();
            positionIds = [.. open.Where(line => planned.Contains(line.Id) && RentTransferRules.IsTransferable(line)).Select(line => line.PositionId!.Value).Distinct()];
            if (positionIds.Count == 0)
            {
                // Lief 2a schon (der neue Auftrag besteht, die Speicherung danach scheiterte), wird der Schritt
                // nachgeholt: 2a liefert dann nur die Zuordnung. Sonst unterbrochen ohne fremden Aufruf.
                var ordersOfTarget = await orders.ListOrderIdsOfDossierAsync(transfer.TargetDossierId, cancellationToken);
                if (!ordersOfTarget.Contains(step.NewOrderId))
                {
                    return Stop(transfer, step, RentTransferRules.NothingLeft(step.Sequence, stepCount).Message);
                }

                positionIds = step.PositionIds;
            }
        }

        // (b) Fremd 2a: neuer Auftrag (wiederholbar über NewOrderId; liefert dann die Zuordnung).
        var created = await orders.TransferOrderAsync(
            new RentOrderTransferRequest(step.NewOrderId, step.SourceOrderId, transfer.TargetDossierId, positionIds),
            cancellationToken);
        if (created.IsFailed)
        {
            return await InterruptAsync(transfer, step, null, RentTransferRules.StepFailure(step.Sequence, stepCount, created.Errors), created.Errors, cancellationToken);
        }

        // (b) Fremd 2b: Verknüpfung mit Checkliste im Ziel (R-67, wiederholbar).
        if (!wasLinked)
        {
            var link = await dossiers.EnsureOrderLinkAsync(transfer.TargetDossierId, step.NewOrderId, step.ChecklistId, cancellationToken);
            if (link.IsFailed)
            {
                return await InterruptAsync(transfer, step, created.Value.NewOrderNumber, RentTransferRules.StepFailure(step.Sequence, stepCount, link.Errors), link.Errors, cancellationToken);
            }
        }

        // (a) Lesen nach den fremden Aufrufen (eigene Änderungen liegen noch keine offen).
        var moves = created.Value.Moves
            .GroupBy(move => move.SourcePositionId)
            .ToDictionary(group => group.Key, group => group.First());
        var taskIds = moves.Values.Select(move => move.NewTaskId).Distinct().ToList();
        var tasks = taskIds.Count == 0
            ? new Dictionary<Guid, RentTaskReference>()
            : (await orders.GetTaskReferencesAsync(taskIds, cancellationToken)).GroupBy(task => task.TaskId).ToDictionary(group => group.Key, group => group.First());
        var dossierById = (await names.GetDossiersAsync([transfer.SourceDossierId, transfer.TargetDossierId], cancellationToken))
            .GroupBy(dossier => dossier.Id)
            .ToDictionary(group => group.Key, group => group.First());
        var target = dossierById.GetValueOrDefault(transfer.TargetDossierId);
        var source = dossierById.GetValueOrDefault(transfer.SourceDossierId);

        // Geschlossene Positionen auf umgezogenen Auftragspositionen (R-66, Original hängt alle um).
        var closed = moves.Count == 0
            ? []
            : (await lines.ListByOrdersAsync([step.SourceOrderId], openOnly: false, cancellationToken))
                .Where(line => line.IsClosed && line.PositionId is { } positionId && moves.ContainsKey(positionId))
                .ToList();

        // (c) Eigene Änderungen.
        try
        {
            transfer.Resume();
            transfer.MarkOrderCreated(step.SourceOrderId, created.Value.NewOrderNumber);
            if (!wasLinked)
            {
                transfer.MarkLinked(step.SourceOrderId);
            }

            var now = clock.UtcNow;
            var moved = 0;
            foreach (var line in open)
            {
                if (line.PositionId is not { } positionId || !moves.TryGetValue(positionId, out var move))
                {
                    continue;
                }

                line.MoveToOrder(Reference(line, move, created.Value, transfer.TargetDossierId, target, tasks, clock.Today), now);
                lines.Update(line);
                moved++;
            }

            foreach (var line in closed)
            {
                var move = moves[line.PositionId!.Value];
                line.FollowMovedPosition(Reference(line, move, created.Value, transfer.TargetDossierId, target, tasks, clock.Today), now);
                lines.Update(line);
            }

            transfer.MarkDone(step.SourceOrderId, moved);
            if (transfer.NextOpenStep is null)
            {
                transfer.Complete(RentTransferRules.CompletedMessage(transfer.MovedCount, source?.Number, target?.Number));
            }

            transfers.Update(transfer);
            return Result.Ok(RentTransferRules.ToDto(transfer));
        }
        catch (DomainException exception)
        {
            return Result.Fail<RentTransferDto>(RentalErrors.FromException(exception));
        }
    }

    /// <summary>
    /// R-66: neuer Auftrag, Etappe und Position mit den Anzeigekopien des neuen Auftrags; fehlt die Kopie der
    /// Etappe, gelten Ziel-Dossier (Bereich, Sparte), heute und die bisherige Dispositionsabteilung.
    /// </summary>
    internal static RentLineReference Reference(
        RentAccountLine line,
        RentPositionMove move,
        RentOrderTransfer created,
        Guid targetDossierId,
        WarehouseDossier? target,
        IReadOnlyDictionary<Guid, RentTaskReference> tasks,
        DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(move);
        ArgumentNullException.ThrowIfNull(created);
        ArgumentNullException.ThrowIfNull(tasks);
        tasks.TryGetValue(move.NewTaskId, out var task);
        var department = task is { DepartmentId: var taskDepartment } && taskDepartment != Guid.Empty
            ? taskDepartment
            : target?.DepartmentId ?? line.DepartmentId;
        return new RentLineReference(
            created.NewOrderId,
            move.NewTaskId,
            move.NewPositionId,
            created.NewOrderNumber,
            task?.OrderDate ?? today,
            task?.TaskNumber ?? move.NewTaskNumber,
            targetDossierId,
            target?.Number,
            department,
            task is null ? target?.BranchId ?? line.BranchId : task.BranchId,
            task is null ? line.SchedulingDepartmentId : task.SchedulingDepartmentId,
            false);
    }

    /// <summary>Alle Schritte erledigt, aber noch nicht abgeschlossen: Meldung setzen (R-68).</summary>
    private async Task<Result<RentTransferDto>> CompleteAsync(RentTransfer transfer, CancellationToken cancellationToken)
    {
        var found = await names.GetDossiersAsync([transfer.SourceDossierId, transfer.TargetDossierId], cancellationToken);
        var source = found.FirstOrDefault(dossier => dossier.Id == transfer.SourceDossierId);
        var target = found.FirstOrDefault(dossier => dossier.Id == transfer.TargetDossierId);
        try
        {
            transfer.Resume();
            transfer.Complete(RentTransferRules.CompletedMessage(transfer.MovedCount, source?.Number, target?.Number));
            transfers.Update(transfer);
            return Result.Ok(RentTransferRules.ToDto(transfer));
        }
        catch (DomainException exception)
        {
            return Result.Fail<RentTransferDto>(RentalErrors.FromException(exception));
        }
    }

    /// <summary>Unterbrechung ohne fremden Aufruf: Erfolg mit «Interrupted»; die Klammer speichert.</summary>
    private Result<RentTransferDto> Stop(RentTransfer transfer, RentTransferStep step, string reason)
    {
        try
        {
            transfer.Resume();
            transfer.Interrupt(step.SourceOrderId, reason);
            transfers.Update(transfer);
            return Result.Ok(RentTransferRules.ToDto(transfer));
        }
        catch (DomainException exception)
        {
            return Result.Fail<RentTransferDto>(RentalErrors.FromException(exception));
        }
    }

    /// <summary>
    /// Ein fremder Schritt ist gescheitert: Unterbrechung (mit der Nummer des neuen Auftrags, wenn er besteht)
    /// nur im Lager speichern und den fremden Fehler melden, damit die Klammer nichts weiter speichert.
    /// </summary>
    private async Task<Result<RentTransferDto>> InterruptAsync(
        RentTransfer transfer,
        RentTransferStep step,
        int? newOrderNumber,
        string reason,
        IReadOnlyList<IError> errors,
        CancellationToken cancellationToken)
    {
        try
        {
            transfer.Resume();
            if (newOrderNumber is { } number)
            {
                transfer.MarkOrderCreated(step.SourceOrderId, number);
            }

            transfer.Interrupt(step.SourceOrderId, reason);
            transfers.Update(transfer);
        }
        catch (DomainException exception)
        {
            return Result.Fail<RentTransferDto>(RentalErrors.FromException(exception));
        }

        await protocol.SaveAsync(cancellationToken);
        return Result.Fail<RentTransferDto>(errors);
    }
}
