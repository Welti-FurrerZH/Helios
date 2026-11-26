using FluentResults;
using FluentValidation;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Tablet.Application.Inbound;

public sealed class GetTaskTabletReturnValidator : AbstractValidator<GetTaskTabletReturn>
{
    public GetTaskTabletReturnValidator() =>
        RuleFor(query => query.TaskId).NotEmpty().WithMessage("Die Etappe fehlt.");
}

public sealed class GetTabletAttachmentValidator : AbstractValidator<GetTabletAttachment>
{
    public GetTabletAttachmentValidator() =>
        RuleFor(query => query.AttachmentId).NotEmpty().WithMessage("Der Anhang fehlt.");
}

/// <summary>
/// Rückmeldung einer Etappe vom Tablet (Entwurf 6.3): Unterzeichner, Arbeitsbeginn und -ende, Texte der
/// jüngsten verbuchten Rückdatei und alle Anhänge der Etappe ohne Inhalt. Recht <c>order.feedback.view</c>
/// (Unterschriften und Anhänge sind nur über die Etappe abrufbar, 5.6). Liest höchstens eine Rückdatei
/// über den Index <c>(tenant_id, task_id, received_at)</c>.
/// </summary>
public sealed class GetTaskTabletReturnHandler(
    ITabletInboundRepository inbound,
    ITabletAttachmentRepository attachments,
    ITabletTaskTransferRepository transfers,
    ICurrentUser currentUser)
    : IQueryHandler<GetTaskTabletReturn, TaskTabletReturnDto?>
{
    public async Task<Result<TaskTabletReturnDto?>> Handle(GetTaskTabletReturn query, CancellationToken cancellationToken)
    {
        var access = TabletInboundAccess.Ensure(currentUser, TabletInboundRules.FeedbackViewPermission);
        if (access.IsFailed)
        {
            return access;
        }

        var summaries = await inbound.ListByTaskAsync(query.TaskId, cancellationToken);
        var latest = summaries.FirstOrDefault(summary => summary.State is TabletInboundStates.Booked or TabletInboundStates.BookedWithWarnings);
        if (latest is null)
        {
            return Result.Ok<TaskTabletReturnDto?>(null);
        }

        var message = await inbound.FindAsync(latest.Id, cancellationToken);
        if (message is null)
        {
            return Result.Ok<TaskTabletReturnDto?>(null);
        }

        var files = await attachments.ListByTaskAsync(query.TaskId, cancellationToken);
        var transfer = await transfers.FindByTaskAsync(query.TaskId, cancellationToken);
        var texts = message.Infos
            .Where(info => info.AttachmentId is null)
            .OrderBy(info => info.Sequence)
            .Select(info => new TabletReturnTextDto(info.InfoType, TabletInboundText.InfoLabel(info.InfoType, hasAttachment: false), info.Question, info.Answer, info.EmployeeNumber))
            .ToList();

        return Result.Ok<TaskTabletReturnDto?>(new TaskTabletReturnDto(
            query.TaskId,
            message.Id,
            message.ExternalOrderId,
            message.State,
            message.ReceivedAt,
            message.BookedAt,
            message.SignerName,
            message.Signer2Name,
            message.WorkStart,
            message.WorkEnd,
            message.RiskAnalysis,
            TabletInboundText.Split(message.Warnings),
            texts,
            files.Select(file => new TabletAttachmentInfoDto(file.Id, file.Kind, file.FileName, file.MediaType, file.SizeBytes, file.DocumentId is not null)).ToList(),
            transfer?.ReturnCount ?? 1));
    }
}

/// <summary>
/// Ein Anhang mit Inhalt (Entwurf 6.3), nur wenn er einer Etappe gehört. Recht <c>order.feedback.view</c>.
/// Ein Anhang ohne Etappe (noch nicht verbucht oder Doppel einer wiederholten Rückdatei) gilt als nicht vorhanden.
/// </summary>
public sealed class GetTabletAttachmentHandler(ITabletAttachmentRepository attachments, ICurrentUser currentUser)
    : IQueryHandler<GetTabletAttachment, TabletAttachmentDto>
{
    public async Task<Result<TabletAttachmentDto>> Handle(GetTabletAttachment query, CancellationToken cancellationToken)
    {
        var access = TabletInboundAccess.Ensure(currentUser, TabletInboundRules.FeedbackViewPermission);
        if (access.IsFailed)
        {
            return access;
        }

        var attachment = await attachments.FindAsync(query.AttachmentId, cancellationToken);
        if (attachment is not { TaskId: { } taskId })
        {
            return Result.Fail<TabletAttachmentDto>(NotFoundError.For<TabletAttachment>(query.AttachmentId));
        }

        return Result.Ok(new TabletAttachmentDto(attachment.Id, taskId, attachment.Kind, attachment.FileName, attachment.MediaType, attachment.Content));
    }
}
