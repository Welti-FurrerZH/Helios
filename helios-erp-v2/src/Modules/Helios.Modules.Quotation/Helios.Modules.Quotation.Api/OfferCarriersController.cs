using Helios.Modules.Quotation.Application.OfferCalculations;
using Helios.Modules.Quotation.Domain.OfferCalculations;
using Helios.Shared.Api;
using Helios.Shared.Application.Messaging;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Quotation.Api;

/// <summary>Angaben eines Verkehrsträgers beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateOfferCarrierRequest(uint Version, OfferCarrierData? Data);

/// <summary>Eingaben einer Kalkulationszeile beim Ändern, mit der Versionsmarke der Zeile.</summary>
public sealed record UpdateOfferCalculationLineRequest(uint Version, OfferCalculationLineData? Data);

/// <summary>Kalkulationsschema, aus dem die Zeilen angelegt werden («Hinzufügen»).</summary>
public sealed record CreateOfferCalculationRequest(Guid TemplateId);

/// <summary>Etappen einer Zeile, mit der Versionsmarke der Zeile.</summary>
public sealed record SetOfferCalculationLineStagesRequest(uint Version, IReadOnlyList<Guid>? StageIds);

/// <summary>Handwert am Total; der Wert 0 hebt ihn auf.</summary>
public sealed record SetOfferCalculationMarginRequest(MarginOverrideKind Kind, decimal Value);

/// <summary>«genehmigt» setzen oder aufheben.</summary>
public sealed record ApproveOfferCarrierRequest(bool IsApproved);

/// <summary>
/// Verkehrsträger und Kalkulation einer Offerte (Reiter «International» und «International
/// Kalkulation»; Offerte-Entwurf 8.3). Schreibende Aufrufe liefern den Verkehrsträger im Stand nach
/// dem Speichern zurück, frisch gerechnet.
/// </summary>
[Route("api/v1/quotation/offers/{id:guid}/carriers")]
public sealed class OfferCarriersController(ISender sender) : ApiController(sender)
{
    /// <summary>Routenname des Einzelabrufs; anwendungsweit eindeutig.</summary>
    private const string GetByIdRoute = "OfferCarriers.GetById";

