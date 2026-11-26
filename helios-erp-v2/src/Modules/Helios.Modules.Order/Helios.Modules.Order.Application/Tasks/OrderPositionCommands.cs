using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Application.Tasks;

// Jeder Befehl an Positionen rechnet den Auftrag neu (Entwurf 5.3; Vertrag 4.4) und speichert
// Positionen und Summen in einem Zug.

// ---------------------------------------------------------------------------
// Positionen einer Etappe (sechs Listen: Dienstleistung, Verkauf, Miete, Gebühren, Pauschal)
// ---------------------------------------------------------------------------

/// <summary>
/// Die Positionen einer Etappe in der Reihenfolge der Erfassung; die Oberfläche verteilt sie nach
/// <see cref="OrderPositionDto.GroupTypeNumber"/> auf die sechs Listen. Verlangt das Leserecht des Auftrags.
/// </summary>
public sealed record ListOrderPositions(Guid OrderId, Guid TaskId) : IQuery<IReadOnlyList<OrderPositionDto>>;

public sealed class ListOrderPositionsValidator : AbstractValidator<ListOrderPositions>
{
    public ListOrderPositionsValidator()
    {
        RuleFor(query => query.OrderId).NotEmpty();
        RuleFor(query => query.TaskId).NotEmpty();
    }
}

public sealed class ListOrderPositionsHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    ICurrentUser currentUser)
    : IQueryHandler<ListOrderPositions, IReadOnlyList<OrderPositionDto>>
{
    public async Task<Result<IReadOnlyList<OrderPositionDto>>> Handle(ListOrderPositions query, CancellationToken cancellationToken)
    {
        var permission = OrderTaskSupport.EnsurePermission(currentUser, OrderPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var order = await OrderTaskSupport.LoadOrderAsync(orders, query.OrderId, cancellationToken);
        if (order.IsFailed)
        {
            return Result.Fail<IReadOnlyList<OrderPositionDto>>(order.Errors);
        }

        var task = await OrderTaskSupport.LoadTaskAsync(tasks, order.Value, query.TaskId, cancellationToken);
        if (task.IsFailed)
        {
            return Result.Fail<IReadOnlyList<OrderPositionDto>>(task.Errors);
        }

        IReadOnlyList<OrderPositionDto> result = (await positions.ListByTaskAsync(task.Value.Id, cancellationToken))
            .Where(position => !position.IsDeleted)
            .Select(position => position.ToDto())
            .ToList();
        return Result.Ok(result);
    }
}

// ---------------------------------------------------------------------------
// Positionen hinzufügen (Knopf «Auswahl», Dialoge selOrderDetail1…7, X:1418-1473)
// ---------------------------------------------------------------------------

/// <summary>
/// Ein gewählter Artikel (Entwurf 8.3). Ohne angeschlossenen Artikelkatalog nimmt der Server die
/// Angaben des Artikels (<paramref name="Item"/>) und den Preis aus der Anfrage (Entwurf 6.1).
/// </summary>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="Quantity">Menge; ohne Angabe 1.</param>
/// <param name="UnitPrice">Preis in Hauswährung; ohne Angabe der Preis der Preisfindung (R-25), sonst 0.</param>
/// <param name="Item">Angaben des Artikels; nur nötig, solange der Artikelkatalog nicht angeschlossen ist.</param>
public sealed record NewPosition(Guid ItemId, decimal? Quantity = null, decimal? UnitPrice = null, ItemSnapshot? Item = null);

/// <summary>
/// Fügt einer Etappe je gewähltem Artikel eine Position hinzu und rechnet den Auftrag neu. Die Art
/// der Position ist die Art der Artikelgruppe (Entwurf 2.2). Artikel, die in der Etappe schon stehen,
/// werden wie in der Offerte übergangen. Vorgaben: Menge 1; Faktor bei Dienstleistung = Dauer des
/// Depot-Fensters (R-09), bei Miete 1 (<c>X:142</c>), sonst 0; Preis nach R-25 (Preisliste des
/// Auftrags, sonst des Kunden, sonst Standardpreisliste von Bereich bzw. Firma, am Auftragsdatum),
/// Preis in Fremdwährung <c>R2(p / k)</c>.
/// </summary>
public sealed record AddOrderPositions(Guid OrderId, Guid TaskId, IReadOnlyList<NewPosition> Positions) : ICommand<OrderPositionsAdded>;

public sealed class NewPositionValidator : AbstractValidator<NewPosition>
{
    public NewPositionValidator()
    {
        RuleFor(position => position.ItemId).NotEmpty();
        RuleFor(position => position.Quantity)
            .Must(value => value is not { } quantity || OrderTaskRules.IsQuantity(quantity))
            .WithMessage(OrderTaskRules.NumberMessage);
        RuleFor(position => position.UnitPrice)
            .Must(value => value is not { } price || OrderTaskRules.IsMoney(price))
            .WithMessage(OrderTaskRules.NumberMessage);
        RuleFor(position => position.Item)
            .Must((position, item) => item is null || item.Id == position.ItemId)
            .WithMessage(OrderTaskRules.ItemMismatchMessage);
    }
}

public sealed class AddOrderPositionsValidator : AbstractValidator<AddOrderPositions>
{
    public AddOrderPositionsValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.TaskId).NotEmpty();
        RuleFor(command => command.Positions)
            .NotEmpty().WithMessage(OrderTaskRules.ItemsRequiredMessage)
            .Must(list => list is null || list.Count <= OrderTaskRules.MaxItemsPerCall).WithMessage(OrderTaskRules.TooManyItemsMessage);
        RuleForEach(command => command.Positions).NotNull().SetValidator(new NewPositionValidator());
    }
}

