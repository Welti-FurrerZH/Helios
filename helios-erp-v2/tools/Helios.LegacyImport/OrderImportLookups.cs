using Helios.Modules.Address.Domain.Addresses;
using Helios.Modules.Address.Domain.Countries;
using Helios.Modules.Address.Infrastructure.Persistence;
using Helios.Modules.Customer.Domain.Customers;
using Helios.Modules.Customer.Infrastructure.Persistence;
using Helios.Modules.Employee.Domain.AgencyEmployees;
using Helios.Modules.Employee.Domain.AgencyVehicles;
using Helios.Modules.Employee.Domain.Employees;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Modules.Employee.Domain.Vehicles;
using Helios.Modules.Employee.Infrastructure.Persistence;
using Helios.Modules.Finance.Domain.Currencies;
using Helios.Modules.Finance.Domain.Vat;
using Helios.Modules.Finance.Infrastructure.Persistence;
using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Infrastructure.Persistence;
using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Modules.Quotation.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.LegacyImport;

/// <summary>Bereiche, Sparten und Standorte nach ihrem Schlüssel des Altsystems (auch gelöschte).</summary>
/// <param name="Departments"><c>intCompDepID</c> → Id des Bereichs.</param>
/// <param name="Branches"><c>intCompDepBraID</c> → Id der Sparte.</param>
/// <param name="Locations"><c>intCompDepLocID</c> → Id des Standorts.</param>
internal sealed record OrderDepartmentTargets(
    IReadOnlyDictionary<int, Guid> Departments,
    IReadOnlyDictionary<int, Guid> Branches,
    IReadOnlyDictionary<int, Guid> Locations);

/// <summary>Ein übernommener Auftrag: Id und ob er im neuen System gelöscht ist.</summary>
internal sealed record OrderTarget(Guid Id, bool IsDeleted);

/// <summary>Eine übernommene Etappe: Id, Auftrag, «Optionen» und ob sie im neuen System gelöscht ist.</summary>
internal sealed record OrderTaskTarget(Guid Id, Guid OrderId, bool IsOption, bool IsDeleted);

/// <summary>Die Währungen des Mandanten mit ihren Kursperioden (auch gelöschte Währungen).</summary>
internal sealed class OrderCurrencies
{
    private readonly Dictionary<int, Guid> _byLegacyId;
    private readonly Dictionary<Guid, CurrencyDefinition> _byId;

