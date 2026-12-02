using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Integration.Rental;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Application.Integration;

// Angebote des Auftrags an das Mietkonto (Entwurf Mietkonto 6.4 VM-1 bis VM-3, Signaturen 8.6; Paket
// MV der Lager-Welle W1). Ohne Route, nur über ISender (Adapter RentOrderDirectoryAdapter im Host);
// sie verlangen deshalb nur eine Anmeldung (Vertrag M-9: Folge eines im Lager geprüften Befehls) und
// sind wiederholbar (Vertrag S-3). Listen umfassen höchstens 200 Ids (Vertrag K-6).

// ---------------------------------------------------------------------------
// VM-1: Etappen und Positionen lesen (auch gelöschte)
// ---------------------------------------------------------------------------

/// <summary>
/// Etappen mit den Angaben ihres Auftrags für das Mietkonto (Anzeige, Rechte nach Bereich,
/// Sachbearbeiter). Liefert auch gelöschte Etappen und Etappen gelöschter Aufträge; unbekannte Ids fehlen.
/// </summary>
/// <param name="TaskIds">1 bis 200 Etappen.</param>
public sealed record ListRentalTaskReferences(IReadOnlyList<Guid> TaskIds) : IQuery<IReadOnlyList<RentalTaskReferenceDto>>;

/// <summary>Eine Etappe mit den Angaben ihres Auftrags.</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="OrderId">Ihr Auftrag.</param>
/// <param name="OrderNumber">Nummer des Auftrags.</param>
/// <param name="OrderTitle">Titel des Auftrags.</param>
/// <param name="OrderDate">Auftragsdatum.</param>
/// <param name="DossierId">Dossier des Auftrags.</param>
/// <param name="CustomerId">Debitor des Auftrags.</param>
/// <param name="DepartmentId">Bereich des Auftrags.</param>
/// <param name="BranchId">Sparte des Auftrags.</param>
/// <param name="SchedulingDepartmentId">Dispositionsbereich der Etappe.</param>
/// <param name="TaskNumber">Nummer der Etappe.</param>
/// <param name="TaskDateFrom">«Datum von» der Etappe.</param>
/// <param name="ResponsibleUserId">Sachbearbeiter des Auftrags.</param>
/// <param name="IsOrderDeleted">Der Auftrag ist gelöscht.</param>
/// <param name="IsTaskDeleted">Die Etappe ist gelöscht.</param>
public sealed record RentalTaskReferenceDto(
    Guid TaskId,
    Guid OrderId,
    int OrderNumber,
    string OrderTitle,
    DateOnly OrderDate,
    Guid? DossierId,
    Guid? CustomerId,
    Guid DepartmentId,
    Guid? BranchId,
    Guid? SchedulingDepartmentId,
    int TaskNumber,
    DateOnly TaskDateFrom,
    Guid? ResponsibleUserId,
    bool IsOrderDeleted,
    bool IsTaskDeleted);

public sealed class ListRentalTaskReferencesValidator : AbstractValidator<ListRentalTaskReferences>
{
    public ListRentalTaskReferencesValidator()
    {
        RuleFor(query => query.TaskIds).Must(OrderFollowUpSupport.IsIdList).WithMessage(OrderFollowUpSupport.IdListMessage);
    }
}

public sealed class ListRentalTaskReferencesHandler(IOrderRentalStore store, ICurrentUser currentUser)
    : IQueryHandler<ListRentalTaskReferences, IReadOnlyList<RentalTaskReferenceDto>>
{
    public async Task<Result<IReadOnlyList<RentalTaskReferenceDto>>> Handle(ListRentalTaskReferences query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var rows = await store.ListTaskReferencesAsync(query.TaskIds.Distinct().ToList(), cancellationToken);
        return Result.Ok(rows);
    }
}

/// <summary>
/// Positionen für das Mietkonto (Preis für die Anzeige, Status, Löschmarke). Liefert auch gelöschte
/// Positionen; unbekannte Ids fehlen.
/// </summary>
/// <param name="PositionIds">1 bis 200 Positionen.</param>
public sealed record ListRentalPositions(IReadOnlyList<Guid> PositionIds) : IQuery<IReadOnlyList<RentalPositionDto>>;

