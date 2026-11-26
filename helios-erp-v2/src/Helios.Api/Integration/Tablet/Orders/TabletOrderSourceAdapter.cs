using System.Globalization;
using FluentResults;
using Helios.Modules.Address.Application.Addresses;
using Helios.Modules.Address.Application.Countries;
using Helios.Modules.Customer.Application.Customers;
using Helios.Modules.Employee.Application.Integration.Tablet;
using Helios.Modules.Item.Application.Integration.Tablet;
using Helios.Modules.Order.Application.Integration.Tablet;
using Helios.Modules.Project.Application.DossierIntegration;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Modules.Tablet.Application.Common.Ports;
using Helios.Modules.Tablet.Domain.Returns;
using MediatR;

namespace Helios.Api.Integration.Tablet.Orders;

/// <summary>
/// Adapter des Ports <see cref="ITabletOrderSource"/> (Tablet → Auftrag, Lesen; Entwurf XOR 6.1): die
/// Zulieferungen des Auftrags (<see cref="ListTabletMarkedTasks"/>, <see cref="GetTabletTaskExports"/>,
/// <see cref="FindTabletTask"/>, <see cref="ListTabletAutoCloseTasks"/>) und die Namen dazu, gebündelt
/// über die gebauten Abfragen von Dossier, Kunde, Adresse, Systemverwaltung, Artikel und Mitarbeiter
/// (je Aufruf höchstens 200 Ids). Fehler kommen unverändert zurück.
/// </summary>
/// <remarks>
/// Keine Fachregel: Der Adapter stellt nur zusammen. Die Auswahl nach XR-01 trifft der Auftrag; ob das
/// Dossier aktiv ist, meldet <see cref="TabletTaskSource.IsDossierActive"/>, der Aufrufer entscheidet.
/// Den Bedarf im Auftragstext bildet <see cref="TabletDemandText"/> wie das Original. Namen und
/// Telefonnummern werden nie protokolliert.
/// </remarks>
internal sealed class TabletOrderSourceAdapter(ISender sender) : ITabletOrderSource
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<Guid>>> ListMarkedTaskIdsAsync(CancellationToken cancellationToken) =>
        await sender.Send(new ListTabletMarkedTasks(), cancellationToken);

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<Guid>>> ListAutoCloseTaskIdsAsync(DateOnly upTo, CancellationToken cancellationToken) =>
        await sender.Send(new ListTabletAutoCloseTasks(upTo), cancellationToken);

    /// <inheritdoc />
    public async Task<Result<TabletTaskState?>> FindTaskAsync(int orderNumber, int taskNumber, CancellationToken cancellationToken)
    {
        var found = await sender.Send(new FindTabletTask(orderNumber, taskNumber), cancellationToken);
        if (found.IsFailed)
        {
            return Result.Fail<TabletTaskState?>(found.Errors);
        }

        if (found.Value is not { } task)
        {
            return Result.Ok<TabletTaskState?>(null);
        }

        var customerName = string.Empty;
        if (task.CustomerId is { } customerId)
        {
            var customers = await sender.Send(new ListCustomerOptionsByIds([customerId]), cancellationToken);
            if (customers.IsFailed)
            {
                return Result.Fail<TabletTaskState?>(customers.Errors);
            }

            customerName = customers.Value.FirstOrDefault(customer => customer.Id == customerId)?.Name ?? string.Empty;
        }

        return Result.Ok<TabletTaskState?>(new TabletTaskState(
            task.TaskId,
            task.OrderNumber,
            task.TaskNumber,
            task.DateFrom,
            task.DateTo,
            task.TransferStatus,
            customerName,
            task.Assignments
                .Select(row => new TabletStateAssignment(row.AssignmentId, row.LegacyId, row.ResourceKind, row.ResourceId, row.FunctionId, row.DateFrom, row.DateTo))
                .ToList(),
            task.Positions.Select(row => new TabletStatePosition(row.PositionId, row.ItemId, row.DeliveredQuantity)).ToList(),
            task.ReportRows
                .Select(row => new TabletStateReportRow(row.RowId, row.AssignmentId, row.ResourceKind, row.ResourceId, row.Origin, row.IsLocked))
                .ToList()));
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<TabletTaskSource>>> GetTasksAsync(IReadOnlyList<Guid> taskIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(taskIds);
        var exports = new List<TabletTaskExportDto>();
        foreach (var chunk in TabletIntegrationSupport.Chunks(taskIds))
        {
            var page = await sender.Send(new GetTabletTaskExports(chunk), cancellationToken);
            if (page.IsFailed)
            {
                return Result.Fail<IReadOnlyList<TabletTaskSource>>(page.Errors);
            }

            exports.AddRange(page.Value);
        }

        if (exports.Count == 0)
        {
            return Result.Ok<IReadOnlyList<TabletTaskSource>>([]);
        }

        var names = await TabletTaskNames.LoadAsync(sender, exports, cancellationToken);
        if (names.IsFailed)
        {
            return Result.Fail<IReadOnlyList<TabletTaskSource>>(names.Errors);
        }

        IReadOnlyList<TabletTaskSource> result = exports.Select(names.Value.ToSource).ToList();
        return Result.Ok(result);
    }
}

