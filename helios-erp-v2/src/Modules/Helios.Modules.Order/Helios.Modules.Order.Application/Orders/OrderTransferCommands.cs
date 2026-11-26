using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Pricing;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Order.Application.Orders;

// ---------------------------------------------------------------------------
// Kopieren (Entwurf 5.8; Vertrag 2.4; vorläufig Reg. C-048: nur im selben Bereich)
// ---------------------------------------------------------------------------

/// <summary>
/// Kopiert einen Auftrag ins selbe Dossier (Entwurf 5.8; <c>P/usp_ORDE_CopyOrder.sql</c>): Kopf mit
/// Texten, Etappen, Adressen, Bedarf und Verkehrsträger, Status 15, neue Nummer; Währung,
/// Preisliste und Zahlungskondition des Debitors. Positionen erhalten den Preis der Preisfindung
/// (R-27) und den Rabatt 0 und werden mit dem Rechenkern gerechnet. Als Unterauftrag ohne Positionen.
/// </summary>
/// <remarks>
/// Weicht <paramref name="TargetDepartmentId"/> vom Bereich der Quelle ab, lehnt der Befehl ab, bis
/// über die Referenzaufträge entschieden ist (Reg. C-048, Vertrag 2.4). Nicht kopiert werden
/// Zuteilungen, Schadenfälle, Kalkulationszeilen und der Verweis auf die Offerte.
/// </remarks>
/// <param name="Id">Der Quellauftrag.</param>
/// <param name="TargetDepartmentId">Bereich der Kopie; vorerst der Bereich der Quelle.</param>
/// <param name="TargetBranchId">Sparte der Kopie; ohne Angabe die der Quelle.</param>
/// <param name="AsSubOrder">Die Kopie wird Unterauftrag der Quelle, ohne Positionen.</param>
public sealed record CopyOrder(Guid Id, Guid TargetDepartmentId, Guid? TargetBranchId, bool AsSubOrder) : ICommand<Guid>;

public sealed class CopyOrderValidator : AbstractValidator<CopyOrder>
{
    public CopyOrderValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.TargetDepartmentId).NotEmpty().WithMessage(OrderMessages.TargetDepartmentRequired);
    }
}

