using FluentResults;
using Helios.Modules.Address.Domain.Addresses;
using Helios.Modules.Address.Domain.Countries;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Address.Application.Addresses;

// Abfragen der Maske «Adresse». Andere Masken suchen Adressen über die Abfragen in
// AddressOptionQueries.cs; diese hier verlangen das Recht auf die Maske.

/// <summary>
/// Sucht Adressen und liefert eine Seite der Treffer, sortiert nach Name, Vorname und
/// Adressnummer. Das Altsystem lädt alle Adressen der Firma in den Client und filtert dort
/// (<c>usp_ADDR_InitAddress</c>, Dialog «Daten filtern»); hier sucht und blättert der Server.
/// </summary>
public sealed record ListAddresses : IQuery<PagedResult<AddressListItemDto>>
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

    /// <summary>Die Adresse trägt mindestens eine dieser Kategorien.</summary>
    public IReadOnlyList<Guid> CategoryTermIds { get; init; } = [];

    /// <summary>Die Adresse trägt keine dieser Kategorien («Kategorie ausgeschlossen»).</summary>
    public IReadOnlyList<Guid> ExcludedCategoryTermIds { get; init; } = [];

    /// <summary>Die Adresse trägt mindestens eine dieser Branchen.</summary>
    public IReadOnlyList<Guid> LineOfBusinessTermIds { get; init; } = [];

    /// <summary>Die Adresse trägt keine dieser Branchen («Branche ausgeschlossen»).</summary>
    public IReadOnlyList<Guid> ExcludedLineOfBusinessTermIds { get; init; } = [];

    /// <summary><c>true</c> nur aktive, <c>false</c> nur inaktive, ohne Angabe alle.</summary>
    public bool? IsActive { get; init; }

    /// <summary><c>true</c> nur Geschäftsadressen, <c>false</c> nur private, ohne Angabe alle.</summary>
    public bool? IsBusiness { get; init; }

    /// <summary>Seite, beginnend bei 1.</summary>
    public int Page { get; init; } = 1;

    /// <summary>Zeilen je Seite; höchstens <see cref="PagedQuery.MaxPageSize"/>.</summary>
    public int PageSize { get; init; } = PagedQuery.DefaultPageSize;
}

public sealed class ListAddressesHandler(
    IAddressEntryRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListAddresses, PagedResult<AddressListItemDto>>
{
    public async Task<Result<PagedResult<AddressListItemDto>>> Handle(ListAddresses query, CancellationToken cancellationToken)
    {
        var permission = AddressSupport.EnsurePermission(currentUser, AddressPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        // PagedQuery begrenzt Seite und Seitengrösse auf zulässige Werte.
        var paging = new PagedQuery { Page = query.Page, PageSize = query.PageSize };

        var criteria = new AddressSearchCriteria
        {
            Text = query.Search,
            Number = query.Number,
            Name = query.Name,
            FirstName = query.FirstName,
            Street = query.Street,
            Zip = query.Zip,
            City = query.City,
            Phone = query.Phone,
            Email = query.Email,
            DepartmentId = query.DepartmentId,
            ResponsibleUserId = query.ResponsibleUserId,
            CountryId = query.CountryId is { } countryId ? CountryId.From(countryId) : null,
            AnyCategoryTermIds = query.CategoryTermIds ?? [],
            NoCategoryTermIds = query.ExcludedCategoryTermIds ?? [],
            AnyLineOfBusinessTermIds = query.LineOfBusinessTermIds ?? [],
            NoLineOfBusinessTermIds = query.ExcludedLineOfBusinessTermIds ?? [],
            IsActive = query.IsActive,
            IsBusiness = query.IsBusiness,
        };

        var found = await repository.SearchAsync(criteria, paging.Skip, paging.Take, cancellationToken);

        return Result.Ok(PagedResult<AddressListItemDto>.Create(
            found.Items.Select(address => address.ToListItemDto()).ToList(),
            paging.Page,
            paging.PageSize,
            found.TotalCount));
    }
}

/// <summary>Eine Adresse mit ihren Kontaktpersonen.</summary>
public sealed record GetAddress(Guid Id) : IQuery<AddressDto>;

public sealed class GetAddressHandler(
    IAddressEntryRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetAddress, AddressDto>
{
    public async Task<Result<AddressDto>> Handle(GetAddress query, CancellationToken cancellationToken)
    {
        var permission = AddressSupport.EnsurePermission(currentUser, AddressPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var address = await repository.GetByIdAsync(AddressEntryId.From(query.Id), cancellationToken);
        return address is null
            ? Result.Fail<AddressDto>(AddressSupport.AddressNotFound(query.Id))
            : Result.Ok(address.ToDto());
    }
}
