using Helios.Modules.Order.Domain.Orders;

namespace Helios.Modules.Order.Tests.Domain;

/// <summary>Gültige Vorgaben für die Tests der Domäne.</summary>
internal static class OrderTestData
{
    public static readonly Guid Department = Guid.Parse("0193a5c0-0000-7000-8000-000000000001");
    public static readonly Guid Currency = Guid.Parse("0193a5c0-0000-7000-8000-000000000002");
    public static readonly DateOnly OrderDate = new(2026, 11, 25);

    public static OrderOrigin Origin() => new() { DepartmentId = Department };

    public static OrderHeaderData Header() => new()
    {
        OrderDate = OrderDate,
        Title = "Umzug Muster",
        CustomerId = Guid.Parse("0193a5c0-0000-7000-8000-000000000003"),
    };

    public static OrderEntry Order(OrderHeaderData? data = null, OrderOrigin? origin = null) =>
        OrderEntry.Create(OrderEntryId.New(), 300_001, origin ?? Origin(), data ?? Header());

    public static OrderTaskData Task() => new()
    {
        Name = "Umzug",
        DateFrom = new DateOnly(2026, 12, 1),
    };

    public static OrderPositionItem ServiceItem() =>
        new(Guid.Parse("0193a5c0-0000-7000-8000-000000000010"), "D-100", "Mitarbeiter", 3, 2, false, true, false, null);
}
