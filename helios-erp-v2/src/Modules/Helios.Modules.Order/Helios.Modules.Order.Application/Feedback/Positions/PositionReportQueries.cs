using System.Globalization;
using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Feedback.Common;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.Feedback.Positions;

// Reiter «Auftragsdetail» der Maske «Auftragsdetail rückmelden» (Entwurf Rückmeldung 2.2, 4.1, 5.1):
// «Anzeigen» liest gespeicherte Amortisationszeilen und Vorschläge aus den Positionen der Arten
// Verkauf und Miete. Nichts wird gespeichert und kein Schlüssel reserviert (F-Rm-08); es gibt keine
// gemeinsame Zwischentabelle (F-Rm-10) und keine Scheinzeile (F-Rm-12); gelesen wird immer im
// Mandanten des Benutzers (F-Rm-11).

/// <summary>
/// «Anzeigen» (Entwurf 5.1): gespeicherte Zeilen (RF-05) und Vorschläge (RF-02 bis RF-04) eines
/// Dossiers und/oder Auftrags, auf Wunsch einer Etappe, sortiert nach RF-06. Ohne Dossier und ohne
/// Auftragsnummer und bei einer unbekannten Nummer ist die Liste leer (RF-01). Recht
/// <see cref="FeedbackPermissions.View"/>.
/// </summary>
/// <param name="DossierId">Das Dossier (die Oberfläche löst die Dossiernummer auf, Entwurf 6.2).</param>
/// <param name="OrderNumber">Auftragsnummer als Zahl.</param>
/// <param name="TaskNumber">Nummer der Etappe; wirkt nur zusammen mit <paramref name="OrderNumber"/>.</param>
public sealed record ListPositionReports(Guid? DossierId, int? OrderNumber, int? TaskNumber) : IQuery<PositionReportSheetDto>
{
    /// <summary>Höchstens so viele Zeilen je «Anzeigen» (RF-14).</summary>
    public const int MaxRows = FeedbackDefaults.MaxSheetRows;
}

public sealed class ListPositionReportsValidator : AbstractValidator<ListPositionReports>
{
    public ListPositionReportsValidator()
    {
        RuleFor(query => query.OrderNumber).GreaterThan(0).When(query => query.OrderNumber is not null)
            .WithMessage("Bitte eine gültige Auftragsnummer eingeben.");
        RuleFor(query => query.TaskNumber).GreaterThan(0).When(query => query.TaskNumber is not null)
            .WithMessage("Bitte eine gültige Etappennummer eingeben.");
    }
}