/// <summary>Eine Position des Auftrags.</summary>
/// <param name="PositionId">Die Position.</param>
/// <param name="OrderId">Ihr Auftrag.</param>
/// <param name="TaskId">Ihre Etappe.</param>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="UnitPrice">Preis in Hauswährung.</param>
/// <param name="Status">Status der Position.</param>
/// <param name="IsDeleted">Die Position ist gelöscht.</param>
public sealed record RentalPositionDto(Guid PositionId, Guid OrderId, Guid TaskId, Guid ItemId, decimal UnitPrice, int Status, bool IsDeleted);

public sealed class ListRentalPositionsValidator : AbstractValidator<ListRentalPositions>
{
    public ListRentalPositionsValidator()
    {
        RuleFor(query => query.PositionIds).Must(OrderFollowUpSupport.IsIdList).WithMessage(OrderFollowUpSupport.IdListMessage);
    }
}

public sealed class ListRentalPositionsHandler(IOrderRentalStore store, ICurrentUser currentUser)
    : IQueryHandler<ListRentalPositions, IReadOnlyList<RentalPositionDto>>
{
    public async Task<Result<IReadOnlyList<RentalPositionDto>>> Handle(ListRentalPositions query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var rows = await store.ListPositionsAsync(query.PositionIds.Distinct().ToList(), cancellationToken);
        IReadOnlyList<RentalPositionDto> positions = rows
            .Select(row => new RentalPositionDto(row.PositionId, row.OrderId, row.TaskId, row.ItemId, row.UnitPrice, row.Status, row.IsDeleted))
            .ToList();
        return Result.Ok(positions);
    }
}

// ---------------------------------------------------------------------------
// VM-2: Saldoverkauf (Mietkonto R-16)
// ---------------------------------------------------------------------------

/// <summary>
/// Legt für einen Saldoverkauf des Mietkontos eine Position mit vorgegebener Id an (Mietkonto R-16):
/// in Auftrag und Etappe der Mietposition, Menge = Liefermenge = verkaufte Menge, Faktor 0, Rabatt 0,
/// Status 30; Preis nach der Preisfindung des Auftrags am Tag des Verkaufs, Fremdwährungspreis zum
/// Kurs des Auftrags (berichtigt F-06). Danach rechnet der Auftrag neu wie bei <c>AddOrderPositions</c>.
/// Gehört der Verkaufsartikel einer Art an, bei der der Faktor zählt (Dienstleistung, Miete,
/// Lagermiete), gilt Faktor 1, damit der Betrag wie im Original Menge × Preis bleibt (R-16).
/// Besteht die Position schon (auch gelöscht), meldet der Befehl Erfolg ohne Wirkung.
/// </summary>
/// <remarks>
/// Preisfindung (R-16): Preisliste des Auftrags, sonst des Kunden; ohne beide der Preis der
/// Rückfallpreisliste (<paramref name="FallbackPriceListLegacyId"/>, Vorgabe 83), den der Adapter
/// im Modul Artikel liest und als <paramref name="FallbackUnitPrice"/> mitgibt, weil die
/// Preisfindung des Auftrags keine alten Listennummern kennt; ohne Preis dort die Standardpreisliste
/// von Bereich bzw. Firma. Anders als <c>AddOrderPositions</c> wird ein schon vorhandener Artikel der
/// Etappe nicht übergangen, und die Sperren von Auftrag und Etappe gelten nicht (das Mietkonto hat
/// den Verkauf bereits geprüft).
/// </remarks>
/// <param name="PositionId">Id der neuen Position (vom Mietkonto vergeben; wiederholbar).</param>
/// <param name="OrderId">Auftrag der Mietposition.</param>
/// <param name="TaskId">Etappe der Mietposition.</param>
/// <param name="ItemId">Der Verkaufsartikel.</param>
/// <param name="Quantity">Die verkaufte Menge (Saldo), grösser als 0.</param>
/// <param name="SaleDate">Tag des Verkaufs; Stichtag des Preises.</param>
/// <param name="FallbackPriceListLegacyId">Alte Nummer der Rückfallpreisliste (Einstellung des Mietkontos).</param>
/// <param name="FallbackUnitPrice">Preis in der Rückfallpreisliste; leer, wenn sie keinen kennt.</param>
public sealed record AddRentalSalePosition(
    Guid PositionId,
    Guid OrderId,
    Guid TaskId,
    Guid ItemId,
    decimal Quantity,
    DateOnly SaleDate,
    int? FallbackPriceListLegacyId,
    decimal? FallbackUnitPrice = null) : ICommand<RentalSalePositionDto>;