public sealed class CopyOrderHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderTaskAddressRepository addresses,
    IOrderTaskRequirementRepository requirements,
    IOrderCarrierRepository carriers,
    IOrderTotalsRepository totals,
    IOrderNumberAllocator numbers,
    IOrderAccessGuard guard,
    ICustomerDirectory customers,
    IDepartmentDirectory departments,
    ICurrencyRates currencyRates,
    IItemCatalog items,
    PricingOptions pricingOptions,
    IDateTimeProvider clock)
    : ICommandHandler<CopyOrder, Guid>
{
    public async Task<Result<Guid>> Handle(CopyOrder command, CancellationToken cancellationToken)
    {
        var source = await orders.GetByIdAsync(OrderEntryId.From(command.Id), cancellationToken);
        if (source is null)
        {
            return Result.Fail<Guid>(OrderSupport.OrderNotFound(command.Id));
        }

        // Recht und Sperren der Quelle: ein gesperrtes Dossier oder ein gesperrter Kunde verbietet das Kopieren (R-33, R-34).
        var editable = await guard.EnsureEditableAsync(source, cancellationToken);
        if (editable.IsFailed)
        {
            return editable;
        }

        if (command.TargetDepartmentId != source.DepartmentId)
        {
            return Result.Fail<Guid>(OrderSupport.Rule(OrderRules.OtherDepartmentNotSupported, OrderMessages.OtherDepartmentNotSupported));
        }

        if (!departments.IsAvailable)
        {
            return Result.Fail<Guid>(IntegrationErrors.Unavailable(OrderPortNames.DepartmentDirectory));
        }

        var department = await departments.GetAsync(source.DepartmentId, cancellationToken);
        if (department is null)
        {
            return Result.Fail<Guid>(OrderSupport.DepartmentNotFound(source.DepartmentId));
        }

        // Währung, Preisliste und Zahlungskondition des Debitors, sonst die der Quelle (P/usp_ORDE_CopyOrder.sql:377-379).
        var customer = source.CustomerId is { } customerId && customers.IsAvailable
            ? await customers.GetAsync(customerId, cancellationToken)
            : null;
        var baseCurrency = await currencyRates.GetBaseCurrencyAsync(cancellationToken);
        var currencyId = customer is null
            ? source.CurrencyId
            : customer.CurrencyId is { } wanted && wanted != Guid.Empty && wanted != baseCurrency.CurrencyId ? wanted : null;
        var rate = 1m;
        if (currencyId is { } foreign)
        {
            rate = foreign == source.CurrencyId
                ? source.ExchangeRate
                : (await currencyRates.GetRateAsync(foreign, source.OrderDate, cancellationToken)).Rate;
            rate = rate > 0m ? rate : 1m;
        }

        var data = source.ToData() with
        {
            CurrencyId = currencyId,
            PriceListId = customer is null ? source.PriceListId : customer.PriceListId,
            PaymentTermNumber = customer?.PaymentTermNumber ?? source.PaymentTermNumber,
        };
        if (currencyId != source.CurrencyId)
        {
            // Neue Währung: der Pauschalbetrag in Hauswährung bleibt, der in Fremdwährung folgt (R-22).
            data = OrderPricingSupport.CompleteFlatTotals(data, rate, enteredInForeignCurrency: false, OrderPricingSupport.HomeCurrencyIsChf(baseCurrency));
        }

        var origin = new OrderOrigin
        {
            DepartmentId = source.DepartmentId,
            BranchId = OrderSupport.NonEmpty(command.TargetBranchId) ?? source.BranchId,
            DossierId = source.DossierId,
            ParentOrderId = command.AsSubOrder ? source.Id : null,
            Language = source.Language,
            ExchangeRate = rate,
        };

        var sourceTasks = await tasks.ListByOrderAsync(source.Id, cancellationToken);
        IReadOnlyList<OrderPosition> sourcePositions = command.AsSubOrder ? [] : await positions.ListByOrderAsync(source.Id, cancellationToken);
        var sourceCarriers = await carriers.ListByOrderAsync(source.Id, cancellationToken);

        try
        {
            var number = await numbers.NextAsync(department.Number, cancellationToken);
            var copy = OrderEntry.Create(OrderEntryId.New(), number, origin, data);
            await orders.AddAsync(copy, cancellationToken);

            var copyTotals = OrderTotals.Create(copy.Id);
            await totals.AddAsync(copyTotals, cancellationToken);

            var created = new List<OrderPosition>();
            var optionTasks = new HashSet<OrderTaskId>();
            foreach (var sourceTask in sourceTasks)
            {
                var task = await CopyTaskAsync(copy, sourceTask, cancellationToken);
                if (task.IsOption)
                {
                    optionTasks.Add(task.Id);
                }

                foreach (var sourcePosition in sourcePositions.Where(position => position.TaskId == sourceTask.Id).OrderBy(position => position.Sequence))
                {
                    created.Add(await CopyPositionAsync(copy, task, sourcePosition, cancellationToken));
                }
            }

            foreach (var sourceCarrier in sourceCarriers)
            {
                await carriers.AddAsync(
                    OrderCarrier.Create(OrderCarrierId.New(), copy.Id, sourceCarrier.ToData(), sourceCarrier.ToQuotationValues()),
                    cancellationToken);
            }

            OrderPricingSupport.Calculate(copy, created, optionTasks, OrderPricingSupport.HomeCurrencyIsChf(baseCurrency), pricingOptions, copyTotals, clock.UtcNow);
            return Result.Ok(copy.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }

    /// <summary>
    /// Die Etappe mit Adressen und Bedarf: Status 15, nicht gesperrt, gleiche Nummer und gleiches Datum;
    /// Standorte der Disposition und Versicherung leer (P/usp_ORDE_CopyOrder.sql:464-489). Der
    /// Dispositionsbereich bleibt, weil die Kopie im selben Bereich liegt.
    /// </summary>
    private async Task<OrderTask> CopyTaskAsync(OrderEntry copy, OrderTask sourceTask, CancellationToken cancellationToken)
    {
        var taskData = sourceTask.ToData() with
        {
            InsuranceNumber = 0,
            LocationId = null,
            DispoLocationId = null,
            ShowInScheduling = true,
        };
        var task = OrderTask.Create(OrderTaskId.New(), copy.Id, sourceTask.Number, taskData);
        await tasks.AddAsync(task, cancellationToken);

        foreach (var address in await addresses.ListByTaskAsync(sourceTask.Id, cancellationToken))
        {
            await addresses.AddAsync(OrderTaskAddress.Create(OrderTaskAddressId.New(), task.Id, address.SortOrder, address.ToData()), cancellationToken);
        }

        foreach (var requirement in await requirements.ListByTaskAsync(sourceTask.Id, cancellationToken))
        {
            await requirements.AddAsync(OrderTaskRequirement.Create(OrderTaskRequirementId.New(), task.Id, requirement.ToData()), cancellationToken);
        }

        return task;
    }

    /// <summary>
    /// Die Position mit der Momentaufnahme der Quelle, dem Preis der Preisfindung am Auftragsdatum
    /// (R-27; ohne angeschlossenen Artikel der Preis der Quelle) und dem Rabatt 0
    /// (P/usp_ORDE_CopyOrder.sql:585-690). Die Beträge rechnet danach der Rechenkern.
    /// </summary>
    private async Task<OrderPosition> CopyPositionAsync(OrderEntry copy, OrderTask task, OrderPosition sourcePosition, CancellationToken cancellationToken)
    {
        var price = items.IsAvailable
            ? await items.FindUnitPriceAsync(sourcePosition.ItemId, copy.OrderDate, copy.PriceListId, cancellationToken)
            : sourcePosition.UnitPrice;
        var positionData = sourcePosition.ToData() with
        {
            UnitPrice = price,
            UnitPriceForeign = OrderPricingSupport.ForeignPrice(price, copy),
            DiscountPercent = 0m,
            OrderTypeNumber = 0,
            Room = string.Empty,
        };
        var position = OrderPosition.Create(OrderPositionId.New(), copy.Id, task.Id, sourcePosition.Sequence, sourcePosition.ToItem(), positionData);
        await positions.AddAsync(position, cancellationToken);
        return position;
    }
}

// ---------------------------------------------------------------------------
// Verschieben in ein anderes Dossier (Entwurf 5.8; Vertrag 2.4, Entscheid 3)
// ---------------------------------------------------------------------------

/// <summary>
/// Setzt das Dossier des Auftrags und aller seiner Unteraufträge (alle Ebenen) und liefert die Ids
/// der mitverschobenen Unteraufträge, ohne den Auftrag selbst. Prüft das Ziel über das Dossier
/// (vorhanden, nicht gesperrt). Wiederholbar.
/// </summary>
/// <param name="Id">Der Auftrag.</param>
/// <param name="DossierId">Das Ziel-Dossier.</param>
public sealed record MoveOrderToDossier(Guid Id, Guid DossierId) : ICommand<IReadOnlyList<Guid>>;

public sealed class MoveOrderToDossierValidator : AbstractValidator<MoveOrderToDossier>
{
    public MoveOrderToDossierValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.DossierId).NotEmpty().WithMessage(OrderMessages.TargetDossierRequired);
    }
}