public sealed class AddOrderPositionsHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderAccessGuard guard,
    IItemCatalog catalog,
    IOrderPriceSource prices,
    ICustomerDirectory customers,
    OrderRecalculator recalculator,
    IReferenceOrderSync referenceSync,
    ICurrentUser currentUser)
    : ICommandHandler<AddOrderPositions, OrderPositionsAdded>
{
    /// <summary>Periode einer neuen Miet- oder Lagermietposition (Original: <c>X:142</c>).</summary>
    public const decimal RentPeriod = 1m;

    /// <summary>Menge einer neuen Position.</summary>
    public const decimal DefaultQuantity = 1m;

    public async Task<Result<OrderPositionsAdded>> Handle(AddOrderPositions command, CancellationToken cancellationToken)
    {
        var permission = OrderTaskSupport.EnsurePermission(currentUser, OrderPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var loaded = await OrderTaskSupport.LoadEditableOrderAsync(orders, guard, command.OrderId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<OrderPositionsAdded>(loaded.Errors);
        }

        var order = loaded.Value;
        var foundTask = await OrderTaskSupport.LoadEditableTaskAsync(tasks, order, command.TaskId, cancellationToken);
        if (foundTask.IsFailed)
        {
            return Result.Fail<OrderPositionsAdded>(foundTask.Errors);
        }

        var task = foundTask.Value;

        // (a) Lesen: Artikel und Preise, bevor sich etwas ändert (Vertrag S-1).
        var existing = (await positions.ListByTaskAsync(task.Id, cancellationToken)).Where(position => !position.IsDeleted).ToList();
        var present = existing.Select(position => position.ItemId).ToHashSet();
        var wanted = new List<(NewPosition Request, OrderPositionItem Item, PriceLineKind Kind)>();
        var skipped = new List<Guid>();
        foreach (var request in command.Positions)
        {
            if (!present.Add(request.ItemId))
            {
                skipped.Add(request.ItemId);
                continue;
            }

            var item = await ItemOfAsync(request, order.Language, cancellationToken);
            if (item.IsFailed)
            {
                return Result.Fail<OrderPositionsAdded>(item.Errors);
            }

            wanted.Add((request, item.Value, PriceLineKinds.FromItemGroup(item.Value.GroupTypeNumber, item.Value.IsWarehouseRent)));
        }

        var unitPrices = new Dictionary<Guid, decimal>();
        var withoutPrice = new List<Guid>();
        if (wanted.Any(entry => entry.Request.UnitPrice is null))
        {
            var priceListId = await PriceListOfAsync(order, cancellationToken);
            foreach (var (request, _, _) in wanted.Where(entry => entry.Request.UnitPrice is null))
            {
                var quote = await prices.FindPriceAsync(new OrderPriceRequest(request.ItemId, order.OrderDate, priceListId, order.DepartmentId), cancellationToken);
                if (quote.IsFailed)
                {
                    return Result.Fail<OrderPositionsAdded>(quote.Errors);
                }

                if (!quote.Value.HasPrice)
                {
                    withoutPrice.Add(request.ItemId);
                }

                unitPrices[request.ItemId] = quote.Value.HasPrice ? MoneyRounding.Round2(quote.Value.UnitPrice) : 0m;
            }
        }

        // (c) Eigene Änderungen.
        try
        {
            var terms = OrderPricingTerms.Of(order);
            var sequence = await positions.NextSequenceAsync(task.Id, cancellationToken);
            var added = new List<OrderPosition>();
            foreach (var (request, item, kind) in wanted)
            {
                var unitPrice = request.UnitPrice ?? unitPrices[request.ItemId];
                var position = OrderPosition.Create(
                    OrderPositionId.New(),
                    order.Id,
                    task.Id,
                    sequence++,
                    item,
                    new OrderPositionData
                    {
                        Quantity = request.Quantity ?? DefaultQuantity,
                        Factor = DefaultFactor(kind, task),
                        UnitPrice = unitPrice,
                        UnitPriceForeign = OrderPricingMapping.ForeignUnitPrice(unitPrice, terms),
                    });
                await positions.AddAsync(position, cancellationToken);
                added.Add(position);
            }

            if (added.Count > 0)
            {
                await recalculator.RecalculateAsync(order, OrderRecalculationChanges.WithPositions(added), cancellationToken);
                await referenceSync.SyncTaskAsync(task.Id, cancellationToken);
            }

            return Result.Ok(new OrderPositionsAdded(added.Select(position => position.Id.Value).ToList(), skipped, withoutPrice));
        }
        catch (DomainException exception)
        {
            return Result.Fail<OrderPositionsAdded>(BusinessRuleError.FromException(exception));
        }
    }

    /// <summary>R-09: Dienstleistung = Dauer des Depot-Fensters; Miete und Lagermiete 1; sonst 0.</summary>
    public static decimal DefaultFactor(PriceLineKind kind, OrderTask task)
    {
        ArgumentNullException.ThrowIfNull(task);
        return kind switch
        {
            PriceLineKind.Service => TaskTimeWindow.DepotHours(task.DepotTimeFrom, task.DepotTimeTo),
            PriceLineKind.Rent or PriceLineKind.WarehouseRent => RentPeriod,
            _ => 0m,
        };
    }

    /// <summary>
    /// Momentaufnahme des Artikels: aus dem Artikelkatalog in der Sprache des Auftrags, sonst aus der
    /// Anfrage (Entwurf 6.1). Nur aktive Artikel.
    /// </summary>
    private async Task<Result<OrderPositionItem>> ItemOfAsync(NewPosition request, string language, CancellationToken cancellationToken)
    {
        ItemSnapshot? snapshot;
        if (catalog.IsAvailable)
        {
            snapshot = await catalog.GetAsync(request.ItemId, language, cancellationToken);
            if (snapshot is null)
            {
                return Result.Fail<OrderPositionItem>(new NotFoundError("Artikel", request.ItemId));
            }
        }
        else
        {
            snapshot = request.Item;
            if (snapshot is null)
            {
                return Result.Fail<OrderPositionItem>(OrderTaskSupport.Rule(
                    OrderTaskRules.ItemSnapshotRequired,
                    "Das Modul Artikel ist nicht angeschlossen: Jede neue Position braucht die Angaben ihres Artikels."));
            }
        }

        return snapshot.IsActive
            ? Result.Ok(snapshot.ToPositionItem())
            : Result.Fail<OrderPositionItem>(OrderTaskSupport.Rule(OrderTaskRules.ItemInactive, $"Der Artikel {snapshot.Number} ist nicht aktiv."));
    }

    /// <summary>
    /// Preisliste des Belegs: die des Auftrags, sonst die des Kunden (<c>usp_ITEM_GetItemList.sql:51-58</c>
    /// nach Vertrag VA-3); ohne angeschlossenen Kunden nur die des Auftrags. Die Standardpreisliste von
    /// Bereich bzw. Firma ergänzt die Preisfindung.
    /// </summary>
    private async Task<Guid?> PriceListOfAsync(OrderEntry order, CancellationToken cancellationToken)
    {
        if (order.PriceListId is { } own)
        {
            return own;
        }

        if (order.CustomerId is not { } customerId || !customers.IsAvailable)
        {
            return null;
        }

        var customer = await customers.GetAsync(customerId, cancellationToken);
        return customer?.PriceListId;
    }
}

// ---------------------------------------------------------------------------
// Position ändern (Zellen Menge, Stunden/Periode, Preis, Preis FW, Rabatt)
// ---------------------------------------------------------------------------

/// <summary>
/// Ändert eine Position und rechnet den Auftrag neu. Preise nach R-16/R-17: Ein eingegebener Preis in
/// Fremdwährung bestimmt den Preis (<c>p = R2(pf × k)</c>); ein geänderter Preis bestimmt den Preis in
/// Fremdwährung (<c>pf = R2(p / k)</c>); bleibt der Preis, wie er war, bleibt auch der Preis in
/// Fremdwährung. Der Rabatt wirkt nur bei Gesamtrabatt 0 und rabattberechtigten Positionen (RK-4).
/// Eine Position mit Rechnung lässt sich nicht ändern (<see cref="OrderPositionInvoiceLock"/>).
/// </summary>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="PositionId">Die Position.</param>
/// <param name="ExpectedVersion">Versionsmarke des gelesenen Stands.</param>
/// <param name="Quantity">Menge.</param>
/// <param name="Factor">Stunden bzw. Periode.</param>
/// <param name="UnitPrice">Preis in Hauswährung.</param>
/// <param name="UnitPriceForeign">Preis in Fremdwährung, nur wenn der Benutzer ihn eingegeben hat.</param>
/// <param name="DiscountPercent">Rabatt der Zeile.</param>
public sealed record UpdateOrderPosition(
    Guid OrderId,
    Guid PositionId,
    uint ExpectedVersion,
    decimal Quantity,
    decimal Factor,
    decimal UnitPrice,
    decimal? UnitPriceForeign,
    decimal DiscountPercent) : ICommand;

public sealed class UpdateOrderPositionValidator : AbstractValidator<UpdateOrderPosition>
{
    public UpdateOrderPositionValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.PositionId).NotEmpty();
        RuleFor(command => command.Quantity).Must(OrderTaskRules.IsQuantity).WithMessage(OrderTaskRules.NumberMessage);
        RuleFor(command => command.Factor).Must(OrderTaskRules.IsQuantity).WithMessage(OrderTaskRules.NumberMessage);
        RuleFor(command => command.UnitPrice).Must(OrderTaskRules.IsMoney).WithMessage(OrderTaskRules.NumberMessage);
        RuleFor(command => command.UnitPriceForeign)
            .Must(value => value is not { } price || OrderTaskRules.IsMoney(price))
            .WithMessage(OrderTaskRules.NumberMessage);
        RuleFor(command => command.DiscountPercent).Must(OrderTaskRules.IsPercent).WithMessage(OrderTaskRules.DiscountMessage);
    }
}

