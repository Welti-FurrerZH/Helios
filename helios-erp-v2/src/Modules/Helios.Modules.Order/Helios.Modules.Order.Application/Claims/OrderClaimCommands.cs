using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Carriers;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Application.Claims;

// Reiter «Schadenfall» des Auftrags (X:2486-2595; Entwurf Auftrag 2.2, 3.6, R-40): Liste, Detail
// und Journal. Jeder Schadenfall wird für sich mit seiner Versionsmarke gespeichert (Reg. A-009).
// Das Journal schreibt allein die Domäne nach R-40 (TR/utr_ORDE_UpdOrderClaim.sql:74-81); die
// Oberfläche zeigt es nur. Ändern verlangt das Recht und dass weder Dossier noch Kunde gesperrt
// sind (R-33, R-34). Routen unter api/v1/order/orders/{orderId}/claims.

/// <summary>Die Schadenfälle eines Auftrags samt Journal. Verlangt das Leserecht.</summary>
public sealed record ListOrderClaims(Guid OrderId) : IQuery<OrderClaimListDto>;

public sealed class ListOrderClaimsValidator : AbstractValidator<ListOrderClaims>
{
    public ListOrderClaimsValidator()
    {
        RuleFor(query => query.OrderId).NotEmpty();
    }
}

public sealed class ListOrderClaimsHandler(
    IOrderEntryRepository orders,
    IOrderClaimRepository claims,
    IOrderAccessGuard guard,
    ICurrentUser currentUser)
    : IQueryHandler<ListOrderClaims, OrderClaimListDto>
{
    public async Task<Result<OrderClaimListDto>> Handle(ListOrderClaims query, CancellationToken cancellationToken)
    {
        var loaded = await OrderExtrasSupport.LoadReadableAsync(orders, currentUser, query.OrderId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<OrderClaimListDto>(loaded.Errors);
        }

        var order = loaded.Value;
        IReadOnlyList<OrderClaimDto> items = (await claims.ListByOrderAsync(order.Id, cancellationToken))
            .Where(claim => !claim.IsDeleted)
            .Select((claim, index) => claim.ToDto(index + 1))
            .ToList();
        var editable = await OrderExtrasSupport.IsEditableAsync(guard, currentUser, order, cancellationToken);
        return Result.Ok(new OrderClaimListDto(order.Id.Value, editable, items));
    }
}

/// <summary>Neuer Schadenfall («Neu»); ohne Angaben leer. Ein gesetztes Statusdatum schreibt den ersten Journaleintrag (R-40). Liefert die Id.</summary>
public sealed record AddOrderClaim(Guid OrderId, OrderClaimData? Data = null) : ICommand<Guid>;

public sealed class AddOrderClaimValidator : AbstractValidator<AddOrderClaim>
{
    public AddOrderClaimValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.Data!).SetValidator(new OrderClaimDataValidator()).When(command => command.Data is not null);
    }
}

public sealed class AddOrderClaimHandler(
    IOrderEntryRepository orders,
    IOrderClaimRepository claims,
    IOrderAccessGuard guard,
    ICurrentUser currentUser)
    : ICommandHandler<AddOrderClaim, Guid>
{
    public async Task<Result<Guid>> Handle(AddOrderClaim command, CancellationToken cancellationToken)
    {
        var loaded = await OrderExtrasSupport.LoadEditableAsync(orders, guard, currentUser, command.OrderId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<Guid>(loaded.Errors);
        }

        try
        {
            var claim = OrderClaim.Create(OrderClaimId.New(), loaded.Value.Id, command.Data ?? new OrderClaimData());
            await claims.AddAsync(claim, cancellationToken);
            return Result.Ok(claim.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

/// <summary>Ändert einen Schadenfall; das Journal führt die Domäne nach R-40.</summary>
public sealed record UpdateOrderClaim(Guid OrderId, Guid ClaimId, uint ExpectedVersion, OrderClaimData Data) : ICommand;

public sealed class UpdateOrderClaimValidator : AbstractValidator<UpdateOrderClaim>
{
    public UpdateOrderClaimValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.ClaimId).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new OrderClaimDataValidator());
    }
}

public sealed class UpdateOrderClaimHandler(
    IOrderEntryRepository orders,
    IOrderClaimRepository claims,
    IOrderAccessGuard guard,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateOrderClaim>
{
    public async Task<Result> Handle(UpdateOrderClaim command, CancellationToken cancellationToken)
    {
        var loaded = await OrderClaimCommandSupport.LoadAsync(orders, claims, guard, currentUser, command.OrderId, command.ClaimId, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        var claim = loaded.Value;
        try
        {
            claim.Update(command.Data);
            claims.Update(claim);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

/// <summary>Löscht einen Schadenfall (weich); das Journal bleibt als Historie mit ihm erhalten.</summary>
public sealed record DeleteOrderClaim(Guid OrderId, Guid ClaimId, uint ExpectedVersion) : ICommand;

public sealed class DeleteOrderClaimValidator : AbstractValidator<DeleteOrderClaim>
{
    public DeleteOrderClaimValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.ClaimId).NotEmpty();
    }
}

public sealed class DeleteOrderClaimHandler(
    IOrderEntryRepository orders,
    IOrderClaimRepository claims,
    IOrderAccessGuard guard,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteOrderClaim>
{
    public async Task<Result> Handle(DeleteOrderClaim command, CancellationToken cancellationToken)
    {
        var loaded = await OrderClaimCommandSupport.LoadAsync(orders, claims, guard, currentUser, command.OrderId, command.ClaimId, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail(loaded.Errors);
        }

        claims.Remove(loaded.Value);
        return Result.Ok();
    }
}

internal static class OrderClaimCommandSupport
{
    /// <summary>Lädt einen Schadenfall zum Ändern: Auftrag änderbar, Zugehörigkeit, Versionsmarke.</summary>
    public static async Task<Result<OrderClaim>> LoadAsync(
        IOrderEntryRepository orders,
        IOrderClaimRepository claims,
        IOrderAccessGuard guard,
        ICurrentUser currentUser,
        Guid orderId,
        Guid claimId,
        uint expectedVersion,
        CancellationToken cancellationToken)
    {
        var order = await OrderExtrasSupport.LoadEditableAsync(orders, guard, currentUser, orderId, cancellationToken).ConfigureAwait(false);
        if (order.IsFailed)
        {
            return Result.Fail<OrderClaim>(order.Errors);
        }

        var claim = await claims.GetByIdAsync(OrderClaimId.From(claimId), cancellationToken).ConfigureAwait(false);
        if (claim is null || claim.IsDeleted || claim.OrderId != order.Value.Id)
        {
            return Result.Fail<OrderClaim>(OrderExtrasSupport.ClaimNotFound(claimId));
        }

        return claim.Version == expectedVersion
            ? Result.Ok(claim)
            : Result.Fail<OrderClaim>(OrderExtrasSupport.Changed("Der Schadenfall"));
    }
}
