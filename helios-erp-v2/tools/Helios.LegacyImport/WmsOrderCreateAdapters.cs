using FluentResults;
using Helios.Modules.Customer.Application.Customers;
using Helios.Modules.Finance.Application.Currencies;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Application.DossierIntegration;
using Helios.Modules.SystemAdmin.Application.Departments;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Shared.Application.Errors;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Die Ports, die <c>CreateWarehouseOrder</c>, <c>EnsureWarehouseMonthDossier</c> und <c>EnsureDossierOrderLink</c> im
/// Werkzeug brauchen. Sie rufen dieselben Abfragen wie die Adapter des Hosts (<c>src/Helios.Api/Integration</c>), aber
/// direkt über ihre Handler statt über MediatR: Das Werkzeug registriert nur die Infrastruktur der Module, ihre
/// Ersatz-Ports bleiben für alle anderen Befehle unverändert.
/// </summary>
internal sealed class WmsOrderCreatePorts
{
    public WmsOrderCreatePorts(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        var departments = new WmsCreateDepartments(Handler<ListDepartmentOptionsHandler>(services));
        var customer = Handler<GetCustomerOptionHandler>(services);
        Dossiers = new WmsCreateDossierDirectory(Handler<GetDossierSummariesHandler>(services));
        Departments = new WmsCreateDepartmentDirectory(departments);
        Customers = new WmsCreateCustomerDirectory(customer);
        CurrencyRates = new WmsCreateCurrencyRates(Handler<GetExchangeRateHandler>(services), Handler<ListCurrencyOptionsHandler>(services));
        DossierCustomers = new WmsCreateDossierCustomerReader(customer, Handler<ListCustomerOptionsByIdsHandler>(services));
        DossierBranches = new WmsCreateDossierBranchReader(departments);
        DossierUsers = new WmsCreateDossierUserReader(Handler<GetUserOptionHandler>(services), Handler<ListUserOptionsByIdsHandler>(services));
        DossierOrders = new WmsCreateDossierOrderGateway(Handler<ListOrdersOfDossierHandler>(services));
    }

    public IDossierDirectory Dossiers { get; }

    public IDepartmentDirectory Departments { get; }

    public ICustomerDirectory Customers { get; }

    public ICurrencyRates CurrencyRates { get; }

    public IDossierCustomerReader DossierCustomers { get; }

    public IDossierBranchReader DossierBranches { get; }

    public IDossierUserReader DossierUsers { get; }

    public IDossierOrderGateway DossierOrders { get; }

    public static InvalidOperationException Failure(string query, IResultBase result) =>
        new($"Die Abfrage {query} ist unerwartet gescheitert ({string.Join(", ", result.Errors.Select(error => error.Message))}).");

    private static T Handler<T>(IServiceProvider services) => ActivatorUtilities.CreateInstance<T>(services);
}

/// <summary>Bereiche mit Sparten, einmal je Lauf gelesen (auch gelöschte; wie die Adapter des Hosts).</summary>
internal sealed class WmsCreateDepartments(ListDepartmentOptionsHandler handler)
{
    private IReadOnlyList<DepartmentOption>? _all;

    public async Task<DepartmentOption?> FindAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        if (departmentId == Guid.Empty)
        {
            return null;
        }

        if (_all is null)
        {
            var result = await handler.Handle(new ListDepartmentOptions(IncludeDeleted: true), cancellationToken);
            _all = result.IsSuccess ? result.Value : throw WmsOrderCreatePorts.Failure(nameof(ListDepartmentOptions), result);
        }

        return _all.FirstOrDefault(department => department.Id == departmentId);
    }
}

internal sealed class WmsCreateDossierDirectory(GetDossierSummariesHandler handler) : IDossierDirectory
{
    public bool IsAvailable => true;

    public async Task<DossierReference?> GetAsync(Guid dossierId, CancellationToken cancellationToken) =>
        dossierId == Guid.Empty ? null : (await LoadAsync([dossierId], cancellationToken)).FirstOrDefault();

    public async Task<IReadOnlyList<DossierReference>> GetManyAsync(IReadOnlyCollection<Guid> dossierIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dossierIds);
        var found = new List<DossierReference>();
        foreach (var chunk in dossierIds.Where(id => id != Guid.Empty).Distinct().Chunk(DossierIntegrationLimits.MaxIds))
        {
            found.AddRange(await LoadAsync(chunk, cancellationToken));
        }

