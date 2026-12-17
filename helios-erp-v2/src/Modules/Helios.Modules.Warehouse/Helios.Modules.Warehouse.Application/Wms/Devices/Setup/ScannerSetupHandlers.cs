using System.Globalization;
using FluentResults;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Domain.Wms.Devices.Rules;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Setup;

/// <summary>Regelnamen der Verwaltung (zusätzlich zu <see cref="ScanRuleNames"/>).</summary>
public static class ScannerSetupRuleNames
{
    /// <summary>Der Lagerkunde der Regel fehlt oder ist gelöscht.</summary>
    public const string RuleClientUnknown = "wms.scanner.rule_client_unknown";

    /// <summary>Der Code der Probe ist leer oder zu lang.</summary>
    public const string ProbeCodeInvalid = "wms.scanner.probe_code_invalid";

    /// <summary>Die Versionsmarke der Barcode-Regel weicht ab: inzwischen geändert (409; Abgleich T3, S5 P5).</summary>
    public const string RuleChanged = "wms.scanner.barcode_rule_changed";
}

/// <summary>Fehler der Verwaltung.</summary>
public static class ScannerSetupErrors
{
    /// <summary>Text des Konflikts, wenn die Regel inzwischen geändert wurde.</summary>
    public const string RuleChangedMessage = "Die Regel wurde inzwischen geändert. Bitte neu laden.";

    /// <summary>Die Barcode-Regel wurde seit dem Lesen geändert (409, Regel <see cref="ScannerSetupRuleNames.RuleChanged"/>).</summary>
    public static ConflictError RuleChanged()
    {
        var error = new ConflictError(RuleChangedMessage);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, ScannerSetupRuleNames.RuleChanged);
        return error;
    }
}

/// <summary>Barcode-Regeln mit Namen der Lagerkunden.</summary>
public sealed class ListBarcodeRulesHandler(IBarcodeRuleRepository rules, IWmsClientDirectory clients, ICurrentUser currentUser)
    : IQueryHandler<ListBarcodeRules, IReadOnlyList<BarcodeRuleDto>>
{
    public async Task<Result<IReadOnlyList<BarcodeRuleDto>>> Handle(ListBarcodeRules query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsScannerPermissions.SetupView);
        if (access.IsFailed)
        {
            return Result.Fail<IReadOnlyList<BarcodeRuleDto>>(access.Errors);
        }

        var all = await rules.ListAllAsync(cancellationToken).ConfigureAwait(false);
        var names = await ScannerSetupNames.ClientsAsync(clients, all.Select(rule => rule.ClientId), cancellationToken).ConfigureAwait(false);
        var result = all
            .OrderBy(rule => rule.SortOrder)
            .ThenBy(rule => rule.Id)
            .Select(rule => new BarcodeRuleDto(
                rule.Id,
                rule.ClientId,
                rule.ClientId is { } clientId ? names.GetValueOrDefault(clientId, string.Empty) : string.Empty,
                rule.SortOrder,
                rule.MatchKind,
                rule.Pattern,
                rule.Transform,
                rule.IsActive,
                rule.Note,
                rule.Version))
            .ToList();
        return Result.Ok<IReadOnlyList<BarcodeRuleDto>>(result);
    }
}

