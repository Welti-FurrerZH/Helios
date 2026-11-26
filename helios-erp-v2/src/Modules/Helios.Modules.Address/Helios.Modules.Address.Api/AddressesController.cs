using Helios.Modules.Address.Application.Addresses;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Address.Api;

/// <summary>Angaben einer Adresse beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateAddressRequest(uint Version, AddressInput? Data);

/// <summary>Einschränkungen der Adressliste (Abfrage-Parameter).</summary>
public sealed record AddressListRequest
{
    /// <summary>Freie Suche über Name, Vorname, Kurzname, Ort, Postleitzahl und Adressnummer.</summary>
    public string? Search { get; init; }

    public int? Number { get; init; }

    public string? Name { get; init; }

    public string? FirstName { get; init; }

    public string? Street { get; init; }

    public string? Zip { get; init; }

    public string? City { get; init; }

    public string? Phone { get; init; }

    public string? Email { get; init; }

    public Guid? DepartmentId { get; init; }

    public Guid? ResponsibleUserId { get; init; }

    public Guid? CountryId { get; init; }

    public Guid[]? CategoryTermIds { get; init; }

    public Guid[]? ExcludedCategoryTermIds { get; init; }

    public Guid[]? LineOfBusinessTermIds { get; init; }

    public Guid[]? ExcludedLineOfBusinessTermIds { get; init; }

    public bool? IsActive { get; init; }

    public bool? IsBusiness { get; init; }

    public int? Page { get; init; }

    public int? PageSize { get; init; }
}

/// <summary>
/// Maske «Adresse»: Adressen mit ihren Kontaktpersonen. Die Liste wird auf dem Server gesucht
/// und geblättert. Schreibende Aufrufe liefern die Adresse im Stand nach dem Speichern zurück.
/// </summary>
[Route("api/v1/address/addresses")]
public sealed class AddressesController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string AddressByIdRoute = "Addresses.GetById";

    /// <summary>Eine Seite der Adressen, sortiert nach Name und Vorname. Verlangt das Recht auf die Maske.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<AddressListItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] AddressListRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new ListAddresses
            {
                Search = request.Search,
                Number = request.Number,
                Name = request.Name,
                FirstName = request.FirstName,
                Street = request.Street,
                Zip = request.Zip,
                City = request.City,
                Phone = request.Phone,
                Email = request.Email,
                DepartmentId = request.DepartmentId,
                ResponsibleUserId = request.ResponsibleUserId,
                CountryId = request.CountryId,
                CategoryTermIds = request.CategoryTermIds ?? [],
                ExcludedCategoryTermIds = request.ExcludedCategoryTermIds ?? [],
                LineOfBusinessTermIds = request.LineOfBusinessTermIds ?? [],
                ExcludedLineOfBusinessTermIds = request.ExcludedLineOfBusinessTermIds ?? [],
                IsActive = request.IsActive,
                IsBusiness = request.IsBusiness,
                Page = request.Page ?? 1,
                PageSize = request.PageSize ?? PagedQuery.DefaultPageSize,
            },
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Adressen für die Auswahl in anderen Masken (Kunde, Mitarbeiter, Offerte, Auftrag,
    /// Rechnung): die ersten Treffer einer Suche. Verlangt nur eine Anmeldung.
    /// </summary>
    /// <param name="search">Wörter, die in Name, Vorname, Kurzname, Ort oder Postleitzahl vorkommen, oder die Adressnummer.</param>
    /// <param name="role">Nur Adressen mit dieser Rolle: Agent, ShippingCompany, CleaningCompany, Airline oder Creditor.</param>
    /// <param name="includeInactive">Auch Adressen ohne das Kennzeichen «Aktiv».</param>
    /// <param name="take">Anzahl Treffer (Vorgabe 25, höchstens 100).</param>
    [HttpGet("options")]
    [ProducesResponseType<IReadOnlyList<AddressOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options(
        [FromQuery] string? search,
        [FromQuery] AddressRole? role,
        [FromQuery] bool includeInactive,
        [FromQuery] int? take,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new SearchAddressOptions(search, role ?? AddressRole.Any, includeInactive, take ?? SearchAddressOptions.DefaultTake),
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Eine Adresse mit ihren Kontaktpersonen für die Anzeige in anderen Masken, auch eine
    /// gelöschte. Verlangt nur eine Anmeldung.
    /// </summary>
    [HttpGet("options/{id:guid}")]
    [ProducesResponseType<AddressOptionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Option(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetAddressOption(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Mehrere Adressen für die Listen anderer Masken in einem Aufruf, auch inaktive und gelöschte,
    /// ohne Kontaktpersonen; unbekannte Ids fehlen in der Antwort. Verlangt nur eine Anmeldung.
    /// </summary>
    /// <param name="ids">Die Ids als JSON-Liste, höchstens 200.</param>
    [HttpPost("options/by-ids")]
    [ProducesResponseType<IReadOnlyList<AddressOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> OptionsByIds([FromBody] IReadOnlyList<Guid>? ids, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListAddressOptionsByIds(ids ?? []), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = AddressByIdRoute)]
    [ProducesResponseType<AddressDto>(StatusCodes.Status200OK)]
    public Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken) => Current(id, cancellationToken);

    [HttpPost]
    [ProducesResponseType<AddressDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] AddressInput body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new CreateAddress(body), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetAddress(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(AddressByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<AddressDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateAddressRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(new UpdateAddress(id, body.Version, body.Data ?? new AddressInput()), cancellationToken);
        return updated.IsSuccess ? await Current(id, cancellationToken) : Failure(updated);
    }

    /// <summary>Löscht die Adresse. Die Zeile bleibt erhalten; bestehende Verweise bleiben lesbar.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteAddress(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    private async Task<IActionResult> Current(Guid id, CancellationToken cancellationToken)
    {
        var current = await Sender.Send(new GetAddress(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }
}