public sealed class ListPositionReportsHandler(
    IOrderFeedbackReader reader,
    IOrderPositionReportRepository reports,
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IAmortizationPriceSource prices,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : IQueryHandler<ListPositionReports, PositionReportSheetDto>
{
    /// <summary>Die Arten der Artikelgruppe, die als Material amortisiert werden (RF-02).</summary>
    private static readonly int[] _materialTypes = [AmortizationRules.SaleGroupType, AmortizationRules.RentGroupType];

    public async Task<Result<PositionReportSheetDto>> Handle(ListPositionReports query, CancellationToken cancellationToken)
    {
        var permission = FeedbackErrors.EnsurePermission(currentUser, FeedbackPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var dossierId = OrderValues.OptionalId(query.DossierId);
        var orderNumber = query.OrderNumber is > 0 ? query.OrderNumber : null;
        var empty = PositionReportSheetDto.Empty(prices.IsAvailable);

        // RF-01: ohne Dossier und ohne Auftragsnummer erscheint nichts.
        if (dossierId is null && orderNumber is null)
        {
            return Result.Ok(empty);
        }

        OrderEntry? order = null;
        IReadOnlyList<OrderTask> orderTasks = [];
        OrderTask? task = null;
        if (orderNumber is { } number)
        {
            order = await reader.FindOrderByNumberAsync(number, cancellationToken);

            // Unbekannte Nummer, oder der Auftrag gehört nicht zum gewählten Dossier: leere Liste (RF-01).
            if (order is null || order.IsDeleted || (dossierId is { } wanted && order.DossierId != wanted))
            {
                return Result.Ok(empty);
            }

            orderTasks = (await tasks.ListByOrdersAsync([order.Id], cancellationToken))
                .Where(entry => !entry.IsDeleted)
                .OrderBy(entry => entry.Number)
                .ThenBy(entry => entry.Id.Value)
                .ToList();

            if (query.TaskNumber is > 0)
            {
                task = orderTasks.FirstOrDefault(entry => entry.Number == query.TaskNumber);
                if (task is null)
                {
                    // Unbekannte Etappe: keine Zeilen; Auftrag und Etappen bleiben für «Hinzufügen».
                    return Result.Ok(empty with { OrderId = order.Id.Value, OrderNumber = order.Number, Tasks = ToTaskDtos(orderTasks) });
                }
            }
        }

        var criteria = new FeedbackPositionCriteria(dossierId, order?.Id.Value, task?.Id.Value);

        // Je eine Zeile mehr als erlaubt, damit sich «es gibt mehr» erkennen lässt (RF-14).
        var saved = await reports.ListAsync(criteria, ListPositionReports.MaxRows + 1, cancellationToken);
        var proposed = await reader.ListMaterialPositionsAsync(criteria, ListPositionReports.MaxRows + 1, cancellationToken);
        var truncated = saved.Count > ListPositionReports.MaxRows || proposed.Count > ListPositionReports.MaxRows;

        var rows = new List<PositionReportRowDto>(saved.Count + proposed.Count);
        await AddSavedRowsAsync(rows, saved, order, orderTasks, cancellationToken);

        var reportedPositions = saved
            .Where(report => !report.IsDeleted && report.PositionId is not null)
            .Select(report => report.PositionId!.Value)
            .ToHashSet();
        var candidates = proposed
            .Where(row => !row.Position.IsDeleted
                && !reportedPositions.Contains(row.Position.Id)
                && AmortizationRules.IsMaterial(row.Position.GroupTypeNumber, row.Position.IsWarehouseRent))
            .ToList();

        var warnings = new List<string>();
        var priceByItem = await FindPricesAsync(candidates, warnings, cancellationToken);
        foreach (var candidate in candidates)
        {
            var position = candidate.Position;
            var quantity = AmortizationRules.DefaultQuantity(position.GroupTypeNumber, position.Quantity, position.DeliveredQuantity);
            var price = priceByItem.GetValueOrDefault(position.ItemId);
            rows.Add(new PositionReportRowDto
            {
                OrderId = position.OrderId.Value,
                OrderNumber = candidate.OrderNumber,
                TaskId = position.TaskId.Value,
                TaskNumber = candidate.TaskNumber,
                TaskDateFrom = candidate.TaskDateFrom,
                PositionId = position.Id.Value,
                ItemId = position.ItemId,
                ItemNumber = position.ItemNumber,
                ItemName = position.ItemName,
                GroupTypeNumber = position.GroupTypeNumber,
                Quantity = position.Quantity,
                DeliveredQuantity = position.DeliveredQuantity,
                AmortizedQuantity = quantity,
                UnitPrice = price,
                Amount = AmortizationRules.Amount(quantity, price),
                Status = position.Status,
            });
        }

        // RF-06: Auftragsnummer, Etappennummer, Artikeltext; danach stabil (gespeicherte vor Vorschlägen).
        var sorted = rows
            .OrderBy(row => row.OrderNumber)
            .ThenBy(row => row.TaskNumber)
            .ThenBy(row => row.ItemName, PositionReportSupport.ItemText)
            .ThenBy(row => row.ItemNumber, StringComparer.Ordinal)
            .ThenBy(row => row.Id is null)
            .ThenBy(row => row.PositionId ?? row.Id)
            .ToList();
        if (sorted.Count > ListPositionReports.MaxRows)
        {
            truncated = true;
            sorted = sorted.Take(ListPositionReports.MaxRows).ToList();
        }

        return Result.Ok(new PositionReportSheetDto(
            order?.Id.Value,
            order?.Number,
            ToTaskDtos(orderTasks),
            sorted,
            truncated,
            prices.IsAvailable)
        {
            Warnings = warnings,
        });
    }

    private static List<PositionReportTaskDto> ToTaskDtos(IReadOnlyList<OrderTask> orderTasks) =>
        orderTasks.Select(entry => new PositionReportTaskDto(entry.Id.Value, entry.Number, entry.DateFrom)).ToList();

    /// <summary>
    /// Gespeicherte Zeilen mit Nummern von Auftrag und Etappe und mit Menge, Liefermenge und Status
    /// ihrer Position (RF-05). Zeilen gelöschter Etappen oder Aufträge erscheinen nicht
    /// (<c>usp_ORDE_GetPostOrderDetail.sql:256</c>).
    /// </summary>
    private async Task AddSavedRowsAsync(
        List<PositionReportRowDto> rows,
        IReadOnlyList<OrderPositionReport> saved,
        OrderEntry? order,
        IReadOnlyList<OrderTask> orderTasks,
        CancellationToken cancellationToken)
    {
        var alive = saved.Where(report => !report.IsDeleted).ToList();
        if (alive.Count == 0)
        {
            return;
        }

        // Aufträge und Etappen: bei gewähltem Auftrag sind sie schon gelesen.
        var orderNumbers = new Dictionary<OrderEntryId, int>();
        var tasksById = new Dictionary<OrderTaskId, OrderTask>();
        if (order is not null)
        {
            orderNumbers[order.Id] = order.Number;
            foreach (var entry in orderTasks)
            {
                tasksById[entry.Id] = entry;
            }
        }

        var missingOrders = alive.Select(report => report.OrderId).Where(id => !orderNumbers.ContainsKey(id)).Distinct().ToList();
        if (missingOrders.Count > 0)
        {
            foreach (var entry in await orders.ListByIdsAsync(missingOrders, cancellationToken))
            {
                if (!entry.IsDeleted)
                {
                    orderNumbers[entry.Id] = entry.Number;
                }
            }

            foreach (var entry in await tasks.ListByOrdersAsync(missingOrders, cancellationToken))
            {
                if (!entry.IsDeleted)
                {
                    tasksById[entry.Id] = entry;
                }
            }
        }

        // Positionen der gespeicherten Zeilen: zwei Abfragen (Verkauf, Miete) statt einer je Zeile.
        var positionsById = new Dictionary<OrderPositionId, OrderPosition>();
        var taskIds = alive.Where(report => report.PositionId is not null).Select(report => report.TaskId).Distinct().ToList();
        if (taskIds.Count > 0)
        {
            foreach (var type in _materialTypes)
            {
                foreach (var position in await positions.ListByTasksAsync(taskIds, type, cancellationToken))
                {
                    positionsById[position.Id] = position;
                }
            }
        }

        foreach (var report in alive)
        {
            if (!orderNumbers.TryGetValue(report.OrderId, out var number) || !tasksById.TryGetValue(report.TaskId, out var task))
            {
                continue;
            }

            OrderPosition? position = null;
            if (report.PositionId is { } positionId)
            {
                positionsById.TryGetValue(positionId, out position);
            }

            rows.Add(new PositionReportRowDto
            {
                Id = report.Id.Value,
                Version = report.Version,
                OrderId = report.OrderId.Value,
                OrderNumber = number,
                TaskId = report.TaskId.Value,
                TaskNumber = task.Number,
                TaskDateFrom = task.DateFrom,
                PositionId = report.PositionId?.Value,
                ItemId = report.ItemId,
                ItemNumber = report.ItemNumber,
                ItemName = report.ItemName,
                GroupTypeNumber = report.GroupTypeNumber,
                Quantity = position?.Quantity ?? 0m,
                DeliveredQuantity = position?.DeliveredQuantity ?? 0m,
                AmortizedQuantity = report.AmortizedQuantity,
                UnitPrice = report.UnitPrice,
                Amount = report.Amount,
                Status = position?.Status ?? OrderStatusRules.Reported,
            });
        }
    }

    /// <summary>
    /// Interner Preis der Vorschläge am heutigen Tag (RF-04), ein Aufruf für alle Artikel. Ohne
    /// angeschlossene Preisfindung bleibt der Preis 0.
    /// </summary>
    private async Task<IReadOnlyDictionary<Guid, decimal>> FindPricesAsync(
        List<FeedbackPositionRow> candidates,
        List<string> warnings,
        CancellationToken cancellationToken)
    {
        if (!prices.IsAvailable || candidates.Count == 0)
        {
            return new Dictionary<Guid, decimal>();
        }

        var itemIds = candidates.Select(candidate => candidate.Position.ItemId).Distinct().ToList();
        if (itemIds.Count > AmortizationPriceLimits.MaxItemsPerCall)
        {
            warnings.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"Der interne Preis wurde nur für die ersten {AmortizationPriceLimits.MaxItemsPerCall} von {itemIds.Count} verschiedenen Artikeln ermittelt; die übrigen stehen mit Preis 0. Bitte Auftrag oder Etappe angeben."));
            itemIds = itemIds.Take(AmortizationPriceLimits.MaxItemsPerCall).ToList();
        }

        return await prices.FindAsync(itemIds, clock.Today, cancellationToken);
    }
}