/// <summary>
/// Legt eine Barcode-Regel an oder ändert sie; ein neu gewählter Lagerkunde muss bestehen. Beim Ändern muss die
/// Versionsmarke genau zum gelesenen Stand passen (Abgleich T3, S5 P5), auch ohne die Prüfung der Pipeline: eine
/// fehlende Marke (<see cref="ScannerSetupLimits.NoVersion"/>) passt zu keiner gespeicherten Regel. Eine Änderung
/// zwischen Lesen und Speichern fängt die Marke beim Speichern ab (<c>xmin</c>).
/// </summary>
public sealed class SaveBarcodeRuleHandler(IBarcodeRuleRepository rules, IWmsClientDirectory clients, ICurrentUser currentUser)
    : ICommandHandler<SaveBarcodeRule, Guid>
{
    public async Task<Result<Guid>> Handle(SaveBarcodeRule command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsScannerPermissions.SetupEdit);
        if (access.IsFailed)
        {
            return Result.Fail<Guid>(access.Errors);
        }

        var clientId = command.ClientId == Guid.Empty ? null : command.ClientId;
        BarcodeRule? rule = null;
        if (command.Id is { } id)
        {
            rule = await rules.GetAsync(id, cancellationToken).ConfigureAwait(false);
            if (rule is null)
            {
                return Result.Fail<Guid>(WmsErrors.NotFound("Barcode-Regel", id));
            }

            if (rule.Version != command.ExpectedVersion)
            {
                return Result.Fail<Guid>(ScannerSetupErrors.RuleChanged());
            }
        }

        // Ein gelöschter Lagerkunde darf an einer bestehenden Regel stehen bleiben, aber nicht neu gewählt werden.
        if (clientId is { } client && client != rule?.ClientId)
        {
            var info = await clients.GetAsync(client, cancellationToken).ConfigureAwait(false);
            if (info is null || info.IsDeleted)
            {
                return Result.Fail<Guid>(WarehouseErrors.Rule(ScannerSetupRuleNames.RuleClientUnknown, "Der Lagerkunde ist unbekannt oder gelöscht."));
            }
        }

        try
        {
            if (rule is null)
            {
                rule = BarcodeRule.Create(Guid.CreateVersion7(), clientId, command.SortOrder, command.MatchKind, command.Pattern, command.Transform, command.Note);
                if (!command.IsActive)
                {
                    rule.Change(clientId, command.SortOrder, command.MatchKind, command.Pattern, command.Transform, false, command.Note);
                }

                rules.Add(rule);
            }
            else
            {
                rule.Change(clientId, command.SortOrder, command.MatchKind, command.Pattern, command.Transform, command.IsActive, command.Note);
            }

            return Result.Ok(rule.Id);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(WarehouseErrors.FromException(exception));
        }
    }
}

/// <summary>
/// Löscht eine Barcode-Regel weich, wenn die Versionsmarke genau zum gelesenen Stand passt (Abgleich T3, S5 P5); eine
/// fehlende Marke (<see cref="ScannerSetupLimits.NoVersion"/>) passt zu keiner gespeicherten Regel.
/// </summary>
public sealed class DeleteBarcodeRuleHandler(IBarcodeRuleRepository rules, ICurrentUser currentUser) : ICommandHandler<DeleteBarcodeRule>
{
    public async Task<Result> Handle(DeleteBarcodeRule command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsScannerPermissions.SetupDelete);
        if (access.IsFailed)
        {
            return access;
        }

        var rule = await rules.GetAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (rule is null)
        {
            return Result.Fail(WmsErrors.NotFound("Barcode-Regel", command.Id));
        }

        if (rule.Version != command.ExpectedVersion)
        {
            return Result.Fail(ScannerSetupErrors.RuleChanged());
        }

        rules.Remove(rule);
        return Result.Ok();
    }
}

/// <summary>Probe der Barcode-Regeln wie «Hinzufügen» am Gerät (WR-S10: alle Leerzeichen entfernt; WR-S12).</summary>
public sealed class TestBarcodeRulesHandler(IBarcodeRuleRepository rules, ICurrentUser currentUser) : IQueryHandler<TestBarcodeRules, string?>
{
    public async Task<Result<string?>> Handle(TestBarcodeRules query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsScannerPermissions.SetupView);
        if (access.IsFailed)
        {
            return Result.Fail<string?>(access.Errors);
        }

