using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common.Ports;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;

/// <summary>Adresssuche (WR-P27; Original <c>GetAddress</c>, <c>AD:71-143</c>): immer nur der Lagerkunde des Kontos.</summary>
public sealed class SearchPortalAddressesHandler(IPortalAccessGuard guard, IPortalAddressReadStore store, IPortalCountryDirectory countries)
    : IQueryHandler<SearchPortalAddresses, PagedResult<PortalAddressDto>>
{
    public async Task<Result<PagedResult<PortalAddressDto>>> Handle(SearchPortalAddresses request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = guard.Require(PortalFunctions.AddressesRead);
        if (principal.IsFailed)
        {
            return principal.ToResult<PagedResult<PortalAddressDto>>();
        }

        var size = Math.Clamp(request.PageSize, 1, PortalCatalogLimits.MaxPageSize);
        var page = Math.Clamp(request.Page, 1, PortalCatalogLimits.MaxPage);
        var filter = new PortalAddressFilter(
            PortalItemViews.Text(request.Name),
            PortalItemViews.Text(request.Street),
            PortalItemViews.Text(request.Zip),
            PortalItemViews.Text(request.City));
        var found = await store.SearchAsync(principal.Value.WmsClientId, filter, (page - 1) * size, size, cancellationToken).ConfigureAwait(false);
        var lookup = found.Items.Count == 0
            ? null
            : await PortalCountryLookup.LoadAsync(countries, principal.Value.Language, cancellationToken).ConfigureAwait(false);
        return Result.Ok(PagedResult<PortalAddressDto>.Create(
            [.. found.Items.Select(address => PortalAddresses.ToDto(address, lookup))],
            page,
            size,
            found.TotalCount));
    }
}

/// <summary>Eine Adresse; fremd oder unbekannt: 404 (WR-P23).</summary>
public sealed class GetPortalAddressHandler(IPortalAccessGuard guard, IPortalAddressReadStore store, IPortalCountryDirectory countries)
    : IQueryHandler<GetPortalAddress, PortalAddressDto>
{
    public async Task<Result<PortalAddressDto>> Handle(GetPortalAddress request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = guard.Require(PortalFunctions.AddressesRead);
        if (principal.IsFailed)
        {
            return principal.ToResult<PortalAddressDto>();
        }

        var address = await store.FindAsync(principal.Value.WmsClientId, request.Id, cancellationToken).ConfigureAwait(false);
        if (address is null)
        {
            return Result.Fail<PortalAddressDto>(PortalErrors.NotFound("Adresse", request.Id));
        }

        var lookup = await PortalCountryLookup.LoadAsync(countries, principal.Value.Language, cancellationToken).ConfigureAwait(false);
        return Result.Ok(PortalAddresses.ToDto(address, lookup));
    }
}

/// <summary>
/// Neue Adresse (WR-P25, WR-P26; Original <c>EditAddress</c>, <c>AD:25-69</c>): aktiv (WF-P15), fortlaufende Nummer je Lagerkunde,
/// ohne Land die Schweiz; ein unbekanntes Land wird abgelehnt (das Original sucht den Text per <c>LIKE</c>).
/// </summary>
public sealed class CreatePortalAddressHandler(IPortalAccessGuard guard, IPortalAddressRepository addresses, IPortalCountryDirectory countries)
    : ICommandHandler<CreatePortalAddress, Guid>
{
    public async Task<Result<Guid>> Handle(CreatePortalAddress request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = guard.Require(PortalFunctions.AddressesEdit);
        if (principal.IsFailed)
        {
            return principal.ToResult<Guid>();
        }

        var data = await PortalAddresses.PrepareAsync(request.Data, countries, principal.Value.Language, cancellationToken).ConfigureAwait(false);
        if (data.IsFailed)
        {
            return data.ToResult<Guid>();
        }

        try
        {
            var clientId = principal.Value.WmsClientId;
            var number = await addresses.NextNumberAsync(clientId, cancellationToken).ConfigureAwait(false);
            var address = PortalAddress.Create(clientId, number, data.Value);
            addresses.Add(address);
            return Result.Ok(address.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

/// <summary>
/// Adresse ändern (WR-P25; WR-P23: fremde Id 404, im Original ohne Prüfung, <c>usp_WEBAPI_ADDR_SaveAddress.sql:158</c>, S9). Eine
/// inaktive Adresse (im Altsystem gelöscht, Übernahme WP6) gilt wie in Suche und Einzelansicht als unbekannt.
/// </summary>
public sealed class UpdatePortalAddressHandler(IPortalAccessGuard guard, IPortalAddressRepository addresses, IPortalCountryDirectory countries)
    : ICommandHandler<UpdatePortalAddress>
{
    public async Task<Result> Handle(UpdatePortalAddress request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = guard.Require(PortalFunctions.AddressesEdit);
        if (principal.IsFailed)
        {
            return principal.ToResult();
        }

        var address = await addresses.GetAsync(principal.Value.WmsClientId, PortalAddressId.From(request.Id), cancellationToken).ConfigureAwait(false);
        if (address is null || address.WmsClientId != principal.Value.WmsClientId || !address.IsActive)
        {
            return Result.Fail(PortalErrors.NotFound("Adresse", request.Id));
        }

        if (address.Version != request.Version)
        {
            return Result.Fail(PortalErrors.VersionConflict());
        }

        var data = await PortalAddresses.PrepareAsync(request.Data, countries, principal.Value.Language, cancellationToken).ConfigureAwait(false);
        if (data.IsFailed)
        {
            return data.ToResult();
        }

        try
        {
            address.Update(data.Value);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

/// <summary>Länderliste in der Sprache des Kontos (für Adressen und Hersteller); verlangt nur die Anmeldung.</summary>
public sealed class ListPortalCountriesHandler(IPortalAccessGuard guard, IPortalCountryDirectory countries)
    : IQueryHandler<ListPortalCountries, IReadOnlyList<PortalCountryDto>>
{
    public async Task<Result<IReadOnlyList<PortalCountryDto>>> Handle(ListPortalCountries request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = guard.RequireSignedIn();
        if (principal.IsFailed)
        {
            return principal.ToResult<IReadOnlyList<PortalCountryDto>>();
        }

        var lookup = await PortalCountryLookup.LoadAsync(countries, principal.Value.Language, cancellationToken).ConfigureAwait(false);
        return Result.Ok<IReadOnlyList<PortalCountryDto>>([.. lookup.Countries
            .Select(country => new PortalCountryDto(country.Id, country.IsoAlpha2, country.Name))
            .OrderBy(country => country.Name, StringComparer.CurrentCultureIgnoreCase)]);
    }
}

/// <summary>Gemeinsames der Adressen: Abbildung und Vorbereitung der Felder.</summary>
internal static class PortalAddresses
{
    public static PortalAddressDto ToDto(PortalAddress address, PortalCountryLookup? countries) =>
        new(address.Id.Value, address.Version, address.Number, address.Data, countries?.Name(address.CountryId) ?? string.Empty, address.IsActive);

    /// <summary>Land prüfen und ohne Angabe die Schweiz setzen (WR-P25); die übrigen Felder prüft die Domäne nach.</summary>
    public static async Task<Result<PortalAddressData>> PrepareAsync(
        PortalAddressData data,
        IPortalCountryDirectory countries,
        string language,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(data);
        var lookup = await PortalCountryLookup.LoadAsync(countries, language, cancellationToken).ConfigureAwait(false);
        var country = lookup.Resolve(data.CountryId, "data.countryId");
        return country.IsFailed ? country.ToResult<PortalAddressData>() : Result.Ok(data with { CountryId = country.Value });
    }
}
