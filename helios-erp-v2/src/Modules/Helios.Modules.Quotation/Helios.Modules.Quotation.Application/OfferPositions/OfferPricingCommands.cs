using System.Globalization;
using FluentResults;
using FluentValidation;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Quotation.Application.OfferPositions;

// ---------------------------------------------------------------------------
// Kasten «Währung und Beträge» (Original: grdQuotationAmounts, CTX:1642-1687)
// ---------------------------------------------------------------------------

/// <summary>Eingaben des Kastens «Währung und Beträge».</summary>
/// <param name="PriceListId">Preisliste der Offerte; leer = Kunde bzw. Standard.</param>
/// <param name="CurrencyId">Fremdwährung; leer oder die Hauswährung = keine Fremdwährung.</param>
/// <param name="ExchangeRate">
/// Kurs von Hand; gilt nur, wenn die Währung gleich bleibt. Bei neu gewählter Währung oder ohne
/// Angabe liest der Server den Kurs am Offertdatum (Entwurf 4.5).
/// </param>
/// <param name="IsFlatRate">«Pauschal».</param>
/// <param name="FlatTotal">Pauschalbetrag in Hauswährung.</param>
/// <param name="FlatTotalForeign">Pauschalbetrag in Fremdwährung.</param>
/// <param name="FlatTotalInForeignCurrency">Der Pauschalbetrag wurde in Fremdwährung eingegeben (Entwurf 4.4).</param>
/// <param name="DiscountPercent">«Gesamtrabatt (%)».</param>
public sealed record OfferPricingInput(
    Guid? PriceListId,
    Guid? CurrencyId,
    decimal? ExchangeRate,
    bool IsFlatRate,
    decimal FlatTotal,
    decimal FlatTotalForeign,
    bool FlatTotalInForeignCurrency,
    decimal DiscountPercent);

/// <summary>Ergebnis der Befehle des Kastens: Hinweise, die der Benutzer sehen soll.</summary>
/// <param name="Notices">Z. B. «kein Kurs am Offertdatum, es gilt der Kurs der Währung».</param>
public sealed record OfferPricingChanged(IReadOnlyList<string> Notices);

/// <summary>
/// Ändert Preisliste, Währung, Kurs, Pauschal, Pauschalbetrag und Gesamtrabatt der Offerte
/// (Entwurf 8.1: <c>Offer.ChangePricing</c>) und rechnet sie neu. Wird der Gesamtrabatt von ≠ 0
/// auf 0 gesetzt, erhalten die berechtigten Positionen den Rabatt 0 (RK-7); wechseln Währung oder
/// Kurs, werden die Preise in Fremdwährung neu gebildet (Entwurf 4.5).
/// </summary>
public sealed record ChangeOfferPricing(Guid OfferId, uint ExpectedVersion, OfferPricingInput Data) : ICommand<OfferPricingChanged>;

public sealed class OfferPricingInputValidator : AbstractValidator<OfferPricingInput>
{
    public OfferPricingInputValidator()
    {
        RuleFor(input => input.ExchangeRate)
            .Must(rate => rate is not { } value || Offer.IsValidExchangeRate(value))
            .WithMessage("Der Kurs muss grösser als 0 sein und darf höchstens vier Nachkommastellen haben.");
        RuleFor(input => input.FlatTotal)
            .Must(Offer.IsValidAmount).WithMessage("Der Pauschalbetrag darf nicht negativ sein und höchstens zwei Nachkommastellen haben.");
        RuleFor(input => input.FlatTotalForeign)
            .Must(Offer.IsValidAmount).WithMessage("Der Pauschalbetrag darf nicht negativ sein und höchstens zwei Nachkommastellen haben.");
        RuleFor(input => input.DiscountPercent)
            .Must(Offer.IsValidDiscountPercent).WithMessage("Der Gesamtrabatt muss zwischen 0 und 100 % liegen und darf höchstens zwei Nachkommastellen haben.");
    }
}

