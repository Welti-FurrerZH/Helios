using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Application.Carriers;

// Reiter «International» (X:2596-2764): Agenten des Kopfs und «Frachtinformationen» je
// Verkehrsträger. Jeder Verkehrsträger wird für sich mit seiner Versionsmarke gespeichert
// (Reg. A-009); die Werte aus der Offerte und die Kalkulationszeilen ändert kein Befehl (W-07).
// Ändern verlangt das Recht und dass weder Dossier noch Kunde gesperrt sind (R-33, R-34).

/// <summary>
/// Neuer Verkehrsträger am Ende der Liste («Neu» der Leiste <c>OrderCarrierStrip</c>). Ohne
/// Angaben ist er leer; die Reihenfolge vergibt der Server (höchste + 1). Liefert die Id.
/// </summary>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="Data">Angaben; ohne Angabe leer. Die Reihenfolge darin zählt nicht.</param>
public sealed record AddOrderCarrier(Guid OrderId, OrderCarrierData? Data = null) : ICommand<Guid>;

public sealed class AddOrderCarrierValidator : AbstractValidator<AddOrderCarrier>
{
    public AddOrderCarrierValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.Data!).SetValidator(new OrderCarrierDataValidator()).When(command => command.Data is not null);
    }
}

public sealed class AddOrderCarrierHandler(
    IOrderEntryRepository orders,
    IOrderCarrierRepository carriers,
    IOrderAccessGuard guard,
    ICurrentUser currentUser)
    : ICommandHandler<AddOrderCarrier, Guid>
{
    public async Task<Result<Guid>> Handle(AddOrderCarrier command, CancellationToken cancellationToken)
    {
        var loaded = await OrderExtrasSupport.LoadEditableAsync(orders, guard, currentUser, command.OrderId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<Guid>(loaded.Errors);
        }

        var order = loaded.Value;
        var existing = await carriers.ListByOrderAsync(order.Id, cancellationToken);
        var next = existing.Where(carrier => !carrier.IsDeleted).Select(carrier => carrier.SortOrder).DefaultIfEmpty(0).Max() + 1;

        try
        {
            var data = (command.Data ?? new OrderCarrierData()) with { SortOrder = next };
            var carrier = OrderCarrier.Create(OrderCarrierId.New(), order.Id, data);
            await carriers.AddAsync(carrier, cancellationToken);
            return Result.Ok(carrier.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

/// <summary>Ändert die Angaben eines Verkehrsträgers, die die Maske freigibt; die Werte aus der Offerte bleiben.</summary>
public sealed record UpdateOrderCarrier(Guid OrderId, Guid CarrierId, uint ExpectedVersion, OrderCarrierData Data) : ICommand;

public sealed class UpdateOrderCarrierValidator : AbstractValidator<UpdateOrderCarrier>
{
    public UpdateOrderCarrierValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.CarrierId).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new OrderCarrierDataValidator());
    }
}

public sealed class UpdateOrderCarrierHandler(
    IOrderEntryRepository orders,
    IOrderCarrierRepository carriers,
    IOrderAccessGuard guard,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateOrderCarrier>
{
    public async Task<Result> Handle(UpdateOrderCarrier command, CancellationToken cancellationToken)
    {
        var loaded = await OrderCarrierCommandSupport.LoadAsync(orders, carriers, guard, currentUser, command.OrderId, command.CarrierId, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var carrier = loaded.Value;
        try
        {
            carrier.Update(command.Data);
            carriers.Update(carrier);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

/// <summary>
/// Löscht einen Verkehrsträger (weich) samt seiner Kalkulationszeilen (Original: Löschen in der
/// Liste <c>dlvOrderCarrier</c>, <c>UserDeleteItems</c>). Die Reihenfolge der übrigen bleibt.
/// </summary>
public sealed record DeleteOrderCarrier(Guid OrderId, Guid CarrierId, uint ExpectedVersion) : ICommand;

public sealed class DeleteOrderCarrierValidator : AbstractValidator<DeleteOrderCarrier>
{
    public DeleteOrderCarrierValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.CarrierId).NotEmpty();
    }
}

public sealed class DeleteOrderCarrierHandler(
    IOrderEntryRepository orders,
    IOrderCarrierRepository carriers,
    IOrderAccessGuard guard,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteOrderCarrier>
{
    public async Task<Result> Handle(DeleteOrderCarrier command, CancellationToken cancellationToken)
    {
        // Wie die übrigen Unterzeilen (Adressen, Bedarf) mit dem Änderungsrecht; «order.orders.delete»
        // gilt für Auftrag und Etappe (OrderPermissions.Delete).
        var loaded = await OrderCarrierCommandSupport.LoadAsync(orders, carriers, guard, currentUser, command.OrderId, command.CarrierId, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        carriers.Remove(loaded.Value);
        return Result.Ok();
    }
}

/// <summary>
/// Speichert die drei Agenten des Auftrags (Buchungs-, Absender-, Empfänger-Agent je mit
/// Kontaktperson). Sie stehen im Kopf; der Befehl ändert nur sie und prüft die Versionsmarke des
/// Kopfs. Eine Kontaktperson ohne Adresse entfällt.
/// </summary>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="ExpectedVersion">Versionsmarke des gelesenen Kopfs.</param>
/// <param name="Data">Die Agenten.</param>
public sealed record UpdateOrderAgents(Guid OrderId, uint ExpectedVersion, OrderAgentsData Data) : ICommand;

public sealed class UpdateOrderAgentsValidator : AbstractValidator<UpdateOrderAgents>
{
    public UpdateOrderAgentsValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.Data).NotNull();
    }
}

public sealed class UpdateOrderAgentsHandler(
    IOrderEntryRepository orders,
    IOrderAccessGuard guard,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateOrderAgents>
{
    public async Task<Result> Handle(UpdateOrderAgents command, CancellationToken cancellationToken)
    {
        var loaded = await OrderExtrasSupport.LoadEditableAsync(orders, guard, currentUser, command.OrderId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var order = loaded.Value;
        if (order.Version != command.ExpectedVersion)
        {
            return Result.Fail(OrderExtrasSupport.Changed("Der Auftrag"));
        }

        var agents = command.Data;
        var booking = OrderValues.OptionalId(agents.BookingAgentAddressId);
        var origin = OrderValues.OptionalId(agents.OriginAgentAddressId);
        var destination = OrderValues.OptionalId(agents.DestinationAgentAddressId);

        try
        {
            order.Update(order.ToData() with
            {
                BookingAgentAddressId = booking,
                BookingAgentContactId = booking is null ? null : OrderValues.OptionalId(agents.BookingAgentContactId),
                OriginAgentAddressId = origin,
                OriginAgentContactId = origin is null ? null : OrderValues.OptionalId(agents.OriginAgentContactId),
                DestinationAgentAddressId = destination,
                DestinationAgentContactId = destination is null ? null : OrderValues.OptionalId(agents.DestinationAgentContactId),
            });
            orders.Update(order);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

internal static class OrderCarrierCommandSupport
{
    /// <summary>Lädt einen Verkehrsträger zum Ändern: Auftrag änderbar, Zugehörigkeit, Versionsmarke.</summary>
    public static async Task<Result<OrderCarrier>> LoadAsync(
        IOrderEntryRepository orders,
        IOrderCarrierRepository carriers,
        IOrderAccessGuard guard,
        ICurrentUser currentUser,
        Guid orderId,
        Guid carrierId,
        uint expectedVersion,
        CancellationToken cancellationToken)
    {
        var order = await OrderExtrasSupport.LoadEditableAsync(orders, guard, currentUser, orderId, cancellationToken).ConfigureAwait(false);
        if (order.IsFailed)
        {
            return Result.Fail<OrderCarrier>(order.Errors);
        }

        var carrier = await carriers.GetByIdAsync(OrderCarrierId.From(carrierId), cancellationToken).ConfigureAwait(false);
        if (carrier is null || carrier.IsDeleted || carrier.OrderId != order.Value.Id)
        {
            return Result.Fail<OrderCarrier>(OrderExtrasSupport.CarrierNotFound(carrierId));
        }

        return carrier.Version == expectedVersion
            ? Result.Ok(carrier)
            : Result.Fail<OrderCarrier>(OrderExtrasSupport.Changed("Der Verkehrsträger"));
    }
}
