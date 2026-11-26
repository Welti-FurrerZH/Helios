using FluentResults;
using Helios.Modules.Customer.Domain.Customers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Customer.Application.Customers;

// Lesezugriff für andere Masken und Module (Offerte, Auftrag, Rechnung, Lager, Projekt):
//
//   var page     = await sender.Send(new SearchCustomerOptions { Search = "muster 1042" }, cancellationToken);
//   var next     = await sender.Send(new SearchCustomerOptions { Search = "muster", Page = 2 }, cancellationToken);
//   var ofAddr   = await sender.Send(new SearchCustomerOptions { AddressId = addressId, IncludeInactive = true }, cancellationToken);
//   var customer = await sender.Send(new GetCustomerOption(customerId), cancellationToken);   // auch ein gelöschter
//   var names    = await sender.Send(new ListCustomerOptionsByIds(customerIds), cancellationToken);   // höchstens 200 Ids
//
// Im Altsystem laden die Masken «Auftrag», «Rechnung», «Projekt» und «Kundenlager» die Kunden
// über usp_CUST_GetCustomerList, unabhängig vom Recht auf die Maske «Kunde». Die Abfragen hier
// verlangen deshalb nur eine Anmeldung. Sie liefern nie alle Kunden, sondern eine Seite einer
// Suche: Die Tabelle ist gross (im Altsystem über 37 000 Zeilen).

/// <summary>
/// Sucht Kunden für die Auswahl in anderen Masken, sortiert nach Name und Kundennummer, mit
/// Blättern. Gelöschte Kunden erscheinen nie.
/// </summary>
/// <remarks>
/// Vorgabe wie <c>usp_CUST_GetCustomerList</c>: nur aktive und nicht gesperrte Kunden. Das
/// Altsystem liefert einen gesperrten Kunden zusätzlich, wenn er der bereits gewählte Kunde des
/// Vorgangs ist; dafür dient hier <see cref="GetCustomerOption"/>.
/// </remarks>
public sealed record SearchCustomerOptions : IQuery<PagedResult<CustomerOptionDto>>
{
    /// <summary>
    /// Freie Suche: Jedes Wort muss im Namen vorkommen oder der Kundennummer oder der
    /// Adressnummer entsprechen. Ohne Angabe die ersten Kunden nach dem Namen.
    /// </summary>
    public string? Search { get; init; }

    /// <summary>Nur Kunden mit dieser Kundenadresse (z. B. «ist diese Adresse ein Kunde?»).</summary>
    public Guid? AddressId { get; init; }

    /// <summary>Auch Kunden ohne das Kennzeichen «Aktiv» liefern.</summary>
    public bool IncludeInactive { get; init; }

    /// <summary>Auch gesperrte Kunden liefern («Kunde gesperrt»).</summary>
    public bool IncludeBlocked { get; init; }

    /// <summary>Seite, beginnend bei 1.</summary>
    public int Page { get; init; } = 1;

    /// <summary>Zeilen je Seite; höchstens <see cref="MaxPageSize"/>.</summary>
    public int PageSize { get; init; } = PagedQuery.DefaultPageSize;

    public const int MaxPageSize = 100;
}

