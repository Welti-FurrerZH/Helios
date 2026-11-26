using FluentResults;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Quotation.Api;

/// <summary>Angaben beim Anlegen einer Offerte («Neu › Offerte»).</summary>
public sealed record CreateOfferRequest(Guid? DepartmentId, Guid? CustomerId, Guid? AddressId, Guid? ContactId, string? Language);

/// <summary>Kopf und Texte mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateOfferRequest(uint Version, OfferData? Data);

/// <summary>Die drei Agenten mit der Versionsmarke des Kopfs.</summary>
public sealed record UpdateOfferAgentsRequest(uint Version, OfferAgentsData? Data);

/// <summary>Statuswechsel mit der Versionsmarke des Kopfs.</summary>
public sealed record ChangeOfferStatusRequest(uint Version, int StatusNumber, int? DeclineReasonNumber, string? DeclineText);

/// <summary>Etappe mit der Versionsmarke der Zeile.</summary>
public sealed record UpdateOfferStageRequest(uint Version, OfferStageData? Data);

/// <summary>Etappenadresse mit der Versionsmarke der Zeile.</summary>
public sealed record UpdateOfferStageAddressRequest(uint Version, OfferStageAddressData? Data);

/// <summary>
/// Maske «Offerte» (Paket 1 der Offerte; Entwurf 8.1): Kopf, Etappen, Etappenadressen, Status,
/// Kopie, Suche und Journal. Schreibende Aufrufe liefern die ganze Offerte im Stand nach dem
/// Speichern zurück (auch nach Änderungen an Etappen und Adressen), die Kopie die neue Offerte.
/// </summary>
[Route("api/v1/quotation/offers")]
public sealed class OffersController(ISender sender) : ApiController(sender)
{
    /// <summary>Name der Route des Einzelabrufs; Routennamen gelten anwendungsweit.</summary>
    private const string GetByIdRoute = "Offers.GetById";

