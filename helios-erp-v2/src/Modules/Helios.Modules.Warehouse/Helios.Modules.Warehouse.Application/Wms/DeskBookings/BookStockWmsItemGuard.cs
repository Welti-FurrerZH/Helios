using FluentResults;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Shared.Domain.Abstractions;
using MediatR;

namespace Helios.Modules.Warehouse.Application.Wms.DeskBookings;

/// <summary>
/// Schritt vor <see cref="BookStock"/> (WR-98): Der Befehl der Lagerbuchungen bucht keine Kundenartikel. Nennt eine Zeile
/// einen Kundenartikel, antwortet der Schritt mit einem Ergebnis ohne Buchung und je betroffene Zeile der Regel
/// <see cref="WmsDeskRuleNames.BookingWmsItem"/>; der Handler und <see cref="IStockBookingService"/> werden nicht gerufen.
/// Geprüft wird der Artikel, nicht der Ort: Artikel des Moduls Artikel dürfen weiter in jedes Fach gebucht werden.
/// </summary>
/// <remarks>
/// Ohne <c>warehouse.stock.edit</c> antwortet der Handler wie bisher (403); der Schritt liest dann nichts. Keine Datei
/// von LB ist geändert; registriert in <c>AddWmsDeskBookings()</c>.
/// </remarks>
public sealed class BookStockWmsItemGuard(IWmsItemReader wmsItems, ICurrentUser currentUser)
    : IPipelineBehavior<BookStock, Result<StockBookingResult>>
{
    /// <inheritdoc />
    public async Task<Result<StockBookingResult>> Handle(
        BookStock request,
        RequestHandlerDelegate<Result<StockBookingResult>> next,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(next);
        if (!currentUser.HasPermission(WarehousePermissions.StockEdit) || request.Lines is not { Count: > 0 })
        {
            return await next().ConfigureAwait(false);
        }

        var customerItems = await WmsItemLookup.FindAsync(
            wmsItems,
            request.Lines.Where(line => line is not null).Select(line => line.ItemId),
            cancellationToken).ConfigureAwait(false);
        if (customerItems.Count == 0)
        {
            return await next().ConfigureAwait(false);
        }

        var issues = request.Lines
            .Where(line => line is not null && customerItems.ContainsKey(line.ItemId))
            .OrderBy(line => line.LineNumber)
            .Select(line => new BookingIssue(
                line.LineNumber,
                WmsDeskRuleNames.BookingWmsItem,
                $"{WmsItemLookup.Label(customerItems[line.ItemId])} ist ein Kundenartikel: Wählen Sie den Lagerkunden und buchen Sie mit Seriennummern."))
            .ToList();
        return Result.Ok(new StockBookingResult(request.BookingId, 0, issues, [], true, []));
    }
}
