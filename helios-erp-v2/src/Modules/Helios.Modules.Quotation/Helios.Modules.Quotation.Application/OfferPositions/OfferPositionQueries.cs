using System.Globalization;
using FluentResults;
using FluentValidation;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Application.OfferPositions;

// ---------------------------------------------------------------------------
// Positionen einer Offerte (Unterreiter «Details» der Etappe)
// ---------------------------------------------------------------------------

/// <summary>
/// Die Positionen einer Offerte, auf Wunsch nur einer Etappe, in der Reihenfolge der Anzeige (Art,
/// Sortierung). Verlangt das Leserecht der Offerte.
/// </summary>
public sealed record ListOfferPositions(Guid OfferId, Guid? StageId = null) : IQuery<IReadOnlyList<OfferPositionDto>>;

public sealed class ListOfferPositionsValidator : AbstractValidator<ListOfferPositions>
{
    public ListOfferPositionsValidator()
    {
        RuleFor(query => query.OfferId).NotEmpty();
    }
}

public sealed class ListOfferPositionsHandler(
    IOfferRepository offers,
    IOfferPositionRepository positions,
    ICurrentUser currentUser)
    : IQueryHandler<ListOfferPositions, IReadOnlyList<OfferPositionDto>>
{
    public async Task<Result<IReadOnlyList<OfferPositionDto>>> Handle(ListOfferPositions query, CancellationToken cancellationToken)
    {
        var permission = OfferPositionSupport.EnsurePermission(currentUser, OfferPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var offerId = OfferId.From(query.OfferId);
        if (!await offers.ExistsAsync(offerId, cancellationToken))
        {
            return Result.Fail<IReadOnlyList<OfferPositionDto>>(OfferPositionSupport.OfferNotFound(query.OfferId));
        }

        var found = await positions.ListByOfferAsync(offerId, cancellationToken);
        IReadOnlyList<OfferPositionDto> result = found
            .Where(position => query.StageId is not { } stageId || position.StageId == stageId)
            .InDisplayOrder()
            .Select(position => position.ToDto())
            .ToList();
        return Result.Ok(result);
    }
}

// ---------------------------------------------------------------------------
// Kasten «Währung und Beträge»
// ---------------------------------------------------------------------------

/// <summary>
/// Angaben der Preisrechnung und gespeicherte Summen einer Offerte mit MwSt.-Zeilen und Meldungen.
/// Rechnet nichts neu. Verlangt das Leserecht der Offerte.
/// </summary>
public sealed record GetOfferAmounts(Guid OfferId) : IQuery<OfferAmountsDto>;

public sealed class GetOfferAmountsValidator : AbstractValidator<GetOfferAmounts>
{
    public GetOfferAmountsValidator()
    {
        RuleFor(query => query.OfferId).NotEmpty();
    }
}

public sealed class GetOfferAmountsHandler(
    IOfferRepository offers,
    IOfferTotalsRepository totals,
    IOfferItemCatalog catalog,
    IOfferCurrencyRates currencyRates,
    ICurrentUser currentUser)
    : IQueryHandler<GetOfferAmounts, OfferAmountsDto>
{
    public async Task<Result<OfferAmountsDto>> Handle(GetOfferAmounts query, CancellationToken cancellationToken)
    {
        var permission = OfferPositionSupport.EnsurePermission(currentUser, OfferPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var offer = await offers.GetByIdAsync(OfferId.From(query.OfferId), cancellationToken);
        if (offer is null)
        {
            return Result.Fail<OfferAmountsDto>(OfferPositionSupport.OfferNotFound(query.OfferId));
        }

        var row = await totals.GetByIdAsync(OfferTotalsId.From(offer.Id.Value), cancellationToken);
        return Result.Ok(OfferAmountsMapping.ToDto(offer, row, catalog.IsAvailable, currencyRates.IsAvailable));
    }
}

internal static class OfferAmountsMapping
{
    public static OfferAmountsDto ToDto(Offer offer, OfferTotals? totals, bool itemsAvailable, bool exchangeRatesAvailable)
    {
        IReadOnlyList<VatLine> vatLines = totals?.VatLines() ?? [];
        IReadOnlyList<Guid> withoutRate = totals?.VatCodesWithoutRate ?? [];
        return new OfferAmountsDto(
            offer.Id.Value,
            offer.Version,
            offer.DepartmentId,
            offer.OfferDate,
            offer.IsLocked,
            offer.PriceListId,
            offer.CurrencyId,
            offer.ExchangeRate,
            offer.IsFlatRate,
            offer.FlatTotal,
            offer.FlatTotalForeign,
            offer.DiscountPercent,
            totals?.SubtotalAmount ?? 0m,
            totals?.DiscountAmount ?? 0m,
            totals?.TotalExclVat ?? 0m,
            totals is null ? 0m : totals.VatAmount,
            totals is null ? 0m : totals.TotalInclVat,
            totals?.SubtotalForeign ?? 0m,
            totals?.DiscountForeign ?? 0m,
            totals?.TotalExclVatForeign ?? 0m,
            totals?.OptionTotalAmount ?? 0m,
            totals?.OptionTotalForeign ?? 0m,
            vatLines,
            withoutRate,
            totals?.LinesWithoutVatCode ?? 0,
            totals?.IsLegacySnapshot ?? false,
            totals?.CalculatedAt,
            Warnings(offer, totals),
            itemsAvailable,
            exchangeRatesAvailable);
    }

    public static OfferAmounts ToAmounts(OfferTotals? totals) =>
        totals is null
            ? new OfferAmounts(0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, false)
            : new OfferAmounts(
                totals.SubtotalAmount,
                totals.DiscountAmount,
                totals.TotalExclVat,
                totals.VatAmount,
                totals.TotalInclVat,
                totals.SubtotalForeign,
                totals.DiscountForeign,
                totals.TotalExclVatForeign,
                totals.IsLegacySnapshot);

    /// <summary>Die Meldungen der Rechnung in Worten (Register A-022).</summary>
    private static IReadOnlyList<string> Warnings(Offer offer, OfferTotals? totals)
    {
        var warnings = new List<string>();
        if (totals is null)
        {
            return warnings;
        }

        if (totals.IsLegacySnapshot)
        {
            warnings.Add("Die Beträge stammen aus dem Altsystem und sind noch nicht neu gerechnet; die erste Änderung rechnet die Offerte neu.");
        }

        var day = offer.OfferDate.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        switch (totals.VatCodesWithoutRate.Length)
        {
            case 0:
                break;
            case 1:
                warnings.Add($"Für einen MwSt.-Code gilt am {day} kein Satz; seine Positionen sind ohne MwSt. gerechnet.");
                break;
            default:
                warnings.Add($"Für {totals.VatCodesWithoutRate.Length} MwSt.-Codes gilt am {day} kein Satz; ihre Positionen sind ohne MwSt. gerechnet.");
                break;
        }

        switch (totals.LinesWithoutVatCode)
        {
            case 0:
                break;
            case 1:
                warnings.Add("Eine Position hat keinen MwSt.-Code und ist ohne MwSt. gerechnet.");
                break;
            default:
                warnings.Add($"{totals.LinesWithoutVatCode} Positionen haben keinen MwSt.-Code und sind ohne MwSt. gerechnet.");
                break;
        }

        if (offer.IsFlatRate && totals.TotalInclVat is null && !totals.IsLegacySnapshot)
        {
            warnings.Add("Pauschal ohne Positionen: Ohne Positionen lässt sich die MwSt. nicht verteilen; ausgewiesen wird nur der Pauschalbetrag.");
        }

        return warnings;
    }
}