    /// <summary>Eine Seite der Suche, nach Datum absteigend. Ohne Administratorrecht nur im eigenen Bereich.</summary>
    [HttpGet(Name = "Offers.List")]
    [ProducesResponseType<PagedResult<OfferListItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] string? search,
        [FromQuery] Guid? departmentId,
        [FromQuery] Guid? branchId,
        [FromQuery] string? numberFrom,
        [FromQuery] string? numberTo,
        [FromQuery] DateOnly? dateFrom,
        [FromQuery] DateOnly? dateTo,
        [FromQuery] int[]? statusNumbers,
        [FromQuery] int? statusTo,
        [FromQuery] Guid[]? clerkUserIds,
        [FromQuery] Guid? consultantUserId,
        [FromQuery] Guid[]? addressIds,
        [FromQuery] Guid? customerId,
        [FromQuery] string? reference,
        [FromQuery] string? loadingCity,
        [FromQuery] string? unloadingCity,
        [FromQuery] decimal? volumeM3,
        [FromQuery] int? carrierTypeNumber,
        [FromQuery] string? etsCity,
        [FromQuery] string? etaCity,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PagedQuery.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(
            new ListOffers
            {
                Search = search,
                DepartmentId = departmentId,
                BranchId = branchId,
                NumberFrom = numberFrom,
                NumberTo = numberTo,
                DateFrom = dateFrom,
                DateTo = dateTo,
                StatusNumbers = statusNumbers,
                StatusTo = statusTo,
                ClerkUserIds = clerkUserIds,
                ConsultantUserId = consultantUserId,
                AddressIds = addressIds,
                CustomerId = customerId,
                Reference = reference,
                LoadingCity = loadingCity,
                UnloadingCity = unloadingCity,
                VolumeM3 = volumeM3,
                CarrierTypeNumber = carrierTypeNumber,
                EtsCity = etsCity,
                EtaCity = etaCity,
                Page = page,
                PageSize = pageSize,
            },
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Vorgaben der Maske für den angemeldeten Benutzer.</summary>
    [HttpGet("settings", Name = "Offers.Settings")]
    [ProducesResponseType<OfferSettingsDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Settings(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetOfferSettings(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Eine Offerte samt Etappen und Adressen.</summary>
    [HttpGet("{id:guid}", Name = GetByIdRoute)]
    [ProducesResponseType<OfferDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetOffer(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>«Neu › Offerte»: legt die Offerte mit Nummer und Etappe 1 an.</summary>
    [HttpPost(Name = "Offers.Create")]
    [ProducesResponseType<OfferDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CreateOfferRequest? body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(
            new CreateOffer(body?.DepartmentId, body?.CustomerId, body?.AddressId, body?.ContactId, body?.Language),
            cancellationToken);
        return await CreatedOfferAsync(created, cancellationToken);
    }

    /// <summary>«Speichern»: Kopf und Texte.</summary>
    [HttpPut("{id:guid}", Name = "Offers.Update")]
    [ProducesResponseType<OfferDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateOfferRequest body, CancellationToken cancellationToken) =>
        await CurrentAfterAsync(id, await Sender.Send(new UpdateOffer(id, body.Version, body.Data!), cancellationToken), cancellationToken);

    /// <summary>Die drei Agenten des Reiters «International».</summary>
    [HttpPut("{id:guid}/agents", Name = "Offers.UpdateAgents")]
    [ProducesResponseType<OfferDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateAgents(Guid id, [FromBody] UpdateOfferAgentsRequest body, CancellationToken cancellationToken) =>
        await CurrentAfterAsync(id, await Sender.Send(new ChangeOfferAgents(id, body.Version, body.Data!), cancellationToken), cancellationToken);

    /// <summary>Löscht die Offerte (weich).</summary>
    [HttpDelete("{id:guid}", Name = "Offers.Delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteOffer(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    /// <summary>«Neu › Neue Kopie anlegen»: liefert die Kopie.</summary>
    [HttpPost("{id:guid}/copy", Name = "Offers.Copy")]
    [ProducesResponseType<OfferDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Copy(Guid id, CancellationToken cancellationToken) =>
        await CreatedOfferAsync(await Sender.Send(new CopyOffer(id), cancellationToken), cancellationToken);

    /// <summary>Statuswechsel, auch bei einer umgewandelten Offerte.</summary>
    [HttpPut("{id:guid}/status", Name = "Offers.ChangeStatus")]
    [ProducesResponseType<OfferDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ChangeStatus(Guid id, [FromBody] ChangeOfferStatusRequest body, CancellationToken cancellationToken) =>
        await CurrentAfterAsync(
            id,
            await Sender.Send(new ChangeOfferStatus(id, body.StatusNumber, body.DeclineReasonNumber, body.DeclineText, body.Version), cancellationToken),
            cancellationToken);

    /// <summary>Neue Etappe; ihre Nummer ist die höchste + 1.</summary>
    [HttpPost("{id:guid}/stages", Name = "Offers.AddStage")]
    [ProducesResponseType<OfferDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> AddStage(Guid id, [FromBody] OfferStageData? body, CancellationToken cancellationToken) =>
        await CurrentAfterAsync(id, await Sender.Send(new AddOfferStage(id, body!), cancellationToken), cancellationToken);

    [HttpPut("{id:guid}/stages/{stageId:guid}", Name = "Offers.UpdateStage")]
    [ProducesResponseType<OfferDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateStage(Guid id, Guid stageId, [FromBody] UpdateOfferStageRequest body, CancellationToken cancellationToken) =>
        await CurrentAfterAsync(id, await Sender.Send(new UpdateOfferStage(id, stageId, body.Version, body.Data!), cancellationToken), cancellationToken);

    [HttpDelete("{id:guid}/stages/{stageId:guid}", Name = "Offers.RemoveStage")]
    [ProducesResponseType<OfferDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RemoveStage(Guid id, Guid stageId, [FromQuery] uint version, CancellationToken cancellationToken) =>
        await CurrentAfterAsync(id, await Sender.Send(new RemoveOfferStage(id, stageId, version), cancellationToken), cancellationToken);

    /// <summary>«Kopiert die ausgewählten Bestellungen mit allen Untereinträgen».</summary>
    [HttpPost("{id:guid}/stages/{stageId:guid}/copy", Name = "Offers.CopyStage")]
    [ProducesResponseType<OfferDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CopyStage(Guid id, Guid stageId, CancellationToken cancellationToken) =>
        await CurrentAfterAsync(id, await Sender.Send(new CopyOfferStage(id, stageId), cancellationToken), cancellationToken);

    [HttpPost("{id:guid}/stages/{stageId:guid}/addresses", Name = "Offers.AddStageAddress")]
    [ProducesResponseType<OfferDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> AddStageAddress(Guid id, Guid stageId, [FromBody] OfferStageAddressData? body, CancellationToken cancellationToken) =>
        await CurrentAfterAsync(id, await Sender.Send(new AddOfferStageAddress(id, stageId, body!), cancellationToken), cancellationToken);

    [HttpPut("{id:guid}/stages/{stageId:guid}/addresses/{addressId:guid}", Name = "Offers.UpdateStageAddress")]
    [ProducesResponseType<OfferDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateStageAddress(
        Guid id,
        Guid stageId,
        Guid addressId,
        [FromBody] UpdateOfferStageAddressRequest body,
        CancellationToken cancellationToken) =>
        await CurrentAfterAsync(
            id,
            await Sender.Send(new UpdateOfferStageAddress(id, stageId, addressId, body.Version, body.Data!), cancellationToken),
            cancellationToken);

    [HttpDelete("{id:guid}/stages/{stageId:guid}/addresses/{addressId:guid}", Name = "Offers.RemoveStageAddress")]
    [ProducesResponseType<OfferDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RemoveStageAddress(Guid id, Guid stageId, Guid addressId, [FromQuery] uint version, CancellationToken cancellationToken) =>
        await CurrentAfterAsync(id, await Sender.Send(new RemoveOfferStageAddress(id, stageId, addressId, version), cancellationToken), cancellationToken);

    /// <summary>Das Journal der Offerte, die neuesten Einträge zuerst.</summary>
    [HttpGet("{id:guid}/events", Name = "Offers.Events")]
    [ProducesResponseType<IReadOnlyList<OfferEventDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Events(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListOfferEvents(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Nach einem Befehl: die Offerte im Stand nach dem Speichern, oder der Fehler des Befehls.</summary>
    private async Task<IActionResult> CurrentAfterAsync(Guid id, IResultBase command, CancellationToken cancellationToken)
    {
        if (command.IsFailed)
        {
            return Failure(command);
        }

        var current = await Sender.Send(new GetOffer(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    private async Task<IActionResult> CreatedOfferAsync(Result<Guid> created, CancellationToken cancellationToken)
    {
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetOffer(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(GetByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }
}
