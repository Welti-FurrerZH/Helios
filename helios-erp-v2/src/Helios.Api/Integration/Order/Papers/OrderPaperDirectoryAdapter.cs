using FluentResults;
using Helios.Modules.Address.Application.Addresses;
using Helios.Modules.Address.Application.Countries;
using Helios.Modules.Employee.Application.AgencyEmployees;
using Helios.Modules.Employee.Application.AgencyVehicles;
using Helios.Modules.Employee.Application.Employees;
using Helios.Modules.Employee.Application.Functions;
using Helios.Modules.Employee.Application.Vehicles;
using Helios.Modules.Order.Application.Papers;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.SystemAdmin.Application.Types;
using Helios.Modules.SystemAdmin.Application.Users;
using MediatR;

namespace Helios.Api.Integration.Order.Papers;

/// <summary>
/// Adapter des Ports <see cref="IOrderPaperDirectory"/> (Auftrag → Adressen, Systemverwaltung,
/// Mitarbeiter; Geschäftskern-Vertrag M-4): Adressen über <see cref="ListAddressOptionsByIds"/>
/// (je 200 Ids, K-6), Länder über <see cref="ListCountryOptions"/>, Benutzer über
/// <see cref="ListUserContactsByIds"/> (je 200 Ids), Typen über <see cref="ListTypeValues"/>,
/// Ressourcen über die Auswahllisten des Moduls Mitarbeiter (auch inaktive), Funktionen über
/// <see cref="ListResourceFunctionOptions"/>. Fehler gehen unverändert zurück; keine Fachregel.
/// </summary>
internal sealed class OrderPaperDirectoryAdapter(ISender sender) : IOrderPaperDirectory
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<OrderPaperAddress>>> GetAddressesAsync(IReadOnlyCollection<Guid> addressIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(addressIds);
        var result = new List<OrderPaperAddress>();
        foreach (var chunk in addressIds.Where(id => id != Guid.Empty).Distinct().Chunk(ListAddressOptionsByIds.MaxIds))
        {
            var found = await sender.Send(new ListAddressOptionsByIds(chunk), cancellationToken);
            if (found.IsFailed)
            {
                return Result.Fail<IReadOnlyList<OrderPaperAddress>>(found.Errors);
            }

            result.AddRange(found.Value.Select(address => new OrderPaperAddress(
                address.Id,
                address.Title,
                address.Name,
                address.FirstName,
                address.AddressLine1,
                address.AddressLine2,
                address.StreetAndNumber,
                address.PostBox,
                address.Zip,
                address.City,
                address.CountryId,
                address.Phone,
                address.Mobile,
                address.Email,
                address.Contacts
                    .Select(contact => new OrderPaperContact(contact.Id, contact.DisplayName, contact.Phone, contact.Mobile, contact.Email))
                    .ToList())));
        }

        return Result.Ok<IReadOnlyList<OrderPaperAddress>>(result);
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<OrderPaperCountry>>> GetCountriesAsync(IReadOnlyCollection<Guid> countryIds, string language, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(countryIds);
        if (countryIds.Count == 0)
        {
            return Result.Ok<IReadOnlyList<OrderPaperCountry>>([]);
        }

        var countries = await sender.Send(new ListCountryOptions(language, IncludeDeleted: true), cancellationToken);
        if (countries.IsFailed)
        {
            return Result.Fail<IReadOnlyList<OrderPaperCountry>>(countries.Errors);
        }

        var wanted = countryIds.ToHashSet();
        IReadOnlyList<OrderPaperCountry> result = countries.Value
            .Where(country => wanted.Contains(country.Id))
            .Select(country => new OrderPaperCountry(country.Id, country.IsoAlpha2, country.Name))
            .ToList();
        return Result.Ok(result);
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<OrderPaperPerson>>> GetUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var result = new List<OrderPaperPerson>();
        foreach (var chunk in userIds.Where(id => id != Guid.Empty).Distinct().Chunk(ListUserContactsByIds.MaxIds))
        {
            var users = await sender.Send(new ListUserContactsByIds(chunk), cancellationToken);
            if (users.IsFailed)
            {
                return Result.Fail<IReadOnlyList<OrderPaperPerson>>(users.Errors);
            }

            result.AddRange(users.Value.Select(user => new OrderPaperPerson(user.Id, user.DisplayName, user.Phone, user.Email)));
        }

        return Result.Ok<IReadOnlyList<OrderPaperPerson>>(result);
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyDictionary<int, string>>> GetTypeTextsAsync(int groupKey, string language, CancellationToken cancellationToken)
    {
        var values = await sender.Send(new ListTypeValues(groupKey, language, TypeValueOrder.Number, IncludeDeleted: true), cancellationToken);
        if (values.IsFailed)
        {
            return Result.Fail<IReadOnlyDictionary<int, string>>(values.Errors);
        }

        // Ein nicht gelöschter Wert geht einem gelöschten mit derselben Nummer vor.
        var texts = new Dictionary<int, string>();
        foreach (var value in values.Value.OrderBy(value => value.IsDeleted))
        {
            texts.TryAdd(value.Number, value.Name);
        }

        return Result.Ok<IReadOnlyDictionary<int, string>>(texts);
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<OrderPaperResource>>> GetResourcesAsync(IReadOnlyCollection<OrderPaperResourceKey> resources, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resources);
        var result = new List<OrderPaperResource>();
        foreach (var kind in resources.Select(resource => resource.Kind).Distinct())
        {
            var wanted = resources.Where(resource => resource.Kind == kind).Select(resource => resource.Id).ToHashSet();
            var names = await NamesOfKindAsync(kind, cancellationToken);
            if (names.IsFailed)
            {
                return Result.Fail<IReadOnlyList<OrderPaperResource>>(names.Errors);
            }

            result.AddRange(names.Value
                .Where(entry => wanted.Contains(entry.Id))
                .Select(entry => new OrderPaperResource(kind, entry.Id, entry.Name)));
        }

        return Result.Ok<IReadOnlyList<OrderPaperResource>>(result);
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyDictionary<Guid, string>>> GetFunctionNamesAsync(IReadOnlyCollection<Guid> functionIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(functionIds);
        if (functionIds.Count == 0)
        {
            return Result.Ok<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());
        }

        var functions = await sender.Send(new ListResourceFunctionOptions(IncludeInactive: true), cancellationToken);
        if (functions.IsFailed)
        {
            return Result.Fail<IReadOnlyDictionary<Guid, string>>(functions.Errors);
        }

        var wanted = functionIds.ToHashSet();
        var names = new Dictionary<Guid, string>();
        foreach (var function in functions.Value.Where(function => wanted.Contains(function.Id)))
        {
            names.TryAdd(function.Id, function.Name);
        }

        return Result.Ok<IReadOnlyDictionary<Guid, string>>(names);
    }

    /// <summary>Die Namen aller Ressourcen einer Art (auch inaktiver), wie die Auswahllisten sie zeigen.</summary>
    private async Task<Result<IReadOnlyList<(Guid Id, string Name)>>> NamesOfKindAsync(int kind, CancellationToken cancellationToken)
    {
        switch (kind)
        {
            case OrderResourceKinds.Employee:
            {
                var found = await sender.Send(new ListStaffMemberOptions(IncludeInactive: true), cancellationToken);
                return found.IsFailed
                    ? Result.Fail<IReadOnlyList<(Guid, string)>>(found.Errors)
                    : Result.Ok<IReadOnlyList<(Guid, string)>>(found.Value.Select(member => (member.Id, member.DisplayName)).ToList());
            }

            case OrderResourceKinds.Vehicle:
            {
                var found = await sender.Send(new ListVehicleOptions(IncludeInactive: true), cancellationToken);
                return found.IsFailed
                    ? Result.Fail<IReadOnlyList<(Guid, string)>>(found.Errors)
                    : Result.Ok<IReadOnlyList<(Guid, string)>>(found.Value.Select(vehicle => (vehicle.Id, vehicle.DisplayName)).ToList());
            }

            case OrderResourceKinds.AgencyEmployee:
            {
                var found = await sender.Send(new ListAgencyEmployeeOptions(IncludeInactive: true), cancellationToken);
                return found.IsFailed
                    ? Result.Fail<IReadOnlyList<(Guid, string)>>(found.Errors)
                    : Result.Ok<IReadOnlyList<(Guid, string)>>(found.Value
                        .Select(employee => (employee.Id, string.IsNullOrWhiteSpace(employee.AgencyName) ? employee.Name : $"{employee.Name} ({employee.AgencyName})"))
                        .ToList());
            }

            case OrderResourceKinds.AgencyVehicle:
            {
                var found = await sender.Send(new ListAgencyVehicleOptions(IncludeInactive: true), cancellationToken);
                return found.IsFailed
                    ? Result.Fail<IReadOnlyList<(Guid, string)>>(found.Errors)
                    : Result.Ok<IReadOnlyList<(Guid, string)>>(found.Value.Select(vehicle => (vehicle.Id, vehicle.DisplayName)).ToList());
            }

            default:
                return Result.Ok<IReadOnlyList<(Guid, string)>>([]);
        }
    }
}
