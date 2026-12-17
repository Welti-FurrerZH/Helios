using System.Globalization;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Orders;

/// <summary>Texte und gemeinsame Prüfungen der Aufträge am Scanner (Texte fest deutsch wie heute, WR-S54).</summary>
internal static class ScannerOrderSupport
{
    /// <summary>Rückfrage «Überbuchen» (WR-S33; <c>OrderMoveOutViewModel.cs:343</c>).</summary>
    public const string OverbookingQuestion = "Möchten Sie den aktuellen Artikel wirklich überbuchen?";

    /// <summary>Rückfrage «Fremdartikel» (WR-S34; <c>OrderMoveOutViewModel.cs:361</c>).</summary>
    public const string ForeignQuestion = "Dieser Artikel ist nicht auf der Bestellung enthalten, möchten Sie ihn dennoch hinzufügen?";

    /// <summary>
    /// WR-S36: Scannen, Zwischenspeichern, Abschliessen nur mit der eigenen Annahme (Regel <c>wms.task.not_locked</c>;
    /// derselbe Text wie die Prüfung der Listen, <c>ScanDraftAccess.TaskOfAsync</c>).
    /// </summary>
    public const string NotMine = Drafts.ScanDraftAccess.NotAcceptedText;

    /// <summary>Abgeschlossen (5.3 Schritt 2).</summary>
    public const string Closed = "Dieser Auftrag ist abgeschlossen.";

    /// <summary>«Dieser Auftrag ist in Bearbeitung von ‹Name›» (WR-S31, VF-S12).</summary>
    public static string LockedBy(string? holderName) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"Dieser Auftrag ist in Bearbeitung von {(string.IsNullOrWhiteSpace(holderName) ? "einem anderen Benutzer" : holderName.Trim())}.");

    /// <summary>Text der Richtung («Auslagern», «Einlagern»).</summary>
    public static string DirectionText(WmsDirection direction) =>
        direction == WmsDirection.Issue ? "Auslagern" : "Einlagern";

    /// <summary>Der angemeldete Benutzer oder der Fehler «nicht angemeldet».</summary>
    public static Result<Guid> UserOf(ICurrentUser currentUser) =>
        currentUser.Id?.Value is { } id && id != Guid.Empty
            ? Result.Ok(id)
            : Result.Fail<Guid>(new UnauthorizedError());

    /// <summary>Etappe fehlt (Regelname <c>wms.task.not_found</c>).</summary>
    public static NotFoundError TaskNotFound(Guid taskId)
    {
        var error = WmsErrors.NotFound("Etappe", taskId);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, WmsRuleNames.TaskNotFound);
        return error;
    }

    /// <summary>Regelname eines Fehlers von Teil 1 (leer ohne).</summary>
    public static string RuleOf(IResultBase result) =>
        result.Errors.Count > 0 && result.Errors[0].Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule)
            ? rule as string ?? string.Empty
            : string.Empty;

    /// <summary>
    /// Fehler des Annehmens bzw. Abbrechens von Teil 1 mit den Texten der App: «in Bearbeitung von ‹Name›» und
    /// «abgeschlossen» (5.3 Schritt 2); übrige Fehler unverändert.
    /// </summary>
    public static Result<T> DeviceText<T>(Result<T> failed, string? holderName)
    {
        var rule = RuleOf(failed);
        return rule switch
        {
            WmsRuleNames.TaskLocked => Result.Fail<T>(WmsErrors.Rule(WmsRuleNames.TaskLocked, LockedBy(holderName))),
            WmsRuleNames.TaskClosed or WmsRuleNames.TaskCompleted => Result.Fail<T>(WmsErrors.Rule(rule, Closed)),
            _ => failed,
        };
    }

    /// <summary>
    /// WR-S36: die eigene Sperre dieser Richtung, sonst der Fehler mit dem Namen des Bearbeiters bzw. «nicht in Ihrer
    /// Bearbeitung».
    /// </summary>
    public static async Task<Result> EnsureOwnLockAsync(
        IWmsDeviceOrders deviceOrders,
        Guid taskId,
        WmsDirection direction,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var held = await deviceOrders.GetLockAsync(taskId, direction, cancellationToken).ConfigureAwait(false);
        if (held is null)
        {
            return Result.Fail(WmsErrors.Rule(WmsRuleNames.TaskNotLocked, NotMine));
        }

        return held.UserId == userId
            ? Result.Ok()
            : Result.Fail(WmsErrors.Rule(WmsRuleNames.TaskLocked, LockedBy(held.UserName)));
    }
}