/// <summary>
/// Die Namen und Nummern zu den Etappen einer Abfrage, je Art in einem gebündelten Aufruf gelesen
/// (Vertrag K-2, K-6), und die Abbildung auf <see cref="TabletTaskSource"/>.
/// </summary>
internal sealed class TabletTaskNames
{
    private TabletTaskNames()
    {
    }

    private Dictionary<Guid, DossierSummaryDto> Dossiers { get; } = [];
    private Dictionary<Guid, CustomerOptionDto> Customers { get; } = [];
    private Dictionary<Guid, AddressOptionDto> Addresses { get; } = [];
    private Dictionary<Guid, UserContactDto> Users { get; } = [];
    private Dictionary<Guid, TabletItemDto> Items { get; } = [];
    private Dictionary<Guid, string> Countries { get; } = [];
    private Dictionary<Guid, TabletFunctionDto> Functions { get; } = [];
    private Dictionary<(int Kind, Guid Id), TabletEmployeeDto> Employees { get; } = [];
    private Dictionary<(int Kind, Guid Id), TabletVehicleDto> Vehicles { get; } = [];
    private IReadOnlyDictionary<Guid, int> Departments { get; set; } = new Dictionary<Guid, int>();
    private IReadOnlyDictionary<int, string> Units { get; set; } = new Dictionary<int, string>();

    /// <summary>Liest alles, was die Etappen nennen.</summary>
    public static async Task<Result<TabletTaskNames>> LoadAsync(ISender sender, IReadOnlyList<TabletTaskExportDto> exports, CancellationToken cancellationToken)
    {
        var names = new TabletTaskNames();
        var steps = new List<Func<Task<Result>>>
        {
            () => names.LoadDossiersAsync(sender, exports, cancellationToken),
            () => names.LoadCustomersAsync(sender, exports, cancellationToken),
            () => names.LoadAddressesAsync(sender, exports, cancellationToken),
            () => names.LoadUsersAsync(sender, exports, cancellationToken),
            () => names.LoadItemsAsync(sender, exports, cancellationToken),
            () => names.LoadCountriesAsync(sender, exports, cancellationToken),
            () => names.LoadResourcesAsync(sender, exports, cancellationToken),
            async () =>
            {
                var departments = await TabletIntegrationSupport.DepartmentNumbersAsync(sender, cancellationToken);
                if (departments.IsSuccess)
                {
                    names.Departments = departments.Value;
                }

                return departments.ToResult();
            },
            async () =>
            {
                var units = await TabletIntegrationSupport.TypeTextsAsync(sender, TabletIntegrationSupport.UnitTypeGroup, cancellationToken);
                if (units.IsSuccess)
                {
                    names.Units = units.Value;
                }

                return units.ToResult();
            },
        };

        foreach (var step in steps)
        {
            var result = await step();
            if (result.IsFailed)
            {
                return Result.Fail<TabletTaskNames>(result.Errors);
            }
        }

        return Result.Ok(names);
    }

