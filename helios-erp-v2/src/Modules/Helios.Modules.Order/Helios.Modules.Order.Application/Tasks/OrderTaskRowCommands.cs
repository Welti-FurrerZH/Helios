using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Application.Tasks;

// Adressen (Reiter «Details/Adressen», X:2119-2261) und Bedarf (Reiter «Fähigkeit/Bewilligung»,
// X:2262-2283) einer Etappe: je Zeile ein Befehl mit eigener Versionsmarke (Reg. A-009). Beide
// Unterlisten sind gesperrt, solange die Etappe nicht bearbeitbar ist (R-36).

/// <summary>Lädt Auftrag und bearbeitbare Etappe für die Befehle an Adressen und Bedarf.</summary>
internal static class OrderTaskRowSupport
{
    public static async Task<Result<(OrderEntry Order, OrderTask Task)>> LoadEditableAsync(
        IOrderEntryRepository orders,
        IOrderTaskRepository tasks,
        IOrderAccessGuard guard,
        ICurrentUser currentUser,
        Guid orderId,
        Guid taskId,
        CancellationToken cancellationToken)
    {
        var permission = OrderTaskSupport.EnsurePermission(currentUser, OrderPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var order = await OrderTaskSupport.LoadEditableOrderAsync(orders, guard, orderId, cancellationToken).ConfigureAwait(false);
        if (order.IsFailed)
        {
            return Result.Fail(order.Errors);
        }

        var task = await OrderTaskSupport.LoadEditableTaskAsync(tasks, order.Value, taskId, cancellationToken).ConfigureAwait(false);
        if (task.IsFailed)
        {
            return Result.Fail(task.Errors);
        }

        return Result.Ok((order.Value, task.Value));
    }

    public static async Task<Result<OrderTask>> LoadReadableAsync(
        IOrderEntryRepository orders,
        IOrderTaskRepository tasks,
        ICurrentUser currentUser,
        Guid orderId,
        Guid taskId,
        CancellationToken cancellationToken)
    {
        var permission = OrderTaskSupport.EnsurePermission(currentUser, OrderPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var order = await OrderTaskSupport.LoadOrderAsync(orders, orderId, cancellationToken).ConfigureAwait(false);
        if (order.IsFailed)
        {
            return Result.Fail<OrderTask>(order.Errors);
        }

        return await OrderTaskSupport.LoadTaskAsync(tasks, order.Value, taskId, cancellationToken).ConfigureAwait(false);
    }
}

// ---------------------------------------------------------------------------
// Adressen der Etappe (Lade- und Abladeadressen)
// ---------------------------------------------------------------------------

/// <summary>Die Adressen einer Etappe nach Reihenfolge (Original <c>ORDER BY intSort</c>). Verlangt das Leserecht.</summary>
public sealed record ListOrderTaskAddresses(Guid OrderId, Guid TaskId) : IQuery<IReadOnlyList<OrderTaskAddressDto>>;

public sealed class ListOrderTaskAddressesValidator : AbstractValidator<ListOrderTaskAddresses>
{
    public ListOrderTaskAddressesValidator()
    {
        RuleFor(query => query.OrderId).NotEmpty();
        RuleFor(query => query.TaskId).NotEmpty();
    }
}

public sealed class ListOrderTaskAddressesHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderTaskAddressRepository addresses,
    ICurrentUser currentUser)
    : IQueryHandler<ListOrderTaskAddresses, IReadOnlyList<OrderTaskAddressDto>>
{
    public async Task<Result<IReadOnlyList<OrderTaskAddressDto>>> Handle(ListOrderTaskAddresses query, CancellationToken cancellationToken)
    {
        var task = await OrderTaskRowSupport.LoadReadableAsync(orders, tasks, currentUser, query.OrderId, query.TaskId, cancellationToken);
        if (task.IsFailed)
        {
            return Result.Fail<IReadOnlyList<OrderTaskAddressDto>>(task.Errors);
        }

        IReadOnlyList<OrderTaskAddressDto> result = (await addresses.ListByTaskAsync(task.Value.Id, cancellationToken))
            .Where(address => !address.IsDeleted)
            .Select(address => address.ToDto())
            .ToList();
        return Result.Ok(result);
    }
}

/// <summary>
/// Neue Adresse am Ende der Liste (Original: Anzahl + 1, <c>X:202</c>). «Übernehmen» aus dem
/// Adressstamm füllt die Oberfläche; gespeichert wird eine Abschrift ohne Verweis (<c>M:2454-2506</c>).
/// </summary>
public sealed record AddOrderTaskAddress(Guid OrderId, Guid TaskId, OrderTaskAddressData Data) : ICommand<Guid>;

public sealed class AddOrderTaskAddressValidator : AbstractValidator<AddOrderTaskAddress>
{
    public AddOrderTaskAddressValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.TaskId).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new OrderTaskAddressDataValidator());
    }
}

