using Helios.Modules.Item.Application.Prices;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Item.Api;

/// <summary>Angaben einer Preisliste beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdatePriceListRequest(uint Version, PriceListData Data);

/// <summary>Angaben einer Periode beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdatePriceListPeriodRequest(uint Version, PriceListPeriodData Data);

/// <summary>Ein neuer Preis: Artikel und Preis in einer Periode.</summary>
public sealed record CreateItemPriceRequest(Guid PeriodId, Guid ItemId, decimal Price);

/// <summary>Mehrere Artikel, die mit demselben Anfangspreis in eine Periode aufgenommen werden.</summary>
public sealed record AddItemPricesRequest(Guid PeriodId, IReadOnlyList<Guid> ItemIds, decimal Price);

/// <summary>Der neue Preis, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateItemPriceRequest(uint Version, decimal Price);

/// <summary>Anzahl der Preise, die ein Sammelaufruf angelegt hat.</summary>
public sealed record ItemPricesAddedResponse(int Added);

/// <summary>
/// Maske «Artikelpreise»: Preislisten, ihre Gültigkeitsperioden und die Preise der Artikel je
/// Periode, dazu die Preisabfrage für andere Masken. Schreibende Aufrufe liefern den Datensatz im
/// Stand nach dem Speichern zurück.
/// </summary>
[Route("api/v1/item/prices")]
public sealed class ItemPricesController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string PriceByIdRoute = "ItemPrices.GetById";

    private const string PriceListByIdRoute = "ItemPrices.GetListById";

    // ----- Preislisten -------------------------------------------------------------------

    /// <summary>Alle Preislisten mit ihren Perioden, sortiert nach Bezeichnung.</summary>
    [HttpGet("lists")]
    [ProducesResponseType<IReadOnlyList<PriceListDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Lists(CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListPriceLists(), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>Preislisten für die Auswahl in anderen Masken. Verlangt nur eine Anmeldung.</summary>
    /// <param name="departmentId">Nur Listen ohne Bereich und Listen dieses Bereichs; ohne Angabe alle.</param>
    [HttpGet("lists/options")]
    [ProducesResponseType<IReadOnlyList<PriceListOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListOptions([FromQuery] Guid? departmentId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListPriceListOptions(departmentId), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("lists/{id:guid}", Name = PriceListByIdRoute)]
    [ProducesResponseType<PriceListDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetListById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetPriceList(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPost("lists")]
    [ProducesResponseType<PriceListDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateList([FromBody] PriceListData body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new CreatePriceList(body), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetPriceList(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(PriceListByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("lists/{id:guid}")]
    [ProducesResponseType<PriceListDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateList(Guid id, [FromBody] UpdatePriceListRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(new UpdatePriceList(id, body.Version, body.Data), cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetPriceList(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht die Preisliste mit ihren Perioden. Die Zeilen bleiben als Historie erhalten.</summary>
    [HttpDelete("lists/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteList(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeletePriceList(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    // ----- Perioden ----------------------------------------------------------------------

    /// <summary>Legt eine Periode an und liefert die Preisliste mit allen Perioden.</summary>
    [HttpPost("lists/{listId:guid}/periods")]
    [ProducesResponseType<PriceListDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreatePeriod(Guid listId, [FromBody] PriceListPeriodData body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new CreatePriceListPeriod(listId, body), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetPriceList(listId), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Ändert eine Periode und liefert die Preisliste mit allen Perioden.</summary>
    [HttpPut("lists/{listId:guid}/periods/{id:guid}")]
    [ProducesResponseType<PriceListDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdatePeriod(
        Guid listId,
        Guid id,
        [FromBody] UpdatePriceListPeriodRequest body,
        CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(new UpdatePriceListPeriod(id, body.Version, body.Data), cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetPriceList(listId), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht eine Periode und liefert die Preisliste mit den verbleibenden Perioden.</summary>
    [HttpDelete("lists/{listId:guid}/periods/{id:guid}")]
    [ProducesResponseType<PriceListDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeletePeriod(Guid listId, Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeletePriceListPeriod(id, version), cancellationToken);
        if (deleted.IsFailed)
        {
            return Failure(deleted);
        }

        var current = await Sender.Send(new GetPriceList(listId), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>
    /// Kopiert die Preise der aktiven Artikel einer anderen Periode in diese Periode; Artikel, die
    /// hier schon einen Preis haben, werden übergangen.
    /// </summary>
    [HttpPost("periods/{id:guid}/copy-from/{sourceId:guid}")]
    [ProducesResponseType<ItemPricesAddedResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CopyPrices(Guid id, Guid sourceId, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new CopyItemPrices(sourceId, id), cancellationToken);
        return result.IsSuccess ? Ok(new ItemPricesAddedResponse(result.Value)) : Failure(result);
    }

    // ----- Preise ------------------------------------------------------------------------

    /// <summary>Die Preise einer Periode, seitenweise, sortiert nach Bezeichnung und Nummer des Artikels.</summary>
    /// <param name="periodId">Die Periode.</param>
    /// <param name="search">Teil der Bezeichnung oder der Nummer des Artikels.</param>
    /// <param name="page">Seite, ab 1.</param>
    /// <param name="pageSize">Zeilen je Seite, höchstens 200.</param>
    [HttpGet]
    [ProducesResponseType<PagedResult<ItemPriceDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] Guid periodId,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = PagedQuery.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new ListItemPrices(periodId, search, page, pageSize), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Preisabfrage für andere Masken: der Preis eines Artikels an einem Stichtag in einer
    /// Preisliste, bei einer Menge und einem Kurs. Verlangt nur eine Anmeldung.
    /// </summary>
    /// <param name="itemId">Der Artikel.</param>
    /// <param name="date">Stichtag (JJJJ-MM-TT).</param>
    /// <param name="quantity">Menge; bestimmt nur den Zeilenbetrag.</param>
    /// <param name="priceListId">Preisliste des Belegs (sonst jene des Kunden).</param>
    /// <param name="priceListLegacyId">Dieselbe Preisliste als Schlüssel des Altsystems.</param>
    /// <param name="fallbackPriceListId">Standardpreisliste der Firma.</param>
    /// <param name="fallbackPriceListLegacyId">Die Standardpreisliste als Schlüssel des Altsystems.</param>
    /// <param name="fallbackDate">Stichtag für die Standardpreisliste; ohne Angabe der Stichtag.</param>
    /// <param name="exchangeRate">Kurs der Währung des Belegs; ohne Angabe 1.</param>
    [HttpGet("lookup")]
    [ProducesResponseType<PriceQuoteDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Lookup(
        [FromQuery] Guid itemId,
        [FromQuery] DateOnly date,
        [FromQuery] decimal quantity = 1m,
        [FromQuery] Guid? priceListId = null,
        [FromQuery] int? priceListLegacyId = null,
        [FromQuery] Guid? fallbackPriceListId = null,
        [FromQuery] int? fallbackPriceListLegacyId = null,
        [FromQuery] DateOnly? fallbackDate = null,
        [FromQuery] decimal? exchangeRate = null,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(
            new FindItemPrice(
                itemId,
                date,
                quantity,
                priceListId,
                priceListLegacyId,
                fallbackPriceListId,
                fallbackPriceListLegacyId,
                fallbackDate,
                exchangeRate),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = PriceByIdRoute)]
    [ProducesResponseType<ItemPriceDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetItemPrice(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpPost]
    [ProducesResponseType<ItemPriceDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CreateItemPriceRequest body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new CreateItemPrice(body.PeriodId, body.ItemId, body.Price), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetItemPrice(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(PriceByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    /// <summary>
    /// Nimmt mehrere Artikel mit demselben Anfangspreis in eine Periode auf; Artikel, die dort
    /// schon einen Preis haben, werden übergangen.
    /// </summary>
    [HttpPost("bulk")]
    [ProducesResponseType<ItemPricesAddedResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> AddMany([FromBody] AddItemPricesRequest body, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new AddItemPrices(body.PeriodId, body.ItemIds, body.Price), cancellationToken);
        return result.IsSuccess ? Ok(new ItemPricesAddedResponse(result.Value)) : Failure(result);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<ItemPriceDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateItemPriceRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(new UpdateItemPrice(id, body.Version, body.Price), cancellationToken);
        if (updated.IsFailed)
        {
            return Failure(updated);
        }

        var current = await Sender.Send(new GetItemPrice(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }

    /// <summary>Löscht den Preis. Die Zeile bleibt als Historie erhalten.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteItemPrice(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }
}