    /// <summary>Die Etappe mit ihren Namen als Datensatz des Ports.</summary>
    public TabletTaskSource ToSource(TabletTaskExportDto task)
    {
        var dossier = task.DossierId is { } dossierId && Dossiers.TryGetValue(dossierId, out var summary) ? summary : null;
        var address = task.CustomerAddressId is { } addressId && Addresses.TryGetValue(addressId, out var entry) ? entry : null;
        var debtor = (task.SourceOrderCustomerId ?? task.CustomerId) is { } customerId && Customers.TryGetValue(customerId, out var customer)
            ? customer.Number.ToString(CultureInfo.InvariantCulture)
            : string.Empty;

        return new TabletTaskSource(
            task.TaskId,
            task.OrderId,
            task.OrderNumber,
            task.TaskNumber,
            task.TaskStatus,
            task.TransferStatus,
            task.ShowInScheduling,
            task.Assignments.Count,
            task.DossierId is null || dossier is { IsActive: true },
            task.IsOpportunitySlip,
            task.DateFrom,
            task.DateTo,
            task.DepotTimeFrom,
            task.DepotTimeTo,
            task.CustomerTimeFrom,
            task.BreakHours,
            TabletIntegrationSupport.NumberOf(Departments, task.SchedulingDepartmentId),
            dossier is null ? string.Empty : DossierNumber.Format(dossier.Number),
            address is null ? TabletCustomerSource.None : new TabletCustomerSource(address.Name, address.FirstName, debtor),
            Person(task.ResponsibleUserId),
            Person(task.ExternalUserId),
            new TabletPersonSource(task.Contact, task.ContactPhone),
            task.ContactEmail,
            task.CustomerReference,
            task.Volume,
            task.DispoRemarks,
            task.AuxiliaryMaterial,
            task.Instructions,
            task.HeavyItems,
            task.Assembly,
            task.Packing,
            TabletDemandText.Vehicles(task.Positions, Items),
            TabletDemandText.Staff(task.Positions, Items, Functions),
            task.Addresses
                .Select(row => new TabletTaskAddressSource(
                    row.SortOrder,
                    row.Kind,
                    row.Company,
                    row.Name,
                    row.FirstName,
                    row.Street,
                    row.AddressLine2,
                    row.Zip,
                    row.City,
                    row.CountryId is { } countryId && Countries.TryGetValue(countryId, out var code) ? code : string.Empty,
                    row.Floor,
                    row.Distance,
                    row.Remarks,
                    row.Phone1))
                .ToList(),
            task.Assignments.Select(ToAssignment).ToList(),
            task.Positions
                .Where(position => position.GroupTypeNumber is TabletItemAccess.SalesGroupType or TabletItemAccess.RentGroupType)
                .Select(position => new TabletTaskPositionSource(
                    position.PositionId,
                    position.ItemId,
                    Items.TryGetValue(position.ItemId, out var item) ? item.LegacyId : null,
                    position.ItemNumber,
                    position.ItemName,
                    TabletIntegrationSupport.TextOf(Units, position.UnitNumber),
                    position.GroupTypeNumber,
                    position.IsWarehouseRent,
                    position.Quantity))
                .ToList());
    }

    private TabletTaskAssignmentSource ToAssignment(TabletAssignmentDto row)
    {
        var function = row.FunctionId is { } functionId && Functions.TryGetValue(functionId, out var found) ? found : null;
        Employees.TryGetValue((row.ResourceKind, row.ResourceId), out var person);
        Vehicles.TryGetValue((row.ResourceKind, row.ResourceId), out var vehicle);
        var name = person is not null
            ? row.ResourceKind == TabletResourceAccess.Employee
                ? string.Join(", ", new[] { person.LastName, person.FirstName }.Where(part => !string.IsNullOrWhiteSpace(part)))
                : person.LastName
            : vehicle?.Description ?? string.Empty;

        return new TabletTaskAssignmentSource(
            row.AssignmentId,
            row.LegacyId,
            row.ResourceKind,
            row.ResourceId,
            row.FunctionId,
            function?.Name ?? string.Empty,
            function?.SortOrder ?? 0,
            row.IsLeader,
            row.IsScheduled,
            row.DepotTimeFrom,
            row.DepotTimeTo,
            person?.Number ?? vehicle?.Number ?? 0,
            vehicle?.LegacyId,
            name,
            (person?.Contract ?? vehicle?.Contract) == TabletResourceAccess.ContractAgencyInternal,
            vehicle?.Description ?? string.Empty,
            vehicle?.LicensePlate ?? string.Empty);
    }

