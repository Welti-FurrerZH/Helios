using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Bookings;

// Befehle des Buchungsdienstes (8.6): je Art ein Befehl über IWmsBookingEngine. Rechte nach 4.9: «wms.bookings.edit» =
// Maske «Handscanner» bearbeiten, Entsorgen = deren Löschrecht (Teil 3 WR-S06). Recht und Lagerkunde (4, Kopf): der
// Lagerkunde besteht, ist nicht gelöscht und im Sichtbereich, sonst wie nicht vorhanden (wie WR-94). Eine Speicherung
// je Befehl (UnitOfWorkBehavior, WR-40); bei Applied = false hinterlässt der Buchungsdienst keine Änderung.

/// <summary>Erfassen (WR-47): Nummer für Nummer; vorhandene werden gemeldet, die übrigen erfasst.</summary>
public sealed class RegisterSerialNumbersHandler(IWmsBookingEngine engine, IWmsClientDirectory clients, ICurrentUser currentUser)
    : ICommandHandler<RegisterSerialNumbers, WmsBookingResult>
{
    /// <inheritdoc />
    public Task<Result<WmsBookingResult>> Handle(RegisterSerialNumbers request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var lines = request.Numbers
            .Select((number, index) => new WmsBookingLineInput(index + 1, number, request.ItemId, null, 1m, null, null, null, null, null))
            .ToList();
        var input = new WmsBookingInput(request.BookingId, request.ClientId, lines, WmsBookingEngine.OriginDevice);
        return WmsBookingCommandSupport.BookAsync(engine, clients, currentUser, WmsPermissions.ScannerEdit, WmsBookingKind.Register, input, cancellationToken);
    }
}

/// <summary>Freies Einlagern.</summary>
public sealed class StoreWmsHandler(IWmsBookingEngine engine, IWmsClientDirectory clients, ICurrentUser currentUser)
    : ICommandHandler<StoreWms, WmsBookingResult>
{
    /// <inheritdoc />
    public Task<Result<WmsBookingResult>> Handle(StoreWms request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return WmsBookingCommandSupport.BookAsync(engine, clients, currentUser, WmsPermissions.ScannerEdit, WmsBookingKind.Store, request.Input, cancellationToken);
    }
}

/// <summary>Entsorgen (Löschrecht der Maske «Handscanner», Teil 3 WR-S06).</summary>
public sealed class DisposeWmsHandler(IWmsBookingEngine engine, IWmsClientDirectory clients, ICurrentUser currentUser)
    : ICommandHandler<DisposeWms, WmsBookingResult>
{
    /// <inheritdoc />
    public Task<Result<WmsBookingResult>> Handle(DisposeWms request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return WmsBookingCommandSupport.BookAsync(engine, clients, currentUser, WmsPermissions.ScannerDelete, WmsBookingKind.Dispose, request.Input, cancellationToken);
    }
}

/// <summary>Umlagern Ausgang.</summary>
public sealed class RelocateOutHandler(IWmsBookingEngine engine, IWmsClientDirectory clients, ICurrentUser currentUser)
    : ICommandHandler<RelocateOut, WmsBookingResult>
{
    /// <inheritdoc />
    public Task<Result<WmsBookingResult>> Handle(RelocateOut request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return WmsBookingCommandSupport.BookAsync(engine, clients, currentUser, WmsPermissions.ScannerEdit, WmsBookingKind.RelocateOut, request.Input, cancellationToken);
    }
}

/// <summary>Umlagern Eingang.</summary>
public sealed class RelocateInHandler(IWmsBookingEngine engine, IWmsClientDirectory clients, ICurrentUser currentUser)
    : ICommandHandler<RelocateIn, WmsBookingResult>
{
    /// <inheritdoc />
    public Task<Result<WmsBookingResult>> Handle(RelocateIn request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return WmsBookingCommandSupport.BookAsync(engine, clients, currentUser, WmsPermissions.ScannerEdit, WmsBookingKind.RelocateIn, request.Input, cancellationToken);
    }
}

/// <summary>Gemeinsamer Weg der Befehle: Recht, Wiederholung (WR-40), Lagerkunde, Buchung.</summary>
internal static class WmsBookingCommandSupport
{
    public static async Task<Result<WmsBookingResult>> BookAsync(
        IWmsBookingEngine engine,
        IWmsClientDirectory clients,
        ICurrentUser currentUser,
        string permission,
        WmsBookingKind kind,
        WmsBookingInput input,
        CancellationToken cancellationToken)
    {
        var allowed = WarehousePermissions.EnsurePermission(currentUser, permission);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        // WR-40 zuerst: ein schon gebuchter Vorgang liefert sein Ergebnis, auch wenn der Lagerkunde seither gelöscht ist.
        if (await engine.FindAsync(input.BookingId, cancellationToken).ConfigureAwait(false) is { } earlier)
        {
            return Result.Ok(earlier);
        }

        var client = await EnsureClientAsync(clients, input.ClientId, cancellationToken).ConfigureAwait(false);
        if (client.IsFailed)
        {
            return client;
        }

        return await engine.BookAsync(kind, input, null, currentUser.Id?.Value, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Der Lagerkunde besteht, ist nicht gelöscht und im Sichtbereich; sonst «nicht gefunden».</summary>
    public static async Task<Result> EnsureClientAsync(IWmsClientDirectory clients, Guid clientId, CancellationToken cancellationToken)
    {
        var visible = await clients.GetVisibleClientIdsAsync(cancellationToken).ConfigureAwait(false);
        if (visible is not null && !visible.Contains(clientId))
        {
            return Result.Fail(ClientNotFound(clientId));
        }

        var client = await clients.GetAsync(clientId, cancellationToken).ConfigureAwait(false);
        return client is null || client.IsDeleted ? Result.Fail(ClientNotFound(clientId)) : Result.Ok();
    }

    private static NotFoundError ClientNotFound(Guid clientId)
    {
        var error = WmsErrors.ClientNotFound(clientId);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, WmsRuleNames.ClientNotFound);
        return error;
    }
}