/// <summary>Die angelegte (oder schon bestehende) Position.</summary>
/// <param name="PositionId">Die Position.</param>
/// <param name="UnitPrice">Preis in Hauswährung.</param>
/// <param name="TotalAmount">Betrag in Hauswährung nach der Neuberechnung.</param>
public sealed record RentalSalePositionDto(Guid PositionId, decimal UnitPrice, decimal TotalAmount);

public sealed class AddRentalSalePositionValidator : AbstractValidator<AddRentalSalePosition>
{
    public AddRentalSalePositionValidator()
    {
        RuleFor(command => command.PositionId).NotEmpty();
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.TaskId).NotEmpty();
        RuleFor(command => command.ItemId).NotEmpty();
        RuleFor(command => command.Quantity)
            .GreaterThan(0m)
            .Must(OrderTaskRules.IsQuantity)
            .WithMessage(OrderTaskRules.NumberMessage);
        RuleFor(command => command.SaleDate).NotEqual(default(DateOnly));
        RuleFor(command => command.FallbackPriceListLegacyId).GreaterThan(0).When(command => command.FallbackPriceListLegacyId is not null);
        RuleFor(command => command.FallbackUnitPrice).GreaterThanOrEqualTo(0m).When(command => command.FallbackUnitPrice is not null);
    }
}

