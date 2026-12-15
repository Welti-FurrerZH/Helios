using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Orders;

// Befehle der Lageraufträge (Entwurf «WMS-Kern» 8.7, Paket WA). Rechte nach 4.9: Anlegen aus der Schnellerfassung
// warehouse.wms.quickorders.edit, sonst (Anlegen aus der Maske, Ändern, Zeilen, Lieferschein) order.orders.edit,
// Löschen order.orders.delete; Abschliessen warehouse.stock.wmsclosetask; Abgleich system.administrator. Herkunft
// der Befehle nur Schnellerfassung oder Maske; Portalaufträge nur über das Portal (IWmsPortalOrderIntake).

/// <summary>Lagerauftrag anlegen (WR-55, WR-56); wiederholbar über <c>RequestId</c>.</summary>
public sealed record CreateWmsOrder(
    Guid RequestId,
    Guid ClientId,
    Guid? ClientBranchId,
    Guid? DossierId,
    Guid? ChecklistId,
    WmsOrderInput Order,
    IReadOnlyList<WmsLineInputDto> Lines,
    WmsOrderSource Source) : ICommand<WmsOrderCreatedDto>;

/// <summary>Lagerauftrag ändern (WR-57): Kopf, Etappe 1, Adressen, Leistungspositionen über den Port.</summary>
public sealed record UpdateWmsOrder(Guid OrderId, WmsOrderInput Order, WmsOrderSource Source) : ICommand;

/// <summary>Lagerauftrag löschen (WR-58).</summary>
public sealed record DeleteWmsOrder(Guid OrderId) : ICommand;

/// <summary>Kundenartikel-Zeilen einer Etappe ändern (WR-50).</summary>
public sealed record SaveWmsOrderLines(Guid TaskId, IReadOnlyList<WmsLineChangeDto> Changes) : ICommand;

/// <summary>Lagerauftrag abschliessen (WR-59); <c>DryRun</c> liefert nur die Anzahl (Teil 2 WR-M74).</summary>
public sealed record CloseWmsTask(Guid TaskId, bool DryRun) : ICommand<int>;

/// <summary>Lieferschein ablegen (WR-60).</summary>
public sealed record ArchiveDeliveryNote(Guid TaskId, string FileName, byte[] Content) : ICommand<Guid>;

/// <summary>Abgleich der Nachmeldungen (WR-61): Etappen mit <c>TaskStatusSync = 1</c>, höchstens <c>Take</c>.</summary>
public sealed record SyncWmsTaskStatuses(int Take = 200) : ICommand<int>;

/// <summary>Prüfung der Eingabe eines Lagerauftrags (Form; Fachregeln prüft der Auftrag).</summary>
public sealed class WmsOrderInputValidator : AbstractValidator<WmsOrderInput>
{
    /// <summary>Höchstens so viele Adressen.</summary>
    public const int MaxAddresses = 50;

    /// <summary>Höchstens so viele Leistungspositionen.</summary>
    public const int MaxServicePositions = 200;

    public WmsOrderInputValidator()
    {
        RuleFor(input => input.Title).NotNull().MaximumLength(WmsValues.NameMaxLength);
        RuleFor(input => input.Task).NotNull();
        RuleFor(input => input.Addresses).NotNull().Must(list => list is null || list.Count <= MaxAddresses)
            .WithMessage($"Höchstens {MaxAddresses} Adressen.");
        RuleFor(input => input.ServicePositions).NotNull().Must(list => list is null || list.Count <= MaxServicePositions)
            .WithMessage($"Höchstens {MaxServicePositions} Leistungspositionen.");
        RuleFor(input => input.Task.DateTo).Must((input, to) => to is null || input.Task is null || to >= input.Task.DateFrom)
            .When(input => input.Task is not null)
            .WithMessage("«Datum bis» liegt vor «Datum von».");
    }
}

