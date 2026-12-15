using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Bookings;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Inventory;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Shared.Domain.Abstractions;
using MediatR;

namespace Helios.Modules.Warehouse.Application.Wms.DeskBookings;

/// <summary>
/// Schritt vor <see cref="BookInventoryCorrections"/> (VW-5, WR-23): Die Inventur verbucht keine Korrektur auf einen
/// Kundenartikel mit Seriennummern, denn Bestand und Seriennummern müssen sich gemeinsam ändern (WR-95). Trifft das auf
/// eine Korrektur zu, antwortet der Schritt wie der Handler, wenn nichts verbucht wird (<c>Guid.Empty</c>, keine Bewegung,
/// Meldungen je betroffene Korrektur mit ihrer Stelle ab 1); der Lauf bleibt im Status 2, keine der Korrekturen ist verbucht.
/// </summary>
/// <remarks>
/// Leere Korrekturen (<see cref="InventoryCorrectionInput.CorrectedQuantity"/> = <c>null</c>), Mengenartikel und Artikel
/// des Moduls Artikel gehen unverändert an den Handler, ebenso jede Anfrage ohne <c>warehouse.inventory.edit</c> (der
/// Handler antwortet dann wie bisher mit 403, und der Schritt verrät nicht, welche Artikel Kundenartikel sind). Keine
/// Datei von LN ist geändert; registriert in <c>AddWmsDeskBookings()</c>.
/// <para>
/// Nachprüfung W5: Bevor der Schritt ablehnt, liest er den Lauf wie der Handler. Ist der Lauf unbekannt, nicht sichtbar,
/// aus dem Altsystem, inzwischen geändert, abgeschlossen, nicht komprimiert oder hat er nicht komprimierte Zählungen, geht
/// die Anfrage an den Handler, der dann wie bisher mit 404, 403, 409 bzw. der Regel antwortet und nichts verbucht. Die
/// Bedingungen sind die von <c>BookInventoryCorrectionsHandler</c> vor der ersten Bewegung
/// (<c>InventoryCommands.cs</c>, <c>Handle</c> und <c>StateRule</c>).
/// </para>
/// </remarks>
public sealed class BookInventoryWmsItemGuard(
    IWmsItemReader wmsItems,
    IInventoryRunRepository runs,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : IPipelineBehavior<BookInventoryCorrections, Result<StockBookingResult>>
{
    /// <inheritdoc />
    public async Task<Result<StockBookingResult>> Handle(
        BookInventoryCorrections request,
        RequestHandlerDelegate<Result<StockBookingResult>> next,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(next);
        if (!currentUser.HasPermission(WarehousePermissions.InventoryEdit) || request.Corrections is not { Count: > 0 })
        {
            return await next().ConfigureAwait(false);
        }

        var corrected = request.Corrections
            .Select((correction, index) => (Correction: correction, Position: index + 1))
            .Where(entry => entry.Correction?.CorrectedQuantity is not null)
            .ToList();
        if (corrected.Count == 0)
        {
            return await next().ConfigureAwait(false);
        }

        var customerItems = await WmsItemLookup.FindAsync(
            wmsItems,
            corrected.Select(entry => entry.Correction.ItemId),
            cancellationToken).ConfigureAwait(false);
        var issues = corrected
            .Where(entry => customerItems.TryGetValue(entry.Correction.ItemId, out var item) && item.HasSerialNumbers)
            .Select(entry => new BookingIssue(
                entry.Position,
                WmsDeskRuleNames.InventoryWmsSerialItem,
                $"{WmsItemLookup.Label(customerItems[entry.Correction.ItemId])} ist ein Kundenartikel mit Seriennummern: Die Inventur bucht ihn nicht. "
                + "Lassen Sie die Korrektur leer und berichtigen Sie mit der Handbuchung."))
            .ToList();
        if (issues.Count == 0 || !await HandlerWouldBookAsync(request, cancellationToken).ConfigureAwait(false))
        {
            return await next().ConfigureAwait(false);
        }

        return Result.Ok(new StockBookingResult(Guid.Empty, 0, issues, [], true, []));
    }

    /// <summary>Der Handler käme bis zur ersten Bewegung (sonst antwortet er selbst, ohne zu verbuchen).</summary>
    private async Task<bool> HandlerWouldBookAsync(BookInventoryCorrections request, CancellationToken cancellationToken)
    {
        var loaded = await InventorySupport
            .LoadAsync(runs, names, currentUser, WarehousePermissions.InventoryEdit, request.Id, cancellationToken)
            .ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return false;
        }

        var run = loaded.Value.Run;
        return !InventorySupport.IsHistory(run)
            && run.Version == request.ExpectedVersion
            && !run.IsClosed
            && run.Status == InventoryStatus.Compressed
            && !run.Counts.Any(count => count.IsCompressible);
    }
}