        var code = ScanText.Normalize(query.Code, removeAllWhitespace: true);
        if (code.Length == 0 || code.Length > ScanText.MaxLength)
        {
            return Result.Fail<string?>(WarehouseErrors.Rule(
                ScannerSetupRuleNames.ProbeCodeInvalid,
                string.Create(CultureInfo.InvariantCulture, $"Der Code ist leer oder länger als {ScanText.MaxLength} Zeichen.")));
        }

        var clientId = query.ClientId == Guid.Empty ? null : query.ClientId;
        var active = await rules.ListActiveAsync(clientId, cancellationToken).ConfigureAwait(false);
        return Result.Ok(ItemNumberRules.Match(code, active));
    }
}

/// <summary>Lagerkunden zur Auswahl in der Regel (wie am Gerät, WR-01).</summary>
public sealed class ListScannerSetupClientsHandler(IWmsClientDirectory clients, ICurrentUser currentUser)
    : IQueryHandler<ListScannerSetupClients, IReadOnlyList<WmsClientOption>>
{
    public async Task<Result<IReadOnlyList<WmsClientOption>>> Handle(ListScannerSetupClients query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsScannerPermissions.SetupView);
        if (access.IsFailed)
        {
            return Result.Fail<IReadOnlyList<WmsClientOption>>(access.Errors);
        }

        return Result.Ok(await clients.ListForDevicesAsync(cancellationToken).ConfigureAwait(false));
    }
}

/// <summary>
/// Offene Scanlisten mit Benutzer und Auftrag, geblättert; Listen ohne Änderung seit
/// <see cref="WmsScannerSettings.OpenDraftNoticeDays"/> Tagen sind markiert (Entwurf 8.2).
/// </summary>
public sealed class ListOpenScanDraftsHandler(
    IScanDraftRepository drafts,
    IWarehouseNames names,
    IWmsTaskDirectory tasks,
    WmsScannerSettings settings,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : IQueryHandler<ListOpenScanDrafts, PagedResult<OpenScanDraftDto>>
{
    public async Task<Result<PagedResult<OpenScanDraftDto>>> Handle(ListOpenScanDrafts query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsScannerPermissions.SetupView);
        if (access.IsFailed)
        {
            return Result.Fail<PagedResult<OpenScanDraftDto>>(access.Errors);
        }

        var page = Math.Clamp(query.Page, 1, ScannerSetupLimits.MaxPage);
        var pageSize = Math.Clamp(query.PageSize, 1, ScannerSetupLimits.MaxPageSize);
        var (items, total) = await drafts.SearchOpenAsync(query.Function, null, (page - 1) * pageSize, pageSize, cancellationToken).ConfigureAwait(false);

        var users = await ScannerSetupNames.UsersAsync(names, items.Select(draft => draft.UserId), cancellationToken).ConfigureAwait(false);
        var taskIds = items.Where(draft => draft.TaskId is not null).Select(draft => draft.TaskId!.Value).Distinct().ToList();
        var taskNumbers = taskIds.Count == 0
            ? []
            : (await tasks.GetTasksAsync(taskIds, cancellationToken).ConfigureAwait(false))
                .ToDictionary(task => task.TaskId, task => BookingFormat.OrderTask(task.OrderNumber, task.TaskNumber));

        var staleBefore = ScannerSetupNotice.StaleBefore(settings, clock.UtcNow);
        var rows = items
            .Select(draft => new OpenScanDraftDto(
                draft.Id.Value,
                draft.Function,
                users.GetValueOrDefault(draft.UserId, string.Empty),
                draft.TaskId is { } taskId ? taskNumbers.GetValueOrDefault(taskId, string.Empty) : null,
                draft.LineCount,
                draft.UpdatedAt,
                ScannerSetupNotice.IsStale(draft.UpdatedAt, staleBefore)))
            .ToList();
        return Result.Ok(PagedResult<OpenScanDraftDto>.Create(rows, page, pageSize, total));
    }
}

