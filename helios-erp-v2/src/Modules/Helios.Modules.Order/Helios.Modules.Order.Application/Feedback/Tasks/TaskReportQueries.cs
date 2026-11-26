using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Feedback.Common;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.Feedback.Tasks;

// Reiter «Arbeitszeiten»: Suchdialog und Laden (Entwurf Rückmeldung 5.6; Original
// usp_ORDE_GetPostOrderList und usp_ORDE_InitPostOrder). Beide Abfragen ändern nichts: das Laden
// reserviert keine Schlüssel und zählt keine Zähler hoch (berichtigt F-Rm-08).

// ---------------------------------------------------------------------------
// Suchdialog
// ---------------------------------------------------------------------------

/// <summary>
/// Eine Seite der Etappen im Suchdialog (RF-20 bis RF-23), sortiert nach Auftrags- und
/// Etappennummer. Das Statusfenster folgt aus «Rückgemeldet» und «nicht disponiert»; einen Filter
/// auf den Bereich gibt es wie im Original nicht (RF-22). Verlangt <c>order.feedback.view</c>.
/// </summary>
/// <remarks>
/// Berichtigt F-Rm-09: «Datum bis» allein ist ein gültiger Filter (das Original scheiterte daran).
/// Neu: Die Suche verlangt eine Eingrenzung (Auftragsnummer, Dossier oder Datum), weil der Bestand
/// mehrere hunderttausend Etappen trägt; das Original lieferte ohne Angabe alles.
/// </remarks>
/// <param name="OrderNumber">Auftragsnummer, genau.</param>
/// <param name="DossierId">Dossier, genau (die Oberfläche löst die Dossiernummer auf).</param>
/// <param name="DateFrom">Mit <paramref name="DateTo"/>: Etappen ganz im Zeitraum; allein: «Datum von» der Etappe an genau diesem Tag.</param>
/// <param name="DateTo">Allein: «Datum von» der Etappe bis zu diesem Tag.</param>
/// <param name="Reported">«Rückgemeldet»: Status 30 bis 40 statt 25 bis 29.</param>
/// <param name="NotScheduled">«nicht disponiert»: Status 15 bis 29; geht «Rückgemeldet» vor.</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">Zeilen je Seite, 1 bis 200.</param>
public sealed record SearchFeedbackTasks(
    int? OrderNumber,
    Guid? DossierId,
    DateOnly? DateFrom,
    DateOnly? DateTo,
    bool Reported,
    bool NotScheduled,
    int Page,
    int PageSize) : IQuery<PagedResult<FeedbackTaskListItemDto>>;

public sealed class SearchFeedbackTasksValidator : AbstractValidator<SearchFeedbackTasks>
{
    public SearchFeedbackTasksValidator()
    {
        RuleFor(query => query.OrderNumber).GreaterThan(0).When(query => query.OrderNumber is not null);
        RuleFor(query => query.DossierId).NotEqual(Guid.Empty).When(query => query.DossierId is not null);
        RuleFor(query => query.DateTo)
            .Must((query, dateTo) => dateTo is not { } to || query.DateFrom is not { } from || to >= from)
            .WithMessage(TaskReportMessages.SearchRange);
        RuleFor(query => query.Page).GreaterThanOrEqualTo(1);
        RuleFor(query => query.PageSize).InclusiveBetween(1, PagedQuery.MaxPageSize);
        RuleFor(query => query)
            .Must(TaskReportRows.IsBoundedSearch)
            .WithName(nameof(SearchFeedbackTasks.DateFrom))
            .WithMessage(TaskReportMessages.SearchUnbounded);
    }
}