    /// <summary>Alle Verkehrsträger der Offerte mit Kalkulation, Etappen und eigener Freigabegrenze.</summary>
    [HttpGet(Name = "OfferCarriers.List")]
    [ProducesResponseType<OfferCarrierListDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListOfferCarriers(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Ein Verkehrsträger mit Kalkulation.</summary>
    [HttpGet("{carrierId:guid}", Name = GetByIdRoute)]
    [ProducesResponseType<OfferCarrierDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, Guid carrierId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetOfferCarrier(id, carrierId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Legt einen Verkehrsträger an («Neu»).</summary>
    [HttpPost(Name = "OfferCarriers.Create")]
    [ProducesResponseType<OfferCarrierDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(Guid id, [FromBody] OfferCarrierData? body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new AddOfferCarrier(id, body ?? OfferCarrierData.New(0)), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetOfferCarrier(id, created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(GetByIdRoute, new { id, carrierId = created.Value }, current.Value)
            : Failure(current);
    }

    /// <summary>Ändert die Angaben des Verkehrsträgers.</summary>
    [HttpPut("{carrierId:guid}", Name = "OfferCarriers.Update")]
    [ProducesResponseType<OfferCarrierDto>(StatusCodes.Status200OK)]
    public Task<IActionResult> Update(Guid id, Guid carrierId, [FromBody] UpdateOfferCarrierRequest body, CancellationToken cancellationToken) =>
        // Fehlt «data», meldet der Validator des Befehls das Feld; hier wird nichts erfunden.
        SendAndReload(id, carrierId, new UpdateOfferCarrier(id, carrierId, body.Version, body.Data!), cancellationToken);

    /// <summary>Löscht den Verkehrsträger; er bleibt mit seiner Kalkulation als Historie erhalten.</summary>
    [HttpDelete("{carrierId:guid}", Name = "OfferCarriers.Delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, Guid carrierId, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new RemoveOfferCarrier(id, carrierId, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    /// <summary>«Kopieren Verkehrsträger mit Kalkulation».</summary>
    [HttpPost("{carrierId:guid}/copy", Name = "OfferCarriers.Copy")]
    [ProducesResponseType<OfferCarrierDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Copy(Guid id, Guid carrierId, CancellationToken cancellationToken)
    {
        var copied = await Sender.Send(new CopyOfferCarrier(id, carrierId), cancellationToken);
        if (copied.IsFailed)
        {
            return Failure(copied);
        }

        var current = await Sender.Send(new GetOfferCarrier(id, copied.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(GetByIdRoute, new { id, carrierId = copied.Value }, current.Value)
            : Failure(current);
    }

    /// <summary>«genehmigt» setzen oder aufheben; prüft die Freigabegrenze des Benutzers.</summary>
    [HttpPut("{carrierId:guid}/approval", Name = "OfferCarriers.Approve")]
    [ProducesResponseType<OfferCarrierDto>(StatusCodes.Status200OK)]
    public Task<IActionResult> Approve(Guid id, Guid carrierId, [FromBody] ApproveOfferCarrierRequest body, CancellationToken cancellationToken) =>
        SendAndReload(id, carrierId, new ApproveOfferCarrier(id, carrierId, body.IsApproved), cancellationToken);

    /// <summary>Legt die Kalkulation aus einem Schema an («Hinzufügen»).</summary>
    [HttpPost("{carrierId:guid}/calculation", Name = "OfferCarriers.CreateCalculation")]
    [ProducesResponseType<OfferCarrierDto>(StatusCodes.Status200OK)]
    public Task<IActionResult> CreateCalculation(Guid id, Guid carrierId, [FromBody] CreateOfferCalculationRequest body, CancellationToken cancellationToken) =>
        SendAndReload(id, carrierId, new CreateOfferCalculation(id, carrierId, body.TemplateId), cancellationToken);

    /// <summary>Setzt den Handwert am Total.</summary>
    [HttpPut("{carrierId:guid}/margin", Name = "OfferCarriers.SetMargin")]
    [ProducesResponseType<OfferCarrierDto>(StatusCodes.Status200OK)]
    public Task<IActionResult> SetMargin(Guid id, Guid carrierId, [FromBody] SetOfferCalculationMarginRequest body, CancellationToken cancellationToken) =>
        SendAndReload(id, carrierId, new SetOfferCalculationMargin(id, carrierId, body.Kind, body.Value), cancellationToken);

    /// <summary>«neue Zeile»: hängt eine Kostenzeile von Hand an.</summary>
    [HttpPost("{carrierId:guid}/lines", Name = "OfferCarriers.AddLine")]
    [ProducesResponseType<OfferCarrierDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> AddLine(Guid id, Guid carrierId, [FromBody] OfferCalculationLineData? body, CancellationToken cancellationToken)
    {
        var added = await Sender.Send(new AddOfferCalculationLine(id, carrierId, body), cancellationToken);
        return added.IsFailed ? Failure(added) : await Reload(id, carrierId, cancellationToken);
    }

    /// <summary>Ändert die Eingaben einer Zeile.</summary>
    [HttpPut("{carrierId:guid}/lines/{lineId:guid}", Name = "OfferCarriers.UpdateLine")]
    [ProducesResponseType<OfferCarrierDto>(StatusCodes.Status200OK)]
    public Task<IActionResult> UpdateLine(
        Guid id, Guid carrierId, Guid lineId, [FromBody] UpdateOfferCalculationLineRequest body, CancellationToken cancellationToken) =>
        SendAndReload(id, carrierId, new UpdateOfferCalculationLine(id, carrierId, lineId, body.Version, body.Data!), cancellationToken);

    /// <summary>Löscht eine Zeile sofort.</summary>
    [HttpDelete("{carrierId:guid}/lines/{lineId:guid}", Name = "OfferCarriers.DeleteLine")]
    [ProducesResponseType<OfferCarrierDto>(StatusCodes.Status200OK)]
    public Task<IActionResult> DeleteLine(Guid id, Guid carrierId, Guid lineId, [FromQuery] uint version, CancellationToken cancellationToken) =>
        SendAndReload(id, carrierId, new RemoveOfferCalculationLine(id, carrierId, lineId, version), cancellationToken);

    /// <summary>Wählt die Etappen, deren Positionen den Betrag der Zeile füllen.</summary>
    [HttpPut("{carrierId:guid}/lines/{lineId:guid}/stages", Name = "OfferCarriers.SetLineStages")]
    [ProducesResponseType<OfferCarrierDto>(StatusCodes.Status200OK)]
    public Task<IActionResult> SetLineStages(
        Guid id, Guid carrierId, Guid lineId, [FromBody] SetOfferCalculationLineStagesRequest body, CancellationToken cancellationToken) =>
        SendAndReload(id, carrierId, new SetOfferCalculationLineStages(id, carrierId, lineId, body.Version, body.StageIds ?? []), cancellationToken);

    private async Task<IActionResult> SendAndReload(Guid id, Guid carrierId, ICommand command, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(command, cancellationToken);
        return result.IsFailed ? Failure(result) : await Reload(id, carrierId, cancellationToken);
    }

    private async Task<IActionResult> Reload(Guid id, Guid carrierId, CancellationToken cancellationToken)
    {
        var current = await Sender.Send(new GetOfferCarrier(id, carrierId), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }
}