public sealed class UpdateOrderPositionHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderAccessGuard guard,
    OrderRecalculator recalculator,
    IReferenceOrderSync referenceSync,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateOrderPosition>
{
    public async Task<Result> Handle(UpdateOrderPosition command, CancellationToken cancellationToken)
    {
        var loaded = await OrderPositionSupport.LoadEditablePositionAsync(
            orders, tasks, positions, guard, currentUser, command.OrderId, command.PositionId, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var (order, task, position) = loaded.Value;

        // Befund ablauf/B6 (Nachprüfung N2): Die Neuberechnung fasst eine Position mit Rechnung nicht an.
        // Geänderte Menge, Stunden, Preise oder Rabatt blieben ohne neuen Betrag, und Auftrag und
        // Rechnung stimmten nicht mehr überein. Jedes Feld dieses Befehls wirkt auf den Betrag.
        var changeable = OrderPositionInvoiceLock.EnsureChangeable(position);
        if (changeable.IsFailed)
        {
            return changeable;
        }

        try
        {
            var terms = OrderPricingTerms.Of(order);
            var (unitPrice, unitPriceForeign) = Prices(position, command, terms);
            position.Update(position.ToData() with
            {
                Quantity = command.Quantity,
                Factor = command.Factor,
                UnitPrice = unitPrice,
                UnitPriceForeign = unitPriceForeign,
                DiscountPercent = command.DiscountPercent,
            });
            positions.Update(position);

            await recalculator.RecalculateAsync(order, OrderRecalculationChanges.None, cancellationToken);
            await referenceSync.SyncTaskAsync(task.Id, cancellationToken);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }

    /// <summary>R-16, R-17 (Entwurf 4.3; wie die Offerte 4.5).</summary>
    public static (decimal UnitPrice, decimal UnitPriceForeign) Prices(OrderPosition position, UpdateOrderPosition command, OrderPricingTerms terms)
    {
        ArgumentNullException.ThrowIfNull(position);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(terms);

        if (terms.HasForeignCurrency && command.UnitPriceForeign is { } foreign)
        {
            return (OrderPricingMapping.HomeUnitPrice(foreign, terms), foreign);
        }

        var unitPriceForeign = terms.HasForeignCurrency && command.UnitPrice == position.UnitPrice
            ? position.UnitPriceForeign
            : OrderPricingMapping.ForeignUnitPrice(command.UnitPrice, terms);
        return (command.UnitPrice, unitPriceForeign);
    }
}

// ---------------------------------------------------------------------------
// Position löschen
// ---------------------------------------------------------------------------

/// <summary>
/// Löscht eine Position (bleibt als Historie erhalten) und rechnet den Auftrag neu. Eine Position, die
/// eine Rechnung trägt (Rechnungsbezug oder Status ab 35, auch 99; <see cref="OrderRecalculation.IsInvoiced"/>),
/// lässt sich nicht löschen (Befund ablauf/B6): Sonst fände die Rechnung sie beim Speichern und
/// Abschliessen nicht mehr, und die Nachmeldung aller Positionen der Rechnung scheiterte.
/// </summary>
public sealed record DeleteOrderPosition(Guid OrderId, Guid PositionId, uint ExpectedVersion) : ICommand;

public sealed class DeleteOrderPositionValidator : AbstractValidator<DeleteOrderPosition>
{
    public DeleteOrderPositionValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.PositionId).NotEmpty();
    }
}

