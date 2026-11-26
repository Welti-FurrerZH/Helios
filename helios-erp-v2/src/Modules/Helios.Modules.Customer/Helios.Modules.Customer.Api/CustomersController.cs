using Helios.Modules.Customer.Application.Customers;
using Helios.Shared.Api;
using Helios.Shared.Application.Models;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Modules.Customer.Api;

/// <summary>Angaben eines Kunden beim Ändern, mit der Versionsmarke des gelesenen Stands.</summary>
public sealed record UpdateCustomerRequest(uint Version, CustomerInput? Data);

/// <summary>Einschränkungen der Kundenliste (Abfrage-Parameter).</summary>
public sealed record CustomerListRequest
{
    /// <summary>Freie Suche über Name, Kundennummer und Adressnummer.</summary>
    public string? Search { get; init; }

    public Guid? GroupId { get; init; }

    public int? TypeNumber { get; init; }

    public Guid? DepartmentId { get; init; }

    public bool? IsActive { get; init; }

    public bool? IsBlocked { get; init; }

    public int? Page { get; init; }

    public int? PageSize { get; init; }
}

/// <summary>Einschränkungen der Kundenauswahl anderer Masken (Abfrage-Parameter).</summary>
public sealed record CustomerOptionRequest
{
    /// <summary>Wörter, die im Namen vorkommen, oder die Kunden- bzw. Adressnummer.</summary>
    public string? Search { get; init; }

    /// <summary>Nur Kunden mit dieser Kundenadresse.</summary>
    public Guid? AddressId { get; init; }

    /// <summary>Auch Kunden ohne das Kennzeichen «Aktiv».</summary>
    public bool IncludeInactive { get; init; }

    /// <summary>Auch gesperrte Kunden.</summary>
    public bool IncludeBlocked { get; init; }

    public int? Page { get; init; }

    /// <summary>Zeilen je Seite (Vorgabe 25, höchstens 100).</summary>
    public int? PageSize { get; init; }
}

/// <summary>
/// Maske «Kunde». Die Liste wird auf dem Server gesucht und geblättert. Schreibende Aufrufe
/// liefern den Kunden im Stand nach dem Speichern zurück.
/// </summary>
[Route("api/v1/customer/customers")]
public sealed class CustomersController(ISender sender) : ApiController(sender)
{
    /// <summary>Routennamen sind in der ganzen Anwendung eindeutig, deshalb mit dem Namen der Maske.</summary>
    private const string CustomerByIdRoute = "Customers.GetById";

    /// <summary>Eine Seite der Kunden, sortiert nach Name und Kundennummer. Verlangt das Recht auf die Maske.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<CustomerListItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] CustomerListRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new ListCustomers
            {
                Search = request.Search,
                GroupId = request.GroupId,
                TypeNumber = request.TypeNumber,
                DepartmentId = request.DepartmentId,
                IsActive = request.IsActive,
                IsBlocked = request.IsBlocked,
                Page = request.Page ?? 1,
                PageSize = request.PageSize ?? PagedQuery.DefaultPageSize,
            },
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Kunden für die Auswahl in anderen Masken (Offerte, Auftrag, Rechnung, Lager, Projekt):
    /// eine Seite einer Suche, ohne Angabe nur aktive und nicht gesperrte Kunden. Verlangt nur
    /// eine Anmeldung.
    /// </summary>
    [HttpGet("options")]
    [ProducesResponseType<PagedResult<CustomerOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Options([FromQuery] CustomerOptionRequest request, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(
            new SearchCustomerOptions
            {
                Search = request.Search,
                AddressId = request.AddressId,
                IncludeInactive = request.IncludeInactive,
                IncludeBlocked = request.IncludeBlocked,
                Page = request.Page ?? 1,
                PageSize = request.PageSize ?? PagedQuery.DefaultPageSize,
            },
            cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Ein Kunde für die Anzeige in anderen Masken, auch ein inaktiver, gesperrter oder
    /// gelöschter. Verlangt nur eine Anmeldung.
    /// </summary>
    [HttpGet("options/{id:guid}")]
    [ProducesResponseType<CustomerOptionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Option(Guid id, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetCustomerOption(id), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    /// <summary>
    /// Mehrere Kunden für die Listen anderer Masken in einem Aufruf, auch inaktive, gesperrte und
    /// gelöschte; unbekannte Ids fehlen in der Antwort. Verlangt nur eine Anmeldung.
    /// </summary>
    /// <param name="ids">Die Ids als JSON-Liste, höchstens 200.</param>
    [HttpPost("options/by-ids")]
    [ProducesResponseType<IReadOnlyList<CustomerOptionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> OptionsByIds([FromBody] IReadOnlyList<Guid>? ids, CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new ListCustomerOptionsByIds(ids ?? []), cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : Failure(result);
    }

    [HttpGet("{id:guid}", Name = CustomerByIdRoute)]
    [ProducesResponseType<CustomerDto>(StatusCodes.Status200OK)]
    public Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken) => Current(id, cancellationToken);

    [HttpPost]
    [ProducesResponseType<CustomerDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CustomerInput body, CancellationToken cancellationToken)
    {
        var created = await Sender.Send(new CreateCustomer(body), cancellationToken);
        if (created.IsFailed)
        {
            return Failure(created);
        }

        var current = await Sender.Send(new GetCustomer(created.Value), cancellationToken);
        return current.IsSuccess
            ? CreatedAtRoute(CustomerByIdRoute, new { id = created.Value }, current.Value)
            : Failure(current);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<CustomerDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateCustomerRequest body, CancellationToken cancellationToken)
    {
        var updated = await Sender.Send(new UpdateCustomer(id, body.Version, body.Data ?? new CustomerInput()), cancellationToken);
        return updated.IsSuccess ? await Current(id, cancellationToken) : Failure(updated);
    }

    /// <summary>Löscht den Kunden. Die Zeile bleibt erhalten; bestehende Verweise bleiben lesbar.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] uint version, CancellationToken cancellationToken)
    {
        var deleted = await Sender.Send(new DeleteCustomer(id, version), cancellationToken);
        return deleted.IsSuccess ? NoContent() : Failure(deleted);
    }

    private async Task<IActionResult> Current(Guid id, CancellationToken cancellationToken)
    {
        var current = await Sender.Send(new GetCustomer(id), cancellationToken);
        return current.IsSuccess ? Ok(current.Value) : Failure(current);
    }
}