/// <summary>Prüfung einer Kundenartikel-Zeile (Form).</summary>
public sealed class WmsLineInputDtoValidator : AbstractValidator<WmsLineInputDto>
{
    public WmsLineInputDtoValidator()
    {
        RuleFor(line => line.ItemId).NotEmpty();
        RuleFor(line => line.Quantity).GreaterThan(0m);
        RuleFor(line => line.LineTypeNumber).GreaterThan(0);
        RuleFor(line => line.UnitPrice).GreaterThanOrEqualTo(0m);
        RuleFor(line => line.Duration).GreaterThanOrEqualTo(0m).When(line => line.Duration is not null);
        RuleFor(line => line.Room).MaximumLength(WmsValues.RoomMaxLength);
    }
}

public sealed class CreateWmsOrderValidator : AbstractValidator<CreateWmsOrder>
{
    public CreateWmsOrderValidator()
    {
        RuleFor(command => command.RequestId).NotEmpty();
        RuleFor(command => command.ClientId).NotEmpty();
        RuleFor(command => command.Order).NotNull().SetValidator(new WmsOrderInputValidator());
        RuleFor(command => command.Lines).NotNull().Must(lines => lines is null || lines.Count <= WmsOrderLimits.MaxLinesPerTask)
            .WithMessage($"Höchstens {WmsOrderLimits.MaxLinesPerTask} Zeilen.");
        RuleForEach(command => command.Lines).SetValidator(new WmsLineInputDtoValidator());
        RuleFor(command => command.Source).Must(WmsOrderAccess.IsDesktopSource).WithMessage(WmsOrderAccess.SourceMessage);
    }
}

public sealed class UpdateWmsOrderValidator : AbstractValidator<UpdateWmsOrder>
{
    public UpdateWmsOrderValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.Order).NotNull().SetValidator(new WmsOrderInputValidator());
        RuleFor(command => command.Source).Must(WmsOrderAccess.IsDesktopSource).WithMessage(WmsOrderAccess.SourceMessage);
    }
}

public sealed class DeleteWmsOrderValidator : AbstractValidator<DeleteWmsOrder>
{
    public DeleteWmsOrderValidator() => RuleFor(command => command.OrderId).NotEmpty();
}

public sealed class SaveWmsOrderLinesValidator : AbstractValidator<SaveWmsOrderLines>
{
    public SaveWmsOrderLinesValidator()
    {
        RuleFor(command => command.TaskId).NotEmpty();
        RuleFor(command => command.Changes).NotNull().Must(changes => changes is null || changes.Count is > 0 and <= WmsOrderLimits.MaxLineChanges)
            .WithMessage($"1 bis {WmsOrderLimits.MaxLineChanges} Änderungen.");
        RuleForEach(command => command.Changes).ChildRules(change =>
        {
            change.RuleFor(row => row.LineId).NotNull().When(row => row.Remove).WithMessage("Zum Entfernen braucht es die Zeile.");
            change.RuleFor(row => row.Line).NotNull().When(row => !row.Remove).WithMessage("Die Zeile fehlt.");
            change.RuleFor(row => row.Line!).SetValidator(new WmsLineInputDtoValidator()).When(row => !row.Remove && row.Line is not null);
        });
    }
}

public sealed class CloseWmsTaskValidator : AbstractValidator<CloseWmsTask>
{
    public CloseWmsTaskValidator() => RuleFor(command => command.TaskId).NotEmpty();
}

public sealed class ArchiveDeliveryNoteValidator : AbstractValidator<ArchiveDeliveryNote>
{
    public ArchiveDeliveryNoteValidator()
    {
        RuleFor(command => command.TaskId).NotEmpty();
        RuleFor(command => command.FileName).NotEmpty().MaximumLength(WmsOrderLimits.MaxFileNameLength);
        RuleFor(command => command.Content).NotNull().Must(content => content is { Length: > 0 and <= WmsOrderLimits.MaxDocumentBytes })
            .WithMessage("Das Dokument ist leer oder grösser als 20 MB.");
    }
}

public sealed class SyncWmsTaskStatusesValidator : AbstractValidator<SyncWmsTaskStatuses>
{
    public SyncWmsTaskStatusesValidator() => RuleFor(command => command.Take).InclusiveBetween(1, WmsOrderLimits.MaxSyncTake);
}

