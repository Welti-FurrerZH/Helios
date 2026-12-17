using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Integration.Wms;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Application.Orders;

// ---------------------------------------------------------------------------
// Speichern des Kopfs (Entwurf 5.3)
// ---------------------------------------------------------------------------

/// <summary>
/// Ändert die Angaben des Kopfs mit der Versionsmarke, auf der die Eingaben beruhen (Entwurf 5.3).
/// Bereich, Sparte, Nummer, Dossier, Offerte und Status ändert dieser Befehl nicht.
/// </summary>
/// <remarks>
/// Wechseln Währung oder Auftragsdatum, liest der Server den Kurs am Auftragsdatum neu (R-15).
/// Ändern Währung, Kurs, Gesamtrabatt, Rabattstufen 2–4 oder der Pauschal-Modus, rechnet er alle
/// Positionen und die Summen neu (R-07, R-19; Vertrag 4.4). Im Pauschal-Modus gilt der eingegebene
/// Pauschalbetrag, der andere entsteht mit dem Kurs (R-22, R-23).
/// </remarks>
/// <param name="Id">Der Auftrag.</param>
/// <param name="ExpectedVersion">Versionsmarke des gelesenen Kopfs.</param>
/// <param name="Data">Die Angaben des Kopfs.</param>
/// <param name="FlatTotalInForeignCurrency">
/// Der Pauschalbetrag wurde in Fremdwährung eingegeben (R-23); sonst gilt der Betrag in Hauswährung
/// (R-22). Ohne Angabe erkennt der Server die Eingabe daran, welcher der beiden Beträge sich geändert hat.
/// </param>
public sealed record UpdateOrder(Guid Id, uint ExpectedVersion, OrderHeaderData Data, bool? FlatTotalInForeignCurrency = null) : ICommand;

public sealed class UpdateOrderValidator : AbstractValidator<UpdateOrder>
{
    public UpdateOrderValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new OrderHeaderDataValidator());
    }
}

