using Helios.Modules.Address.Application.Addresses;
using Helios.Modules.Customer.Application.Customers;
using Helios.Modules.Project.Application.DossierIntegration;
using Helios.Modules.SystemAdmin.Application.Companies;
using Helios.Modules.SystemAdmin.Application.Departments;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Shared.Application.Errors;
using MediatR;

namespace Helios.Api.Integration.Warehouse.Core;

/// <summary>
/// <see cref="IWarehouseNames"/> (Gesamtplan 3.1): Kunde, Adresse, Dossier und Systemverwaltung über
/// ihre Abfragen, je Abfrage höchstens 200 Ids.
/// </summary>
internal sealed class WarehouseNamesAdapter(ISender sender) : IWarehouseNames
{
    public bool IsAvailable => true;

    public async Task<IReadOnlyList<WarehouseCustomer>> GetCustomersAsync(IReadOnlyCollection<Guid> customerIds, CancellationToken cancellationToken)
    {
        var result = new List<WarehouseCustomer>();
        foreach (var chunk in WarehouseIntegrationIds.Chunks(customerIds))
        {
            var customers = await sender.Send(new ListCustomerOptionsByIds(chunk), cancellationToken);
            if (customers.IsFailed)
            {
                throw WarehouseIntegrationFailure.Of(nameof(ListCustomerOptionsByIds), customers);
            }

            result.AddRange(customers.Value.Select(customer => new WarehouseCustomer(
                customer.Id,
                customer.Number,
                customer.Name,
                customer.AddressId,
                customer.IsActive,
                customer.IsDeleted)));
        }

        return result;
    }

    public async Task<IReadOnlyList<WarehouseAddress>> GetAddressesAsync(IReadOnlyCollection<Guid> addressIds, CancellationToken cancellationToken)
    {
        var result = new List<WarehouseAddress>();
        foreach (var chunk in WarehouseIntegrationIds.Chunks(addressIds))
        {
            var addresses = await sender.Send(new ListAddressOptionsByIds(chunk), cancellationToken);
            if (addresses.IsFailed)
            {
                throw WarehouseIntegrationFailure.Of(nameof(ListAddressOptionsByIds), addresses);
            }

            result.AddRange(addresses.Value.Select(address => new WarehouseAddress(address.Id, Line(address), address.Language)));
        }

        return result;
    }

    public async Task<IReadOnlyList<WarehouseDossier>> GetDossiersAsync(IReadOnlyCollection<Guid> dossierIds, CancellationToken cancellationToken)
    {
        var result = new List<WarehouseDossier>();
        foreach (var chunk in WarehouseIntegrationIds.Chunks(dossierIds))
        {
            var dossiers = await sender.Send(new GetDossierSummaries(chunk), cancellationToken);
            if (dossiers.IsFailed)
            {
                throw WarehouseIntegrationFailure.Of(nameof(GetDossierSummaries), dossiers);
            }

            result.AddRange(dossiers.Value.Select(dossier => new WarehouseDossier(
                dossier.Id,
                dossier.Number,
                dossier.Name1,
                dossier.DepartmentId,
                dossier.BranchId,
                dossier.CustomerId,
                dossier.Responsibles.ResponsibleUserId,
                dossier.IsActive,
                dossier.IsOpen,
                dossier.IsLocked,
                dossier.IsDeleted,
                dossier.ClosingDate)));
        }

        return result;
    }

    public async Task<Guid?> GetUserDepartmentIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty)
        {
            return null;
        }

        var user = await sender.Send(new GetUserOption(userId), cancellationToken);
        if (user.IsSuccess)
        {
            return user.Value.DepartmentId is { } departmentId && departmentId != Guid.Empty ? departmentId : null;
        }

        // Systembenutzer und unbekannte Benutzer haben keinen Bereich.
        return user.HasError<NotFoundError>()
            ? null
            : throw WarehouseIntegrationFailure.Of(nameof(GetUserOption), user);
    }

    public async Task<IReadOnlyList<WarehouseUserName>> GetUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        var result = new List<WarehouseUserName>();
        foreach (var chunk in WarehouseIntegrationIds.Chunks(userIds))
        {
            var users = await sender.Send(new ListUserOptionsByIds(chunk), cancellationToken);
            if (users.IsFailed)
            {
                throw WarehouseIntegrationFailure.Of(nameof(ListUserOptionsByIds), users);
            }

            var flags = await sender.Send(new ListUserInvoiceFlagsByIds(chunk), cancellationToken);
            if (flags.IsFailed)
            {
                throw WarehouseIntegrationFailure.Of(nameof(ListUserInvoiceFlagsByIds), flags);
            }

            var abacus = flags.Value
                .GroupBy(flag => flag.UserId)
                .ToDictionary(group => group.Key, group => group.First().AbacusNumber);
            result.AddRange(users.Value.Select(user => new WarehouseUserName(
                user.Id,
                user.DisplayName,
                user.Initials,
                user.DepartmentId,
                abacus.GetValueOrDefault(user.Id))));
        }

        return result;
    }

    public async Task<IReadOnlyList<WarehouseDepartment>> GetDepartmentsAsync(CancellationToken cancellationToken)
    {
        var departments = await sender.Send(new ListDepartmentOptions(IncludeDeleted: true), cancellationToken);
        if (departments.IsFailed)
        {
            throw WarehouseIntegrationFailure.Of(nameof(ListDepartmentOptions), departments);
        }

        // Auch gelöschte Bereiche und Sparten: alte Lagerhäuser und Buchungen verweisen auf sie.
        return [.. departments.Value.Select(department => new WarehouseDepartment(
            department.Id,
            department.LegacyId,
            department.Number,
            department.Name,
            department.IsDeleted,
            [.. department.Branches.Select(branch => new WarehouseBranch(branch.Id, branch.LegacyId, branch.Number, branch.Name))]))];
    }

    // «Name Vorname Strasse Nr PLZ Ort» (Entwurf «Kundenlager» 8.3), leere Teile ausgelassen.
    internal static string Line(AddressOptionDto address) =>
        string.Join(
            ' ',
            new[] { address.Name, address.FirstName, address.StreetAndNumber, address.Zip, address.City }
                .Select(part => (part ?? string.Empty).Trim())
                .Where(part => part.Length > 0));
}
