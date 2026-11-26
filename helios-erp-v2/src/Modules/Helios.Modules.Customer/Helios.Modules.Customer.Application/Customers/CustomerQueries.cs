using FluentResults;
using Helios.Modules.Customer.Domain.Customers;
using Helios.Modules.Customer.Domain.Groups;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Customer.Application.Customers;

// Abfragen der Maske «Kunde». Andere Masken suchen Kunden über die Abfragen in
// CustomerOptionQueries.cs; diese hier verlangen das Recht auf die Maske.

/// <summary>
/// Sucht Kunden und liefert eine Seite der Treffer, sortiert nach Name und Kundennummer. Das
/// Altsystem lädt alle Kunden der Firma in den Client (<c>usp_CUST_InitGetCustomer</c>, über
/// 37 000 Zeilen); hier sucht und blättert der Server.
/// </summary>
public sealed record ListCustomers : IQuery<PagedResult<CustomerListItemDto>>
{
    /// <summary>Freie Suche über Name, Kundennummer und Adressnummer.</summary>
    public string? Search { get; init; }

    public Guid? GroupId { get; init; }

    /// <summary>Kundentyp als Nummer.</summary>
    public int? TypeNumber { get; init; }

    public Guid? DepartmentId { get; init; }

    /// <summary><c>true</c> nur aktive, <c>false</c> nur inaktive, ohne Angabe alle.</summary>
    public bool? IsActive { get; init; }

    /// <summary><c>true</c> nur gesperrte, <c>false</c> nur nicht gesperrte, ohne Angabe alle.</summary>
    public bool? IsBlocked { get; init; }

    /// <summary>Seite, beginnend bei 1.</summary>
    public int Page { get; init; } = 1;

    /// <summary>Zeilen je Seite; höchstens <see cref="PagedQuery.MaxPageSize"/>.</summary>
    public int PageSize { get; init; } = PagedQuery.DefaultPageSize;
}

public sealed class ListCustomersHandler(
    ICustomerEntryRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListCustomers, PagedResult<CustomerListItemDto>>
{
    public async Task<Result<PagedResult<CustomerListItemDto>>> Handle(ListCustomers query, CancellationToken cancellationToken)
    {
        var permission = CustomerSupport.EnsurePermission(currentUser, CustomerPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        // PagedQuery begrenzt Seite und Seitengrösse auf zulässige Werte.
        var paging = new PagedQuery { Page = query.Page, PageSize = query.PageSize };

        var criteria = new CustomerSearchCriteria
        {
            Text = query.Search,
            GroupId = query.GroupId is { } groupId ? CustomerGroupId.From(groupId) : null,
            TypeNumber = query.TypeNumber,
            DepartmentId = query.DepartmentId,
            IsActive = query.IsActive,
            IsBlocked = query.IsBlocked,
        };

        var found = await repository.SearchAsync(criteria, paging.Skip, paging.Take, cancellationToken);

        return Result.Ok(PagedResult<CustomerListItemDto>.Create(
            found.Items.Select(customer => customer.ToListItemDto()).ToList(),
            paging.Page,
            paging.PageSize,
            found.TotalCount));
    }
}

/// <summary>Ein Kunde mit allen Angaben der Maske.</summary>
public sealed record GetCustomer(Guid Id) : IQuery<CustomerDto>;

public sealed class GetCustomerHandler(
    ICustomerEntryRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<GetCustomer, CustomerDto>
{
    public async Task<Result<CustomerDto>> Handle(GetCustomer query, CancellationToken cancellationToken)
    {
        var permission = CustomerSupport.EnsurePermission(currentUser, CustomerPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var customer = await repository.GetByIdAsync(CustomerEntryId.From(query.Id), cancellationToken);
        return customer is null
            ? Result.Fail<CustomerDto>(CustomerSupport.CustomerNotFound(query.Id))
            : Result.Ok(customer.ToDto());
    }
}