public sealed class MoveOrderToDossierHandler(
    IOrderEntryRepository orders,
    IDossierDirectory dossiers,
    ICurrentUser currentUser)
    : ICommandHandler<MoveOrderToDossier, IReadOnlyList<Guid>>
{
    public async Task<Result<IReadOnlyList<Guid>>> Handle(MoveOrderToDossier command, CancellationToken cancellationToken)
    {
        var permission = OrderSupport.EnsurePermission(currentUser, OrderPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var order = await orders.GetByIdAsync(OrderEntryId.From(command.Id), cancellationToken);
        if (order is null)
        {
            return Result.Fail<IReadOnlyList<Guid>>(OrderSupport.OrderNotFound(command.Id));
        }

        // Das Ziel prüft das Dossier; ohne angeschlossenes Dossier gibt es keines (Port P-2).
        if (!dossiers.IsAvailable)
        {
            return Result.Fail<IReadOnlyList<Guid>>(IntegrationErrors.Unavailable(OrderPortNames.DossierDirectory));
        }

        var target = await dossiers.GetAsync(command.DossierId, cancellationToken);
        if (target is null || target.IsDeleted)
        {
            return Result.Fail<IReadOnlyList<Guid>>(OrderSupport.DossierNotFound(command.DossierId));
        }

        if (OrderLocks.DossierLock(target) is { } targetLock)
        {
            return Result.Fail<IReadOnlyList<Guid>>(OrderSupport.Rule(OrderRules.TargetDossierLocked, targetLock.Message));
        }

        try
        {
            var subOrders = await orders.ListSubOrdersAsync(order.Id, cancellationToken);
            order.MoveToDossier(target.Id);
            orders.Update(order);
            foreach (var subOrder in subOrders)
            {
                subOrder.MoveToDossier(target.Id);
                orders.Update(subOrder);
            }

            IReadOnlyList<Guid> moved = subOrders.Select(subOrder => subOrder.Id.Value).ToList();
            return Result.Ok(moved);
        }
        catch (DomainException exception)
        {
            return Result.Fail<IReadOnlyList<Guid>>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Löschen (Entwurf 5.8, R-38, F-10; Vertrag 2.4)
// ---------------------------------------------------------------------------

/// <summary>
/// Löscht einen Auftrag (weich) samt Etappen, Positionen, Adressen, Bedarf, Zuteilungen,
/// Verkehrsträgern, Schadenfällen und Summen. Nur wenn alle Etappen Status unter 17 haben (R-38) und
/// weder Dossier noch Kunde sperren (R-33, R-34). Unteraufträge bleiben bestehen. Trägt der Auftrag
/// eine Offerte, meldet er ihr als letzten Schritt die Freigabe (S-2). Wiederholbar: Ein bereits
/// gelöschter Auftrag meldet Erfolg.
/// </summary>
/// <param name="Id">Der Auftrag.</param>
/// <param name="ExpectedVersion">Versionsmarke des gelesenen Kopfs.</param>
public sealed record DeleteOrder(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeleteOrderValidator : AbstractValidator<DeleteOrder>
{
    public DeleteOrderValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteOrderHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderTaskAddressRepository addresses,
    IOrderTaskRequirementRepository requirements,
    IOrderTaskAssignmentRepository assignments,
    IOrderCarrierRepository carriers,
    IOrderClaimRepository claims,
    IOrderTotalsRepository totals,
    IDossierDirectory dossiers,
    ICustomerDirectory customers,
    IQuotationHandoverSource quotations,
    ICurrentUser currentUser,
    ILogger<DeleteOrderHandler> logger)
    : ICommandHandler<DeleteOrder>
{
    public async Task<Result> Handle(DeleteOrder command, CancellationToken cancellationToken)
    {
        var permission = OrderSupport.EnsurePermission(currentUser, OrderPermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var id = OrderEntryId.From(command.Id);
        var order = await orders.GetByIdAsync(id, cancellationToken);
        if (order is null)
        {
            // Wiederholbar (Vertrag 1.2, S-3): ein schon gelöschter Auftrag meldet Erfolg und wiederholt die Freigabe.
            var deleted = await orders.FindIncludingDeletedAsync(id, cancellationToken);
            if (deleted is not { IsDeleted: true })
            {
                return Result.Fail(OrderSupport.OrderNotFound(command.Id));
            }

            await ReleaseQuotationAsync(deleted, cancellationToken);
            return Result.Ok();
        }

        if (order.Version != command.ExpectedVersion)
        {
            return Result.Fail(OrderSupport.OrderChanged());
        }

        var locks = await OrderLocks.ReadAsync(order, dossiers, customers, cancellationToken);
        if (locks.IsLocked)
        {
            return locks.ToResult();
        }

        // R-38; ein Auftrag ohne Etappe ist löschbar (F-10).
        var orderTasks = await tasks.ListByOrderAsync(order.Id, cancellationToken);
        if (!OrderStatusRules.IsOrderDeletable(orderTasks.Select(task => task.Status)))
        {
            return Result.Fail(OrderSupport.Rule(OrderRules.NotDeletable, OrderMessages.NotDeletable));
        }

        // Positionen mit Rechnung sperren das Löschen (Befund ablauf/B6).
        var orderPositions = await positions.ListByOrderAsync(order.Id, cancellationToken);
        var invoiced = OrderPositionInvoiceLock.EnsureNoneInvoiced(orderPositions, $"Der Auftrag {order.Number}");
        if (invoiced.IsFailed)
        {
            return invoiced;
        }

        // Eigene Änderungen zuerst, alle Unterzeilen mit (F-10).
        foreach (var position in orderPositions)
        {
            positions.Remove(position);
        }

        foreach (var task in orderTasks)
        {
            foreach (var address in await addresses.ListByTaskAsync(task.Id, cancellationToken))
            {
                addresses.Remove(address);
            }

            foreach (var requirement in await requirements.ListByTaskAsync(task.Id, cancellationToken))
            {
                requirements.Remove(requirement);
            }

            foreach (var assignment in await assignments.ListByTaskAsync(task.Id, cancellationToken))
            {
                assignments.Remove(assignment);
            }

            tasks.Remove(task);
        }

        foreach (var carrier in await carriers.ListByOrderAsync(order.Id, cancellationToken))
        {
            carriers.Remove(carrier);
        }

        foreach (var claim in await claims.ListByOrderAsync(order.Id, cancellationToken))
        {
            claims.Remove(claim);
        }

        if (await totals.GetByIdAsync(order.Id, cancellationToken) is { } orderTotals)
        {
            totals.Remove(orderTotals);
        }

        orders.Remove(order);

        // Freigabe an die Offerte als letzter Schritt (S-2).
        await ReleaseQuotationAsync(order, cancellationToken);
        return Result.Ok();
    }

    private async Task ReleaseQuotationAsync(OrderEntry order, CancellationToken cancellationToken)
    {
        if (order.QuotationId is not { } quotationId)
        {
            return;
        }

        var released = await quotations.ReleaseOrderedAsync(quotationId, order.Id.Value, cancellationToken);
        if (released.IsFailed)
        {
            logger.LogWarning(
                "Die Offerte konnte die Löschung des Auftrags {OrderId} nicht vermerken; der Abgleich holt es nach.",
                order.Id.Value);
        }
    }
}
