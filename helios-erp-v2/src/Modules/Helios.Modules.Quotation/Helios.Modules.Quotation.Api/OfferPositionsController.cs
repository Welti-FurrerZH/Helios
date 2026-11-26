using Helios.Modules.Quotation.Application.OfferPositions;
using Helios.Shared.Api;
using Helios.Shared.Domain.Pricing;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Quotation.Api;

/// <summary>Artikel, die einer Etappe als Positionen einer Art hinzugefügt werden.</summary>
/// <param name="Kind">Art des Unterreiters (2 Dienstleistung, 1 Verkauf, 3 Miete, 4 Gebühren, 6/7 Pauschal).</param>
/// <param name="ItemIds">Die gewählten Artikel.</param>
public sealed record AddOfferPositionsRequest(PriceLineKind Kind, IReadOnlyList<Guid>? ItemIds);

/// <summary>Antwort auf das Hinzufügen: die neuen Positionen, was übergangen wurde, und die neuen Summen.</summary>
public sealed record AddOfferPositionsResponse(
    IReadOnlyList<Guid> PositionIds,
    IReadOnlyList<Guid> SkippedItemIds,
    IReadOnlyList<Guid> ItemIdsWithoutPrice,
    OfferAmountsDto Amounts);

/// <summary>Eingaben einer Position mit der Versionsmarke des gelesenen Stands.</summary>
/// <param name="Version">Versionsmarke der Position.</param>
/// <param name="Quantity">Menge.</param>
/// <param name="Period">Stunden bzw. Periode.</param>
/// <param name="UnitPrice">Preis.</param>
/// <param name="UnitPriceForeign">Preis in Fremdwährung, nur wenn er eingegeben wurde.</param>
/// <param name="DiscountPercent">Rabatt der Zeile.</param>
public sealed record UpdateOfferPositionRequest(uint Version, decimal Quantity, decimal Period, decimal UnitPrice, decimal? UnitPriceForeign, decimal DiscountPercent);

/// <summary>Rabatt für alle Positionen eines Unterreiters der Etappe.</summary>
public sealed record SetOfferPositionsDiscountRequest(PriceLineKind Kind, decimal Percent);

/// <summary>Eingaben des Kastens «Währung und Beträge» mit der Versionsmarke des Kopfs.</summary>
public sealed record ChangeOfferPricingRequest(
    uint Version,
    Guid? PriceListId,
    Guid? CurrencyId,
    decimal? ExchangeRate,
    bool IsFlatRate,
    decimal FlatTotal,
    decimal FlatTotalForeign,
    bool FlatTotalInForeignCurrency,
    decimal DiscountPercent);

/// <summary>Versionsmarke des Kopfs für «Kurs aktualisieren».</summary>
public sealed record RefreshOfferExchangeRateRequest(uint Version);

/// <summary>Antwort der Befehle des Kastens: die neuen Summen samt neuer Versionsmarke des Kopfs und die Hinweise.</summary>
public sealed record OfferPricingResponse(OfferAmountsDto Amounts, IReadOnlyList<string> Notices);

/// <summary>
/// Positionen, Preise und Summen der Offerte (Entwurf Offerte 8.2, Paket 2). Jeder schreibende
/// Aufruf rechnet die Offerte neu und liefert die neuen Summen zurück.
/// </summary>
[Route("api/v1/quotation/offers")]
public sealed class OfferPositionsController(ISender sender) : ApiController(sender)
{
    private const string AmountsRoute = "OfferPositions.GetAmounts";

