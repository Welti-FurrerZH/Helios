using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.Clients;

/// <summary>Gemeinsame Bausteine der Tests des Stammdaten-Servers (Paket WS): Benutzer, Namen, Lagerkunden. Nur erfundene Werte.</summary>
internal static class WmsMasterDataKit
{
    public static readonly Guid CustomerId = Guid.Parse("7a000000-0000-4000-8000-000000000001");

    public static readonly Guid InactiveCustomerId = Guid.Parse("7a000000-0000-4000-8000-000000000002");

    public static readonly Guid DepartmentId = Guid.Parse("7a000000-0000-4000-8000-000000000010");

    public static readonly Guid BranchId = Guid.Parse("7a000000-0000-4000-8000-000000000011");

    public static readonly Guid ForeignBranchId = Guid.Parse("7a000000-0000-4000-8000-000000000012");

    public static readonly Guid UserId = Guid.Parse("7a000000-0000-4000-8000-000000000020");

    public const int CustomerNumber = 4711;

    /// <summary>Ein angemeldeter Benutzer mit genau diesen Rechten.</summary>
    public static ICurrentUser User(params string[] permissions)
    {
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(true);
        user.Id.Returns(new UserId(UserId));
        user.Permissions.Returns(permissions);
        user.HasPermission(Arg.Any<string>()).Returns(call => permissions.Contains(call.Arg<string>()));
        return user;
    }

    /// <summary>Namen mit einem aktiven und einem inaktiven Kunden, einem Bereich mit einer Sparte und einem Benutzer.</summary>
    public static IWarehouseNames Names(bool available = true)
    {
        var names = Substitute.For<IWarehouseNames>();
        names.IsAvailable.Returns(available);
        WarehouseCustomer[] customers =
        [
            new(CustomerId, CustomerNumber, "Muster AG", null, true, false),
            new(InactiveCustomerId, 4712, "Alt AG", null, false, false),
        ];
        names.GetCustomersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<WarehouseCustomer>>(
                [.. customers.Where(customer => call.Arg<IReadOnlyCollection<Guid>>().Contains(customer.Id))]));
        names.GetDepartmentsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<WarehouseDepartment>>(
                [new WarehouseDepartment(DepartmentId, null, 1, "Lager", false, [new WarehouseBranch(BranchId, null, 1, "Kundenlager")])]));
        names.GetUsersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<WarehouseUserName>>(
                call.Arg<IReadOnlyCollection<Guid>>().Contains(UserId) ? [new WarehouseUserName(UserId, "Muster Hans", "MH", DepartmentId, null)] : []));
        return names;
    }

    /// <summary>Eingabe eines gültigen Lagerkunden.</summary>
    public static WmsClientInput Input(int number = CustomerNumber, Guid? customerId = null, Guid? branchId = null, Guid? distanceId = null) =>
        new(number, "MUS", "Muster Lager", customerId ?? CustomerId, DepartmentId, branchId ?? BranchId, null, null, null, null,
            "lager@example.test", [new WmsClientTextDto("de", "Muster", "Kopf", "AGB", "Fuss")], "ZH", distanceId, "Notiz");

    /// <summary>Ein Lagerkunde wie gespeichert.</summary>
    public static WmsClient Client(int number = CustomerNumber, Guid? customerId = null)
    {
        var client = WmsClient.Create(WmsClientId.New(), WmsClientSupport.Data(Input(number, customerId)));
        client.SetActive(true);
        return client;
    }

    /// <summary>Regelname des ersten Regelfehlers.</summary>
    public static string? RuleOf(IResultBase result) =>
        result.Errors.OfType<BusinessRuleError>()
            .Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null)
            .FirstOrDefault();
}
