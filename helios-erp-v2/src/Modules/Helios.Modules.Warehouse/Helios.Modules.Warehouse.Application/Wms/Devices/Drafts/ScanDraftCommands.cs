using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;

/// <summary>
/// Öffnet die Liste einer freien Funktion (1 bis 5) oder setzt die offene fort (Route <c>POST drafts</c>; WR-S20:
/// «Offene Liste vom …»). Auftragslisten entstehen beim Annehmen (S3).
/// </summary>
public sealed record OpenScanDraft(ScanFunction Function) : ICommand<ScanDraftDto>;

// Kein eigener Befehl «Menge ändern»: ChangeAmountCommand des Originals ist in keiner Seite gebunden. Die Menge eines
// Mengen-Codes ändert ein erneuter Scan des Codes (SubmitScan, WR-S21, WR-S22); Register-Zeile im Bericht (C-097).

/// <summary>WR-S26: eine Zeile löschen (Route <c>DELETE drafts/{id}/lines/{lineId}</c>).</summary>
public sealed record RemoveScanLine(Guid DraftId, Guid LineId) : ICommand<ScanDraftDto>;

/// <summary>WR-S26: alle Zeilen eines Artikels löschen (Route <c>DELETE drafts/{id}/items/{itemId}</c>).</summary>
public sealed record RemoveScanItem(Guid DraftId, Guid ItemId) : ICommand<ScanDraftDto>;

/// <summary>
/// WR-S26 «Löschen» der ganzen Liste einer freien Funktion (Route <c>DELETE drafts/{id}</c>; Rückfrage in der App).
/// Auftragslisten verwirft «Abbrechen» des Auftrags (S3, WR-S38), weil dort auch die Sperre fällt.
/// </summary>
public sealed record DiscardScanDraft(Guid DraftId) : ICommand;

public sealed class OpenScanDraftValidator : AbstractValidator<OpenScanDraft>
{
    public OpenScanDraftValidator() =>
        RuleFor(command => command.Function)
            .Must(ScanDraft.IsFreeFunction)
            .WithMessage("Ohne Auftrag gibt es nur die Funktionen Hinzufügen, Einlagern, Entsorgen und Umlagern.");
}

public sealed class RemoveScanLineValidator : AbstractValidator<RemoveScanLine>
{
    public RemoveScanLineValidator()
    {
        RuleFor(command => command.DraftId).NotEmpty();
        RuleFor(command => command.LineId).NotEmpty();
    }
}

public sealed class RemoveScanItemValidator : AbstractValidator<RemoveScanItem>
{
    public RemoveScanItemValidator()
    {
        RuleFor(command => command.DraftId).NotEmpty();
        RuleFor(command => command.ItemId).NotEmpty();
    }
}

public sealed class DiscardScanDraftValidator : AbstractValidator<DiscardScanDraft>
{
    public DiscardScanDraftValidator() => RuleFor(command => command.DraftId).NotEmpty();
}

public sealed class OpenScanDraftHandler(
    IScanDraftRepository drafts,
    IScanDraftViews views,
    IDateTimeProvider clock,
    ICurrentUser currentUser) : ICommandHandler<OpenScanDraft, ScanDraftDto>
{
    public async Task<Result<ScanDraftDto>> Handle(OpenScanDraft request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = ScanDraftAccess.UserWith(currentUser, WmsScannerPermissions.ForFunction(request.Function));
        if (user.IsFailed)
        {
            return user.ToResult<ScanDraftDto>();
        }

        var open = await drafts.FindOpenAsync(user.Value, request.Function, cancellationToken).ConfigureAwait(false);
        if (open is not null)
        {
            return await views.BuildAsync(open, null, cancellationToken).ConfigureAwait(false);
        }

        ScanDraft draft;
        try
        {
            draft = ScanDraft.OpenFree(ScanDraftId.New(), user.Value, request.Function);
        }
        catch (BusinessRuleViolationException exception)
        {
            return Result.Fail(WmsErrors.FromException(exception));
        }

        drafts.Add(draft);
        return await views.BuildAsync(draft, clock.UtcNow, cancellationToken).ConfigureAwait(false);
    }
}

public sealed class RemoveScanLineHandler(
    IScanDraftRepository drafts,
    IScanDraftViews views,
    IWmsTaskDirectory tasks,
    IDateTimeProvider clock,
    ICurrentUser currentUser) : ICommandHandler<RemoveScanLine, ScanDraftDto>
{
    public async Task<Result<ScanDraftDto>> Handle(RemoveScanLine request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var access = await ScanDraftAccess.OwnDraftWithRightAsync(drafts, currentUser, request.DraftId, cancellationToken).ConfigureAwait(false);
        if (access.IsFailed)
        {
            return access.ToResult<ScanDraftDto>();
        }

        var (userId, draft) = access.Value;
        var task = await ScanDraftAccess.TaskOfAsync(tasks, draft, userId, cancellationToken).ConfigureAwait(false);
        if (task.IsFailed)
        {
            return task.ToResult<ScanDraftDto>();
        }

        try
        {
            draft.RemoveLine(request.LineId);
        }
        catch (BusinessRuleViolationException exception)
        {
            return Result.Fail(WmsErrors.FromException(exception));
        }

        return await views.BuildAsync(draft, clock.UtcNow, cancellationToken).ConfigureAwait(false);
    }
}

public sealed class RemoveScanItemHandler(
    IScanDraftRepository drafts,
    IScanDraftViews views,
    IWmsTaskDirectory tasks,
    IDateTimeProvider clock,
    ICurrentUser currentUser) : ICommandHandler<RemoveScanItem, ScanDraftDto>
{
    public async Task<Result<ScanDraftDto>> Handle(RemoveScanItem request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var access = await ScanDraftAccess.OwnDraftWithRightAsync(drafts, currentUser, request.DraftId, cancellationToken).ConfigureAwait(false);
        if (access.IsFailed)
        {
            return access.ToResult<ScanDraftDto>();
        }

        var (userId, draft) = access.Value;
        var task = await ScanDraftAccess.TaskOfAsync(tasks, draft, userId, cancellationToken).ConfigureAwait(false);
        if (task.IsFailed)
        {
            return task.ToResult<ScanDraftDto>();
        }

        var removed = draft.RemoveItem(request.ItemId);
        return await views.BuildAsync(draft, removed > 0 ? clock.UtcNow : null, cancellationToken).ConfigureAwait(false);
    }
}

public sealed class DiscardScanDraftHandler(IScanDraftRepository drafts, ICurrentUser currentUser)
    : ICommandHandler<DiscardScanDraft>
{
    public async Task<Result> Handle(DiscardScanDraft request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var access = await ScanDraftAccess.OwnDraftWithRightAsync(drafts, currentUser, request.DraftId, cancellationToken).ConfigureAwait(false);
        if (access.IsFailed)
        {
            return access.ToResult();
        }

        var (_, draft) = access.Value;
        if (draft.IsTaskDraft)
        {
            return Result.Fail(WmsErrors.Rule(
                ScanRuleNames.DraftOfTask, "Eine Auftragsliste wird mit «Abbrechen» des Auftrags verworfen."));
        }

        drafts.Remove(draft);
        return Result.Ok();
    }
}