    /// <summary>Die Positionen der Offerte, auf Wunsch nur einer Etappe. Verlangt das Leserecht der Offerte.</summary>
    [HttpGet("{id:guid}/positions", Name = "OfferPositions.List")]
    [ProducesResponseType<IReadOnlyList<OfferPositionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid id, [FromQuery] Guid? stageId = null, CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new ListOfferPositions(id, stageId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Fügt der Etappe die gewählten Artikel als Positionen hinzu.</summary>
    [HttpPost("{id:guid}/stages/{stageId:guid}/positions", Name = "OfferPositions.Add")]
    [ProducesResponseType<AddOfferPositionsResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Add(Guid id, Guid stageId, [FromBody] AddOfferPositionsRequest body, CancellationToken cancellationToken)
    {
        var added = await Sender.Send(new AddOfferPositions(id, stageId, body.Kind, body.ItemIds ?? []), cancellationToken);
        if (added.IsFailed)
        {
            return Failure(added);
        }

        var amounts = await Sender.Send(new GetOfferAmounts(id), cancellationToken);
        return amounts.IsSuccess
            ? Ok(new AddOfferPositionsResponse(added.Value.PositionIds, added.Value.SkippedItemIds, added.Value.ItemIdsWithoutPrice, amounts.Value))
            : Failure(amounts);
    }

    /// <summary>Ändert eine Position.</summary>
    [HttpPut("{id:guid}/positions/{positionId:guid}", Name = "OfferPositions.Update")]
    [ProducesResponseType<OfferAmountsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, Guid positionId, [FromBody] UpdateOfferPositionRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(
            new UpdateOfferPosition(id, positionId, body.Version, new OfferPositionInput(body.Quantity, body.Period, body.UnitPrice, body.UnitPriceForeign, body.DiscountPercent)),
            cancellationToken);
        return updated.IsFailed ? Failure(updated) : await AmountsAsync(id, cancellationToken);
    }

    /// <summary>Löscht eine Position.</summary>
    [HttpDelete("{id:guid}/positions/{positionId:guid}", Name = "OfferPositions.Remove")]
    [ProducesResponseType<OfferAmountsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Remove(Guid id, Guid positionId, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var removed = await Sender.Send(new RemoveOfferPosition(id, positionId, version), cancellationToken);
        return removed.IsFailed ? Failure(removed) : await AmountsAsync(id, cancellationToken);
    }

    /// <summary>Setzt den Rabatt aller Positionen eines Unterreiters der Etappe (Leiste «Rabatt (%)»).</summary>
    [HttpPut("{id:guid}/stages/{stageId:guid}/positions/discount", Name = "OfferPositions.SetDiscount")]
    [ProducesResponseType<OfferAmountsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetDiscount(Guid id, Guid stageId, [FromBody] SetOfferPositionsDiscountRequest body, CancellationToken cancellationToken)
    {
        var changed = await Sender.Send(new SetOfferPositionsDiscount(id, stageId, body.Kind, body.Percent), cancellationToken);
        return changed.IsFailed ? Failure(changed) : await AmountsAsync(id, cancellationToken);
    }

    /// <summary>Angaben der Preisrechnung und Summen mit MwSt. (Kasten «Währung und Beträge»). Verlangt das Leserecht der Offerte.</summary>
    [HttpGet("{id:guid}/amounts", Name = AmountsRoute)]
    [ProducesResponseType<OfferAmountsDto>(StatusCodes.Status200OK)]
    public Task<IActionResult> Amounts(Guid id, CancellationToken cancellationToken) => AmountsAsync(id, cancellationToken);

    /// <summary>Ändert Preisliste, Währung, Kurs, Pauschal und Gesamtrabatt und rechnet neu.</summary>
    [HttpPut("{id:guid}/pricing", Name = "OfferPositions.ChangePricing")]
    [ProducesResponseType<OfferPricingResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ChangePricing(Guid id, [FromBody] ChangeOfferPricingRequest body, CancellationToken cancellationToken)
    {
        var changed = await Sender.Send(
            new ChangeOfferPricing(
                id,
                body.Version,
                new OfferPricingInput(
                    body.PriceListId,
                    body.CurrencyId,
                    body.ExchangeRate,
                    body.IsFlatRate,
                    body.FlatTotal,
                    body.FlatTotalForeign,
                    body.FlatTotalInForeignCurrency,
                    body.DiscountPercent)),
            cancellationToken);
        if (changed.IsFailed)
        {
            return Failure(changed);
        }

        var amounts = await Sender.Send(new GetOfferAmounts(id), cancellationToken);
        return amounts.IsSuccess ? Ok(new OfferPricingResponse(amounts.Value, changed.Value.Notices)) : Failure(amounts);
    }

    /// <summary>Liest den Kurs am Offertdatum neu («Kurs aktualisieren») und rechnet neu.</summary>
    [HttpPost("{id:guid}/pricing/refresh-rate", Name = "OfferPositions.RefreshRate")]
    [ProducesResponseType<OfferPricingResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RefreshRate(Guid id, [FromBody] RefreshOfferExchangeRateRequest body, CancellationToken cancellationToken)
    {
        var changed = await Sender.Send(new RefreshOfferExchangeRate(id, body.Version), cancellationToken);
        if (changed.IsFailed)
        {
            return Failure(changed);
        }

        var amounts = await Sender.Send(new GetOfferAmounts(id), cancellationToken);
        return amounts.IsSuccess ? Ok(new OfferPricingResponse(amounts.Value, changed.Value.Notices)) : Failure(amounts);
    }

    private async Task<IActionResult> AmountsAsync(Guid id, CancellationToken cancellationToken)
    {
        var amounts = await Sender.Send(new GetOfferAmounts(id), cancellationToken);
        return amounts.IsSuccess ? Ok(amounts.Value) : Failure(amounts);
    }
}
