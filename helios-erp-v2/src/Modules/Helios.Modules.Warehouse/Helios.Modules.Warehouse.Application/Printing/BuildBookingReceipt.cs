using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Warehouse.Application.Printing;

/// <summary>Prüft die Anfrage.</summary>
public sealed class BuildBookingReceiptValidator : AbstractValidator<BuildBookingReceipt>
{
    /// <summary>Regeln.</summary>
    public BuildBookingReceiptValidator()
    {
        RuleFor(query => query.BookingId).NotEmpty().WithMessage("Bitte eine Buchung angeben.");
    }
}

/// <summary>
/// Buchungsbeleg (W-L09, Annahme): die Bewegungen eines Vorgangs in Zeilenfolge mit Artikel, Menge,
/// Quelle, Ziel, Auftrag und Beschreibung; Valuta, Buchungszeit und Buchender im Kopf. Ohne
/// Administratorrecht nur, wenn alle Orte im Sichtbereich liegen (R-L05).
/// </summary>
public sealed class BuildBookingReceiptHandler(
    IStockRepository stock,
    IWarehouseTreeReader trees,
    IWarehouseNames names,
    IWarehouseItemCatalog items,
    IWarehouseOrderGateway orders,
    IWarehousePrintLayoutSource layouts,
    IPdfRenderer renderer,
    IDateTimeProvider clock,
    ICurrentUser currentUser,
    ILogger<BuildBookingReceiptHandler> logger)
    : IQueryHandler<BuildBookingReceipt, WarehouseListPdf>
{
    /// <summary>Titel des Belegs.</summary>
    public const string Title = "Buchungsbeleg";

    /// <summary>Spalten der Tabelle (A4 quer).</summary>
    public static IReadOnlyList<PrintTableColumn> Columns { get; } =
    [
        new("Zeile", 11, PrintAlignment.Right),
        new("Art", 22),
        new("Artikel-Nr.", 24),
        new("Bezeichnung", 0),
        new("Menge", 16, PrintAlignment.Right),
        new("Von", 0),
        new("Nach", 0),
        new("Auftrag", 26),
        new("Beschreibung", 0),
    ];

    /// <inheritdoc />
    public async Task<Result<WarehouseListPdf>> Handle(BuildBookingReceipt query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = WarehousePermissions.EnsurePermission(currentUser, WarehousePermissions.StockView);
        if (access.IsFailed)
        {
            return Result.Fail<WarehouseListPdf>(access.Errors);
        }

        var movements = (await stock.ListBookingAsync(query.BookingId, cancellationToken).ConfigureAwait(false))
            .OrderBy(movement => movement.LineNumber)
            .ToList();
        if (movements.Count == 0)
        {
            return Result.Fail<WarehouseListPdf>(new NotFoundError("Buchung", query.BookingId));
        }

        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        if (!scope.SeesAll)
        {
            var tree = await trees.LoadAsync(cancellationToken).ConfigureAwait(false);
            if (!AllVisible(movements, tree, scope))
            {
                return Result.Fail<WarehouseListPdf>(WarehouseErrors.NotVisible());
            }
        }

        var catalog = await WarehouseListLookups.ItemsAsync(items, movements.Select(movement => movement.ItemId), cancellationToken).ConfigureAwait(false);
        var labels = await WarehouseListLookups.OrdersAsync(orders, movements, cancellationToken).ConfigureAwait(false);
        var users = await WarehouseListLookups.UsersAsync(names, movements.Select(movement => movement.BookedByUserId).OfType<Guid>(), cancellationToken).ConfigureAwait(false);

        var zone = clock.SwissTimeZone;
        var first = movements[0];
        var rows = movements.Select(movement =>
        {
            var item = catalog.GetValueOrDefault(movement.ItemId);
            return new PrintTableRow(
            [
                movement.LineNumber.ToString(System.Globalization.CultureInfo.InvariantCulture),
                WarehouseListFormat.Kind(movement.Kind),
                item?.Number ?? string.Empty,
                item is null ? "(Artikel unbekannt)" : item.Name.Trim(),
                WarehouseListFormat.Quantity(movement.Quantity),
                movement.FromPath,
                movement.ToPath,
                labels.Of(movement.OrderId, movement.TaskId),
                movement.Text,
            ]);
        }).ToList();

        var bookedBy = first.BookedByUserId is { } userId && users.TryGetValue(userId, out var user)
            ? user.DisplayName
            : first.BookedByName;
        var head = new List<string>
        {
            $"Valuta: {WarehouseListFormat.Date(first.ValueDate)}",
            $"Gebucht: {WarehouseListFormat.Stamp(first.BookedAt, zone)}",
            string.IsNullOrWhiteSpace(bookedBy) ? string.Empty : $"von {bookedBy.Trim()}",
            movements.Any(movement => movement.IsReturn) ? "Rücknahme" : string.Empty,
            $"Zeilen: {movements.Count}",
        };
        var document = WarehouseListLayout.Compose(
            Title,
            head,
            WarehouseListFormat.Stamp(clock.UtcNow, zone),
            WarehouseListLayout.Landscape,
            [new PrintTable(Columns, rows)]);
        var list = new WarehouseListDocument(document, WarehouseListFormat.FileName(Title, WarehouseListFormat.FileDay(first.ValueDate)));

        var department = scope.DepartmentId
            ?? await WarehouseListAccess.UserDepartmentAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var layout = await WarehouseListAccess.LayoutAsync(layouts, department, logger, cancellationToken).ConfigureAwait(false);
        return await WarehouseListAccess.RenderAsync(renderer, list, layout, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Alle Quellen und Ziele des Vorgangs liegen im Sichtbereich (ein gelöschter Ort nicht).</summary>
    internal static bool AllVisible(IEnumerable<StockMovement> movements, LocationTree tree, WarehouseScope scope) =>
        movements
            .SelectMany(movement => new[] { movement.FromLocationId, movement.ToLocationId })
            .OfType<StorageLocationId>()
            .Distinct()
            .All(location => scope.CanSee(tree, location));
}
