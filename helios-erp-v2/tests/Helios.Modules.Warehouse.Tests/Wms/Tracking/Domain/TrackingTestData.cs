using Helios.Modules.Warehouse.Domain.Wms.Tracking;

namespace Helios.Modules.Warehouse.Tests.Wms.Tracking.Domain;

/// <summary>Erfundene Angaben für die Tests des Trackings (Paket TRK).</summary>
internal static class TrackingTestData
{
    public static readonly Guid SomeOrder = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-7a0000000001");
    public static readonly Guid TaskA = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-7a00000000a1");
    public static readonly Guid TaskB = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-7a00000000b1");
    public static readonly Guid Client = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-7a00000000c1");
    public static readonly Guid OtherClient = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-7a00000000c2");
    public static readonly Guid SomeItem = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-7a00000000d1");
    public static readonly Guid OtherItem = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-7a00000000d2");
    public static readonly Guid Serial1 = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-7a00000000e1");
    public static readonly Guid Serial2 = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-7a00000000e2");
    public static readonly Guid Serial3 = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-7a00000000e3");
    public static readonly Guid User = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-7a00000000f1");
    public static readonly Guid Operation = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-7a0000000101");
    public static readonly DateTimeOffset Now = new(2026, 12, 15, 9, 30, 0, TimeSpan.Zero);

    public static WmsTrackingEntryData Data(
        TrackingDirection direction,
        int stage,
        Guid? serial = null,
        decimal quantity = 1m,
        Guid? task = null,
        Guid? item = null,
        DateTimeOffset? at = null) =>
        new(SomeOrder, task ?? TaskA, PositionId: null, Client, item ?? SomeItem, serial, direction, stage, quantity, at ?? Now, User, "Anna Muster");

    public static WmsTrackingEntry Capture(
        TrackingDirection direction,
        int stage,
        Guid? serial = null,
        decimal quantity = 1m,
        Guid? task = null,
        Guid? item = null,
        DateTimeOffset? at = null) =>
        WmsTrackingEntry.RecordCapture(Data(direction, stage, serial, quantity, task, item, at), Operation).Value;

    public static WmsTrackingEntry Base(TrackingDirection direction, Guid? serial = null, decimal quantity = 1m, Guid? task = null, Guid? item = null) =>
        WmsTrackingEntry.RecordBaseStage(Data(direction, WmsTrackingKeys.BaseStage(direction), serial, quantity, task, item)).Value;
}