/// <summary>
/// Interner Preis eines Artikels am heutigen Tag für den Dialog «Neue Position erstellen» (Entwurf
/// 5.2, RF-04, RF-08); 0 ohne Preis oder ohne angeschlossene Preisfindung. Recht
/// <see cref="FeedbackPermissions.View"/>.
/// </summary>
/// <param name="ItemId">Der Artikel.</param>
public sealed record GetAmortizationPrice(Guid ItemId) : IQuery<decimal>;

public sealed class GetAmortizationPriceValidator : AbstractValidator<GetAmortizationPrice>
{
    public GetAmortizationPriceValidator()
    {
        RuleFor(query => query.ItemId).NotEmpty().WithMessage("Bitte einen Artikel wählen.");
    }
}

public sealed class GetAmortizationPriceHandler(
    IAmortizationPriceSource prices,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : IQueryHandler<GetAmortizationPrice, decimal>
{
    public async Task<Result<decimal>> Handle(GetAmortizationPrice query, CancellationToken cancellationToken)
    {
        var permission = FeedbackErrors.EnsurePermission(currentUser, FeedbackPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (!prices.IsAvailable)
        {
            return Result.Ok(0m);
        }

        var found = await prices.FindAsync([query.ItemId], clock.Today, cancellationToken);
        return Result.Ok(found.GetValueOrDefault(query.ItemId));
    }
}

/// <summary>
/// Einstellungen der Amortisation für die Oberfläche: Vorgabe des Prozentsatzes im Druckdialog
/// (Reg. C-063; Entwurf A-Rm-11). Recht <see cref="FeedbackPermissions.View"/>.
/// </summary>
public sealed record GetAmortizationSettings : IQuery<AmortizationSettingsDto>;

public sealed class GetAmortizationSettingsHandler(
    AmortizationSettings settings,
    IAmortizationPriceSource prices,
    ICurrentUser currentUser)
    : IQueryHandler<GetAmortizationSettings, AmortizationSettingsDto>
{
    public Task<Result<AmortizationSettingsDto>> Handle(GetAmortizationSettings query, CancellationToken cancellationToken)
    {
        var permission = FeedbackErrors.EnsurePermission(currentUser, FeedbackPermissions.View);
        return Task.FromResult(permission.IsFailed
            ? Result.Fail<AmortizationSettingsDto>(permission.Errors)
            : Result.Ok(new AmortizationSettingsDto(settings.DefaultPercent, prices.IsAvailable)));
    }
}
