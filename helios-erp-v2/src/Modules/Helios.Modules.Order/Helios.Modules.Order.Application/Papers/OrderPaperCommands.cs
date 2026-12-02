using System.Globalization;
using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Carriers;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Papers.MaterialSlips;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.Papers;

/// <summary>
/// Erzeugt ein Auftragspapier als PDF (Entwurf Auftrag 5.9, 6.3: <c>BuildOrderPaper(TaskId,
/// OrderPaperKind, MarkPrinted)</c>). Ohne <paramref name="MarkPrinted"/> ist es eine Vorschau ohne
/// Wirkung (Original <c>@IsPreview</c>) und verlangt das Leserecht. Mit <paramref name="MarkPrinted"/>
/// vermerkt der Server den Druck wie das Original (N-13), was das Änderungsrecht verlangt:
/// Auftragsschein: disponierte Etappe → 26; Rüstschein: gedruckte Materialpositionen (Verkauf und
/// Miete ohne Lagermiete) → 20; Lieferschein: gedruckte Materialpositionen und die Etappe → 22
/// (Status steigen nur, Entwurf 3.9; Entwurf Materialschein V-01, V-02).
/// </summary>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="TaskId">Die Etappe; Pflicht für die Papiere je Etappe, bei der Auftragsbestätigung ohne Bedeutung.</param>
/// <param name="Kind">Das Papier.</param>
/// <param name="MarkPrinted">Den Druck vermerken (Status setzen).</param>
public sealed record BuildOrderPaper(Guid OrderId, Guid? TaskId, OrderPaperKind Kind, bool MarkPrinted = false) : ICommand<OrderPaperPdf>;

public sealed class BuildOrderPaperValidator : AbstractValidator<BuildOrderPaper>
{
    public BuildOrderPaperValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.Kind).IsInEnum().WithMessage("Dieses Papier gibt es nicht.");
        RuleFor(command => command.TaskId)
            .Must(taskId => taskId is { } id && id != Guid.Empty)
            .When(command => OrderPaperKinds.IsTaskPaper(command.Kind))
            .WithMessage("Bitte eine Bestellung (Etappe) wählen.");
    }
}

public sealed class BuildOrderPaperHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderPaperBuilder builder,
    ICurrentUser currentUser)
    : ICommandHandler<BuildOrderPaper, OrderPaperPdf>
{
    public async Task<Result<OrderPaperPdf>> Handle(BuildOrderPaper command, CancellationToken cancellationToken)
    {
        var permission = OrderExtrasSupport.EnsurePermission(currentUser, command.MarkPrinted ? OrderPermissions.Edit : OrderPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var loaded = await OrderExtrasSupport.LoadReadableAsync(orders, currentUser, command.OrderId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<OrderPaperPdf>(loaded.Errors);
        }

        var order = loaded.Value;
        OrderTask? task = null;
        if (OrderPaperKinds.IsTaskPaper(command.Kind))
        {
            var taskId = command.TaskId ?? Guid.Empty;
            task = await tasks.GetByIdAsync(OrderTaskId.From(taskId), cancellationToken);
            if (task is null || task.IsDeleted || task.OrderId != order.Id)
            {
                return Result.Fail<OrderPaperPdf>(OrderExtrasSupport.TaskNotFound(taskId));
            }
        }

        var built = await builder.BuildAsync(order, task, command.Kind, cancellationToken);
        if (built.IsFailed)
        {
            return Result.Fail<OrderPaperPdf>(built.Errors);
        }

        var (pdf, source) = built.Value;
        if (!command.MarkPrinted || task is null)
        {
            return Result.Ok(pdf);
        }

        var statusBefore = task.Status;
        var notes = MarkPrinted(command.Kind, task, source, positions);
        if (task.Status != statusBefore)
        {
            tasks.Update(task);
        }

        return Result.Ok(pdf with { Warnings = [.. pdf.Warnings, .. notes] });
    }

    /// <summary>Setzt die Status nach dem Druck und beschreibt, was geändert wurde.</summary>
    internal static List<string> MarkPrinted(OrderPaperKind kind, OrderTask task, OrderPaperSource source, IOrderPositionRepository positions)
    {
        var notes = new List<string>();
        if (OrderPaperKinds.PositionStatusAfterPrint(kind) is { } positionStatus)
        {
            var changed = 0;
            // V-02 (berichtigt N-03): nur die Positionen, die der Schein druckt; Lagermiete und
            // Zeilen ohne Liefermenge bleiben unberührt.
            foreach (var position in MaterialSlipFactory.PrintedPositions(source))
            {
                var before = position.Status;
                position.RaiseStatus(positionStatus);
                if (position.Status != before)
                {
                    positions.Update(position);
                    changed++;
                }
            }

            if (changed > 0)
            {
                notes.Add(string.Create(CultureInfo.InvariantCulture, $"Als gedruckt vermerkt: {changed} Position(en) mit Status {positionStatus}."));
            }
        }

        if (OrderPaperKinds.TaskStatusAfterPrint(kind) is { } taskStatus)
        {
            if (kind == OrderPaperKind.OrderSlip && task.Status < OrderStatusRules.Dispatched)
            {
                notes.Add("Die Bestellung ist nicht disponiert; ihr Status bleibt.");
                return notes;
            }

            var before = task.Status;
            task.RaiseStatus(taskStatus);
            if (task.Status != before)
            {
                notes.Add(string.Create(CultureInfo.InvariantCulture, $"Als gedruckt vermerkt: Bestellung {task.Number} mit Status {task.Status}."));
            }
        }

        return notes;
    }
}