public sealed class DeleteOrderPositionHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderAccessGuard guard,
    OrderRecalculator recalculator,
    IReferenceOrderSync referenceSync,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteOrderPosition>
{
    /// <summary>Regelname: Die Position ist in einer Rechnung erfasst oder verrechnet und lässt sich nicht löschen.</summary>
    public const string InvoicedRule = OrderPositionInvoiceLock.Rule;

    public async Task<Result> Handle(DeleteOrderPosition command, CancellationToken cancellationToken)
    {
        // Eine Position zu löschen ist eine Änderung der Etappe (Original: Unterliste der Maske).
        var loaded = await OrderPositionSupport.LoadEditablePositionAsync(
            orders, tasks, positions, guard, currentUser, command.OrderId, command.PositionId, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var (order, task, position) = loaded.Value;

        // Befund ablauf/B6: Die Etappe bleibt bis Status 24 bearbeitbar, auch wenn eine ihrer Positionen
        // schon in einem Rechnungsentwurf steht (SetInvoice ändert die Etappe nicht). Dieselbe Regel, nach
        // der die Neuberechnung eine Position mit Rechnung nicht anfasst.
        var deletable = OrderPositionInvoiceLock.EnsureDeletable(position);
        if (deletable.IsFailed)
        {
            return deletable;
        }

        try
        {
            positions.Remove(position);
            await recalculator.RecalculateAsync(order, OrderRecalculationChanges.None, cancellationToken);
            await referenceSync.SyncTaskAsync(task.Id, cancellationToken);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Rabatt für alle Zeilen einer Art setzen (Leiste «Rabatt» mit «berechnen», R-08)
// ---------------------------------------------------------------------------

/// <summary>
/// R-08 «berechnen»: setzt den Rabatt aller Positionen einer Art der Etappe (Miete samt Lagermiete)
/// und rechnet neu. Nicht für Gebühren; bei einem Gesamtrabatt ≠ 0 gewinnt dieser (RK-4). Gibt die
/// Anzahl der betroffenen Positionen zurück.
/// </summary>
public sealed record ApplyGroupDiscount(Guid OrderId, Guid TaskId, int GroupTypeNumber, decimal Percent) : ICommand<int>;

public sealed class ApplyGroupDiscountValidator : AbstractValidator<ApplyGroupDiscount>
{
    public ApplyGroupDiscountValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.TaskId).NotEmpty();
        RuleFor(command => command.GroupTypeNumber)
            .Must(number => OrderTaskRules.ListGroupTypeNumbers.Contains(number))
            .WithMessage(OrderTaskRules.GroupTypeMessage);
        RuleFor(command => command.Percent).Must(OrderTaskRules.IsPercent).WithMessage(OrderTaskRules.DiscountMessage);
    }
}

public sealed class ApplyGroupDiscountHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderAccessGuard guard,
    OrderRecalculator recalculator,
    IReferenceOrderSync referenceSync,
    ICurrentUser currentUser)
    : ICommandHandler<ApplyGroupDiscount, int>
{
    /// <summary>Art der Gebühren (Liste 1078).</summary>
    public const int FeeGroupTypeNumber = 4;

    public async Task<Result<int>> Handle(ApplyGroupDiscount command, CancellationToken cancellationToken)
    {
        var permission = OrderTaskSupport.EnsurePermission(currentUser, OrderPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (command.GroupTypeNumber == FeeGroupTypeNumber)
        {
            // Gebühren haben keine Rabattspalte (X:2074-2083); «berechnen» übergeht sie (R-08).
            return Result.Fail<int>(OrderTaskSupport.Rule(OrderTaskRules.FeeWithoutDiscount, "Für Gebühren gibt es keinen Rabatt der Zeile."));
        }

        var loaded = await OrderTaskSupport.LoadEditableOrderAsync(orders, guard, command.OrderId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<int>(loaded.Errors);
        }

        var order = loaded.Value;
        var task = await OrderTaskSupport.LoadEditableTaskAsync(tasks, order, command.TaskId, cancellationToken);
        if (task.IsFailed)
        {
            return Result.Fail<int>(task.Errors);
        }

        try
        {
            var affected = (await positions.ListByTaskAsync(task.Value.Id, cancellationToken))
                .Where(position => !position.IsDeleted
                    && position.GroupTypeNumber == command.GroupTypeNumber
                    && !OrderRecalculation.IsInvoiced(position))
                .ToList();
            foreach (var position in affected)
            {
                position.Update(position.ToData() with { DiscountPercent = command.Percent });
                positions.Update(position);
            }

            if (affected.Count > 0)
            {
                await recalculator.RecalculateAsync(order, OrderRecalculationChanges.None, cancellationToken);
                await referenceSync.SyncTaskAsync(task.Value.Id, cancellationToken);
            }

            return Result.Ok(affected.Count);
        }
        catch (DomainException exception)
        {
            return Result.Fail<int>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Positionen mit Rechnung (Befund ablauf/B6)
// ---------------------------------------------------------------------------

/// <summary>
/// Sperre der Positionen, die eine Rechnung tragen (Rechnungsbezug oder Status ab 35, auch 99;
/// <see cref="OrderRecalculation.IsInvoiced"/>; Befund ablauf/B6). Ihre Etappe bleibt bis Status 24
/// bearbeitbar, weil <c>SetInvoice</c> die Etappe nicht ändert; darum prüft jeder Befehl, der eine
/// Position ändert oder löscht, selbst. Die Neuberechnung fasst eine Position mit Rechnung nicht an
/// (eine Änderung bliebe ohne neuen Betrag), und ohne die Position fände die Rechnung sie beim Speichern
/// und Abschliessen nicht mehr: Die Nachmeldung aller ihrer Positionen scheiterte.
/// </summary>
/// <remarks>
/// Die Meldung trägt die Ids der gesperrten Positionen als Metadatum <see cref="OrderPositionIdsMetadataKey"/>
/// (derselbe Schlüssel wie in der Rechnung), damit eine Maske sie markieren kann.
/// </remarks>
public static class OrderPositionInvoiceLock
{
    /// <summary>Regelname: Die Position ist in einer Rechnung erfasst oder als fakturiert markiert.</summary>
    public const string Rule = "order.position.invoiced";

    /// <summary>Metadatum der Meldung: die gesperrten Positionen (Ids).</summary>
    public const string OrderPositionIdsMetadataKey = "orderPositionIds";

    /// <summary>So viele Bezeichnungen nennt die Meldung beim Löschen einer Etappe oder eines Auftrags höchstens.</summary>
    public const int NamedPositions = 3;

    /// <summary>Lehnt das Ändern einer Position mit Rechnung ab (Menge, Stunden/Periode, Preise, Rabatt).</summary>
    public static Result EnsureChangeable(OrderPosition position) => EnsureSingle(position, "ändern");

    /// <summary>Lehnt das Löschen einer Position mit Rechnung ab.</summary>
    public static Result EnsureDeletable(OrderPosition position) => EnsureSingle(position, "löschen");

    /// <summary>
    /// Lehnt das Löschen einer Etappe oder eines Auftrags ab, wenn eine nicht gelöschte Position eine
    /// Rechnung trägt (für das Löschen von Etappe und Auftrag; dort löscht es alle Positionen mit).
    /// </summary>
    /// <param name="positions">Die Positionen der Etappe bzw. des Auftrags; gelöschte zählen nicht.</param>
    /// <param name="subject">Was gelöscht werden soll, z. B. «Die Etappe 3».</param>
    public static Result EnsureNoneInvoiced(IEnumerable<OrderPosition> positions, string subject)
    {
        ArgumentNullException.ThrowIfNull(positions);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);

        var invoiced = positions.Where(position => !position.IsDeleted && OrderRecalculation.IsInvoiced(position)).ToList();
        if (invoiced.Count == 0)
        {
            return Result.Ok();
        }

        var names = string.Join(", ", invoiced.Take(NamedPositions).Select(position => $"«{position.ItemName}»"));
        var more = invoiced.Count > NamedPositions ? ", …" : string.Empty;
        return Result.Fail(Refusal(
            $"{subject} enthält Positionen, die in einer Rechnung erfasst oder als fakturiert markiert sind ({names}{more}), und lässt sich nicht löschen. Stehen sie in einem Rechnungsentwurf, bitte sie zuerst dort entfernen.",
            invoiced));
    }

    private static Result EnsureSingle(OrderPosition position, string verb)
    {
        ArgumentNullException.ThrowIfNull(position);
        return OrderRecalculation.IsInvoiced(position)
            ? Result.Fail(Refusal(
                $"Die Position «{position.ItemName}» ist in einer Rechnung erfasst oder als fakturiert markiert und lässt sich nicht {verb}. Steht sie in einem Rechnungsentwurf, bitte sie zuerst dort entfernen.",
                [position]))
            : Result.Ok();
    }

    private static BusinessRuleError Refusal(string message, IReadOnlyList<OrderPosition> positions)
    {
        var error = OrderTaskSupport.Rule(Rule, message);
        error.WithMetadata(OrderPositionIdsMetadataKey, positions.Select(position => position.Id.Value).ToArray());
        return error;
    }
}

internal static class OrderPositionSupport
{
    /// <summary>
    /// Recht, Auftrag änderbar (R-33, R-34), Position gehört zum Auftrag und entspricht dem gelesenen
    /// Stand, ihre Etappe ist bearbeitbar (R-36).
    /// </summary>
    public static async Task<Result<(OrderEntry Order, OrderTask Task, OrderPosition Position)>> LoadEditablePositionAsync(
        IOrderEntryRepository orders,
        IOrderTaskRepository tasks,
        IOrderPositionRepository positions,
        IOrderAccessGuard guard,
        ICurrentUser currentUser,
        Guid orderId,
        Guid positionId,
        uint expectedVersion,
        CancellationToken cancellationToken)
    {
        var permission = OrderTaskSupport.EnsurePermission(currentUser, OrderPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var loaded = await OrderTaskSupport.LoadEditableOrderAsync(orders, guard, orderId, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var order = loaded.Value;
        var position = await positions.GetByIdAsync(OrderPositionId.From(positionId), cancellationToken).ConfigureAwait(false);
        if (position is null || position.OrderId != order.Id)
        {
            return Result.Fail(OrderTaskSupport.PositionNotFound(positionId));
        }

        var version = OrderTaskSupport.EnsureVersion(position.Version, expectedVersion, "Die Position");
        if (version.IsFailed)
        {
            return version;
        }

        var task = await OrderTaskSupport.LoadEditableTaskAsync(tasks, order, position.TaskId.Value, cancellationToken).ConfigureAwait(false);
        if (task.IsFailed)
        {
            return Result.Fail(task.Errors);
        }

        return Result.Ok((order, task.Value, position));
    }
}