public sealed class AddRentalSalePositionHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderRentalStore store,
    IItemCatalog catalog,
    IOrderPriceSource prices,
    ICustomerDirectory customers,
    OrderRecalculator recalculator,
    IReferenceOrderSync referenceSync,
    ICurrentUser currentUser)
    : ICommandHandler<AddRentalSalePosition, RentalSalePositionDto>
{
    public async Task<Result<RentalSalePositionDto>> Handle(AddRentalSalePosition command, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        // Wiederholbar: Eine schon bestehende Position bleibt, wie sie ist (auch eine gelöschte).
        var existing = await positions.GetByIdAsync(OrderPositionId.From(command.PositionId), cancellationToken);
        if (existing is not null)
        {
            return Result.Ok(new RentalSalePositionDto(existing.Id.Value, existing.UnitPrice, existing.TotalAmount));
        }

        var stored = (await store.ListPositionsAsync([command.PositionId], cancellationToken)).FirstOrDefault();
        if (stored is not null)
        {
            return Result.Ok(new RentalSalePositionDto(stored.PositionId, stored.UnitPrice, stored.TotalAmount));
        }

        // (a) Lesen und prüfen.
        var loaded = await OrderTaskSupport.LoadOrderAsync(orders, command.OrderId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<RentalSalePositionDto>(loaded.Errors);
        }

        var order = loaded.Value;
        var foundTask = await OrderTaskSupport.LoadTaskAsync(tasks, order, command.TaskId, cancellationToken);
        if (foundTask.IsFailed)
        {
            return Result.Fail<RentalSalePositionDto>(foundTask.Errors);
        }

        var task = foundTask.Value;

        // Ohne Artikelkatalog keine Momentaufnahme des Verkaufsartikels (die Anfrage trägt keine).
        if (!catalog.IsAvailable)
        {
            return Result.Fail<RentalSalePositionDto>(IntegrationErrors.Unavailable(RentalOrderRules.ItemCatalogPort));
        }

        var snapshot = await catalog.GetAsync(command.ItemId, order.Language, cancellationToken);
        if (snapshot is null)
        {
            return Result.Fail<RentalSalePositionDto>(new NotFoundError("Artikel", command.ItemId));
        }

        var price = await UnitPriceAsync(command, order, cancellationToken);
        if (price.IsFailed)
        {
            return Result.Fail<RentalSalePositionDto>(price.Errors);
        }

        // (c) Eigene Änderungen.
        try
        {
            var unitPrice = price.Value;
            var item = snapshot.ToPositionItem();
            var sequence = await positions.NextSequenceAsync(task.Id, cancellationToken);
            var position = OrderPosition.Create(
                OrderPositionId.From(command.PositionId),
                order.Id,
                task.Id,
                sequence,
                item,
                new OrderPositionData
                {
                    Quantity = command.Quantity,
                    Factor = SaleFactor(item),
                    UnitPrice = unitPrice,
                    UnitPriceForeign = OrderPricingMapping.ForeignUnitPrice(unitPrice, OrderPricingTerms.Of(order)),
                    DiscountPercent = 0m,
                });
            position.SetDeliveredQuantity(command.Quantity);
            position.RaiseStatus(OrderStatusRules.Reported);
            await positions.AddAsync(position, cancellationToken);

            await recalculator.RecalculateAsync(order, OrderRecalculationChanges.WithPositions([position]), cancellationToken);
            await referenceSync.SyncTaskAsync(task.Id, cancellationToken);

            return Result.Ok(new RentalSalePositionDto(position.Id.Value, position.UnitPrice, position.TotalAmount));
        }
        catch (DomainException exception)
        {
            return Result.Fail<RentalSalePositionDto>(BusinessRuleError.FromException(exception));
        }
    }

    /// <summary>
    /// R-16: Faktor 0 wie im Original; zählt der Faktor in der Zeilenrechnung (Dienstleistung, Miete,
    /// Lagermiete), 1, damit der Betrag Menge × Preis bleibt (Original: <c>decQty * decPrice</c>).
    /// </summary>
    /// <param name="item">Der Verkaufsartikel.</param>
    internal static decimal SaleFactor(OrderPositionItem item) =>
        PriceLineKinds.UsesFactor(PriceLineKinds.FromItemGroup(item.GroupTypeNumber, item.IsWarehouseRent)) ? 1m : 0m;

    /// <summary>
    /// R-16: Preisliste des Auftrags, sonst des Kunden, über die Preisfindung des Auftrags; ohne beide
    /// der Preis der Rückfallpreisliste, falls sie einen kennt; sonst die Standardpreisliste.
    /// </summary>
    private async Task<Result<decimal>> UnitPriceAsync(AddRentalSalePosition command, OrderEntry order, CancellationToken cancellationToken)
    {
        var priceListId = order.PriceListId;
        if (priceListId is null && order.CustomerId is { } customerId && customers.IsAvailable)
        {
            priceListId = (await customers.GetAsync(customerId, cancellationToken))?.PriceListId;
        }

        if (priceListId is null && command.FallbackUnitPrice is { } fallback)
        {
            return Result.Ok(MoneyRounding.Round2(fallback));
        }

        var quote = await prices.FindPriceAsync(new OrderPriceRequest(command.ItemId, command.SaleDate, priceListId, order.DepartmentId), cancellationToken);
        if (quote.IsFailed)
        {
            return Result.Fail<decimal>(quote.Errors);
        }

        return Result.Ok(quote.Value.HasPrice ? MoneyRounding.Round2(quote.Value.UnitPrice) : 0m);
    }
}

// ---------------------------------------------------------------------------
// VM-3: Transfer Mietartikel (Mietkonto R-64 bis R-66)
// ---------------------------------------------------------------------------

