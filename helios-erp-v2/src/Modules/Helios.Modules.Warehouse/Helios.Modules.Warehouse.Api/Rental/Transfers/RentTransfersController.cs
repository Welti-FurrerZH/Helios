using Helios.Modules.Warehouse.Application.Rental.Transfers;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Warehouse.Api.Rental.Transfers;

/// <summary>
/// Maske «Transfer Mietartikel» (Entwurf Mietkonto 2.4, 4.11, 5; Paket MT): Kunden, Quell- und Ziel-Dossiers,
/// Plan, Fortsetzen und Stand eines Transfers. Die Rechte prüfen die Handler.
/// </summary>
[Route("api/v1/warehouse/rent-transfers")]
public sealed class RentTransfersController(ISender sender) : ApiController(sender)
{
    private const string ByIdRoute = "RentTransfers.Get";

    /// <summary>R-60: Kunden mit offenen Mietpositionen, nach Name, geblättert.</summary>
    [HttpGet("customers", Name = "RentTransfers.Customers")]
    [ProducesResponseType<PagedResult<RentTransferCustomerDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Customers([FromQuery] string? search, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new ListRentTransferCustomers(search, page ?? 1, pageSize ?? ListRentTransferCustomers.DefaultPageSize),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>R-61: Quell-Dossiers des Kunden, Nummer absteigend.</summary>
    [HttpGet("sources", Name = "RentTransfers.Sources")]
    [ProducesResponseType<IReadOnlyList<RentTransferDossierDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Sources([FromQuery] Guid customerId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListRentTransferSources(customerId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>R-62: Ziel-Dossiers (offen, gleicher Bereich, ohne die Quelle), geblättert.</summary>
    [HttpGet("targets", Name = "RentTransfers.Targets")]
    [ProducesResponseType<PagedResult<RentTransferDossierDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Targets(
        [FromQuery] Guid sourceDossierId,
        [FromQuery] string? search,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new ListRentTransferTargets(sourceDossierId, search, page ?? 1, pageSize ?? ListRentTransferTargets.DefaultPageSize),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Plant den Transfer (Schritt 1) und liefert seinen Stand; die Oberfläche ruft danach «resume».</summary>
    [HttpPost(Name = "RentTransfers.Create")]
    [ProducesResponseType<RentTransferDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] TransferRentItemsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var created = await Sender.Send(new TransferRentItems(request.SourceDossierId, request.TargetDossierId), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetRentTransfer(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(ByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    /// <summary>Führt den nächsten offenen Schritt aus (ein Quellauftrag); auch «Fortsetzen».</summary>
    [HttpPost("{id:guid}/resume", Name = "RentTransfers.Resume")]
    [ProducesResponseType<RentTransferDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Resume(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ResumeRentTransfer(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Stand eines Transfers.</summary>
    [HttpGet("{id:guid}", Name = ByIdRoute)]
    [ProducesResponseType<RentTransferDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetRentTransfer(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }
}

/// <summary>Körper von «Transfer».</summary>
/// <param name="SourceDossierId">Quell-Dossier.</param>
/// <param name="TargetDossierId">Ziel-Dossier.</param>
public sealed record TransferRentItemsRequest(Guid SourceDossierId, Guid TargetDossierId);