public sealed class SearchCustomerOptionsHandler(
    ICustomerEntryRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<SearchCustomerOptions, PagedResult<CustomerOptionDto>>
{
    public async Task<Result<PagedResult<CustomerOptionDto>>> Handle(SearchCustomerOptions query, CancellationToken cancellationToken)
    {
        var signedIn = CustomerSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var paging = new PagedQuery
        {
            Page = query.Page,
            PageSize = query.PageSize < 1 ? PagedQuery.DefaultPageSize : Math.Min(query.PageSize, SearchCustomerOptions.MaxPageSize),
        };

        var criteria = new CustomerSearchCriteria
        {
            Text = query.Search,
            AddressId = query.AddressId,
            IsActive = query.IncludeInactive ? null : true,
            IsBlocked = query.IncludeBlocked ? null : false,
        };

        var found = await repository.SearchAsync(criteria, paging.Skip, paging.Take, cancellationToken);

        return Result.Ok(PagedResult<CustomerOptionDto>.Create(
            found.Items.Select(customer => customer.ToOptionDto()).ToList(),
            paging.Page,
            paging.PageSize,
            found.TotalCount));
    }
}

/// <summary>
/// Ein Kunde anhand seiner Id, auch wenn er inaktiv, gesperrt oder inzwischen gelöscht ist
/// (<see cref="CustomerOptionDto.IsDeleted"/>): Dokumente zeigen ihn weiterhin.
/// </summary>
public sealed record GetCustomerOption(Guid Id) : IQuery<CustomerOptionDto>;

public sealed class GetCustomerOptionHandler(
    ICustomerEntryRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetCustomerOption, CustomerOptionDto>
{
    public async Task<Result<CustomerOptionDto>> Handle(GetCustomerOption query, CancellationToken cancellationToken)
    {
        var signedIn = CustomerSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var customer = await repository.FindIncludingDeletedAsync(CustomerEntryId.From(query.Id), cancellationToken);
        return customer is null
            ? Result.Fail<CustomerOptionDto>(CustomerSupport.CustomerNotFound(query.Id))
            : Result.Ok(customer.ToOptionDto());
    }
}

/// <summary>
/// Mehrere Kunden anhand ihrer Ids in einem einzigen Datenbankzugriff: Andere Module holen damit
/// die Kunden für ihre eigenen Listen gebündelt statt je Zeile (Vertrag 2.1, K-2). Geliefert
/// werden auch inaktive, gesperrte und gelöschte Kunden (<see cref="CustomerOptionDto.IsDeleted"/>).
/// </summary>
/// <remarks>
/// Jeder gefundene Kunde erscheint genau einmal, in der Reihenfolge seines ersten Vorkommens in
/// der Anfrage. Unbekannte Ids (auch die leere Id und Kunden anderer Mandanten) fehlen in der
/// Antwort, ohne Fehler: Was der Aufrufer nicht erhält, gibt es nicht (K-4). Eine leere Liste
/// ergibt eine leere Antwort ohne Datenbankzugriff.
/// </remarks>
/// <param name="Ids">
/// Höchstens <see cref="ListCustomerOptionsByIds.MaxIds"/> Ids, doppelte mitgezählt; grössere
/// Mengen teilt der Aufrufer auf (K-6).
/// </param>
public sealed record ListCustomerOptionsByIds(IReadOnlyList<Guid> Ids) : IQuery<IReadOnlyList<CustomerOptionDto>>
{
    /// <summary>Obergrenze der Ids je Aufruf (Vertrag 2.1, K-6).</summary>
    public const int MaxIds = 200;
}

public sealed class ListCustomerOptionsByIdsHandler(
    ICustomerEntryRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListCustomerOptionsByIds, IReadOnlyList<CustomerOptionDto>>
{
    public async Task<Result<IReadOnlyList<CustomerOptionDto>>> Handle(ListCustomerOptionsByIds query, CancellationToken cancellationToken)
    {
        var signedIn = CustomerSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var ids = query.Ids ?? [];
        if (ids.Count > ListCustomerOptionsByIds.MaxIds)
        {
            return Result.Fail<IReadOnlyList<CustomerOptionDto>>(new ValidationError(
                nameof(ListCustomerOptionsByIds.Ids),
                $"Es sind höchstens {ListCustomerOptionsByIds.MaxIds} Ids je Abfrage erlaubt; grössere Mengen bitte aufteilen.",
                ids.Count));
        }

        // Jede Id einmal, in der Reihenfolge der Anfrage; ohne Ids kein Datenbankzugriff.
        var wanted = ids.Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return Result.Ok<IReadOnlyList<CustomerOptionDto>>([]);
        }

        var found = await repository.ListByIdsIncludingDeletedAsync(
            wanted.Select(CustomerEntryId.From).ToList(),
            cancellationToken);
        var byId = new Dictionary<Guid, CustomerEntry>(found.Count);
        foreach (var customer in found)
        {
            byId.TryAdd(customer.Id.Value, customer);
        }

        IReadOnlyList<CustomerOptionDto> result = wanted
            .Where(byId.ContainsKey)
            .Select(id => byId[id].ToOptionDto())
            .ToList();

        return Result.Ok(result);
    }
}