    private TabletPersonSource Person(Guid? userId)
    {
        if (userId is not { } id || !Users.TryGetValue(id, out var user))
        {
            return TabletPersonSource.None;
        }

        var name = string.Join(" ", new[] { user.FirstName, user.LastName }.Where(part => !string.IsNullOrWhiteSpace(part)));
        return new TabletPersonSource(name.Length > 0 ? name : user.DisplayName, user.Phone);
    }

    private async Task<Result> LoadDossiersAsync(ISender sender, IReadOnlyList<TabletTaskExportDto> exports, CancellationToken cancellationToken)
    {
        foreach (var chunk in TabletIntegrationSupport.Chunks(exports.Select(task => task.DossierId ?? Guid.Empty)))
        {
            var found = await sender.Send(new GetDossierSummaries(chunk), cancellationToken);
            if (found.IsFailed)
            {
                return found.ToResult();
            }

            foreach (var dossier in found.Value)
            {
                Dossiers[dossier.Id] = dossier;
            }
        }

        return Result.Ok();
    }

    private async Task<Result> LoadCustomersAsync(ISender sender, IReadOnlyList<TabletTaskExportDto> exports, CancellationToken cancellationToken)
    {
        var ids = exports.SelectMany(task => new[] { task.CustomerId ?? Guid.Empty, task.SourceOrderCustomerId ?? Guid.Empty });
        foreach (var chunk in TabletIntegrationSupport.Chunks(ids))
        {
            var found = await sender.Send(new ListCustomerOptionsByIds(chunk), cancellationToken);
            if (found.IsFailed)
            {
                return found.ToResult();
            }

            foreach (var customer in found.Value)
            {
                Customers[customer.Id] = customer;
            }
        }

        return Result.Ok();
    }

    private async Task<Result> LoadAddressesAsync(ISender sender, IReadOnlyList<TabletTaskExportDto> exports, CancellationToken cancellationToken)
    {
        foreach (var chunk in TabletIntegrationSupport.Chunks(exports.Select(task => task.CustomerAddressId ?? Guid.Empty)))
        {
            var found = await sender.Send(new ListAddressOptionsByIds(chunk), cancellationToken);
            if (found.IsFailed)
            {
                return found.ToResult();
            }

            foreach (var address in found.Value)
            {
                Addresses[address.Id] = address;
            }
        }

        return Result.Ok();
    }

    private async Task<Result> LoadUsersAsync(ISender sender, IReadOnlyList<TabletTaskExportDto> exports, CancellationToken cancellationToken)
    {
        var ids = exports.SelectMany(task => new[] { task.ResponsibleUserId ?? Guid.Empty, task.ExternalUserId ?? Guid.Empty });
        foreach (var chunk in TabletIntegrationSupport.Chunks(ids))
        {
            var found = await sender.Send(new ListUserContactsByIds(chunk), cancellationToken);
            if (found.IsFailed)
            {
                return found.ToResult();
            }

            foreach (var user in found.Value)
            {
                Users[user.Id] = user;
            }
        }

        return Result.Ok();
    }

    private async Task<Result> LoadItemsAsync(ISender sender, IReadOnlyList<TabletTaskExportDto> exports, CancellationToken cancellationToken)
    {
        foreach (var chunk in TabletIntegrationSupport.Chunks(exports.SelectMany(task => task.Positions).Select(position => position.ItemId)))
        {
            var found = await sender.Send(new ListTabletItemsByIds(chunk), cancellationToken);
            if (found.IsFailed)
            {
                return found.ToResult();
            }

            foreach (var item in found.Value)
            {
                Items[item.Id] = item;
            }
        }

        // Namen der Funktionen: Zuteilungen und Bedarf «Mitarbeiter: …».
        var needsFunctions = exports.Any(task => task.Assignments.Any(row => row.FunctionId is not null))
            || Items.Values.Any(item => item.EmployeeFunctionId is not null);
        if (needsFunctions)
        {
            var functions = await sender.Send(new ListTabletFunctions(), cancellationToken);
            if (functions.IsFailed)
            {
                return functions.ToResult();
            }

            foreach (var function in functions.Value)
            {
                Functions[function.Id] = function;
            }
        }

        return Result.Ok();
    }