/// <summary>
/// Zieht die Positionen eines Quellauftrags in einen neuen Auftrag im Zieldossier um (Mietkonto R-64
/// bis R-66, ein Schritt des Transfers). Der neue Auftrag trägt die Vorgaben des Zieldossiers wie
/// <c>CreateOrder</c> (Bereich, Sparte, Sachbearbeiter, heutiges Datum, Status 15, ohne Offerte) und aus
/// dem Quellauftrag Kunde, Kundenadresse, Kontakt, Titel, Referenz, Kontaktperson, Kontaktart,
/// Volumen, Objekt, Zahlungskondition, Pauschale (auch in Fremdwährung), Rabatt 1 bis 4 sowie
/// Währung, Kurs, Preisliste und Sprache. Je Quelletappe mit umziehenden Positionen entsteht eine
/// Etappe mit allen Angaben, Status und Übertragungsstatus, «In Disposition anzeigen» nein. Jede
/// Position wird mit allen Werten, Beträgen und ihrem Status kopiert (ohne Rechnungsbezug, Herkunft =
/// alte Position) und im Quellauftrag gelöscht. Danach werden die geänderten Quelletappen und die neuen
/// Etappen im Referenzauftrag nachgeführt (<see cref="IReferenceOrderSync"/>).
/// </summary>
/// <remarks>
/// Berichtigt F-13: Kontakt und Objekt erhalten ihre eigenen Werte (Original: die Adress-Id); jede
/// Quelletappe erhält ihre eigene Etappe; gelöschte Positionen ziehen nicht um. Eine Position mit
/// Rechnung (Rechnungsbezug oder Status ab 35) bleibt im Quellauftrag stehen, damit die Rechnung
/// ihre Position behält; ihre Kopie trägt wie im Original den Status der Quelle (ab 35; nur mit
/// Rechnungsbezug unter 35: 99) und ist damit nicht fakturierbar: Die Miete fakturiert danach allein das
/// Mietkonto über seine Perioden. Die Sperre des Quelldossiers gilt nicht, die des Ziels schon.
/// Wiederholbar über <paramref name="NewOrderId"/>: Besteht der Auftrag schon, meldet der Befehl die
/// Zuordnung aus <c>SourcePositionId</c> ohne weitere Wirkung.
/// </remarks>
/// <param name="NewOrderId">Id des neuen Auftrags (vom Mietkonto vergeben).</param>
/// <param name="SourceOrderId">Der Quellauftrag.</param>
/// <param name="TargetDossierId">Das Zieldossier.</param>
/// <param name="PositionIds">Die Positionen des Quellauftrags (1 bis 200).</param>
public sealed record TransferRentalOrder(Guid NewOrderId, Guid SourceOrderId, Guid TargetDossierId, IReadOnlyList<Guid> PositionIds)
    : ICommand<RentalOrderTransferDto>;

/// <summary>Ergebnis eines Transfers.</summary>
/// <param name="NewOrderId">Der neue Auftrag.</param>
/// <param name="NewOrderNumber">Seine Nummer.</param>
/// <param name="Moves">Je umgezogene Position die neue Position und Etappe.</param>
public sealed record RentalOrderTransferDto(Guid NewOrderId, int NewOrderNumber, IReadOnlyList<RentalPositionMoveDto> Moves);

/// <summary>Eine umgezogene Position.</summary>
/// <param name="SourcePositionId">Die alte Position.</param>
/// <param name="NewPositionId">Die neue Position.</param>
/// <param name="NewTaskId">Die neue Etappe.</param>
/// <param name="NewTaskNumber">Nummer der neuen Etappe.</param>
public sealed record RentalPositionMoveDto(Guid SourcePositionId, Guid NewPositionId, Guid NewTaskId, int NewTaskNumber);

public sealed class TransferRentalOrderValidator : AbstractValidator<TransferRentalOrder>
{
    public TransferRentalOrderValidator()
    {
        RuleFor(command => command.NewOrderId).NotEmpty().NotEqual(command => command.SourceOrderId);
        RuleFor(command => command.SourceOrderId).NotEmpty();
        RuleFor(command => command.TargetDossierId).NotEmpty();
        RuleFor(command => command.PositionIds).Must(OrderFollowUpSupport.IsIdList).WithMessage(OrderFollowUpSupport.IdListMessage);
    }
}

