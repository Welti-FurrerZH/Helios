using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;

namespace Helios.Modules.Warehouse.Tests.Rental.Domain;

/// <summary>Erfundene Konten, Aufträge und Artikel für die Tests des Mietkonto-Kerns (Paket MK).</summary>
internal static class RentSamples
{
    public static readonly Guid CustomerId = Guid.Parse("6d000000-0000-4000-8000-000000000001");

    public static readonly Guid DepartmentId = Guid.Parse("6d000000-0000-4000-8000-000000000002");

    public static readonly Guid OrderId = Guid.Parse("6d000000-0000-4000-8000-000000000003");

    public static readonly Guid TaskId = Guid.Parse("6d000000-0000-4000-8000-000000000004");

    public static readonly Guid PositionId = Guid.Parse("6d000000-0000-4000-8000-000000000005");

    public static readonly Guid ItemId = Guid.Parse("6d000000-0000-4000-8000-000000000006");

    public static readonly Guid DossierId = Guid.Parse("6d000000-0000-4000-8000-000000000007");

    /// <summary>05.03.2026 10:00 Schweizer Zeit (MEZ).</summary>
    public static readonly DateTimeOffset Now = new(2026, 3, 5, 9, 0, 0, TimeSpan.Zero);

    public static readonly DateOnly Day = new(2026, 3, 5);

    public static RentLineReference Reference(
        Guid? orderId = null,
        Guid? taskId = null,
        Guid? positionId = null,
        int orderNumber = 4711,
        Guid? departmentId = null) =>
        new(
            orderId ?? OrderId,
            taskId ?? TaskId,
            positionId ?? PositionId,
            orderNumber,
            new DateOnly(2026, 3, 1),
            1,
            DossierId,
            20_260_001,
            departmentId ?? DepartmentId,
            null,
            null,
            false);

    public static RentItemSnapshot RentItem(Guid? itemId = null, bool hasSerialNumbers = false) =>
        new(itemId ?? ItemId, RentLineRules.RentGroupType, false, hasSerialNumbers);

    public static RentItemSnapshot WarehouseRentItem() => new(ItemId, RentLineRules.RentGroupType, true, false);

    public static RentAccount Account(RentAccountKind kind = RentAccountKind.Rent) => RentAccount.Create(CustomerId, kind, DepartmentId);

    public static RentAccountLine Line(RentItemSnapshot? item = null, DateTimeOffset? enteredAt = null, RentLineReference? reference = null) =>
        RentAccountLine.Create(RentAccountId.New(), reference ?? Reference(), item ?? RentItem(), enteredAt ?? Now);

    /// <summary>Position mit einer Lieferung über <paramref name="quantity"/> am <paramref name="valueDate"/>.</summary>
    public static RentAccountLine Delivered(decimal quantity = 10m, DateOnly? valueDate = null, RentItemSnapshot? item = null)
    {
        var line = Line(item);
        line.Deliver(RentJournalEntryId.New(), quantity, valueDate ?? Day, "Lieferung", RentEntrySource.Manual, null, null, Now);
        return line;
    }

    public static RentJournalEntry Return(RentAccountLine line, decimal quantity, DateOnly? valueDate = null) =>
        line.Return(RentJournalEntryId.New(), quantity, valueDate ?? Day, "Rücknahme", RentEntrySource.Manual, null, Now);
}