public sealed class SearchFeedbackTasksHandler(
    IOrderFeedbackReader reader,
    IDossierDirectory dossiers,
    ICurrentUser currentUser)
    : IQueryHandler<SearchFeedbackTasks, PagedResult<FeedbackTaskListItemDto>>
{
    public async Task<Result<PagedResult<FeedbackTaskListItemDto>>> Handle(SearchFeedbackTasks query, CancellationToken cancellationToken)
    {
        var permission = FeedbackErrors.EnsurePermission(currentUser, FeedbackPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, PagedQuery.MaxPageSize);
        var (statusFrom, statusTo) = FeedbackStatusWindow.For(query.Reported, query.NotScheduled);
        var criteria = new FeedbackTaskCriteria(
            statusFrom,
            statusTo,
            query.OrderNumber,
            query.DossierId is { } dossierId && dossierId != Guid.Empty ? dossierId : null,
            query.DateFrom,
            query.DateTo);

        var found = await reader.SearchTasksAsync(criteria, (page - 1) * pageSize, pageSize, cancellationToken);
        if (found.Items.Count == 0)
        {
            return Result.Ok(PagedResult<FeedbackTaskListItemDto>.Create([], page, pageSize, found.TotalCount));
        }

        // Dossiernummern der ganzen Seite in einem Aufruf (Vertrag K-2).
        var dossierIds = found.Items.Where(row => row.DossierId is not null).Select(row => row.DossierId!.Value).Distinct().ToList();
        var numbers = dossierIds.Count == 0
            ? []
            : (await dossiers.GetManyAsync(dossierIds, cancellationToken))
                .GroupBy(dossier => dossier.Id)
                .ToDictionary(group => group.Key, group => group.First().Number);

        var items = found.Items
            .Select(row => row.ToListItem(row.DossierId is { } id && numbers.TryGetValue(id, out var number) ? number : null))
            .ToList();
        return Result.Ok(PagedResult<FeedbackTaskListItemDto>.Create(items, page, pageSize, found.TotalCount));
    }
}

// ---------------------------------------------------------------------------
// Laden («Ok» im Suchdialog)
// ---------------------------------------------------------------------------

/// <summary>
/// Der Auftrag der gewählten Etappe mit seinen Rückmeldungen (RF-24): (a) jede Etappe ohne
/// Rückmeldung, deren Status zwischen dem der gewählten Etappe und 34 liegt, als Vorschlag;
/// (b) jede Etappe mit Rückmeldung. Je Etappe die gespeicherten Ist-Zeilen und dahinter die
/// Vorschläge aus den Zuteilungen ohne Ist-Zeile (RF-25). Nichts wird gespeichert. Verlangt
/// <c>order.feedback.view</c>.
/// </summary>
/// <param name="TaskId">Die im Suchdialog gewählte Etappe.</param>
public sealed record GetOrderFeedback(Guid TaskId) : IQuery<OrderFeedbackDto>;

public sealed class GetOrderFeedbackValidator : AbstractValidator<GetOrderFeedback>
{
    public GetOrderFeedbackValidator() => RuleFor(query => query.TaskId).NotEmpty();
}

