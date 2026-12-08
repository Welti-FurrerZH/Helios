using System.Globalization;
using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Papers;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Domain.PaperLists;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.PaperLists;

/// <summary>
/// Sammeldruck der Maske «Materialschein drucken» (Entwurf Materialschein 5, V-01 bis V-04): ein PDF
/// mit dem Lieferschein jeder gewählten Etappe in der Reihenfolge von <paramref name="TaskIds"/>. Ohne
/// <paramref name="MarkPrinted"/> ist es die Vorschau ohne Wirkung (berichtigt F-Ms-04) und verlangt
/// <see cref="PaperListPermissions.DeliveryNotesView"/>; mit Vermerk steigen die gedruckten
/// Materialpositionen und die Etappen auf 22 (<see cref="PaperListPermissions.DeliveryNotesEdit"/>).
/// </summary>
/// <param name="TaskIds">Die angehakten Etappen, höchstens 100.</param>
/// <param name="MarkPrinted">Den Druck vermerken.</param>
public sealed record PrintDeliveryNotes(IReadOnlyList<Guid> TaskIds, bool MarkPrinted) : ICommand<OrderPaperPdf>;

/// <summary>
/// Sammeldruck der Maske «Auftragsscheine drucken»: ein PDF mit dem Auftragsschein jeder gewählten
/// Etappe. Mit <paramref name="MarkPrinted"/> steigen disponierte Etappen (ab 25) auf 26; nicht
/// disponierte bleiben (berichtigt F-Ms-05). Für Nicht-Administratoren mit eigenem Bereich druckt der
/// Server nur Etappen dieses Dispositionsbereichs (L-12); andere übergeht er mit Hinweis.
/// </summary>
/// <param name="TaskIds">Die angehakten Etappen, höchstens 100.</param>
/// <param name="MarkPrinted">Den Druck vermerken.</param>
public sealed record PrintOrderSlips(IReadOnlyList<Guid> TaskIds, bool MarkPrinted) : ICommand<OrderPaperPdf>;

public sealed class PrintDeliveryNotesValidator : AbstractValidator<PrintDeliveryNotes>
{
    public PrintDeliveryNotesValidator()
    {
        RuleFor(command => command.TaskIds).Custom((taskIds, context) =>
        {
            if (PaperBatchPrinter.Validate(taskIds) is { } message)
            {
                context.AddFailure(message);
            }
        });
    }
}

public sealed class PrintOrderSlipsValidator : AbstractValidator<PrintOrderSlips>
{
    public PrintOrderSlipsValidator()
    {
        RuleFor(command => command.TaskIds).Custom((taskIds, context) =>
        {
            if (PaperBatchPrinter.Validate(taskIds) is { } message)
            {
                context.AddFailure(message);
            }
        });
    }
}

public sealed class PrintDeliveryNotesHandler(
    IOrderPaperTaskStore store,
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderPaperBuilder builder,
    IPdfMerger merger,
    ICurrentUser currentUser)
    : ICommandHandler<PrintDeliveryNotes, OrderPaperPdf>
{
    public async Task<Result<OrderPaperPdf>> Handle(PrintDeliveryNotes command, CancellationToken cancellationToken)
    {
        var permission = PaperListSupport.EnsurePermission(
            currentUser,
            command.MarkPrinted ? PaperListPermissions.DeliveryNotesEdit : PaperListPermissions.DeliveryNotesView);
        if (permission.IsFailed)
        {
            return permission;
        }

        var printer = new PaperBatchPrinter(store, orders, tasks, positions, builder, merger);
        return await printer
            .PrintAsync(OrderPaperKind.DeliveryNote, command.TaskIds, command.MarkPrinted, onlyDepartmentId: null, cancellationToken)
            .ConfigureAwait(false);
    }
}

public sealed class PrintOrderSlipsHandler(
    IOrderPaperTaskStore store,
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderPaperBuilder builder,
    IPdfMerger merger,
    IPaperListUsers users,
    ICurrentUser currentUser)
    : ICommandHandler<PrintOrderSlips, OrderPaperPdf>
{
    public async Task<Result<OrderPaperPdf>> Handle(PrintOrderSlips command, CancellationToken cancellationToken)
    {
        var permission = PaperListSupport.EnsurePermission(
            currentUser,
            command.MarkPrinted ? PaperListPermissions.OrderSlipsEdit : PaperListPermissions.OrderSlipsView);
        if (permission.IsFailed)
        {
            return permission;
        }

        // L-12: Der feste Bereich gilt auch für den Druck, nicht nur für die Liste.
        var ownDepartmentId = await PaperListSupport.FixedDepartmentAsync(users, currentUser, cancellationToken).ConfigureAwait(false);
        var printer = new PaperBatchPrinter(store, orders, tasks, positions, builder, merger);
        return await printer
            .PrintAsync(OrderPaperKind.OrderSlip, command.TaskIds, command.MarkPrinted, ownDepartmentId, cancellationToken)
            .ConfigureAwait(false);
    }
}