/// <summary>Rechte der Lageraufträge (4.9).</summary>
public static class WmsOrderAccess
{
    /// <summary>Meldung, wenn ein Befehl eine andere Herkunft als Schnellerfassung oder Maske nennt.</summary>
    public const string SourceMessage = "Die Herkunft muss Schnellerfassung oder Maske sein; Portalaufträge legt nur das Portal an.";

    /// <summary>
    /// Herkunft der Befehle <see cref="CreateWmsOrder"/> und <see cref="UpdateWmsOrder"/>: nur Schnellerfassung (1) oder Maske
    /// (3). Portalaufträge (2) entstehen nur über das Portal mit Portalkonto (<c>IWmsPortalOrderIntake</c>, Teil 4 B-4),
    /// Übernahme (9) nur über die Übernahme.
    /// </summary>
    public static bool IsDesktopSource(WmsOrderSource source) => source is WmsOrderSource.QuickEntry or WmsOrderSource.Mask;

    /// <summary>
    /// Anlegen (4.9): Schnellerfassung <c>warehouse.wms.quickorders.edit</c>; sonst <c>order.orders.edit</c>. Das Recht der
    /// Schnellerfassung gilt nur für <c>CreateWmsOrder</c> mit Herkunft 1; Ändern verlangt immer <see cref="EnsureUpdate"/>.
    /// </summary>
    public static Result EnsureCreate(ICurrentUser currentUser, WmsOrderSource source) =>
        WarehousePermissions.EnsurePermission(currentUser, source == WmsOrderSource.QuickEntry ? WmsPermissions.QuickOrdersEdit : WmsPermissions.OrdersEdit);

    /// <summary>Ändern (4.9): immer <c>order.orders.edit</c>, gleich welche Herkunft der Befehl nennt.</summary>
    public static Result EnsureUpdate(ICurrentUser currentUser) =>
        WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.OrdersEdit);

    /// <summary>Lagerkunde sichtbar (Bereich des Benutzers); sonst «nicht gefunden».</summary>
    public static async Task<Result> EnsureVisibleAsync(IWmsClientDirectory clients, Guid clientId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(clients);
        var visible = await clients.GetVisibleClientIdsAsync(cancellationToken).ConfigureAwait(false);
        return visible is null || visible.Contains(clientId) ? Result.Ok() : Result.Fail(WmsErrors.ClientNotFound(clientId));
    }
}

public sealed class CreateWmsOrderHandler(WmsOrderService service, IWmsClientDirectory clients, ICurrentUser currentUser)
    : ICommandHandler<CreateWmsOrder, WmsOrderCreatedDto>
{
    public async Task<Result<WmsOrderCreatedDto>> Handle(CreateWmsOrder request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WmsOrderAccess.EnsureCreate(currentUser, request.Source);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        if (!WmsOrderAccess.IsDesktopSource(request.Source))
        {
            return Result.Fail<WmsOrderCreatedDto>(WmsErrors.Rule(WmsRuleNames.ValueInvalid, WmsOrderAccess.SourceMessage));
        }

        var visible = await WmsOrderAccess.EnsureVisibleAsync(clients, request.ClientId, cancellationToken).ConfigureAwait(false);
        if (visible.IsFailed)
        {
            return visible;
        }

        return await service.CreateAsync(
            new WmsOrderCreation(request.RequestId, request.ClientId, request.ClientBranchId, request.DossierId, request.ChecklistId, request.Order, request.Lines, request.Source),
            cancellationToken).ConfigureAwait(false);
    }
}

public sealed class UpdateWmsOrderHandler(WmsOrderService service, IWmsOrderReader reader, IWmsClientDirectory clients, ICurrentUser currentUser)
    : ICommandHandler<UpdateWmsOrder>
{
    public async Task<Result> Handle(UpdateWmsOrder request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WmsOrderAccess.EnsureUpdate(currentUser);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        if (!WmsOrderAccess.IsDesktopSource(request.Source))
        {
            return Result.Fail(WmsErrors.Rule(WmsRuleNames.ValueInvalid, WmsOrderAccess.SourceMessage));
        }

        var part = await reader.GetOrderPartAsync(request.OrderId, cancellationToken).ConfigureAwait(false);
        if (part is null)
        {
            return Result.Fail(WmsErrors.OrderNotFound(request.OrderId));
        }

        var visible = await WmsOrderAccess.EnsureVisibleAsync(clients, part.ClientId, cancellationToken).ConfigureAwait(false);
        return visible.IsFailed
            ? visible
            : (await service.UpdateAsync(request.OrderId, request.Order, request.Source, cancellationToken).ConfigureAwait(false)).ToResult();
    }
}

