using Helios.Modules.Warehouse.Application.Wms.Pricing;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Pricing;

/// <summary>
/// Maske «Artikel-Preismodell» und Preisberechnung (Entwurf «WMS-Kern» 8.4; WR-70, WR-71). Die Rechte prüfen die Handler
/// (<c>warehouse.wms.pricemodels.*</c>; die Berechnung nur Anmeldung).
/// </summary>
[Route("api/v1/warehouse/wms/pricing")]
public sealed class WmsPricingController(ISender sender) : ApiController(sender)
{
    /// <summary>Das Preismodell des Lagerkunden mit Distanzen, Kategorien und Auftragsarten.</summary>
    [HttpGet("{clientId:guid}", Name = "WmsPricing.Get")]
    [ProducesResponseType<WmsPriceModelDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid clientId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetWmsPriceModel(clientId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Speichert das Preismodell als Ganzes; ohne Preismodell ohne Versionsmarke.</summary>
    [HttpPut("{clientId:guid}", Name = "WmsPricing.Save")]
    [ProducesResponseType<WmsPriceModelDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Save(Guid clientId, [FromBody] SaveWmsPriceModelRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var saved = await Sender.Send(new SaveWmsPriceModel(clientId, body.Version, body.Data!), cancellationToken);
        if (saved.IsFailed)
        {
            return Failure(saved);
        }

        var current = await Sender.Send(new GetWmsPriceModel(clientId), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Preis je Kundenartikel für eine Auftragsart (WR-71).</summary>
    [HttpPost("{clientId:guid}/prices", Name = "WmsPricing.Calculate")]
    [ProducesResponseType<IReadOnlyList<WmsItemPriceDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Calculate(Guid clientId, [FromBody] CalculateWmsPricesRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var result = await Sender.Send(new CalculateWmsPrices(clientId, body.LineTypeNumber, body.ItemIds ?? []), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}

/// <summary>Speichern des Preismodells: Versionsmarke (leer, solange keines besteht) und Eingabe.</summary>
public sealed record SaveWmsPriceModelRequest(uint? Version, WmsPriceModelInput? Data);

/// <summary>Preisberechnung: Auftragsart und Kundenartikel.</summary>
public sealed record CalculateWmsPricesRequest(int LineTypeNumber, IReadOnlyList<Guid>? ItemIds);