        return found;
    }

    private async Task<IReadOnlyList<DossierReference>> LoadAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
    {
        var result = await handler.Handle(new GetDossierSummaries(ids), cancellationToken);
        if (result.IsFailed)
        {
            throw WmsOrderCreatePorts.Failure(nameof(GetDossierSummaries), result);
        }

        return result.Value
            .Select(summary => new DossierReference(
                summary.Id,
                summary.Number,
                summary.CustomerId,
                summary.DepartmentId,
                summary.BranchId,
                summary.Responsibles,
                summary.OrderDate,
                summary.QuotationId,
                summary.IsActive,
                summary.IsOpen,
                summary.ClosingDate,
                summary.IsDeleted))
            .ToList();
    }
}

internal sealed class WmsCreateDepartmentDirectory(WmsCreateDepartments departments) : IDepartmentDirectory
{
    public bool IsAvailable => true;

    public async Task<DepartmentReference?> GetAsync(Guid departmentId, CancellationToken cancellationToken) =>
        await departments.FindAsync(departmentId, cancellationToken) is { } department
            ? new DepartmentReference(department.Id, department.Number, department.Abbreviation, department.IsSchedulingDepartment)
            : null;
}

internal sealed class WmsCreateCustomerDirectory(GetCustomerOptionHandler handler) : ICustomerDirectory
{
    public bool IsAvailable => true;

    public async Task<CustomerReference?> GetAsync(Guid customerId, CancellationToken cancellationToken)
    {
        if (customerId == Guid.Empty)
        {
            return null;
        }

        var result = await handler.Handle(new GetCustomerOption(customerId), cancellationToken);
        if (result.IsSuccess)
        {
            var customer = result.Value;
            return new CustomerReference(
                customer.Id,
                customer.Number,
                customer.Name,
                customer.AddressId,
                customer.CurrencyId,
                customer.PriceListId,
                customer.PaymentTermNumber,
                customer.IsBlocked,
                customer.IsActive && !customer.IsDeleted);
        }

        return result.HasError<NotFoundError>() ? null : throw WmsOrderCreatePorts.Failure(nameof(GetCustomerOption), result);
    }
}

internal sealed class WmsCreateCurrencyRates(GetExchangeRateHandler rates, ListCurrencyOptionsHandler currencies) : ICurrencyRates
{
    private BaseCurrency? _base;

    public bool IsAvailable => true;

    public async Task<CurrencyRate> GetRateAsync(Guid currencyId, DateOnly date, CancellationToken cancellationToken)
    {
        var result = await rates.Handle(new GetExchangeRate(currencyId, date), cancellationToken);
        if (result.IsSuccess)
        {
            var found = result.Value;
            return new CurrencyRate(found.CurrencyId, found.IsoCode, found.Found ? found.Rate : 1m, found.Found);
        }

        return result.HasError<NotFoundError>()
            ? new CurrencyRate(currencyId, string.Empty, 1m, HasValidPeriod: false)
            : throw WmsOrderCreatePorts.Failure(nameof(GetExchangeRate), result);
    }

    public async Task<BaseCurrency> GetBaseCurrencyAsync(CancellationToken cancellationToken)
    {
        if (_base is null)
        {
            var result = await currencies.Handle(new ListCurrencyOptions(), cancellationToken);
            if (result.IsFailed)
            {
                throw WmsOrderCreatePorts.Failure(nameof(ListCurrencyOptions), result);
            }

            var home = result.Value.FirstOrDefault(option => option.IsBaseCurrency);
            _base = home is null ? new BaseCurrency(Guid.Empty, string.Empty) : new BaseCurrency(home.Id, home.IsoCode);
        }

        return _base;
    }
}

internal sealed class WmsCreateDossierCustomerReader(GetCustomerOptionHandler single, ListCustomerOptionsByIdsHandler many) : IDossierCustomerReader
{
    public bool IsAvailable => true;

    public async Task<DossierCustomerInfo?> FindAsync(Guid customerId, CancellationToken cancellationToken)
    {
        if (customerId == Guid.Empty)
        {
            return null;
        }

        var result = await single.Handle(new GetCustomerOption(customerId), cancellationToken);
        if (result.IsSuccess)
        {
            return ToInfo(result.Value);
        }

        return result.HasError<NotFoundError>() ? null : throw WmsOrderCreatePorts.Failure(nameof(GetCustomerOption), result);
    }

