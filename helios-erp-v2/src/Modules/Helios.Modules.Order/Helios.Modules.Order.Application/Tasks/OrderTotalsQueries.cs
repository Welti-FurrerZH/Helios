using System.Globalization;
using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Application.Tasks;

/// <summary>
/// Kasten «Währung und Beträge» des Auftrags (Entwurf 8.3, <c>GetOrderTotals</c>): gespeicherte
/// Summen, Kurs mit Kennzeichen «Kurs fehlt» (R-15), wirksamer Gesamtbetrag (R-21) und die MwSt.
/// am Auftragsdatum (Entwurf 4.6, Vertrag RK-12). Rechnet keine Zeile neu und speichert nichts.
/// Verlangt das Leserecht des Auftrags.
/// </summary>
public sealed record GetOrderTotals(Guid OrderId) : IQuery<OrderTotalsDto>;

public sealed class GetOrderTotalsValidator : AbstractValidator<GetOrderTotals>
{
    public GetOrderTotalsValidator()
    {
        RuleFor(query => query.OrderId).NotEmpty();
    }
}

public sealed class GetOrderTotalsHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderTotalsRepository totals,
    ICurrencyRates currencyRates,
    IOrderVatRates vatRates,
    IItemCatalog catalog,
    PricingOptions options,
    ICurrentUser currentUser)
    : IQueryHandler<GetOrderTotals, OrderTotalsDto>
{
    private static readonly IReadOnlyDictionary<Guid, decimal?> NoRates = new Dictionary<Guid, decimal?>();

    public async Task<Result<OrderTotalsDto>> Handle(GetOrderTotals query, CancellationToken cancellationToken)
    {
        var permission = OrderTaskSupport.EnsurePermission(currentUser, OrderPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var loaded = await OrderTaskSupport.LoadOrderAsync(orders, query.OrderId, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<OrderTotalsDto>(loaded.Errors);
        }

        var order = loaded.Value;
        var home = await currencyRates.GetBaseCurrencyAsync(cancellationToken);
        var homeCurrencyIsChf = OrderPricingMapping.HomeCurrencyIsChf(home);
        var inputs = await OrderCalculationInputs.LoadAsync(tasks, positions, order.Id, OrderRecalculationChanges.None, cancellationToken);
        var terms = OrderPricingTerms.Of(order);
        var (header, lines, prices) = OrderRecalculation.Summarize(terms, homeCurrencyIsChf, inputs.Positions, inputs.IsOptionTask, options);

        var rates = await vatRates.GetRatesOnAsync(order.OrderDate, cancellationToken);
        if (rates.IsFailed)
        {
            return Result.Fail<OrderTotalsDto>(rates.Errors);
        }

        var vat = VatCalculator.Calculate(header, prices, lines, rates.ValueOrDefault ?? NoRates, options);
        var rateMissing = await IsExchangeRateMissingAsync(order, cancellationToken);
        var row = await totals.GetByIdAsync(order.Id, cancellationToken);

        return Result.Ok(OrderTotalsMapping.ToDto(
            order,
            row,
            prices,
            vat,
            inputs.Positions.Count,
            rateMissing,
            new OrderTotalsSources(catalog.IsAvailable, currencyRates.IsAvailable, vatRates.IsAvailable)));
    }

    /// <summary>
    /// R-15, Reg. A-047: Gilt für die Währung am Auftragsdatum keine Kursperiode, rechnet der Auftrag
    /// mit 1, und die Summenabfrage meldet es. Ohne angeschlossene Kurse wird nichts gemeldet.
    /// </summary>
    private async Task<bool> IsExchangeRateMissingAsync(OrderEntry order, CancellationToken cancellationToken)
    {
        if (order.CurrencyId is not { } currencyId || !currencyRates.IsAvailable)
        {
            return false;
        }

        var rate = await currencyRates.GetRateAsync(currencyId, order.OrderDate, cancellationToken);
        return !rate.HasValidPeriod;
    }
}

/// <summary>Welche anderen Module für die Summen angeschlossen sind.</summary>
internal sealed record OrderTotalsSources(bool Items, bool CurrencyRates, bool VatRates);

internal static class OrderTotalsMapping
{
    /// <summary>
    /// Die Summen des Auftrags: die gespeicherten (<c>orders.order_totals</c>), solange es sie gibt,
    /// sonst die aus den Zeilen gebildeten; MwSt. und Optionen aus den Zeilen.
    /// </summary>
    public static OrderTotalsDto ToDto(
        OrderEntry order,
        OrderTotals? row,
        PriceCalculation prices,
        VatCalculation vat,
        int positionCount,
        bool rateMissing,
        OrderTotalsSources sources)
    {
        var lineHome = row?.HomeAmounts ?? prices.LineTotals.Home;
        var lineForeign = row?.ForeignAmounts ?? prices.LineTotals.Foreign;
        var flatForeign = order.HasForeignCurrency ? order.FlatTotalForeign : order.FlatTotal;

        return new OrderTotalsDto
        {
            OrderId = order.Id.Value,
            OrderVersion = order.Version,
            OrderDate = order.OrderDate,
            CurrencyId = order.CurrencyId,
            ExchangeRate = order.ExchangeRate,
            IsExchangeRateMissing = rateMissing,
            IsFlatRate = order.IsFlatRate,
            FlatTotal = order.FlatTotal,
            FlatTotalForeign = flatForeign,
            DiscountPercent = order.DiscountPercent,
            NetAmount = lineHome.Net,
            Discount1Amount = lineHome.Discount1,
            Discount2Amount = lineHome.Discount2,
            Discount3Amount = lineHome.Discount3,
            Discount4Amount = lineHome.Discount4,
            DiscountAmount = lineHome.Discount,
            TotalAmount = lineHome.Total,
            NetAmountForeign = lineForeign.Net,
            DiscountAmountForeign = lineForeign.Discount,
            TotalAmountForeign = lineForeign.Total,
            EffectiveTotalAmount = order.IsFlatRate ? order.FlatTotal : lineHome.Total,
            EffectiveTotalAmountForeign = order.IsFlatRate ? flatForeign : lineForeign.Total,
            OptionTotalAmount = prices.OptionTotals.Home.Total,
            VatAmount = vat.VatAmount,
            TotalInclVat = vat.TotalInclVat,
            VatLines = vat.Lines.Select(line => new OrderVatLineDto(line.VatCodeId, line.RatePercent, line.BaseAmount, line.VatAmount)).ToList(),
            VatCodesWithoutRate = vat.VatCodesWithoutRate,
            LinesWithoutVatCode = vat.LinesWithoutVatCode,
            PositionCount = positionCount,
            CalculatedAt = row?.CalculatedAt,
            IsItemCatalogAvailable = sources.Items,
            IsCurrencyRatesAvailable = sources.CurrencyRates,
            IsVatRatesAvailable = sources.VatRates,
            Warnings = Warnings(order, vat, positionCount, rateMissing, sources.VatRates),
        };
    }

    /// <summary>Die Meldungen in Worten (Reg. A-022, A-047).</summary>
    private static IReadOnlyList<string> Warnings(OrderEntry order, VatCalculation vat, int positionCount, bool rateMissing, bool vatRatesAvailable)
    {
        var warnings = new List<string>();
        var day = order.OrderDate.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        if (rateMissing)
        {
            warnings.Add($"Für die Währung gilt am {day} kein Kurs; gerechnet wird mit dem Kurs 1.");
        }

        if (!vatRatesAvailable)
        {
            if (positionCount > 0)
            {
                warnings.Add("Die MwSt.-Sätze sind nicht angeschlossen; die MwSt. ist nicht ausgewiesen.");
            }
        }
        else
        {
            switch (vat.VatCodesWithoutRate.Count)
            {
                case 0:
                    break;
                case 1:
                    warnings.Add($"Für einen MwSt.-Code gilt am {day} kein Satz; seine Positionen sind ohne MwSt. gerechnet.");
                    break;
                default:
                    warnings.Add($"Für {vat.VatCodesWithoutRate.Count} MwSt.-Codes gilt am {day} kein Satz; ihre Positionen sind ohne MwSt. gerechnet.");
                    break;
            }
        }

        switch (vat.LinesWithoutVatCode)
        {
            case 0:
                break;
            case 1:
                warnings.Add("Eine Position hat keinen MwSt.-Code und ist ohne MwSt. gerechnet.");
                break;
            default:
                warnings.Add($"{vat.LinesWithoutVatCode} Positionen haben keinen MwSt.-Code und sind ohne MwSt. gerechnet.");
                break;
        }

        if (order.IsFlatRate && vat.TotalInclVat is null)
        {
            warnings.Add("Pauschal ohne Positionen: Ohne Positionen lässt sich die MwSt. nicht verteilen; ausgewiesen wird nur der Pauschalbetrag.");
        }

        return warnings;
    }
}
