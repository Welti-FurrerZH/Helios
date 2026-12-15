using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Locations;

/// <summary>WMS-Angaben eines Orts setzen (Teil 2 WR-M71).</summary>
public sealed record SetLocationWmsAttributesRequest(
    uint ExpectedVersion,
    string? Abbreviation,
    decimal? BinLengthCm,
    decimal? BinWidthCm,
    decimal? BinHeightCm,
    int? PalletCapacity,
    bool IsWmsWarehouse);

/// <summary>Fächer eines Regals generieren (Teil 2 WR-M72); ohne <c>Plan</c> die Vorgaben von WR-34.</summary>
public sealed record GenerateRackBinsRequest(RackBinPlanInput? Plan, bool DryRun);

/// <summary>
/// Lagerorte des WMS (Entwurf «WMS-Kern» 8.5, Paket WL): Platzcode auflösen, WMS-Angaben, Fächer generieren und
/// löschen, Lagerplatz-Etiketten, Inhalt eines Fachs. Rechte prüfen die Befehle und Abfragen.
/// </summary>
[Route("api/v1/warehouse/wms/locations")]
public sealed class WmsLocationsController(ISender sender) : ApiController(sender)
{
    /// <summary>Platzcode «Lager-Geschoss-Regal-Fach» auflösen (WR-33); 422 mit Regelname, wenn kein Fach passt.</summary>
    [HttpGet("resolve", Name = "WmsLocations.Resolve")]
    [ProducesResponseType<WmsBinRefDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Resolve([FromQuery] string code, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ResolveLocationCode(code ?? string.Empty), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Kürzel, Masse, Paletten je Regal, Kennzeichen «WMS-Lagerhaus» (WR-31, WR-32).</summary>
    [HttpPut("{id:guid}/wms", Name = "WmsLocations.SetAttributes")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SetAttributes(Guid id, [FromBody] SetLocationWmsAttributesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(
            new SetLocationWmsAttributes(
                id,
                request.ExpectedVersion,
                request.Abbreviation ?? string.Empty,
                request.BinLengthCm,
                request.BinWidthCm,
                request.BinHeightCm,
                request.PalletCapacity,
                request.IsWmsWarehouse),
            cancellationToken);
        return result.IsSuccess ? NoContent() : Failure(result);
    }

    /// <summary>Fächer eines Regals generieren (WR-34); <c>dryRun</c> = Vorschau.</summary>
    [HttpPost("{id:guid}/bins", Name = "WmsLocations.GenerateBins")]
    [ProducesResponseType<RackBinResultDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GenerateBins(Guid id, [FromBody] GenerateRackBinsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(new GenerateRackBins(id, request.Plan, request.DryRun), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Leere Fächer eines Regals löschen (WR-35); <c>dryRun</c> = Vorschau.</summary>
    [HttpDelete("{id:guid}/bins", Name = "WmsLocations.DeleteBins")]
    [ProducesResponseType<RackBinResultDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteBins(Guid id, [FromQuery] bool dryRun = false, CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new DeleteRackBins(id, dryRun), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Daten der Lagerplatz-Etiketten des Orts und der Fächer darunter (Teil 2 WR-M62).</summary>
    [HttpGet("{id:guid}/labels", Name = "WmsLocations.Labels")]
    [ProducesResponseType<IReadOnlyList<LocationLabelDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Labels(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListLocationLabels(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Inhalt eines Fachs: Kundenartikel mit Bestand und Seriennummern im Zustand 1, 2.</summary>
    [HttpGet("{id:guid}/content", Name = "WmsLocations.Content")]
    [ProducesResponseType<WmsBinContentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Content(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetBinContent(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}