    private async Task<Result> LoadCountriesAsync(ISender sender, IReadOnlyList<TabletTaskExportDto> exports, CancellationToken cancellationToken)
    {
        if (!exports.Any(task => task.Addresses.Any(address => address.CountryId is not null)))
        {
            return Result.Ok();
        }

        var countries = await sender.Send(new ListCountryOptions(TabletIntegrationSupport.FileLanguage, IncludeDeleted: true), cancellationToken);
        if (countries.IsFailed)
        {
            return countries.ToResult();
        }

        foreach (var country in countries.Value.OrderBy(country => country.IsDeleted))
        {
            Countries.TryAdd(country.Id, country.IsoAlpha2);
        }

        return Result.Ok();
    }

    private async Task<Result> LoadResourcesAsync(ISender sender, IReadOnlyList<TabletTaskExportDto> exports, CancellationToken cancellationToken)
    {
        var assignments = exports.SelectMany(task => task.Assignments).ToList();
        if (assignments.Exists(row => row.ResourceKind is TabletResourceAccess.Employee or TabletResourceAccess.AgencyEmployee))
        {
            var people = await sender.Send(new ListTabletEmployees(), cancellationToken);
            if (people.IsFailed)
            {
                return people.ToResult();
            }

            foreach (var person in people.Value)
            {
                Employees[(person.Kind, person.Id)] = person;
            }
        }

        if (assignments.Exists(row => row.ResourceKind is TabletResourceAccess.Vehicle or TabletResourceAccess.AgencyVehicle))
        {
            var vehicles = await sender.Send(new ListTabletVehicles(), cancellationToken);
            if (vehicles.IsFailed)
            {
                return vehicles.ToResult();
            }

            foreach (var vehicle in vehicles.Value)
            {
                Vehicles[(vehicle.Kind, vehicle.Id)] = vehicle;
            }
        }

        return Result.Ok();
    }
}

/// <summary>
/// Bedarf im Kopf des Auftragstexts (Entwurf XOR 4.5; Original <c>usp_ORDE_LL_InitOrderTaskAll.sql:47-62</c>):
/// je Position, deren Artikel einen Fahrzeugtyp bzw. eine Funktion des Mitarbeiters verrechnet,
/// «Menge Kurzbezeichnung» (1. Artikelnummer) bzw. «Menge Funktion», getrennt durch «, »; die Menge
/// ganzzahlig gerundet wie <c>CONVERT(numeric(4,0), decQty)</c>.
/// </summary>
internal static class TabletDemandText
{
    /// <summary>«Fahrzeuge: …» ohne Vorsatz.</summary>
    public static string Vehicles(IEnumerable<TabletPositionDto> positions, IReadOnlyDictionary<Guid, TabletItemDto> items) =>
        string.Join(", ", positions
            .Where(position => items.TryGetValue(position.ItemId, out var item) && item.VehicleFunctionId is not null)
            .Select(position => Quantity(position.Quantity) + " " + items[position.ItemId].Number1));

    /// <summary>«Mitarbeiter: …» ohne Vorsatz.</summary>
    public static string Staff(
        IEnumerable<TabletPositionDto> positions,
        IReadOnlyDictionary<Guid, TabletItemDto> items,
        IReadOnlyDictionary<Guid, TabletFunctionDto> functions) =>
        string.Join(", ", positions
            .Where(position => items.TryGetValue(position.ItemId, out var item)
                && item.EmployeeFunctionId is { } functionId
                && functions.ContainsKey(functionId))
            .Select(position => Quantity(position.Quantity) + " " + functions[items[position.ItemId].EmployeeFunctionId!.Value].Name));

    private static string Quantity(decimal quantity) =>
        Math.Round(quantity, 0, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);
}