public sealed class GetOrderFeedbackHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderTaskAssignmentRepository assignments,
    IOrderTaskReportRepository reports,
    IDossierDirectory dossiers,
    ICurrentUser currentUser)
    : IQueryHandler<GetOrderFeedback, OrderFeedbackDto>
{
    public async Task<Result<OrderFeedbackDto>> Handle(GetOrderFeedback query, CancellationToken cancellationToken)
    {
        var permission = FeedbackErrors.EnsurePermission(currentUser, FeedbackPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var selected = await tasks.GetByIdAsync(OrderTaskId.From(query.TaskId), cancellationToken);
        if (selected is null || selected.IsDeleted)
        {
            return Result.Fail<OrderFeedbackDto>(FeedbackErrors.TaskNotFound(query.TaskId));
        }

        var order = await orders.GetByIdAsync(selected.OrderId, cancellationToken);
        if (order is null || order.IsDeleted)
        {
            return Result.Fail<OrderFeedbackDto>(FeedbackErrors.OrderNotFound(selected.OrderId.Value));
        }

        var orderTasks = (await tasks.ListByOrdersAsync([order.Id], cancellationToken))
            .Where(task => !task.IsDeleted)
            .ToList();
        var reportByTask = (await reports.ListByOrderAsync(order.Id, cancellationToken))
            .Where(report => !report.IsDeleted)
            .GroupBy(report => report.TaskId)
            .ToDictionary(group => group.Key, group => group.First());

        // RF-24. Die gewählte Etappe erscheint immer, auch wenn sie (ohne Rückmeldung) über 34 liegt.
        var shown = orderTasks
            .Where(task => task.Id == selected.Id
                || reportByTask.ContainsKey(task.Id)
                || TaskReportRows.IsInProposalWindow(task.Status, selected.Status))
            .OrderBy(task => task.Number)
            .ThenBy(task => task.Id.Value)
            .ToList();

        var shownIds = shown.Select(task => task.Id).ToList();
        var assignmentsByTask = (await assignments.ListByTasksAsync(shownIds, cancellationToken))
            .Where(assignment => !assignment.IsDeleted)
            .ToLookup(assignment => assignment.TaskId);

        var taskDtos = shown
            .Select(task => ToDto(task, reportByTask.GetValueOrDefault(task.Id), assignmentsByTask[task.Id].ToList()))
            .ToList();

        long? dossierNumber = null;
        if (order.DossierId is { } dossierId)
        {
            dossierNumber = (await dossiers.GetAsync(dossierId, cancellationToken))?.Number;
        }

        int? sourceOrderNumber = null;
        if (order.SourceOrderId is { } sourceOrderId)
        {
            var source = await orders.GetByIdAsync(sourceOrderId, cancellationToken);
            sourceOrderNumber = source is null || source.IsDeleted ? null : source.Number;
        }

        return Result.Ok(new OrderFeedbackDto(
            order.Id.Value,
            order.Number,
            sourceOrderNumber,
            order.Title,
            order.Status,
            order.CustomerId,
            order.DossierId,
            dossierNumber,
            order.DepartmentId,
            selected.Id.Value,
            taskDtos));
    }

    private static TaskFeedbackDto ToDto(OrderTask task, OrderTaskReport? report, IReadOnlyList<OrderTaskAssignment> taskAssignments)
    {
        var isReportable = FeedbackStatusWindow.IsReportable(task.Status);
        var saved = report is null
            ? []
            : report.Resources
                .Where(row => !row.IsDeleted)
                .OrderBy(row => row.DateFrom)
                .ThenBy(row => row.Id.Value)
                .ToList();

        // RF-25: Vorschläge nur, wo sich noch rückmelden lässt; Art und Id unterscheiden die
        // Ressourcen (berichtigt F-Rm-07: Mitarbeiter und Fahrzeug gleicher Nummer verdrängen sich nicht).
        IReadOnlyList<ProposedResource> proposals = isReportable && report is not { IsLocked: true }
            ? TaskReportProposal.Build(taskAssignments, saved)
            : [];

        var resources = saved.Select(row => row.ToDto()).Concat(proposals.Select(proposal => proposal.ToDto())).ToList();
        return new TaskFeedbackDto
        {
            TaskId = task.Id.Value,
            TaskNumber = task.Number,
            TaskName = task.Name,
            TaskStatus = task.Status,
            IsReportable = isReportable,
            ReportId = report?.Id.Value,
            ReportVersion = report?.Version ?? 0,
            ReportStatus = report?.Status,
            IsAutomatic = report?.IsAutomatic ?? false,
            IsLocked = report?.IsLocked ?? false,
            Description = report?.Description ?? task.Name,
            DateFrom = report?.DateFrom ?? task.DateFrom,
            DateTo = report is null ? task.DateTo : report.DateTo,
            TimeFrom = report is null ? task.CustomerTimeFrom : report.TimeFrom,
            TimeTo = report is null ? task.CustomerTimeTo : report.TimeTo,
            Resources = resources,
        };
    }
}