public sealed class UpdateOrderHandler(
    IOrderEntryRepository orders,
    IOrderPositionRepository positions,
    IOrderAccessGuard guard,
    ICustomerDirectory customers,
    ICurrencyRates currencyRates,
    IOrderRecalculator recalculator,
    IOrderRentGoods? rentGoods = null,
    IOrderWmsHeadSync? wmsHeads = null)
    : ICommandHandler<UpdateOrder>
{
    public async Task<Result> Handle(UpdateOrder command, CancellationToken cancellationToken)
    {
        var order = await orders.GetByIdAsync(OrderEntryId.From(command.Id), cancellationToken);
        if (order is null)
        {
            return Result.Fail(OrderSupport.OrderNotFound(command.Id));
        }

        var editable = await guard.EnsureEditableAsync(order, cancellationToken);
        if (editable.IsFailed)
        {
            return editable;
        }

        if (order.Version != command.ExpectedVersion)
        {
            return Result.Fail(OrderSupport.OrderChanged());
        }

        var data = command.Data with { CurrencyId = OrderSupport.NonEmpty(command.Data.CurrencyId) };
        if (data.CurrencyId is { } chosen && chosen != order.CurrencyId)
        {
            // Die Hauswährung ist keine Fremdwährung (RK-11).
            var home = await currencyRates.GetBaseCurrencyAsync(cancellationToken);
            if (chosen == home.CurrencyId)
            {
                data = data with { CurrencyId = null };
            }
        }

        // Ein neuer Debitor muss bestehen und darf nicht gesperrt sein (R-34).
        if (data.CustomerId != order.CustomerId && data.CustomerId is { } customerId && customers.IsAvailable)
        {
            var customer = await customers.GetAsync(customerId, cancellationToken);
            if (customer is null)
            {
                return Result.Fail(new ValidationError("Data.CustomerId", "Der gewählte Kunde ist unbekannt."));
            }

            if (customer.IsBlocked)
            {
                return Result.Fail(OrderSupport.Rule(OrderRules.CustomerBlocked, OrderLocks.CustomerLock(customer).Message));
            }
        }

        // Offene Güter im Mietkonto halten den Debitor fest (AE R-39, Mietkonto VM-5). Antwortet das
        // Mietkonto nicht, gilt keine Sperre.
        if (data.CustomerId != order.CustomerId && rentGoods is { IsAvailable: true }
            && await rentGoods.HasOpenGoodsAsync(order.Id.Value, cancellationToken) == true)
        {
            return Result.Fail(OrderSupport.Rule(OrderRentGoodsRules.CustomerRentGoodsOpen, OrderRentGoodsRules.CustomerRentGoodsOpenMessage));
        }

        var before = PricingState.Of(order);
        var headBefore = OrderWmsHeadChange.Of(order);

        // Kurs am Auftragsdatum (R-15): neu gelesen, wenn Währung oder Datum wechseln; sonst bleibt der gespeicherte.
        var rate = 1m;
        if (data.CurrencyId is { } currencyId)
        {
            rate = currencyId == order.CurrencyId && data.OrderDate == order.OrderDate
                ? order.ExchangeRate
                : (await currencyRates.GetRateAsync(currencyId, data.OrderDate, cancellationToken)).Rate;
            rate = rate > 0m ? rate : 1m;
        }

        if (NeedsFlatTotalConversion(order, data, rate))
        {
            var baseCurrency = await currencyRates.GetBaseCurrencyAsync(cancellationToken);
            var enteredInForeign = command.FlatTotalInForeignCurrency
                ?? (data.FlatTotal == order.FlatTotal && data.FlatTotalForeign != order.FlatTotalForeign);
            data = OrderPricingSupport.CompleteFlatTotals(data, rate, enteredInForeign, OrderPricingSupport.HomeCurrencyIsChf(baseCurrency));
        }

        try
        {
            order.Update(data);
            if (order.HasForeignCurrency)
            {
                order.SetExchangeRate(rate);
            }
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }

        orders.Update(order);

        var after = PricingState.Of(order);
        if (after != before)
        {
            var result = await RepriceAsync(order, before, after, cancellationToken);
            if (result.IsFailed)
            {
                return result;
            }
        }

        // Zuletzt: Portaldaten eines Lagerauftrags nachführen (Paket WAK). Im Original schrieb XS:Lager den Kopf in die
        // WMS-Datenbank, die das Portal las; ohne Lagerauftrag geschieht im WMS nichts.
        var headAfter = OrderWmsHeadChange.Of(order);
        if (wmsHeads is { IsAvailable: true } && headAfter != headBefore)
        {
            var synced = await wmsHeads.HeadChangedAsync(headBefore, headAfter, cancellationToken);
            if (synced.IsFailed)
            {
                return synced;
            }
        }

        return Result.Ok();
    }

    /// <summary>
    /// Ob die Pauschalbeträge ergänzt werden müssen: nur im Pauschal-Modus und nur, wenn sich ein
    /// Betrag, die Währung oder der Kurs ändert oder der Modus neu eingeschaltet wird. So bleibt ein
    /// gespeicherter Betrag beim Speichern anderer Felder unverändert.
    /// </summary>
    private static bool NeedsFlatTotalConversion(OrderEntry order, OrderHeaderData data, decimal rate) =>
        data.IsFlatRate
        && (!order.IsFlatRate
            || data.FlatTotal != order.FlatTotal
            || data.FlatTotalForeign != order.FlatTotalForeign
            || data.CurrencyId != order.CurrencyId
            || rate != order.ExchangeRate);

    private async Task<Result> RepriceAsync(OrderEntry order, PricingState before, PricingState after, CancellationToken cancellationToken)
    {
        try
        {
            var clearDiscount = before.DiscountPercent != 0m && after.DiscountPercent == 0m;
            var rebuildForeign = before.CurrencyId != after.CurrencyId || before.ExchangeRate != after.ExchangeRate;
            if (clearDiscount || rebuildForeign)
            {
                var rows = await positions.ListByOrderAsync(order.Id, cancellationToken);
                if (clearDiscount)
                {
                    OrderPricingSupport.ClearHeaderDiscount(rows);
                }

                if (rebuildForeign)
                {
                    OrderPricingSupport.RebuildForeignPrices(rows, order);
                }
            }

            await recalculator.RecalculateAsync(order.Id, cancellationToken);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

/// <summary>Die Kopfwerte, die in die Rechnung der Positionen eingehen (R-07, R-19).</summary>
internal sealed record PricingState(
    Guid? CurrencyId,
    decimal ExchangeRate,
    decimal DiscountPercent,
    decimal Discount2Percent,
    decimal Discount3Percent,
    decimal Discount4Percent,
    bool IsFlatRate)
{
    public static PricingState Of(OrderEntry order) =>
        new(
            order.CurrencyId,
            order.ExchangeRate,
            order.DiscountPercent,
            order.Discount2Percent,
            order.Discount3Percent,
            order.Discount4Percent,
            order.IsFlatRate);
}

// ---------------------------------------------------------------------------
// «Kurs aktualisieren» (R-15)
// ---------------------------------------------------------------------------

/// <summary>
/// Liest den Kurs der Auftragswährung am Auftragsdatum neu, speichert ihn am Kopf und rechnet die
/// Positionen neu (R-15, R-19). Ohne Fremdwährung geschieht nichts.
/// </summary>
public sealed record RefreshExchangeRate(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class RefreshExchangeRateValidator : AbstractValidator<RefreshExchangeRate>
{
    public RefreshExchangeRateValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class RefreshExchangeRateHandler(
    IOrderEntryRepository orders,
    IOrderPositionRepository positions,
    IOrderAccessGuard guard,
    ICurrencyRates currencyRates,
    IOrderRecalculator recalculator)
    : ICommandHandler<RefreshExchangeRate>
{
    public async Task<Result> Handle(RefreshExchangeRate command, CancellationToken cancellationToken)
    {
        var order = await orders.GetByIdAsync(OrderEntryId.From(command.Id), cancellationToken);
        if (order is null)
        {
            return Result.Fail(OrderSupport.OrderNotFound(command.Id));
        }

        var editable = await guard.EnsureEditableAsync(order, cancellationToken);
        if (editable.IsFailed)
        {
            return editable;
        }

        if (order.Version != command.ExpectedVersion)
        {
            return Result.Fail(OrderSupport.OrderChanged());
        }

        if (order.CurrencyId is not { } currencyId)
        {
            return Result.Ok();
        }

        var read = await currencyRates.GetRateAsync(currencyId, order.OrderDate, cancellationToken);
        var rate = read.Rate > 0m ? read.Rate : 1m;
        if (rate == order.ExchangeRate)
        {
            return Result.Ok();
        }

        try
        {
            order.SetExchangeRate(rate);
            if (order.IsFlatRate)
            {
                // Der Pauschalbetrag in Hauswährung bleibt; der in Fremdwährung folgt dem neuen Kurs (R-22).
                var baseCurrency = await currencyRates.GetBaseCurrencyAsync(cancellationToken);
                order.Update(OrderPricingSupport.CompleteFlatTotals(order.ToData(), rate, enteredInForeignCurrency: false, OrderPricingSupport.HomeCurrencyIsChf(baseCurrency)));
            }

            orders.Update(order);
            OrderPricingSupport.RebuildForeignPrices(await positions.ListByOrderAsync(order.Id, cancellationToken), order);
            await recalculator.RecalculateAsync(order.Id, cancellationToken);
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }

        return Result.Ok();
    }
}