/// <summary>
/// Gesperrte Etappen ohne Scanliste der gesperrten Richtung, älteste Sperre zuerst, geblättert (F-S9). Ohne diese Liste
/// liesse sich eine Sperre aus der Übernahme (WU) oder nach einer verlorenen Liste nur durch den Sperrenden lösen.
/// </summary>
public sealed class ListLockedScanTasksHandler(
    IScannerSetupReader reader,
    IWarehouseNames names,
    IWmsTaskDirectory tasks,
    WmsScannerSettings settings,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : IQueryHandler<ListLockedScanTasks, PagedResult<LockedScanTaskDto>>
{
    public async Task<Result<PagedResult<LockedScanTaskDto>>> Handle(ListLockedScanTasks query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsScannerPermissions.SetupView);
        if (access.IsFailed)
        {
            return Result.Fail<PagedResult<LockedScanTaskDto>>(access.Errors);
        }

        var page = Math.Clamp(query.Page, 1, ScannerSetupLimits.MaxPage);
        var pageSize = Math.Clamp(query.PageSize, 1, ScannerSetupLimits.MaxPageSize);
        var (items, total) = await reader.SearchLockedWithoutDraftAsync((page - 1) * pageSize, pageSize, cancellationToken).ConfigureAwait(false);

        var users = await ScannerSetupNames.UsersAsync(names, items.Select(row => row.UserId), cancellationToken).ConfigureAwait(false);
        var taskIds = items.Select(row => row.TaskId).Distinct().ToList();
        var views = taskIds.Count == 0
            ? []
            : (await tasks.GetTasksAsync(taskIds, cancellationToken).ConfigureAwait(false)).ToDictionary(task => task.TaskId);

        var staleBefore = ScannerSetupNotice.StaleBefore(settings, clock.UtcNow);
        var rows = items
            .Select(row =>
            {
                var view = views.GetValueOrDefault(row.TaskId);
                var userName = users.GetValueOrDefault(row.UserId) ?? view?.LockedByName ?? string.Empty;
                return new LockedScanTaskDto(
                    row.TaskId,
                    row.Direction,
                    view is null ? string.Empty : BookingFormat.OrderTask(view.OrderNumber, view.TaskNumber),
                    userName,
                    row.LockedAt,
                    row.LockedAt is { } lockedAt && ScannerSetupNotice.IsStale(lockedAt, staleBefore));
            })
            .ToList();
        return Result.Ok(PagedResult<LockedScanTaskDto>.Create(rows, page, pageSize, total));
    }
}

/// <summary>
/// Gibt eine gesperrte Etappe als Lagerleitung frei (F-S9; Entwurf 6.1 «Sperre aufheben in der Desktop-Maske»): Teil 1
/// setzt die Zeilen der Richtung auf 15 und ruft den Haken von Teil 3, der eine Liste der Richtung verwirft. Ohne Sperre
/// in dieser Richtung Erfolg ohne Wirkung (Teil 1). Eine Speicherung (Pipeline).
/// </summary>
public sealed class ReleaseScanTaskLockHandler(IWmsDeviceOrders orders, ICurrentUser currentUser) : ICommandHandler<ReleaseScanTaskLock>
{
    public async Task<Result> Handle(ReleaseScanTaskLock command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsScannerPermissions.SetupDelete);
        if (access.IsFailed)
        {
            return access;
        }

