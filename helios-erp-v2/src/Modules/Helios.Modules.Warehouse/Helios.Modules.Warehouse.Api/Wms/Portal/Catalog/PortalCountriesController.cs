using Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;
using Helios.Shared.Api;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Portal.Catalog;

/// <summary>
/// Länderliste für Adressen und Hersteller (WR-P25: Auswahl per Id; das Original nimmt den Landesnamen als Text und sucht ihn
/// per <c>LIKE</c>, <c>usp_WEBAPI_ADDR_SaveAddress.sql:81</c>). Verlangt nur die Portal-Sitzung.
/// </summary>
[Route(PortalCatalogHttp.RoutePrefix + "/countries")]
[Authorize(AuthenticationSchemes = PortalCatalogHttp.SchemeName)]
public sealed class PortalCountriesController(ISender sender) : ApiController(sender)
{
    /// <summary>Alle Länder in der Sprache des Kontos, nach Name.</summary>
    [HttpGet("", Name = "PortalCountries.List")]
    [ProducesResponseType<IReadOnlyList<PortalCountryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListPortalCountries(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}
