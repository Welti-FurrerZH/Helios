using Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Wms.Portal.Catalog;

/// <summary>
/// Adressbuch im Portal (Entwurf «Kundenportal» 6.4; Original <c>api/Address/EditAddress</c>, <c>GetAddress</c>, <c>AD:25-143</c>).
/// Funktionen <c>addresses.read</c> und <c>addresses.edit</c> prüfen die Handler (WR-P14), immer im Lagerkunden des Kontos (WR-P23).
/// </summary>
[Route(PortalCatalogHttp.RoutePrefix + "/addresses")]
[Authorize(AuthenticationSchemes = PortalCatalogHttp.SchemeName)]
[RequestSizeLimit(PortalCatalogHttp.MaxJsonRequestBytes)]
public sealed class PortalAddressesController(ISender sender) : ApiController(sender)
{
    private const string AddressByIdRoute = "PortalAddresses.Get";

    /// <summary>Suche nach Name, Adresszeile 1, PLZ und Ort, je «enthält» (WR-P27).</summary>
    [HttpGet("", Name = "PortalAddresses.Search")]
    [ProducesResponseType<PagedResult<PortalAddressDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Search([FromQuery] PortalAddressSearchRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await Sender.Send(
            new SearchPortalAddresses(request.Name, request.Street, request.Zip, request.City, request.Page ?? 1, request.PageSize ?? PortalCatalogLimits.DefaultPageSize),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Eine Adresse; fremd oder unbekannt: 404.</summary>
    [HttpGet("{id:guid}", Name = AddressByIdRoute)]
    [ProducesResponseType<PortalAddressDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetPortalAddress(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Legt eine Adresse an (201 mit der Adresse).</summary>
    [HttpPost("", Name = "PortalAddresses.Create")]
    [ProducesResponseType<PortalAddressDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] PortalAddressData body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var created = await Sender.Send(new CreatePortalAddress(body), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetPortalAddress(created.Value), cancellationToken);
        return current.IsSuccess ? CreatedAtRoute(AddressByIdRoute, new { id = created.Value }, current.Value) : Failure(current);
    }

    /// <summary>Ändert eine Adresse (Versionsmarke im Körper; 409 bei gleichzeitiger Änderung).</summary>
    [HttpPut("{id:guid}", Name = "PortalAddresses.Update")]
    [ProducesResponseType<PortalAddressDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdatePortalAddressRequest body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var updated = await Sender.Send(new UpdatePortalAddress(id, body.Version, body.Data!), cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetPortalAddress(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }
}

/// <summary>Filter und Seite von <c>GET addresses</c>.</summary>
public sealed record PortalAddressSearchRequest
{
    public string? Name { get; init; }

    public string? Street { get; init; }

    public string? Zip { get; init; }

    public string? City { get; init; }

    public int? Page { get; init; }

    public int? PageSize { get; init; }
}

/// <summary>Ändern: Versionsmarke und Felder.</summary>
public sealed record UpdatePortalAddressRequest(uint Version, PortalAddressData? Data);