public sealed class TransferRentalOrderHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderRentalStore store,
    IOrderNumberAllocator numbers,
    IDossierDirectory dossiers,
    IDepartmentDirectory departments,
    OrderRecalculator recalculator,
    IReferenceOrderSync referenceSync,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<TransferRentalOrder, RentalOrderTransferDto>
{
    public async Task<Result<RentalOrderTransferDto>> Handle(TransferRentalOrder command, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        // Wiederholbar: Der neue Auftrag besteht schon.
        var done = await orders.FindIncludingDeletedAsync(OrderEntryId.From(command.NewOrderId), cancellationToken);
        if (done is not null)
        {
            return done.IsDeleted
                ? Result.Fail<RentalOrderTransferDto>(OrderSupport.Rule(RentalOrderRules.TransferOrderDeleted, RentalOrderRules.TransferOrderDeletedMessage))
                : Result.Ok(await MovesOfAsync(done, cancellationToken));
        }

        var source = await orders.GetByIdAsync(OrderEntryId.From(command.SourceOrderId), cancellationToken);
        if (source is null)
        {
            return Result.Fail<RentalOrderTransferDto>(OrderSupport.OrderNotFound(command.SourceOrderId));
        }

        // Ziel über das Dossier (Port P-2); seine Sperre gilt (R-63), die der Quelle nicht.
        if (!dossiers.IsAvailable)
        {
            return Result.Fail<RentalOrderTransferDto>(IntegrationErrors.Unavailable(OrderPortNames.DossierDirectory));
        }

        var target = await dossiers.GetAsync(command.TargetDossierId, cancellationToken);
        if (target is null || target.IsDeleted)
        {
            return Result.Fail<RentalOrderTransferDto>(OrderSupport.DossierNotFound(command.TargetDossierId));
        }

        if (OrderLocks.DossierLock(target) is { } targetLock)
        {
            return Result.Fail<RentalOrderTransferDto>(OrderSupport.Rule(OrderRules.TargetDossierLocked, targetLock.Message));
        }

        // Ohne Bereichsnummer gibt es keine Auftragsnummer.
        if (!departments.IsAvailable)
        {
            return Result.Fail<RentalOrderTransferDto>(IntegrationErrors.Unavailable(OrderPortNames.DepartmentDirectory));
        }

        var department = await departments.GetAsync(target.DepartmentId, cancellationToken);
        if (department is null)
        {
            return Result.Fail<RentalOrderTransferDto>(OrderSupport.DepartmentNotFound(target.DepartmentId));
        }

        var moving = await MovingPositionsAsync(command, source, cancellationToken);
        if (moving.IsFailed)
        {
            return Result.Fail<RentalOrderTransferDto>(moving.Errors);
        }

        var sourceTasks = (await tasks.ListByOrderAsync(source.Id, cancellationToken)).ToDictionary(task => task.Id);
        var byTask = moving.Value
            .Where(position => sourceTasks.ContainsKey(position.TaskId))
            .GroupBy(position => position.TaskId)
            .OrderBy(group => sourceTasks[group.Key].Number)
            .ThenBy(group => group.Key.Value)
            .ToList();
        if (byTask.Count == 0)
        {
            return Result.Fail<RentalOrderTransferDto>(OrderSupport.Rule(RentalOrderRules.NothingToTransfer, RentalOrderRules.NothingToTransferMessage));
        }

        // (c) Eigene Änderungen.
        try
        {
            var number = await numbers.NextAsync(department.Number, cancellationToken);
            var created = OrderEntry.Create(OrderEntryId.From(command.NewOrderId), number, Origin(source, target), Header(source, target, clock.Today));
            await orders.AddAsync(created, cancellationToken);

            var addedTasks = new List<OrderTask>();
            var addedPositions = new List<OrderPosition>();
            var changedSourceTasks = new List<OrderTaskId>();
            var moves = new List<RentalPositionMoveDto>();
            foreach (var group in byTask)
            {
                var sourceTask = sourceTasks[group.Key];
                var task = OrderTask.Create(
                    OrderTaskId.New(),
                    created.Id,
                    sourceTask.Number,
                    sourceTask.ToData() with { ShowInScheduling = false },
                    new OrderTaskState(sourceTask.Status, TransferStatus: sourceTask.TransferStatus),
                    sourceTask.Id);
                await tasks.AddAsync(task, cancellationToken);
                addedTasks.Add(task);

                foreach (var sourcePosition in group.OrderBy(position => position.Sequence).ThenBy(position => position.Id.Value))
                {
                    var position = CopyPosition(created, task, sourcePosition);
                    await positions.AddAsync(position, cancellationToken);
                    addedPositions.Add(position);
                    if (!OrderRecalculation.IsInvoiced(sourcePosition))
                    {
                        positions.Remove(sourcePosition);
                        if (!changedSourceTasks.Contains(group.Key))
                        {
                            changedSourceTasks.Add(group.Key);
                        }
                    }

                    moves.Add(new RentalPositionMoveDto(sourcePosition.Id.Value, position.Id.Value, task.Id.Value, task.Number));
                }
            }

            await recalculator.RecalculateAsync(created, new OrderRecalculationChanges(addedTasks, addedPositions), cancellationToken);
            await recalculator.RecalculateAsync(source, OrderRecalculationChanges.None, cancellationToken);

            // Referenzauftrag nachführen wie AddOrderPositions und das Löschen von Positionen.
            foreach (var taskId in changedSourceTasks.Concat(addedTasks.Select(task => task.Id)))
            {
                await referenceSync.SyncTaskAsync(taskId, cancellationToken);
            }

            return Result.Ok(new RentalOrderTransferDto(created.Id.Value, created.Number, moves));
        }
        catch (DomainException exception)
        {
            return Result.Fail<RentalOrderTransferDto>(BusinessRuleError.FromException(exception));
        }
    }

    /// <summary>Kopf des neuen Auftrags (R-64): Vorgaben des Zieldossiers, Angaben der Quelle.</summary>
    internal static OrderHeaderData Header(OrderEntry source, DossierReference target, DateOnly today) => new()
    {
        OrderDate = today,
        CustomerId = source.CustomerId,
        CustomerAddressId = source.CustomerAddressId,
        CustomerContactId = source.CustomerContactId,
        Title = source.Title,
        CustomerReference = source.CustomerReference,
        Contact1 = source.Contact1,
        ContactTypeNumber = source.ContactTypeNumber,
        Volume = source.Volume,
        ObjectDescription = source.ObjectDescription,
        PaymentTermNumber = source.PaymentTermNumber,
        PriceListId = source.PriceListId,
        CurrencyId = source.CurrencyId,
        IsFlatRate = source.IsFlatRate,
        FlatTotal = source.FlatTotal,
        FlatTotalForeign = source.FlatTotalForeign,
        DiscountPercent = source.DiscountPercent,
        Discount2Percent = source.Discount2Percent,
        Discount3Percent = source.Discount3Percent,
        Discount4Percent = source.Discount4Percent,
        ResponsibleUserId = target.Responsibles.ResponsibleUserId,
        ExternalUserId = target.Responsibles.ConsultantUserId,
        AccountManagerUserId = target.Responsibles.SalesUserId,
    };

    /// <summary>Herkunft des neuen Auftrags: Bereich und Sparte des Zieldossiers, Sprache und Kurs der Quelle.</summary>
    internal static OrderOrigin Origin(OrderEntry source, DossierReference target) => new()
    {
        DepartmentId = target.DepartmentId,
        BranchId = target.BranchId,
        DossierId = target.Id,
        Language = source.Language,
        ExchangeRate = source.HasForeignCurrency ? source.ExchangeRate : 1m,
    };

    /// <summary>
    /// Die Kopie einer Position (R-66): alle Werte und gespeicherten Beträge, Liefermenge, Herkunft = alte
    /// Position, ohne Rechnungsbezug, mit dem Status der Quelle (<see cref="CopiedStatus"/>). Die
    /// Neuberechnung des neuen Auftrags rechnet nur Positionen ohne Rechnung neu; eine Kopie mit Status ab 35
    /// behält die Beträge der Quelle wie im Original.
    /// </summary>
    internal static OrderPosition CopyPosition(OrderEntry created, OrderTask task, OrderPosition sourcePosition)
    {
        var position = OrderPosition.Create(
            OrderPositionId.New(),
            created.Id,
            task.Id,
            sourcePosition.Sequence,
            sourcePosition.ToItem(),
            sourcePosition.ToData(),
            sourcePosition.Id);
        position.SetDeliveredQuantity(sourcePosition.DeliveredQuantity);
        position.ApplyCalculation(OrderPricingMapping.StoredResult(sourcePosition) with { Key = position.Id.Value });
        position.RaiseStatus(CopiedStatus(sourcePosition));
        return position;
    }

    /// <summary>
    /// Status der Kopie: der Status der Quelle wie im Original (<c>Transfer:260</c>). Trägt die Quelle eine
    /// Rechnung, bleibt die Kopie so nicht fakturierbar (Status über 34, R-11 der Rechnung), sonst würde die
    /// schon fakturierte Miete als gewöhnliche Auftragsposition ein zweites Mal vorgeschlagen; hat sie nur
    /// den Rechnungsbezug bei einem Status unter 35 (Altdaten), erhält die Kopie 99 «als fakturiert markiert».
    /// </summary>
    /// <param name="sourcePosition">Die alte Position.</param>
    internal static int CopiedStatus(OrderPosition sourcePosition) =>
        OrderRecalculation.IsInvoiced(sourcePosition) && sourcePosition.Status < OrderStatusRules.InvoiceCaptured
            ? OrderStatusRules.MarkedInvoiced
            : sourcePosition.Status;

    /// <summary>
    /// Die umziehenden Positionen des Quellauftrags. Gelöschte Positionen ziehen nicht um (berichtigt
    /// F-13); eine Id, die nicht zum Quellauftrag gehört, ist nicht gefunden.
    /// </summary>
    private async Task<Result<IReadOnlyList<OrderPosition>>> MovingPositionsAsync(TransferRentalOrder command, OrderEntry source, CancellationToken cancellationToken)
    {
        var visible = (await positions.ListByOrderAsync(source.Id, cancellationToken)).ToDictionary(position => position.Id.Value);
        var wanted = command.PositionIds.Distinct().ToList();
        var missing = wanted.Where(id => !visible.ContainsKey(id)).ToList();
        if (missing.Count > 0)
        {
            var stored = (await store.ListPositionsAsync(missing, cancellationToken)).ToDictionary(row => row.PositionId);
            var unknown = missing.FirstOrDefault(id => !stored.TryGetValue(id, out var row) || row.OrderId != source.Id.Value);
            if (unknown != Guid.Empty)
            {
                return Result.Fail<IReadOnlyList<OrderPosition>>(OrderFollowUpSupport.PositionNotFound(unknown));
            }
        }

        IReadOnlyList<OrderPosition> moving = wanted.Where(visible.ContainsKey).Select(id => visible[id]).ToList();
        return Result.Ok(moving);
    }

    /// <summary>Zuordnung eines schon angelegten Auftrags aus <c>SourcePositionId</c> (Wiederholung).</summary>
    private async Task<RentalOrderTransferDto> MovesOfAsync(OrderEntry created, CancellationToken cancellationToken)
    {
        var createdTasks = (await tasks.ListByOrderAsync(created.Id, cancellationToken)).ToDictionary(task => task.Id);
        var moves = (await positions.ListByOrderAsync(created.Id, cancellationToken))
            .Where(position => position.SourcePositionId is not null && createdTasks.ContainsKey(position.TaskId))
            .OrderBy(position => createdTasks[position.TaskId].Number)
            .ThenBy(position => position.Sequence)
            .Select(position => new RentalPositionMoveDto(
                position.SourcePositionId!.Value.Value,
                position.Id.Value,
                position.TaskId.Value,
                createdTasks[position.TaskId].Number))
            .ToList();
        return new RentalOrderTransferDto(created.Id.Value, created.Number, moves);
    }
}

/// <summary>Regeln und Portnamen der Angebote an das Mietkonto.</summary>
public static class RentalOrderRules
{
    /// <summary>Kurzname des Artikelkatalogs in <c>IntegrationErrors.Unavailable</c>.</summary>
    public const string ItemCatalogPort = "item_catalog";

    /// <summary>Keine der Positionen lässt sich umziehen (alle gelöscht).</summary>
    public const string NothingToTransfer = "order.rental.nothing_to_transfer";

    /// <summary>Meldung der Regel <see cref="NothingToTransfer"/>.</summary>
    public const string NothingToTransferMessage = "Keine der Positionen lässt sich umziehen: Sie sind im Auftrag gelöscht.";

    /// <summary>Der neue Auftrag eines wiederholten Transfers wurde inzwischen gelöscht.</summary>
    public const string TransferOrderDeleted = "order.rental.transfer_order_deleted";

    /// <summary>Meldung der Regel <see cref="TransferOrderDeleted"/>.</summary>
    public const string TransferOrderDeletedMessage = "Der neue Auftrag dieses Transfers wurde inzwischen gelöscht.";
}
