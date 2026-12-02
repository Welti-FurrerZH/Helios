using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Rental;

/// <summary>
/// Gespeicherter Plan eines Transfers von Mietartikeln zwischen zwei Dossiers (Tabellen
/// <c>warehouse.rent_transfers</c>, <c>warehouse.rent_transfer_steps</c>; neu; Entwurf Mietkonto 3.5, 5,
/// R-63 bis R-68). Der Transfer schreibt in Auftrag und Dossier; der Plan macht ihn Schritt für Schritt
/// fortsetzbar (V S-1, S-3, S-6).
/// </summary>
public sealed class RentTransfer : AuditableEntity<RentTransferId>
{
    private readonly List<RentTransferStep> _steps = [];

    private RentTransfer(RentTransferId id)
        : base(id)
    {
    }

    private RentTransfer()
    {
    }

    public Guid SourceDossierId { get; private set; }

    public Guid TargetDossierId { get; private set; }

    public RentTransferState State { get; private set; }

    /// <summary>Anzahl umgezogener Positionen (R-68).</summary>
    public int MovedCount { get; private set; }

    /// <summary>Meldung am Ende bzw. Grund der Unterbrechung.</summary>
    public string Message { get; private set; } = string.Empty;

    /// <summary>Zähler der Änderungen (wechselt die Versionsmarke auch bei Änderungen nur an Schritten).</summary>
    public int Revision { get; private set; }

    /// <summary>Die Schritte nach ihrer Reihenfolge.</summary>
    public IReadOnlyList<RentTransferStep> Steps => _steps.OrderBy(s => s.Sequence).ToList();

    /// <summary>Der nächste nicht erledigte Schritt, sonst <c>null</c>.</summary>
    public RentTransferStep? NextOpenStep => _steps.Where(s => s.State != RentTransferStepState.Done).MinBy(s => s.Sequence);

    /// <summary>Plant den Transfer (R-63): Ziel ≠ Quelle, mindestens eine offene Position.</summary>
    /// <param name="sourceDossierId">Quell-Dossier.</param>
    /// <param name="targetDossierId">Ziel-Dossier.</param>
    /// <param name="steps">Je Quellauftrag ein Schritt mit der vorab vergebenen Id des neuen Auftrags.</param>
    public static RentTransfer Plan(Guid sourceDossierId, Guid targetDossierId, IReadOnlyList<RentTransferStepPlan> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        var source = RentalValues.RequiredId(sourceDossierId, "source_dossier", "Das Quell-Dossier");
        var target = RentalValues.RequiredId(targetDossierId, "target_dossier", "Das Ziel-Dossier");
        if (source == target)
        {
            throw new BusinessRuleViolationException(RentalRules.TransferSameDossier, "Ziel und Quelle sind dasselbe Dossier.");
        }

        var usable = steps.Where(step => step is not null && step.LineIds is { Count: > 0 }).ToList();
        if (usable.Count == 0)
        {
            throw new BusinessRuleViolationException(RentalRules.TransferNothingOpen, "Im Quell-Dossier gibt es keine offene Mietposition.");
        }

        if (usable.Select(step => step.SourceOrderId).Distinct().Count() != usable.Count)
        {
            throw new ArgumentException("Je Quellauftrag gibt es genau einen Schritt.", nameof(steps));
        }

        var transfer = new RentTransfer(RentTransferId.New())
        {
            SourceDossierId = source,
            TargetDossierId = target,
            State = RentTransferState.Pending,
        };
        var sequence = 0;
        foreach (var step in usable)
        {
            transfer._steps.Add(RentTransferStep.Create(transfer.Id, ++sequence, step));
        }

        return transfer;
    }

    /// <summary>Schritt 2a: Der neue Auftrag besteht.</summary>
    public void MarkOrderCreated(Guid sourceOrderId, int newOrderNumber)
    {
        var step = PendingStep(sourceOrderId);
        step.OrderCreated(newOrderNumber);
        Revision++;
    }

    /// <summary>Schritt 2b: Der neue Auftrag hängt mit Checkliste im Ziel-Dossier (R-67).</summary>
    public void MarkLinked(Guid sourceOrderId)
    {
        var step = PendingStep(sourceOrderId);
        step.Linked();
        Revision++;
    }

    /// <summary>Schritt 2c: Die Positionen sind umgehängt.</summary>
    /// <param name="sourceOrderId">Quellauftrag des Schritts.</param>
    /// <param name="movedCount">Anzahl umgezogener Positionen.</param>
    public void MarkDone(Guid sourceOrderId, int movedCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(movedCount);
        var step = PendingStep(sourceOrderId);
        if (step.State == RentTransferStepState.Done)
        {
            return;
        }

        step.Done(movedCount);
        MovedCount += movedCount;
        Revision++;
    }

    /// <summary>Ein Schritt ist gescheitert: der Transfer ist «unterbrochen» mit Grund (R-68).</summary>
    public void Interrupt(Guid sourceOrderId, string error)
    {
        var step = PendingStep(sourceOrderId);
        var reason = RentalValues.Truncate(error, RentalValues.MessageMaxLength);
        step.Fail(reason);
        State = RentTransferState.Interrupted;
        Message = reason;
        Revision++;
    }

    /// <summary>«Fortsetzen»: ein unterbrochener Transfer läuft mit den offenen Schritten weiter.</summary>
    public void Resume()
    {
        if (State == RentTransferState.Completed)
        {
            throw new BusinessRuleViolationException(RentalRules.TransferState, "Der Transfer ist abgeschlossen.");
        }

        if (State == RentTransferState.Pending)
        {
            return;
        }

        State = RentTransferState.Pending;
        Message = string.Empty;
        foreach (var step in _steps)
        {
            step.ClearError();
        }

        Revision++;
    }