    public async Task<IReadOnlyList<DossierCustomerInfo>> FindManyAsync(IReadOnlyCollection<Guid> customerIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(customerIds);
        var found = new List<DossierCustomerInfo>();
        foreach (var chunk in customerIds.Where(id => id != Guid.Empty).Distinct().Chunk(ListCustomerOptionsByIds.MaxIds))
        {
            var result = await many.Handle(new ListCustomerOptionsByIds(chunk), cancellationToken);
            found.AddRange(result.IsSuccess ? result.Value.Select(ToInfo) : throw WmsOrderCreatePorts.Failure(nameof(ListCustomerOptionsByIds), result));
        }

        return found;
    }

    private static DossierCustomerInfo ToInfo(CustomerOptionDto customer) =>
        new(customer.Id, customer.Number, customer.Name, customer.IsActive, customer.IsBlocked, customer.IsDeleted);
}

internal sealed class WmsCreateDossierBranchReader(WmsCreateDepartments departments) : IDossierBranchReader
{
    public bool IsAvailable => true;

    public async Task<DossierBranchInfo?> FindAsync(Guid departmentId, Guid branchId, CancellationToken cancellationToken)
    {
        if (branchId == Guid.Empty || await departments.FindAsync(departmentId, cancellationToken) is not { } department)
        {
            return null;
        }

        var branch = department.Branches.FirstOrDefault(candidate => candidate.Id == branchId);
        return branch is null ? null : new DossierBranchInfo(department.Id, branch.Id, branch.Number, department.IsDeleted || branch.IsDeleted);
    }
}

internal sealed class WmsCreateDossierUserReader(GetUserOptionHandler single, ListUserOptionsByIdsHandler many) : IDossierUserReader
{
    public bool IsAvailable => true;

    public async Task<DossierUserInfo?> FindAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty)
        {
            return null;
        }

        var result = await single.Handle(new GetUserOption(userId), cancellationToken);
        if (result.IsSuccess)
        {
            return ToInfo(result.Value);
        }

        return result.HasError<NotFoundError>() ? null : throw WmsOrderCreatePorts.Failure(nameof(GetUserOption), result);
    }

    public async Task<IReadOnlyList<DossierUserInfo>> FindManyAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var found = new List<DossierUserInfo>();
        foreach (var chunk in userIds.Where(id => id != Guid.Empty).Distinct().Chunk(ListUserOptionsByIds.MaxIds))
        {
            var result = await many.Handle(new ListUserOptionsByIds(chunk), cancellationToken);
            found.AddRange(result.IsSuccess ? result.Value.Select(ToInfo) : throw WmsOrderCreatePorts.Failure(nameof(ListUserOptionsByIds), result));
        }

        return found;
    }

    private static DossierUserInfo ToInfo(UserOptionDto user) =>
        new(user.Id, user.DisplayName, user.DepartmentId, user.IsFieldStaff, user.IsMiddleman, user.CanLockCustomers, user.CanTransferOrders, user.IsLocked)
        {
            IsDeleted = user.IsDeleted,
            IsCompanyMember = user.IsCompanyMember,
        };
}

/// <summary>Nur die Liste der Aufträge eines Dossiers (für <c>EnsureDossierOrderLink</c>); alles andere gibt es im Werkzeug nicht.</summary>
internal sealed class WmsCreateDossierOrderGateway(ListOrdersOfDossierHandler handler) : IDossierOrderGateway
{
    private const string NotInTool = "Im Übernahme-Werkzeug nicht verfügbar.";

    public bool IsAvailable => true;

    public async Task<Result<IReadOnlyList<DossierOrderSummary>>> ListAsync(Guid dossierId, CancellationToken cancellationToken)
    {
        var result = await handler.Handle(new ListOrdersOfDossier(dossierId), cancellationToken);
        if (result.IsFailed)
        {
            return Result.Fail<IReadOnlyList<DossierOrderSummary>>(result.Errors);
        }

        IReadOnlyList<DossierOrderSummary> orders = result.Value
            .Select(order => new DossierOrderSummary(order.Id, order.Number, order.Title, order.Status, order.CustomerId, order.ParentOrderId, order.QuotationId, order.Version, order.IsDeleted))
            .ToList();
        return Result.Ok(orders);
    }

    public Task<Result<Guid>> CreateAsync(Guid dossierId, Guid? quotationId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<Guid>(NotInTool));

    public Task<Result<Guid>> CopyAsync(Guid sourceOrderId, Guid departmentId, Guid? branchId, bool asSubOrder, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<Guid>(NotInTool));

    public Task<Result> DeleteAsync(Guid orderId, uint expectedVersion, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail(NotInTool));

    public Task<Result<IReadOnlyList<Guid>>> MoveAsync(IReadOnlyCollection<Guid> orderIds, Guid targetDossierId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<IReadOnlyList<Guid>>(NotInTool));
}