public sealed class AddOrderTaskAddressHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderTaskAddressRepository addresses,
    IOrderAccessGuard guard,
    IReferenceOrderSync referenceSync,
    ICurrentUser currentUser)
    : ICommandHandler<AddOrderTaskAddress, Guid>
{
    public async Task<Result<Guid>> Handle(AddOrderTaskAddress command, CancellationToken cancellationToken)
    {
        var loaded = await OrderTaskRowSupport.LoadEditableAsync(orders, tasks, guard, currentUser, command.OrderId, command.TaskId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<Guid>(loaded.Errors);
        }

        var task = loaded.Value.Task;
        try
        {
            var sortOrder = await addresses.NextSortOrderAsync(task.Id, cancellationToken);
            var address = OrderTaskAddress.Create(OrderTaskAddressId.New(), task.Id, sortOrder, command.Data);
            await addresses.AddAsync(address, cancellationToken);
            await referenceSync.SyncTaskAsync(task.Id, cancellationToken);
            return Result.Ok(address.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

/// <summary>Ändert eine Adresse der Etappe.</summary>
public sealed record UpdateOrderTaskAddress(Guid OrderId, Guid TaskId, Guid AddressId, uint ExpectedVersion, OrderTaskAddressData Data) : ICommand;

public sealed class UpdateOrderTaskAddressValidator : AbstractValidator<UpdateOrderTaskAddress>
{
    public UpdateOrderTaskAddressValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.TaskId).NotEmpty();
        RuleFor(command => command.AddressId).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new OrderTaskAddressDataValidator());
    }
}

public sealed class UpdateOrderTaskAddressHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderTaskAddressRepository addresses,
    IOrderAccessGuard guard,
    IReferenceOrderSync referenceSync,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateOrderTaskAddress>
{
    public async Task<Result> Handle(UpdateOrderTaskAddress command, CancellationToken cancellationToken)
    {
        var loaded = await OrderTaskRowSupport.LoadEditableAsync(orders, tasks, guard, currentUser, command.OrderId, command.TaskId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var task = loaded.Value.Task;
        var address = await addresses.GetByIdAsync(OrderTaskAddressId.From(command.AddressId), cancellationToken);
        if (address is null || address.TaskId != task.Id)
        {
            return Result.Fail(OrderTaskSupport.AddressNotFound(command.AddressId));
        }

        var version = OrderTaskSupport.EnsureVersion(address.Version, command.ExpectedVersion, "Die Adresse");
        if (version.IsFailed)
        {
            return version;
        }

        try
        {
            address.Update(command.Data);
            addresses.Update(address);
            await referenceSync.SyncTaskAsync(task.Id, cancellationToken);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

/// <summary>Löscht eine Adresse der Etappe (weich). Die Reihenfolge der übrigen bleibt.</summary>
public sealed record DeleteOrderTaskAddress(Guid OrderId, Guid TaskId, Guid AddressId, uint ExpectedVersion) : ICommand;

public sealed class DeleteOrderTaskAddressValidator : AbstractValidator<DeleteOrderTaskAddress>
{
    public DeleteOrderTaskAddressValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.TaskId).NotEmpty();
        RuleFor(command => command.AddressId).NotEmpty();
    }
}

public sealed class DeleteOrderTaskAddressHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderTaskAddressRepository addresses,
    IOrderAccessGuard guard,
    IReferenceOrderSync referenceSync,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteOrderTaskAddress>
{
    public async Task<Result> Handle(DeleteOrderTaskAddress command, CancellationToken cancellationToken)
    {
        var loaded = await OrderTaskRowSupport.LoadEditableAsync(orders, tasks, guard, currentUser, command.OrderId, command.TaskId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var task = loaded.Value.Task;
        var address = await addresses.GetByIdAsync(OrderTaskAddressId.From(command.AddressId), cancellationToken);
        if (address is null || address.TaskId != task.Id)
        {
            return Result.Fail(OrderTaskSupport.AddressNotFound(command.AddressId));
        }

        var version = OrderTaskSupport.EnsureVersion(address.Version, command.ExpectedVersion, "Die Adresse");
        if (version.IsFailed)
        {
            return version;
        }

        addresses.Remove(address);
        await referenceSync.SyncTaskAsync(task.Id, cancellationToken);
        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Bedarf der Etappe (Fähigkeit, Bewilligung, Menge)
// ---------------------------------------------------------------------------

/// <summary>Der Bedarf einer Etappe in der Reihenfolge der Erfassung. Verlangt das Leserecht.</summary>
public sealed record ListOrderTaskRequirements(Guid OrderId, Guid TaskId) : IQuery<IReadOnlyList<OrderTaskRequirementDto>>;

public sealed class ListOrderTaskRequirementsValidator : AbstractValidator<ListOrderTaskRequirements>
{
    public ListOrderTaskRequirementsValidator()
    {
        RuleFor(query => query.OrderId).NotEmpty();
        RuleFor(query => query.TaskId).NotEmpty();
    }
}

public sealed class ListOrderTaskRequirementsHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderTaskRequirementRepository requirements,
    ICurrentUser currentUser)
    : IQueryHandler<ListOrderTaskRequirements, IReadOnlyList<OrderTaskRequirementDto>>
{
    public async Task<Result<IReadOnlyList<OrderTaskRequirementDto>>> Handle(ListOrderTaskRequirements query, CancellationToken cancellationToken)
    {
        var task = await OrderTaskRowSupport.LoadReadableAsync(orders, tasks, currentUser, query.OrderId, query.TaskId, cancellationToken);
        if (task.IsFailed)
        {
            return Result.Fail<IReadOnlyList<OrderTaskRequirementDto>>(task.Errors);
        }

        IReadOnlyList<OrderTaskRequirementDto> result = (await requirements.ListByTaskAsync(task.Value.Id, cancellationToken))
            .Where(requirement => !requirement.IsDeleted)
            .Select(requirement => requirement.ToDto())
            .ToList();
        return Result.Ok(result);
    }
}

/// <summary>Neuer Bedarf an einer Fähigkeit oder Bewilligung (R-35 verlangt ihn für die Disposition).</summary>
public sealed record AddOrderTaskRequirement(Guid OrderId, Guid TaskId, OrderTaskRequirementData Data) : ICommand<Guid>;

public sealed class AddOrderTaskRequirementValidator : AbstractValidator<AddOrderTaskRequirement>
{
    public AddOrderTaskRequirementValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.TaskId).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new OrderTaskRequirementDataValidator());
    }
}

public sealed class AddOrderTaskRequirementHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderTaskRequirementRepository requirements,
    IOrderAccessGuard guard,
    IReferenceOrderSync referenceSync,
    ICurrentUser currentUser)
    : ICommandHandler<AddOrderTaskRequirement, Guid>
{
    public async Task<Result<Guid>> Handle(AddOrderTaskRequirement command, CancellationToken cancellationToken)
    {
        var loaded = await OrderTaskRowSupport.LoadEditableAsync(orders, tasks, guard, currentUser, command.OrderId, command.TaskId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<Guid>(loaded.Errors);
        }

        var task = loaded.Value.Task;
        try
        {
            var requirement = OrderTaskRequirement.Create(OrderTaskRequirementId.New(), task.Id, command.Data);
            await requirements.AddAsync(requirement, cancellationToken);
            await referenceSync.SyncTaskAsync(task.Id, cancellationToken);
            return Result.Ok(requirement.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

/// <summary>Ändert Fähigkeit, Bewilligung und Menge eines Bedarfs.</summary>
public sealed record UpdateOrderTaskRequirement(Guid OrderId, Guid TaskId, Guid RequirementId, uint ExpectedVersion, OrderTaskRequirementData Data) : ICommand;

public sealed class UpdateOrderTaskRequirementValidator : AbstractValidator<UpdateOrderTaskRequirement>
{
    public UpdateOrderTaskRequirementValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.TaskId).NotEmpty();
        RuleFor(command => command.RequirementId).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new OrderTaskRequirementDataValidator());
    }
}

public sealed class UpdateOrderTaskRequirementHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderTaskRequirementRepository requirements,
    IOrderAccessGuard guard,
    IReferenceOrderSync referenceSync,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateOrderTaskRequirement>
{
    public async Task<Result> Handle(UpdateOrderTaskRequirement command, CancellationToken cancellationToken)
    {
        var loaded = await OrderTaskRowSupport.LoadEditableAsync(orders, tasks, guard, currentUser, command.OrderId, command.TaskId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var task = loaded.Value.Task;
        var requirement = await requirements.GetByIdAsync(OrderTaskRequirementId.From(command.RequirementId), cancellationToken);
        if (requirement is null || requirement.TaskId != task.Id)
        {
            return Result.Fail(OrderTaskSupport.RequirementNotFound(command.RequirementId));
        }

        var version = OrderTaskSupport.EnsureVersion(requirement.Version, command.ExpectedVersion, "Der Bedarf");
        if (version.IsFailed)
        {
            return version;
        }

        try
        {
            requirement.Update(command.Data);
            requirements.Update(requirement);
            await referenceSync.SyncTaskAsync(task.Id, cancellationToken);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

/// <summary>
/// Löscht einen Bedarf (weich). Den letzten Bedarf einer Etappe mit «In Disposition anzeigen» lehnt
/// der Server ab (R-35; im Original scheiterte danach das Speichern, <c>M:964-1024</c>): zuerst den
/// neuen Bedarf erfassen oder «In Disposition anzeigen» ausschalten.
/// </summary>
public sealed record DeleteOrderTaskRequirement(Guid OrderId, Guid TaskId, Guid RequirementId, uint ExpectedVersion) : ICommand;

public sealed class DeleteOrderTaskRequirementValidator : AbstractValidator<DeleteOrderTaskRequirement>
{
    public DeleteOrderTaskRequirementValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.TaskId).NotEmpty();
        RuleFor(command => command.RequirementId).NotEmpty();
    }
}

public sealed class DeleteOrderTaskRequirementHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderTaskRequirementRepository requirements,
    IOrderAccessGuard guard,
    IReferenceOrderSync referenceSync,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteOrderTaskRequirement>
{
    public async Task<Result> Handle(DeleteOrderTaskRequirement command, CancellationToken cancellationToken)
    {
        var loaded = await OrderTaskRowSupport.LoadEditableAsync(orders, tasks, guard, currentUser, command.OrderId, command.TaskId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var task = loaded.Value.Task;
        var current = (await requirements.ListByTaskAsync(task.Id, cancellationToken)).Where(entry => !entry.IsDeleted).ToList();
        var requirement = current.FirstOrDefault(entry => entry.Id.Value == command.RequirementId);
        if (requirement is null)
        {
            return Result.Fail(OrderTaskSupport.RequirementNotFound(command.RequirementId));
        }

        var version = OrderTaskSupport.EnsureVersion(requirement.Version, command.ExpectedVersion, "Der Bedarf");
        if (version.IsFailed)
        {
            return version;
        }

        if (task.ShowInScheduling && current.Count <= 1)
        {
            return Result.Fail(OrderTaskSupport.Rule(
                OrderTaskRules.SchedulingRequirementMissing,
                "«In Disposition anzeigen» verlangt mindestens einen Bedarf: zuerst einen neuen erfassen oder «In Disposition anzeigen» ausschalten."));
        }

        requirements.Remove(requirement);
        await referenceSync.SyncTaskAsync(task.Id, cancellationToken);
        return Result.Ok();
    }
}