        var userId = currentUser.Id?.Value ?? Guid.Empty;
        return await orders.ReleaseAsync(command.TaskId, command.Direction, userId, isAdministrator: true, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Hinweis auf liegengebliebene Listen und Sperren (<see cref="WmsScannerSettings.OpenDraftNoticeDays"/>, Entwurf 8.2).</summary>
internal static class ScannerSetupNotice
{
    /// <summary>Höchstwert der Einstellung (rund zehn Jahre); grössere Werte gelten als «nie».</summary>
    public const int MaxNoticeDays = 3_650;

    /// <summary>Was zuletzt vor diesem Zeitpunkt geändert wurde, gilt als alt; <c>null</c> = Hinweis aus (0 oder weniger Tage).</summary>
    public static DateTimeOffset? StaleBefore(WmsScannerSettings settings, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var days = settings.OpenDraftNoticeDays;
        return days is > 0 and <= MaxNoticeDays ? now.AddDays(-days) : null;
    }

    public static bool IsStale(DateTimeOffset changedAt, DateTimeOffset? staleBefore) =>
        staleBefore is { } limit && changedAt <= limit;
}

/// <summary>
/// Verwirft eine offene Scanliste. Bei einem Auftrag gibt die Lagerleitung zuerst die Etappe frei (F-S9; Teil 1 setzt
/// die Zeilen der Richtung auf 15 und ruft den Haken von Teil 3); eine Etappe, die es nicht mehr gibt, hindert das
/// Verwerfen nicht. Eine Speicherung (Pipeline).
/// </summary>
public sealed class DiscardOpenScanDraftHandler(IScanDraftRepository drafts, IWmsDeviceOrders orders, ICurrentUser currentUser)
    : ICommandHandler<DiscardOpenScanDraft>
{
    public async Task<Result> Handle(DiscardOpenScanDraft command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsScannerPermissions.SetupDelete);
        if (access.IsFailed)
        {
            return access;
        }

        var draft = await drafts.GetAsync(ScanDraftId.From(command.Id), cancellationToken).ConfigureAwait(false);
        if (draft is null)
        {
            return Result.Fail(WarehouseErrors.Rule(ScanRuleNames.DraftNotFound, "Die Scanliste gibt es nicht mehr."));
        }

        if (draft.TaskId is { } taskId && ScanFunctionTexts.DirectionOf(draft.Function) is { } direction)
        {
            var userId = currentUser.Id?.Value ?? Guid.Empty;
            var released = await orders.ReleaseAsync(taskId, direction, userId, isAdministrator: true, cancellationToken).ConfigureAwait(false);
            if (released.IsFailed && !released.HasError<NotFoundError>())
            {
                return released;
            }
        }

        // Der Haken von Teil 3 kann die Liste beim Freigeben schon entfernt haben; ein zweites Entfernen ändert nichts.
        drafts.Remove(draft);
        return Result.Ok();
    }
}

/// <summary>Namen für die Listen der Verwaltung, je höchstens <see cref="ScannerSetupLimits.MaxChunk"/> Ids je Anfrage.</summary>
internal static class ScannerSetupNames
{
    /// <summary>«Kürzel – Name» je Lagerkunde, gelöschte mit «(gelöscht)».</summary>
    public static async Task<Dictionary<Guid, string>> ClientsAsync(IWmsClientDirectory clients, IEnumerable<Guid?> clientIds, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, string>();
        foreach (var chunk in clientIds.OfType<Guid>().Distinct().Chunk(ScannerSetupLimits.MaxChunk))
        {
            foreach (var client in await clients.GetManyAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                var label = client.Abbreviation.Length > 0 && client.Name.Length > 0
                    ? $"{client.Abbreviation} – {client.Name}"
                    : client.Abbreviation + client.Name;
                result[client.Id] = client.IsDeleted ? label + " (gelöscht)" : label;
            }
        }

        return result;
    }

    /// <summary>Angezeigter Name je Benutzer; ohne Adapter leer.</summary>
    public static async Task<Dictionary<Guid, string>> UsersAsync(IWarehouseNames names, IEnumerable<Guid> userIds, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, string>();
        if (!names.IsAvailable)
        {
            return result;
        }

        foreach (var chunk in userIds.Distinct().Chunk(ScannerSetupLimits.MaxChunk))
        {
            foreach (var user in await names.GetUsersAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                result[user.Id] = user.DisplayName;
            }
        }

        return result;
    }
}