    /// <summary>Schliesst den Transfer mit der Meldung ab, wenn alle Schritte erledigt sind (R-68).</summary>
    public void Complete(string message)
    {
        if (State == RentTransferState.Completed)
        {
            return;
        }

        if (State != RentTransferState.Pending || NextOpenStep is not null)
        {
            throw new BusinessRuleViolationException(RentalRules.TransferState, "Der Transfer hat noch offene Schritte.");
        }

        State = RentTransferState.Completed;
        Message = RentalValues.Truncate(message, RentalValues.MessageMaxLength);
        Revision++;
    }

    private RentTransferStep PendingStep(Guid sourceOrderId)
    {
        if (State != RentTransferState.Pending)
        {
            throw new BusinessRuleViolationException(RentalRules.TransferState, "Der Transfer ist nicht in Arbeit.");
        }

        return _steps.Find(s => s.SourceOrderId == sourceOrderId)
            ?? throw new BusinessRuleViolationException(RentalRules.TransferState, "Der Quellauftrag gehört nicht zu diesem Transfer.");
    }
}

/// <summary>Ein Schritt (je Quellauftrag) eines Transfers (Entwurf 3.5, 5).</summary>
public sealed class RentTransferStep : AuditableEntity<RentTransferStepId>
{
    private RentTransferStep(RentTransferStepId id)
        : base(id)
    {
    }

    private RentTransferStep()
    {
    }

    public RentTransferId TransferId { get; private set; }

    /// <summary>Reihenfolge im Transfer, ab 1.</summary>
    public int Sequence { get; private set; }

    public Guid SourceOrderId { get; private set; }

    /// <summary>Id des neuen Auftrags, vor dem ersten fremden Aufruf vergeben.</summary>
    public Guid NewOrderId { get; private set; }

    public int? NewOrderNumber { get; private set; }

    /// <summary>Die umzuziehenden Positionen des Mietkontos.</summary>
    public IReadOnlyList<RentAccountLineId> LineIds { get; private set; } = [];

    /// <summary>Die zu kopierenden Auftragspositionen.</summary>
    public IReadOnlyList<Guid> PositionIds { get; private set; } = [];

    /// <summary>Checkliste des Quellauftrags im Quell-Dossier (R-67).</summary>
    public Guid? ChecklistId { get; private set; }

    public RentTransferStepState State { get; private set; }

    public string? Error { get; private set; }

    public int MovedCount { get; private set; }

    internal static RentTransferStep Create(RentTransferId transferId, int sequence, RentTransferStepPlan plan) =>
        new(RentTransferStepId.New())
        {
            TransferId = transferId,
            Sequence = sequence,
            SourceOrderId = RentalValues.RequiredId(plan.SourceOrderId, "source_order", "Der Quellauftrag"),
            NewOrderId = RentalValues.RequiredId(plan.NewOrderId, "new_order", "Der neue Auftrag"),
            LineIds = plan.LineIds.Where(id => !id.IsEmpty).Distinct().ToList(),
            PositionIds = (plan.PositionIds ?? []).Where(id => id != Guid.Empty).Distinct().ToList(),
            ChecklistId = RentalValues.OptionalId(plan.ChecklistId),
            State = RentTransferStepState.Open,
        };

    internal void OrderCreated(int newOrderNumber)
    {
        if (State == RentTransferStepState.Done)
        {
            throw new BusinessRuleViolationException(RentalRules.TransferState, "Der Schritt ist erledigt.");
        }

        NewOrderNumber = newOrderNumber;
        if (State == RentTransferStepState.Open)
        {
            State = RentTransferStepState.OrderCreated;
        }
    }

    internal void Linked()
    {
        if (State is RentTransferStepState.Open or RentTransferStepState.Done)
        {
            throw new BusinessRuleViolationException(RentalRules.TransferState, "Der neue Auftrag besteht noch nicht oder der Schritt ist erledigt.");
        }

        State = RentTransferStepState.Linked;
    }

    internal void Done(int movedCount)
    {
        if (State == RentTransferStepState.Done)
        {
            return;
        }

        if (State != RentTransferStepState.Linked)
        {
            throw new BusinessRuleViolationException(RentalRules.TransferState, "Der neue Auftrag hängt noch nicht im Ziel-Dossier.");
        }

        State = RentTransferStepState.Done;
        MovedCount = movedCount;
        Error = null;
    }

    internal void Fail(string error) => Error = error;

    internal void ClearError() => Error = null;
}

/// <summary>Plan eines Schritts (je Quellauftrag) eines Transfers (Entwurf 8.3).</summary>
/// <param name="SourceOrderId">Quellauftrag.</param>
/// <param name="NewOrderId">Vorab vergebene Id des neuen Auftrags.</param>
/// <param name="LineIds">Offene Positionen des Mietkontos in diesem Auftrag.</param>
/// <param name="PositionIds">Ihre Auftragspositionen.</param>
/// <param name="ChecklistId">Checkliste des Quellauftrags.</param>
public sealed record RentTransferStepPlan(
    Guid SourceOrderId,
    Guid NewOrderId,
    IReadOnlyList<RentAccountLineId> LineIds,
    IReadOnlyList<Guid> PositionIds,
    Guid? ChecklistId);