public sealed class ChangeOfferPricingValidator : AbstractValidator<ChangeOfferPricing>
{
    public ChangeOfferPricingValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new OfferPricingInputValidator());
    }
}

public sealed class ChangeOfferPricingHandler(
    IOfferRepository offers,
    IOfferPositionRepository positions,
    IOfferCurrencyRates currencyRates,
    OfferRecalculator recalculator,
    ICurrentUser currentUser)
    : ICommandHandler<ChangeOfferPricing, OfferPricingChanged>
{
    public async Task<Result<OfferPricingChanged>> Handle(ChangeOfferPricing command, CancellationToken cancellationToken)
    {
        var permission = OfferPositionSupport.EnsurePermission(currentUser, OfferPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var loaded = await OfferPositionSupport.LoadEditableAsync(offers, command.OfferId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<OfferPricingChanged>(loaded.Errors);
        }

        var offer = loaded.Value;
        if (offer.Version != command.ExpectedVersion)
        {
            return Result.Fail<OfferPricingChanged>(OfferPositionSupport.OfferChangedByAnotherUser());
        }

        var input = command.Data;
        var notices = new List<string>();
        var currencyId = input.CurrencyId is { } wanted && wanted != Guid.Empty ? wanted : (Guid?)null;
        var rate = 1m;
        if (currencyId is { } chosen)
        {
            if (chosen == offer.CurrencyId && input.ExchangeRate is { } manual)
            {
                rate = manual;
            }
            else
            {
                var read = await OfferPricingSupport.RateOnAsync(currencyRates, chosen, offer.OfferDate, notices, cancellationToken);
                if (read.IsFailed)
                {
                    return Result.Fail<OfferPricingChanged>(read.Errors);
                }

                (currencyId, rate) = read.Value;
            }
        }

        var homeCurrencyIsChf = await recalculator.HomeCurrencyIsChfAsync(cancellationToken);
        var (flatTotal, flatTotalForeign) = OfferPricingMapping.FlatTotals(
            input.FlatTotal,
            input.FlatTotalForeign,
            input.FlatTotalInForeignCurrency,
            currencyId,
            rate,
            homeCurrencyIsChf);

        try
        {
            offer.ChangePricing(new OfferPricingData(
                PriceListId: input.PriceListId,
                CurrencyId: currencyId,
                ExchangeRate: rate,
                IsFlatRate: input.IsFlatRate,
                FlatTotal: flatTotal,
                FlatTotalForeign: flatTotalForeign,
                DiscountPercent: input.DiscountPercent));
            offers.Update(offer);

            var current = await positions.ListByOfferAsync(offer.Id, cancellationToken);
            await recalculator.RecalculateAsync(offer, current, cancellationToken);
            return Result.Ok(new OfferPricingChanged(notices));
        }
        catch (DomainException exception)
        {
            return Result.Fail<OfferPricingChanged>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// «Kurs aktualisieren» (Entwurf 4.5)
// ---------------------------------------------------------------------------

/// <summary>Liest den Kurs der Fremdwährung am Offertdatum neu, bildet die Preise in Fremdwährung neu und rechnet.</summary>
public sealed record RefreshOfferExchangeRate(Guid OfferId, uint ExpectedVersion) : ICommand<OfferPricingChanged>;

public sealed class RefreshOfferExchangeRateValidator : AbstractValidator<RefreshOfferExchangeRate>
{
    public RefreshOfferExchangeRateValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
    }
}

public sealed class RefreshOfferExchangeRateHandler(
    IOfferRepository offers,
    IOfferPositionRepository positions,
    IOfferCurrencyRates currencyRates,
    OfferRecalculator recalculator,
    ICurrentUser currentUser)
    : ICommandHandler<RefreshOfferExchangeRate, OfferPricingChanged>
{
    public async Task<Result<OfferPricingChanged>> Handle(RefreshOfferExchangeRate command, CancellationToken cancellationToken)
    {
        var permission = OfferPositionSupport.EnsurePermission(currentUser, OfferPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var loaded = await OfferPositionSupport.LoadEditableAsync(offers, command.OfferId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<OfferPricingChanged>(loaded.Errors);
        }

        var offer = loaded.Value;
        if (offer.Version != command.ExpectedVersion)
        {
            return Result.Fail<OfferPricingChanged>(OfferPositionSupport.OfferChangedByAnotherUser());
        }

        if (offer.CurrencyId is not { } currencyId)
        {
            return Result.Fail<OfferPricingChanged>(OfferPositionSupport.Rule(
                OfferPositionRules.NoForeignCurrency, "Die Offerte hat keine Fremdwährung; es gibt keinen Kurs zu aktualisieren."));
        }

        var notices = new List<string>();
        var read = await OfferPricingSupport.RateOnAsync(currencyRates, currencyId, offer.OfferDate, notices, cancellationToken);
        if (read.IsFailed)
        {
            return Result.Fail<OfferPricingChanged>(read.Errors);
        }

        var (newCurrencyId, rate) = read.Value;
        var homeCurrencyIsChf = await recalculator.HomeCurrencyIsChfAsync(cancellationToken);
        var (flatTotal, flatTotalForeign) = OfferPricingMapping.FlatTotals(
            offer.FlatTotal, offer.FlatTotalForeign, false, newCurrencyId, rate, homeCurrencyIsChf);

        try
        {
            offer.ChangePricing(offer.ToPricingData() with
            {
                CurrencyId = newCurrencyId,
                ExchangeRate = rate,
                FlatTotal = flatTotal,
                FlatTotalForeign = flatTotalForeign,
            });
            offers.Update(offer);

            var current = await positions.ListByOfferAsync(offer.Id, cancellationToken);
            await recalculator.RecalculateAsync(offer, current, cancellationToken);
            return Result.Ok(new OfferPricingChanged(notices));
        }
        catch (DomainException exception)
        {
            return Result.Fail<OfferPricingChanged>(BusinessRuleError.FromException(exception));
        }
    }
}

internal static class OfferPricingSupport
{
    /// <summary>
    /// Kurs einer Währung am Offertdatum (<c>GetExchangeRate</c>, Vertrag VA-2). Die Hauswährung
    /// gilt als «keine Fremdwährung» mit Kurs 1. Gilt am Stichtag keine Kursperiode, gilt der Kurs,
    /// den die Währung selbst führt, und der Benutzer erhält einen Hinweis; ohne jeden Kurs ist die
    /// Währung nicht wählbar.
    /// </summary>
    public static async Task<Result<(Guid? CurrencyId, decimal Rate)>> RateOnAsync(
        IOfferCurrencyRates currencyRates,
        Guid currencyId,
        DateOnly date,
        List<string> notices,
        CancellationToken cancellationToken)
    {
        var read = await currencyRates.GetRateAsync(currencyId, date, cancellationToken);
        if (read.IsFailed)
        {
            return Result.Fail<(Guid?, decimal)>(read.Errors);
        }

        var rate = read.Value;
        if (rate.IsBaseCurrency)
        {
            return Result.Ok<(Guid?, decimal)>((null, 1m));
        }

        if (rate.Rate <= 0m)
        {
            return Result.Fail<(Guid?, decimal)>(OfferPositionSupport.Rule(
                OfferPositionRules.NoExchangeRate,
                $"Für die Währung {Code(rate)} ist am {Day(date)} kein Kurs erfasst."));
        }

        if (!rate.Found)
        {
            notices.Add($"Für die Währung {Code(rate)} gilt am {Day(date)} keine Kursperiode; es gilt der Kurs der Währung ({rate.Rate.ToString("0.0000", CultureInfo.InvariantCulture)}).");
        }

        return Result.Ok<(Guid?, decimal)>((currencyId, decimal.Round(rate.Rate, Offer.ExchangeRateDecimals, MidpointRounding.AwayFromZero)));
    }

    private static string Code(OfferExchangeRate rate) => string.IsNullOrWhiteSpace(rate.IsoCode) ? "(ohne Code)" : rate.IsoCode;

    private static string Day(DateOnly date) => date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
}