public sealed class DeleteWmsOrderHandler(WmsOrderService service, IWmsOrderReader reader, IWmsClientDirectory clients, ICurrentUser currentUser)
    : ICommandHandler<DeleteWmsOrder>
{
    public async Task<Result> Handle(DeleteWmsOrder request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.OrdersDelete);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var part = await reader.GetOrderPartAsync(request.OrderId, cancellationToken).ConfigureAwait(false);
        if (part is null)
        {
            return Result.Fail(WmsErrors.OrderNotFound(request.OrderId));
        }

        var visible = await WmsOrderAccess.EnsureVisibleAsync(clients, part.ClientId, cancellationToken).ConfigureAwait(false);
        return visible.IsFailed
            ? visible
            : (await service.DeleteAsync(request.OrderId, cancellationToken).ConfigureAwait(false)).ToResult();
    }
}

public sealed class SaveWmsOrderLinesHandler(WmsOrderService service, IWmsOrderReader reader, IWmsClientDirectory clients, ICurrentUser currentUser)
    : ICommandHandler<SaveWmsOrderLines>
{
    public async Task<Result> Handle(SaveWmsOrderLines request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.OrdersEdit);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var part = (await reader.GetTaskPartsAsync([request.TaskId], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        if (part is null)
        {
            return Result.Fail(WmsErrors.NotFound("Etappe", request.TaskId));
        }

        var visible = await WmsOrderAccess.EnsureVisibleAsync(clients, part.ClientId, cancellationToken).ConfigureAwait(false);
        return visible.IsFailed
            ? visible
            : (await service.SaveLinesAsync(request.TaskId, request.Changes, cancellationToken).ConfigureAwait(false)).ToResult();
    }
}

/// <summary>
/// WR-59: zuerst über den Port die Auftragspositionen der Gruppenarten 1 und 3 mit Status &lt; 30 auf 30 (wie Original,
/// auch Lagermiete), dann die Kundenartikel-Zeilen der Etappe auf 25 und die Sperre frei (Haken Teil 3). Der Testlauf
/// zählt dieselben Positionen: die Liste über <see cref="IWmsOrderGateway"/>, den Status über
/// <see cref="IWarehouseOrderGateway"/> (der Port des WMS liefert keinen Status).
/// </summary>
public sealed class CloseWmsTaskHandler(
    IWmsOrderRepository orders,
    IWmsOrderGateway orderGateway,
    IWarehouseOrderGateway warehouseOrders,
    IWmsClientDirectory clients,
    IWmsTaskReleaseHook releaseHook,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<CloseWmsTask, int>
{
    public async Task<Result<int>> Handle(CloseWmsTask request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.CloseTask);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var order = await orders.GetByTaskAsync(request.TaskId, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return Result.Fail<int>(WmsErrors.NotFound("Etappe", request.TaskId));
        }

        var visible = await WmsOrderAccess.EnsureVisibleAsync(clients, order.ClientId.Value, cancellationToken).ConfigureAwait(false);
        if (visible.IsFailed)
        {
            return visible;
        }

        if (!orderGateway.IsAvailable)
        {
            return Result.Fail<int>(Shared.Application.Business.IntegrationErrors.Unavailable(UnavailableWmsOrderGateway.PortName));
        }

        if (request.DryRun)
        {
            return await CountOpenPositionsAsync(request.TaskId, cancellationToken).ConfigureAwait(false);
        }

        var closed = await orderGateway.CloseTaskPositionsAsync(request.TaskId, cancellationToken).ConfigureAwait(false);
        if (closed.IsFailed)
        {
            return closed;
        }

        var task = order.GetTask(request.TaskId);
        var lockedDirection = task.LockedDirection;
        order.CloseTask(request.TaskId, clock.UtcNow);
        orders.Update(order);
        if (lockedDirection is { } direction)
        {
            await releaseHook.OnReleasedAsync(request.TaskId, (int)direction, cancellationToken).ConfigureAwait(false);
        }

        return closed;
    }

    /// <summary>Gruppenart der Positionen, die <c>CloseTaskPositionsAsync</c> schliesst (1 Verkauf, 3 Miete).</summary>
    internal static bool IsClosedGroup(int groupTypeNumber) => groupTypeNumber is 1 or 3;

    /// <summary>
    /// Anzahl für die Rückfrage (Teil 2 WR-M74): nicht gelöschte Positionen der Gruppenarten 1 und 3 mit Status &lt; 30, auch
    /// Lagermiete – genau die, die der Abschluss auf 30 setzt.
    /// </summary>
    private async Task<Result<int>> CountOpenPositionsAsync(Guid taskId, CancellationToken cancellationToken)
    {
        if (!warehouseOrders.IsAvailable)
        {
            return Result.Fail<int>(Shared.Application.Business.IntegrationErrors.Unavailable(UnavailableWarehouseOrderGateway.PortName));
        }

        var positions = await orderGateway.ListDeliveryPositionsAsync(taskId, cancellationToken).ConfigureAwait(false);
        if (positions.IsFailed)
        {
            return positions.ToResult<int>();
        }

        var candidates = positions.Value
            .Where(position => !position.IsDeleted && IsClosedGroup(position.GroupTypeNumber))
            .Select(position => position.PositionId)
            .Distinct()
            .ToList();
        if (candidates.Count == 0)
        {
            return Result.Ok(0);
        }

        var states = await warehouseOrders.GetPositionsAsync(candidates, cancellationToken).ConfigureAwait(false);
        return Result.Ok(states.Count(position => !position.IsDeleted
            && IsClosedGroup(position.GroupTypeNumber)
            && position.Status < WmsTaskStatus.PositionReported));
    }
}

public sealed class ArchiveDeliveryNoteHandler(IWmsOrderReader reader, IWmsTaskDocumentStore documents, IWmsClientDirectory clients, ICurrentUser currentUser)
    : ICommandHandler<ArchiveDeliveryNote, Guid>
{
    /// <summary>Art des Lieferscheins.</summary>
    public const string PdfContentType = "application/pdf";

    public async Task<Result<Guid>> Handle(ArchiveDeliveryNote request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.OrdersEdit);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var part = (await reader.GetTaskPartsAsync([request.TaskId], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        if (part is null)
        {
            return Result.Fail<Guid>(WmsErrors.NotFound("Etappe", request.TaskId));
        }

        var visible = await WmsOrderAccess.EnsureVisibleAsync(clients, part.ClientId, cancellationToken).ConfigureAwait(false);
        return visible.IsFailed
            ? visible
            : await documents.StoreAsync(part.OrderId, request.TaskId, WmsTaskDocumentKind.DeliveryNote, request.FileName, PdfContentType, request.Content, cancellationToken)
                .ConfigureAwait(false);
    }
}

/// <summary>WR-61: hebt die Etappen mit offener Nachmeldung über den Port auf 21; liefert die Zahl der gelungenen.</summary>
public sealed class SyncWmsTaskStatusesHandler(IWmsOrderRepository orders, WmsDeviceOrders deviceOrders, ICurrentUser currentUser)
    : ICommandHandler<SyncWmsTaskStatuses, int>
{
    public async Task<Result<int>> Handle(SyncWmsTaskStatuses request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.Administrator);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var pending = await orders.ListPendingStatusSyncAsync(Math.Clamp(request.Take, 1, WmsOrderLimits.MaxSyncTake), cancellationToken).ConfigureAwait(false);
        var done = 0;
        foreach (var taskId in pending.Select(task => task.TaskId).Distinct())
        {
            var result = await deviceOrders.NotifyTaskStatusAsync(taskId, cancellationToken).ConfigureAwait(false);
            if (result.IsSuccess)
            {
                done++;
            }
        }

        return Result.Ok(done);
    }
}