/// <summary>
/// Ablauf «Drucken» für mehrere Etappen (Entwurf Materialschein 5, V-04): (a) Etappen und Aufträge
/// laden, (b) je Etappe das Papier erzeugen, (c) die PDF aneinanderhängen, (d) mit Vermerk die Status
/// setzen. Scheitert ein Papier, entsteht kein PDF und nichts ist vermerkt: Die Status ändern erst
/// nach dem letzten Schritt, der scheitern kann, und die Klammer speichert nur bei Erfolg, einmal.
/// </summary>
/// <remarks>
/// Jedes Papier ist ein eigenes PDF mit eigenem Logo: Die Zeit je Papier wächst mit der Zahl der
/// Bildpunkte des Logos im Drucklayout (gemessen rund 0,1 s je Million Bildpunkte, dazu 13 bis 15
/// Lesezugriffe). Dauert Schritt (b) länger als <see cref="BuildBudget"/>, endet der Befehl mit einer
/// Meldung statt mit dem Zeitlimit der Oberfläche (60 s).
/// </remarks>
internal sealed class PaperBatchPrinter(
    IOrderPaperTaskStore store,
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderPaperBuilder builder,
    IPdfMerger merger,
    TimeProvider? timeProvider = null)
{
    /// <summary>
    /// So lange dürfen die Papiere eines Drucks entstehen. Die Oberfläche wartet 60 s auf das PDF; der
    /// Rest bleibt für das letzte Papier, das Aneinanderhängen, den Vermerk und die Übertragung.
    /// </summary>
    public static readonly TimeSpan BuildBudget = TimeSpan.FromSeconds(45);

    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;

    /// <summary>Prüft die Auswahl; <c>null</c>, wenn sie gilt.</summary>
    public static string? Validate(IReadOnlyList<Guid>? taskIds)
    {
        if (taskIds is null || taskIds.Count == 0)
        {
            return PaperListSupport.NothingSelected;
        }

        if (taskIds.Count > PaperListLimits.MaxPrintTasks)
        {
            return PaperListSupport.TooManyPrintTasks;
        }

        if (taskIds.Any(taskId => taskId == Guid.Empty))
        {
            return PaperListSupport.TaskRequired;
        }

        return taskIds.Distinct().Count() == taskIds.Count ? null : PaperListSupport.TaskTwice;
    }

    /// <summary>Erzeugt das gemeinsame PDF und vermerkt auf Wunsch den Druck.</summary>
    /// <param name="kind">Das Papier je Etappe.</param>
    /// <param name="taskIds">Die Etappen in der Reihenfolge des PDF.</param>
    /// <param name="markPrinted">Den Druck vermerken.</param>
    /// <param name="onlyDepartmentId">L-12: nur Etappen dieses Dispositionsbereichs; <c>null</c> = alle.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    public async Task<Result<OrderPaperPdf>> PrintAsync(
        OrderPaperKind kind,
        IReadOnlyList<Guid> taskIds,
        bool markPrinted,
        Guid? onlyDepartmentId,
        CancellationToken cancellationToken)
    {
        // (a) Etappen (zum Ändern) und Aufträge (zum Lesen), je in einem Zugriff.
        var wanted = taskIds.Select(OrderTaskId.From).ToList();
        var tasksById = (await store.ListForUpdateAsync(wanted, cancellationToken).ConfigureAwait(false))
            .Where(task => !task.IsDeleted)
            .ToDictionary(task => task.Id.Value);
        var orderIds = tasksById.Values.Select(task => task.OrderId).Distinct().ToList();
        var ordersById = orderIds.Count == 0
            ? new Dictionary<Guid, OrderEntry>()
            : (await orders.ListByIdsAsync(orderIds, cancellationToken).ConfigureAwait(false))
                .Where(order => !order.IsDeleted)
                .ToDictionary(order => order.Id.Value);

        var warnings = new PaperWarningList();
        var selected = new List<(OrderEntry Order, OrderTask Task, string Label)>();
        var missing = 0;
        var foreign = 0;
        foreach (var taskId in taskIds)
        {
            if (!tasksById.TryGetValue(taskId, out var task) || !ordersById.TryGetValue(task.OrderId.Value, out var order))
            {
                missing++;
                continue;
            }

            if (onlyDepartmentId is { } departmentId && task.SchedulingDepartmentId != departmentId)
            {
                foreign++;
                continue;
            }

            // Die Kennung der Hinweise ist die der Liste: «…-M<n>» beim Lieferschein, «…-A<n>» beim Auftragsschein.
            selected.Add((order, task, PaperListSupport.Label(kind, order.Number, task.Number)));
        }

        if (missing > 0)
        {
            warnings.AddGeneral(PaperListSupport.MissingTasks(missing));
        }

        if (foreign > 0)
        {
            warnings.AddGeneral(foreign == 1
                ? "Eine Bestellung gehört nicht zu Ihrem Bereich; sie wurde übergangen."
                : string.Create(CultureInfo.InvariantCulture, $"{foreign} Bestellungen gehören nicht zu Ihrem Bereich; sie wurden übergangen."));
        }

        if (selected.Count == 0)
        {
            var nothing = new BusinessRuleError("Keine der gewählten Bestellungen lässt sich drucken. " + string.Join(" ", warnings.ToList(0)));
            nothing.WithMetadata(BusinessRuleError.RuleMetadataKey, PaperListSupport.NothingToPrintRule);
            return Result.Fail<OrderPaperPdf>(nothing);
        }

        // (b) Jedes Papier; scheitert eines, endet der Befehl ohne PDF und ohne Vermerk.
        var papers = new List<(OrderTask Task, string Label, OrderPaperPdf Pdf, OrderPaperSource Source)>(selected.Count);
        var started = _time.GetTimestamp();
        foreach (var (order, task, label) in selected)
        {
            // Ein weiteres Papier beginnt nur, solange die Oberfläche noch auf das PDF wartet.
            if (papers.Count > 0 && _time.GetElapsedTime(started) > BuildBudget)
            {
                return Result.Fail<OrderPaperPdf>(TooSlow(papers.Count, selected.Count));
            }

            var built = await builder.BuildAsync(order, task, kind, cancellationToken).ConfigureAwait(false);
            if (built.IsFailed)
            {
                return Result.Fail<OrderPaperPdf>(built.Errors.Select(error => Labelled(label, error)));
            }

            papers.Add((task, label, built.Value.Pdf, built.Value.Source));
            foreach (var warning in built.Value.Pdf.Warnings)
            {
                warnings.Add(label, warning);
            }
        }

        // (c) Ein PDF; bei einer Etappe das einzelne Papier mit seinem Namen.
        var first = papers[0];
        var content = first.Pdf.Content;
        var pageCount = first.Pdf.PageCount;
        var fileName = first.Pdf.FileName;
        if (papers.Count > 1)
        {
            var date = OrderPaperFormat.Date(first.Task.DateFrom);
            var plural = Plural(kind);
            try
            {
                var merged = await merger
                    .MergeAsync(papers.Select(paper => paper.Pdf.Content).ToList(), $"{plural} {date}", cancellationToken)
                    .ConfigureAwait(false);
                content = merged.Content;
                pageCount = merged.PageCount;
            }
            catch (PrintDocumentException exception)
            {
                var error = new BusinessRuleError($"Das gemeinsame PDF lässt sich nicht erstellen: {exception.Message}");
                error.WithMetadata(BusinessRuleError.RuleMetadataKey, OrderPaperBuilder.NotPrintableRule);
                return Result.Fail<OrderPaperPdf>(error);
            }

            fileName = OrderPaperFormat.FileName($"{plural}-{date}.pdf");
        }

        // (d) Vermerk nach V-01, V-02: nur anheben, nur die gedruckten Zeilen. Wartet niemand mehr auf
        // das PDF (Anfrage abgebrochen), wird nichts vermerkt.
        if (markPrinted)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var (task, label, _, source) in papers)
            {
                var statusBefore = task.Status;
                var notes = BuildOrderPaperHandler.MarkPrinted(kind, task, source, positions);
                if (task.Status != statusBefore)
                {
                    tasks.Update(task);
                }

                foreach (var note in notes)
                {
                    warnings.Add(label, note);
                }
            }
        }

        var unresolved = papers.SelectMany(paper => paper.Pdf.Unresolved).Distinct(StringComparer.Ordinal).ToList();
        return Result.Ok(new OrderPaperPdf(content, fileName, pageCount, warnings.ToList(papers.Count), unresolved));
    }

    /// <summary>Die Papiere entstehen zu langsam: Meldung, was zu tun ist.</summary>
    private static BusinessRuleError TooSlow(int built, int selected)
    {
        var error = new BusinessRuleError(string.Create(
            CultureInfo.InvariantCulture,
            $"Der Druck dauert zu lange: In {BuildBudget.TotalSeconds:0} Sekunden sind {built} von {selected} Papieren entstanden. Bitte weniger Bestellungen anhaken und in mehreren Schritten drucken."));
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, PaperListSupport.PrintTooSlowRule);
        return error;
    }

    private static string Plural(OrderPaperKind kind) => kind switch
    {
        OrderPaperKind.DeliveryNote => "Lieferscheine",
        OrderPaperKind.OrderSlip => "Auftragsscheine",
        _ => OrderPaperKinds.Title(kind),
    };

    /// <summary>Stellt der Meldung einer verletzten Regel die Kennung der Etappe voran; andere Fehler bleiben.</summary>
    private static IError Labelled(string label, IError error)
    {
        if (error is not BusinessRuleError rule)
        {
            return error;
        }

        var labelled = new BusinessRuleError(rule.Code, $"{label}: {rule.Message}");
        foreach (var (key, value) in rule.Metadata)
        {
            if (!string.Equals(key, Helios.Shared.Application.Errors.Error.CodeMetadataKey, StringComparison.Ordinal))
            {
                labelled.WithMetadata(key, value);
            }
        }

        return labelled;
    }
}
