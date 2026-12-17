using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;

/// <summary>
/// Abschluss einer Liste (Route <c>POST drafts/{id}/complete</c>; WR-S27). Heute buchten die Prozeduren Zeile für Zeile
/// und meldeten <c>success</c> trotz verworfener Zeilen (<c>SP/usp_WMS_SD_WARE_SaveMoveIn.sql:123-126</c>, B-S03);
/// hier bucht Teil 1 alles oder nichts unter dem Vorgangsschlüssel des Geräts.
/// </summary>
/// <param name="DraftId">Liste.</param>
/// <param name="BookingId">Vorgangsschlüssel vom Gerät; die Wiederholung liefert das Ergebnis der ersten Buchung.</param>
public sealed record CompleteScanDraft(Guid DraftId, Guid BookingId) : ICommand<ScanCompletionDto>;

public sealed class CompleteScanDraftValidator : AbstractValidator<CompleteScanDraft>
{
    public CompleteScanDraftValidator()
    {
        RuleFor(command => command.DraftId).NotEmpty();
        RuleFor(command => command.BookingId).NotEmpty();
    }
}

/// <summary>
/// Ablauf: eigene Liste und Recht (sonst: Wiederholung eines gelungenen Abschlusses desselben Benutzers →
/// gespeichertes Ergebnis) → Sperre bei Aufträgen (WR-S36) → Regel der Funktion bucht über Teil 1, ohne zu speichern →
/// nicht gebucht: alles Ungespeicherte verwerfen, die Liste bleibt; gebucht (auch mit Warnungen): Liste löschen → eine
/// Speicherung.
/// </summary>
public sealed class CompleteScanDraftHandler(
    IScanDraftRepository drafts,
    IEnumerable<IScanFunctionPolicy> policies,
    IWmsBookingEngine engine,
    IWmsBookingRepository bookings,
    IWmsTaskDirectory tasks,
    IStockBookingSession session,
    ICurrentUser currentUser) : ICommandHandler<CompleteScanDraft, ScanCompletionDto>
{
    public async Task<Result<ScanCompletionDto>> Handle(CompleteScanDraft request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = ScanDraftAccess.UserOf(currentUser);
        if (user.IsFailed)
        {
            return user.ToResult<ScanCompletionDto>();
        }

        var userId = user.Value;
        var draft = await drafts.GetAsync(ScanDraftId.From(request.DraftId), cancellationToken).ConfigureAwait(false);
        if (draft is null || draft.UserId != userId)
        {
            // WR-S27: Die erste Anfrage hat gebucht und die Liste gelöscht; die Antwort ging verloren.
            return await RepeatedAsync(request, userId, cancellationToken).ConfigureAwait(false);
        }

        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsScannerPermissions.ForFunction(draft.Function));
        if (allowed.IsFailed)
        {
            return allowed.ToResult<ScanCompletionDto>();
        }

        var policy = policies.LastOrDefault(candidate => candidate.Function == draft.Function);
        if (policy is null)
        {
            return Result.Fail(WmsErrors.Rule(
                ScanRuleNames.FunctionUnavailable, $"Die Funktion «{ScanFunctionTexts.Title(draft.Function)}» ist nicht verfügbar."));
        }

        allowed = WarehousePermissions.EnsurePermission(currentUser, policy.Permission);
        if (allowed.IsFailed)
        {
            return allowed.ToResult<ScanCompletionDto>();
        }

        var task = await ScanDraftAccess.TaskOfAsync(tasks, draft, userId, cancellationToken).ConfigureAwait(false);
        if (task.IsFailed)
        {
            return task.ToResult<ScanCompletionDto>();
        }

        // Ein Vorgangsschlüssel gehört zu genau einer Buchung: Steht die Liste noch, gehört er zu einer anderen.
        if (await engine.FindAsync(request.BookingId, cancellationToken).ConfigureAwait(false) is not null)
        {
            return Result.Fail(WmsErrors.Rule(
                WmsBookingRuleNames.BookingIdUsed, "Die Id des Vorgangs gehört schon zu einer anderen Lagerbuchung."));
        }

        Result<ScanCompletionDto> completed;
        try
        {
            completed = await policy.CompleteAsync(draft, request.BookingId, userId, cancellationToken).ConfigureAwait(false);
        }
        catch (BusinessRuleViolationException exception)
        {
            session.DiscardUnsavedChanges();
            return Result.Fail(WmsErrors.FromException(exception));
        }
        catch
        {
            session.DiscardUnsavedChanges();
            throw;
        }

        if (completed.IsFailed)
        {
            session.DiscardUnsavedChanges();
            return completed;
        }

        var outcome = completed.Value;
        if (!outcome.Booked)
        {
            // Alles oder nichts: Die Liste bleibt, nichts wird gespeichert.
            session.DiscardUnsavedChanges();
            return Result.Ok(outcome with { AlreadyBooked = false });
        }

        // Gebucht: Meldungen sind hier nur Warnungen von Teil 1 (z. B. «Seriennummer hat kein Fach»); sie gehen ans
        // Gerät, die Buchung gilt (Abgleich W6). Jede Regel meldet abgewiesene Zeilen mit Booked = false.
        drafts.Remove(draft);
        return Result.Ok(outcome);
    }

    private async Task<Result<ScanCompletionDto>> RepeatedAsync(CompleteScanDraft request, Guid userId, CancellationToken cancellationToken)
    {
        var earlier = await engine.FindAsync(request.BookingId, cancellationToken).ConfigureAwait(false);
        var stored = earlier is null ? null : await bookings.FindAsync(request.BookingId, cancellationToken).ConfigureAwait(false);
        if (earlier is null || stored is null || stored.UserId != userId)
        {
            return Result.Fail(WmsErrors.NotFound("Scanliste", request.DraftId));
        }

        return Result.Ok(new ScanCompletionDto(
            request.BookingId,
            Booked: true,
            AlreadyBooked: true,
            earlier.MovementIds.Count,
            stored.Kind == WmsBookingKind.Register ? earlier.SerialCount : 0,
            []));
    }
}