    private OrderCurrencies(IReadOnlyList<CurrencyDefinition> currencies)
    {
        _byId = currencies.ToDictionary(currency => currency.Id.Value);
        _byLegacyId = new Dictionary<int, Guid>();

        // Zuerst die Währungen selbst, dann die Kursperioden: Das Altsystem führt beide in
        // tblCurrency; ein Verweis auf eine Kursperiode meint ihre Währung.
        foreach (var currency in currencies)
        {
            if (currency.LegacyId is { } legacyId)
            {
                _byLegacyId.TryAdd(legacyId, currency.Id.Value);
            }
        }

        foreach (var currency in currencies)
        {
            foreach (var rate in currency.Rates)
            {
                if (rate.LegacyId is { } legacyId)
                {
                    _byLegacyId.TryAdd(legacyId, currency.Id.Value);
                }
            }
        }

        RoundTotalsToFiveCentimes = currencies.Any(currency =>
            currency.IsBaseCurrency && !currency.IsDeleted && string.Equals(currency.IsoCode, "CHF", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Alter Schlüssel (Währung oder Kursperiode) → Id der Währung.</summary>
    public IReadOnlyDictionary<int, Guid> ByLegacyId => _byLegacyId;

    /// <summary>Die Hauswährung ist CHF: Summen werden auf 5 Rappen gerundet (RK-8).</summary>
    public bool RoundTotalsToFiveCentimes { get; }

    public bool IsBaseCurrency(Guid currencyId) => _byId.TryGetValue(currencyId, out var currency) && currency.IsBaseCurrency;

    /// <summary>
    /// Kurs am Stichtag nach der Regel von <c>GetExchangeRate</c>: Hauswährung 1, sonst die nicht
    /// gelöschte Kursperiode mit ab ≤ Stichtag und bis ≥ Stichtag; ohne Periode <c>null</c>.
    /// </summary>
    public decimal? RateOn(Guid currencyId, DateOnly date)
    {
        if (!_byId.TryGetValue(currencyId, out var currency))
        {
            return null;
        }

        if (currency.IsBaseCurrency)
        {
            return 1m;
        }

        return currency.Rates.FirstOrDefault(rate => rate.IsValidOn(date))?.Rate;
    }

    public static async Task<OrderCurrencies> LoadAsync(FinanceDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        // Die Kursperioden werden mit der Währung immer mitgeladen.
        var currencies = await context.Currencies
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(currency => currency.TenantId == tenantId)
            .ToListAsync(cancellationToken);
        return new OrderCurrencies(currencies);
    }
}

/// <summary>
/// Lädt die Datensätze anderer Module und des Auftrags nach ihrem Schlüssel des Altsystems, auch
/// gelöschte (ein Verweis darauf geht so nicht verloren). Nur lesend.
/// </summary>
internal static class OrderImportLookups
{
    public static async Task<OrderDepartmentTargets> DepartmentsAsync(SystemAdminDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        // Sparten und Standorte werden mit dem Bereich immer mitgeladen, auch gelöschte.
        var departments = await context.Set<Department>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(department => department.TenantId == tenantId)
            .ToListAsync(cancellationToken);

        var byLegacyId = new Dictionary<int, Guid>();
        var branches = new Dictionary<int, Guid>();
        var locations = new Dictionary<int, Guid>();
        foreach (var department in departments)
        {
            if (department.LegacyId is { } legacyId)
            {
                byLegacyId.TryAdd(legacyId, department.Id.Value);
            }

            foreach (var branch in department.Branches)
            {
                if (branch.LegacyId is { } branchId)
                {
                    branches.TryAdd(branchId, branch.Id.Value);
                }
            }

            foreach (var location in department.Locations)
            {
                if (location.LegacyId is { } locationId)
                {
                    locations.TryAdd(locationId, location.Id.Value);
                }
            }
        }

        return new OrderDepartmentTargets(byLegacyId, branches, locations);
    }

    /// <summary>Benutzer gehören zu keiner Firma; ihre alte Id ist in der ganzen Datenbank eindeutig.</summary>
    public static async Task<IReadOnlyDictionary<int, Guid>> UsersAsync(SystemAdminDbContext context, CancellationToken cancellationToken)
    {
        var users = await context.Users
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(user => user.LegacyId != null)
            .Select(user => new { user.Id, LegacyId = user.LegacyId!.Value })
            .ToListAsync(cancellationToken);
        return ToMap(users.Select(user => (user.LegacyId, user.Id.Value)));
    }

    public static async Task<IReadOnlyDictionary<int, Guid>> CustomersAsync(CustomerDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var customers = await context.Set<CustomerEntry>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(customer => customer.TenantId == tenantId && customer.LegacyId != null)
            .Select(customer => new { customer.Id, LegacyId = customer.LegacyId!.Value })
            .ToListAsync(cancellationToken);
        return ToMap(customers.Select(customer => (customer.LegacyId, customer.Id.Value)));
    }

    public static async Task<IReadOnlyDictionary<int, Guid>> AddressesAsync(AddressDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var addresses = await context.Set<AddressEntry>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(address => address.TenantId == tenantId && address.LegacyId != null)
            .Select(address => new { address.Id, LegacyId = address.LegacyId!.Value })
            .ToListAsync(cancellationToken);
        return ToMap(addresses.Select(address => (address.LegacyId, address.Id.Value)));
    }

    public static async Task<IReadOnlyDictionary<int, Guid>> ContactsAsync(AddressDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var contacts = await context.Set<AddressContact>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(contact => contact.TenantId == tenantId && contact.LegacyId != null)
            .Select(contact => new { contact.Id, LegacyId = contact.LegacyId!.Value })
            .ToListAsync(cancellationToken);
        return ToMap(contacts.Select(contact => (contact.LegacyId, contact.Id.Value)));
    }

    public static async Task<IReadOnlyDictionary<int, Guid>> CountriesAsync(AddressDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var countries = await context.Set<Country>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(country => country.TenantId == tenantId && country.LegacyId != null)
            .Select(country => new { country.Id, LegacyId = country.LegacyId!.Value })
            .ToListAsync(cancellationToken);
        return ToMap(countries.Select(country => (country.LegacyId, country.Id.Value)));
    }

    public static async Task<IReadOnlyDictionary<int, Guid>> VatCodesAsync(FinanceDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var codes = await context.Set<VatCode>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(code => code.TenantId == tenantId && code.LegacyId != null)
            .Select(code => new { code.Id, LegacyId = code.LegacyId!.Value })
            .ToListAsync(cancellationToken);
        return ToMap(codes.Select(code => (code.LegacyId, code.Id.Value)));
    }

    /// <summary>
    /// Momentaufnahme je Artikel aus dem heutigen Artikelstamm (Entwurf 3.4, N-07): Nummer,
    /// deutsche Bezeichnung, Einheit, Art und Lagermiete der Gruppe, Rabatt, Pauschalpreis, Inland-MwSt.
    /// </summary>
    public static async Task<IReadOnlyDictionary<int, OrderPositionItem>> ItemsAsync(ItemDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var groups = (await context.Set<ItemGroup>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(group => group.TenantId == tenantId)
                .Select(group => new { group.Id, group.TypeNumber, group.IsWarehouseRent })
                .ToListAsync(cancellationToken))
            .ToDictionary(group => group.Id);

        var items = await context.Set<ItemDefinition>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(item => item.TenantId == tenantId && item.LegacyId != null)
            .Select(item => new
            {
                item.Id,
                LegacyId = item.LegacyId!.Value,
                item.Number,
                item.Name,
                item.UnitNumber,
                item.GroupId,
                item.IsDiscountAllowed,
                item.IsFlatPrice,
                item.VatCodeDomesticId,
            })
            .ToListAsync(cancellationToken);

        var map = new Dictionary<int, OrderPositionItem>();
        foreach (var item in items)
        {
            var group = item.GroupId is { } groupId && groups.TryGetValue(groupId, out var found) ? found : null;
            map.TryAdd(item.LegacyId, new OrderPositionItem(
                item.Id.Value,
                Shorten(item.Number, OrderPosition.ItemNumberMaxLength),
                Shorten(item.Name, OrderPosition.ItemNameMaxLength),
                Math.Max(0, item.UnitNumber),
                Math.Max(0, group?.TypeNumber ?? 0),
                group?.IsWarehouseRent ?? false,
                item.IsDiscountAllowed,
                item.IsFlatPrice,
                item.VatCodeDomesticId));
        }

        return map;
    }

    public static async Task<IReadOnlyDictionary<int, Guid>> FunctionsAsync(EmployeeDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var functions = await context.Set<ResourceFunction>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(function => function.TenantId == tenantId && function.LegacyId != null)
            .Select(function => new { function.Id, LegacyId = function.LegacyId!.Value })
            .ToListAsync(cancellationToken);
        return ToMap(functions.Select(function => (function.LegacyId, function.Id.Value)));
    }

    public static async Task<IReadOnlyDictionary<int, Guid>> EmployeesAsync(EmployeeDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var employees = await context.Set<StaffMember>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(employee => employee.TenantId == tenantId && employee.LegacyId != null)
            .Select(employee => new { employee.Id, LegacyId = employee.LegacyId!.Value })
            .ToListAsync(cancellationToken);
        return ToMap(employees.Select(employee => (employee.LegacyId, employee.Id.Value)));
    }

    public static async Task<IReadOnlyDictionary<int, Guid>> VehiclesAsync(EmployeeDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var vehicles = await context.Set<Vehicle>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(vehicle => vehicle.TenantId == tenantId && vehicle.LegacyId != null)
            .Select(vehicle => new { vehicle.Id, LegacyId = vehicle.LegacyId!.Value })
            .ToListAsync(cancellationToken);
        return ToMap(vehicles.Select(vehicle => (vehicle.LegacyId, vehicle.Id.Value)));
    }

    /// <summary>Agenturmitarbeiter nach <c>tblTempResource.intTempResourceID</c>.</summary>
    public static async Task<IReadOnlyDictionary<int, Guid>> AgencyEmployeesAsync(EmployeeDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var employees = await context.Set<AgencyEmployee>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(employee => employee.TenantId == tenantId && employee.LegacyId != null)
            .Select(employee => new { employee.Id, LegacyId = employee.LegacyId!.Value })
            .ToListAsync(cancellationToken);
        return ToMap(employees.Select(employee => (employee.LegacyId, employee.Id.Value)));
    }

    /// <summary>Agenturfahrzeuge nach <c>tblTempResource.intTempResourceID</c>.</summary>
    public static async Task<IReadOnlyDictionary<int, Guid>> AgencyVehiclesAsync(EmployeeDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var vehicles = await context.Set<AgencyVehicle>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(vehicle => vehicle.TenantId == tenantId && vehicle.LegacyId != null)
            .Select(vehicle => new { vehicle.Id, LegacyId = vehicle.LegacyId!.Value })
            .ToListAsync(cancellationToken);
        return ToMap(vehicles.Select(vehicle => (vehicle.LegacyId, vehicle.Id.Value)));
    }

    /// <summary>Dossiers nach <c>tblProject.intProjectID</c> (Befehl «dossiers»); leer, solange keine übernommen sind.</summary>
    public static async Task<IReadOnlyDictionary<int, Guid>> DossiersAsync(ProjectDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var dossiers = await context.Set<Dossier>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(dossier => dossier.TenantId == tenantId && dossier.LegacyId != null)
            .Select(dossier => new { dossier.Id, LegacyId = dossier.LegacyId!.Value })
            .ToListAsync(cancellationToken);
        return ToMap(dossiers.Select(dossier => (dossier.LegacyId, dossier.Id.Value)));
    }

    /// <summary>Offerten nach <c>tblQuotation.intQuotationID</c> (Befehl «offers»); leer, solange keine übernommen sind.</summary>
    public static async Task<IReadOnlyDictionary<int, Guid>> OffersAsync(QuotationDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var offers = await context.Set<Offer>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(offer => offer.TenantId == tenantId && offer.LegacyId != null)
            .Select(offer => new { offer.Id, LegacyId = offer.LegacyId!.Value })
            .ToListAsync(cancellationToken);
        return ToMap(offers.Select(offer => (offer.LegacyId, offer.Id.Value)));
    }

    /// <summary>Zeilen der Kalkulationsschemas nach <c>tblCalculationDetail.intCalculationDID</c> (Befehl «calculation-templates»).</summary>
    public static async Task<IReadOnlyDictionary<int, Guid>> TemplateLinesAsync(QuotationDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        // Die Zeilen werden mit dem Schema immer mitgeladen.
        var templates = await context.Set<CalculationTemplate>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(template => template.TenantId == tenantId)
            .ToListAsync(cancellationToken);
        return ToMap(templates
            .SelectMany(template => template.Lines)
            .Where(line => line.LegacyId != null)
            .Select(line => (line.LegacyId!.Value, line.Id.Value)));
    }

    /// <summary>Übernommene Aufträge des Mandanten (auch gelöschte).</summary>
    public static async Task<Dictionary<int, OrderTarget>> OrdersAsync(OrderDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var orders = await context.Set<OrderEntry>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(order => order.TenantId == tenantId && order.LegacyId != null)
            .Select(order => new { order.Id, LegacyId = order.LegacyId!.Value, order.IsDeleted })
            .ToListAsync(cancellationToken);

        var map = new Dictionary<int, OrderTarget>(orders.Count);
        foreach (var order in orders)
        {
            map.TryAdd(order.LegacyId, new OrderTarget(order.Id.Value, order.IsDeleted));
        }

        return map;
    }

    /// <summary>Übernommene Etappen des Mandanten (auch gelöschte).</summary>
    public static async Task<Dictionary<int, OrderTaskTarget>> TasksAsync(OrderDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var tasks = await context.Set<OrderTask>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(task => task.TenantId == tenantId && task.LegacyId != null)
            .Select(task => new { task.Id, LegacyId = task.LegacyId!.Value, task.OrderId, task.IsOption, task.IsDeleted })
            .ToListAsync(cancellationToken);

        var map = new Dictionary<int, OrderTaskTarget>(tasks.Count);
        foreach (var task in tasks)
        {
            map.TryAdd(task.LegacyId, new OrderTaskTarget(task.Id.Value, task.OrderId.Value, task.IsOption, task.IsDeleted));
        }

        return map;
    }

    /// <summary>Nur die Ids einer Zuordnung von Aufträgen.</summary>
    public static IReadOnlyDictionary<int, Guid> Ids(IReadOnlyDictionary<int, OrderTarget> orders) =>
        orders.ToDictionary(entry => entry.Key, entry => entry.Value.Id);

    private static Dictionary<int, Guid> ToMap(IEnumerable<(int LegacyId, Guid Id)> entries)
    {
        var map = new Dictionary<int, Guid>();
        foreach (var (legacyId, id) in entries)
        {
            map.TryAdd(legacyId, id);
        }

        return map;
    }

    private static string Shorten(string? value, int maxLength)
    {
        var text = (value ?? string.Empty).Trim();
        return text.Length <= maxLength ? text : text[..maxLength].TrimEnd();
    }
}
