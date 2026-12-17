using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Domain.Wms.Devices.Rules;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;

/// <summary>
/// Ein Scan auf einer Liste (Route <c>POST drafts/{id}/scans</c>; Entwurf «Scanner-App» 8.2, WR-S10 bis WR-S28). Heute
/// <c>OnScanned</c> der Seiten (<c>MoveInViewModel.cs:217-301</c>, <c>OrderMoveOutViewModel.cs:300-452</c>,
/// <c>AddViewModel.cs:285-349</c>) mit der Liste nur im Speicher; hier wird jeder Scan sofort gespeichert (WR-S20).
/// </summary>
/// <param name="DraftId">Liste.</param>
/// <param name="ScanId">Kennung des Scans vom Gerät (WR-S23).</param>
/// <param name="Text">Roher Text.</param>
/// <param name="Symbology">Angabe des Geräts oder der Kamera.</param>
/// <param name="Quantity">Menge nach der Abfrage (Mengenartikel).</param>
/// <param name="Confirm">Bestätigte Rückfrage.</param>
/// <param name="SourceLocationId">Gewähltes Quellfach nach der Rückfrage «Aus welchem Fach?» (Fachwahl am Gerät, W6b).</param>
public sealed record SubmitScan(
    Guid DraftId,
    Guid ScanId,
    string Text,
    string? Symbology,
    decimal? Quantity,
    ScanConfirmation Confirm,
    Guid? SourceLocationId = null) : ICommand<ScanResultDto>;

public sealed class SubmitScanValidator : AbstractValidator<SubmitScan>
{
    /// <summary>Höchstlänge des rohen Texts (vor der Bereinigung; bereinigt gelten 200 Zeichen).</summary>
    public const int RawTextMaxLength = 1000;

    public SubmitScanValidator()
    {
        RuleFor(command => command.DraftId).NotEmpty();
        RuleFor(command => command.ScanId).NotEmpty();
        RuleFor(command => command.Text).NotNull().MaximumLength(RawTextMaxLength);
        RuleFor(command => command.Symbology).MaximumLength(50);
        RuleFor(command => command.Confirm).IsInEnum();
        RuleFor(command => command.SourceLocationId).NotEqual(Guid.Empty).When(command => command.SourceLocationId is not null);
    }
}

/// <summary>
/// Ablauf: Recht der Funktion → eigene Liste → bei Aufträgen die Sperre (WR-S36) → Wiederholung (WR-S23) → Erkennung
/// (<see cref="IScanClassifier"/>) → gemeinsame Abweisungen (leer, zu lang, Code 39, Seriennummer schon in der Liste,
/// Menge, volle Liste) → Regel der Funktion (<see cref="IScanFunctionPolicy"/>) → Zeile bzw. Platz schreiben → eine
/// Speicherung (<c>UnitOfWorkBehavior</c>). Eine Regelverletzung der Domäne liefert einen Fehler; dann wird nichts
/// gespeichert.
/// </summary>
public sealed class SubmitScanHandler(
    IScanDraftRepository drafts,
    IScanClassifier classifier,
    IEnumerable<IScanFunctionPolicy> policies,
    IScanDraftViews views,
    IWmsTaskDirectory tasks,
    WmsScannerSettings settings,
    IDateTimeProvider clock,
    ICurrentUser currentUser) : ICommandHandler<SubmitScan, ScanResultDto>
{
    public async Task<Result<ScanResultDto>> Handle(SubmitScan request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var access = await ScanDraftAccess.OwnDraftWithRightAsync(drafts, currentUser, request.DraftId, cancellationToken).ConfigureAwait(false);
        if (access.IsFailed)
        {
            return access.ToResult<ScanResultDto>();
        }

        var (userId, draft) = access.Value;
        var policy = policies.LastOrDefault(candidate => candidate.Function == draft.Function);
        if (policy is null)
        {
            return Result.Fail(WmsErrors.Rule(
                ScanRuleNames.FunctionUnavailable, $"Die Funktion «{ScanFunctionTexts.Title(draft.Function)}» ist nicht verfügbar."));
        }

        var allowed = WarehousePermissions.EnsurePermission(currentUser, policy.Permission);
        if (allowed.IsFailed)
        {
            return allowed.ToResult<ScanResultDto>();
        }

        var task = await ScanDraftAccess.TaskOfAsync(tasks, draft, userId, cancellationToken).ConfigureAwait(false);
        if (task.IsFailed)
        {
            return task.ToResult<ScanResultDto>();
        }

        // WR-S23: derselbe Scan noch einmal ändert nichts.
        if (draft.HasScan(request.ScanId))
        {
            return await AnswerAsync(ScanDecision.Added("Scan bereits aufgenommen."), draft, null, cancellationToken).ConfigureAwait(false);
        }

        var scanRequest = new ScanRequest(request.ScanId, request.Text, request.Symbology, request.Quantity, request.Confirm, request.SourceLocationId);
        var context = new ScanContext(draft.Function, task.Value?.ClientId ?? draft.ClientId);
        var revision = draft.Revision;
        ScanDecision decision;
        try
        {
            var scan = await classifier.ClassifyAsync(new ScanInput(request.Text, request.Symbology), context, cancellationToken)
                .ConfigureAwait(false);
            decision = Precheck(draft, scan, scanRequest, settings)
                ?? await policy.EvaluateAsync(draft, scan, scanRequest, cancellationToken).ConfigureAwait(false);
            Apply(draft, decision, scanRequest, clock.UtcNow, settings);
        }
        catch (BusinessRuleViolationException exception)
        {
            return Result.Fail(WmsErrors.FromException(exception));
        }

        var changedAt = draft.Revision != revision ? clock.UtcNow : (DateTimeOffset?)null;
        return await AnswerAsync(decision, draft, changedAt, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Abweisungen, die für jede Funktion gelten (WR-S10, WR-S11, WR-S21, WR-S22, WR-S28); <c>null</c> = an die Regel der
    /// Funktion.
    /// </summary>
    internal static ScanDecision? Precheck(ScanDraft draft, ScanClass scan, ScanRequest request, WmsScannerSettings settings)
    {
        if (scan.Kind == ScanClassKind.Empty || scan.Code.Length == 0)
        {
            return ScanDecision.Rejected(ScanRuleNames.ScanEmpty, "Leerer Scan.");
        }

        if (scan.Code.Length > ScanText.MaxLength)
        {
            return ScanDecision.Rejected(ScanRuleNames.CodeInvalid, $"Der Code ist länger als {ScanText.MaxLength} Zeichen.");
        }

        if (scan.Symbology == ScanSymbology.Code39)
        {
            return ScanDecision.Rejected(ScanRuleNames.SymbologyNotAccepted, "Code 39 gilt nur in der Lagerinformation.");
        }

        var isSerialCode = scan.Kind switch
        {
            ScanClassKind.KnownCode => scan.CodeInfo?.IsSerialItem ?? false,
            ScanClassKind.UnknownCode => draft.Function == ScanFunction.AddSerials,
            _ => false,
        };
        if (isSerialCode && draft.HasSerial(scan.Code))
        {
            return ScanDecision.Duplicate($"{scan.Code} bereits erfasst.");
        }

        if (request.Quantity is { } quantity && (!DraftLimits.IsValidQuantity(quantity) || quantity > settings.QuantityLimit))
        {
            return ScanDecision.Rejected(
                ScanRuleNames.QuantityInvalid,
                $"Die Menge muss eine ganze Zahl von 1 bis {ScanDraftViews.FormatQuantity(settings.QuantityLimit)} sein.");
        }

        var couldAdd = scan.Kind is ScanClassKind.KnownCode or ScanClassKind.UnknownCode;
        if (couldAdd && draft.Lines.Count >= settings.LineLimit && draft.FindQuantityCode(scan.Code, request.SourceLocationId) is null)
        {
            return ScanDecision.Rejected(
                ScanRuleNames.DraftFull, $"Die Liste hat schon {settings.LineLimit} Zeilen. Bitte zuerst abschliessen.");
        }

        return null;
    }

    /// <summary>
    /// Schreibt Zeile bzw. Platz der Antwort, wenn die Regel die Liste nicht selbst geändert hat. Ein schon gescannter
    /// Mengen-Code desselben Artikels aus demselben Quellfach erhält die neue Menge (WR-S21: ersetzt, Vorschlag war die
    /// bisherige Menge); aus einem anderen Fach gewählt, entsteht eine eigene Zeile (Fachwahl am Gerät, W6b).
    /// </summary>
    internal static void Apply(ScanDraft draft, ScanDecision decision, ScanRequest request, DateTimeOffset now, WmsScannerSettings settings)
    {
        if (decision.Verdict == ScanVerdict.Added && decision.Line is { } plan && !draft.HasScan(request.ScanId))
        {
            if (!plan.IsSerial && draft.FindQuantityCode(plan.Code, plan.SourceLocationId) is { } existing && existing.ItemId == plan.ItemId)
            {
                draft.SetQuantity(existing.Id, plan.Quantity, plan.OverbookingConfirmed);
                if (plan.SourceLocationId is { } source && existing.SourceLocationId is null)
                {
                    draft.AssignSource(existing.Id, source, plan.SourceCode);
                }
            }
            else
            {
                draft.AddLine(
                    request.ScanId,
                    plan.Code,
                    plan.SerialId,
                    plan.ItemId,
                    plan.IsSerial,
                    plan.Quantity,
                    plan.IsForeign,
                    plan.OverbookingConfirmed,
                    now,
                    settings.LineLimit,
                    plan.SourceLocationId,
                    plan.SourceCode);
            }
        }

        if (decision.Verdict == ScanVerdict.TargetSet && decision.Target is { } target)
        {
            draft.SetTarget(target.LocationId, target.Code);
        }
    }

    private async Task<Result<ScanResultDto>> AnswerAsync(
        ScanDecision decision,
        ScanDraft draft,
        DateTimeOffset? changedAt,
        CancellationToken cancellationToken)
    {
        var view = await views.BuildAsync(draft, changedAt, cancellationToken).ConfigureAwait(false);
        return new ScanResultDto(decision.Verdict, decision.Rule, decision.Message, decision.Confirmation, decision.SuggestedQuantity, view)
        {
            Sources = decision.Sources ?? [],
        };
    }
}
