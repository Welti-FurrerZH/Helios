using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Application.Wms.Portal.Orders;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Orders;

/// <summary>Uhr mit festem Zeitpunkt (Schweizer Zeit = UTC + 1 im Dezember).</summary>
internal sealed class PortalTestClock(DateTimeOffset utcNow) : IDateTimeProvider
{
    public DateTimeOffset UtcNow { get; set; } = utcNow;

    public DateOnly Today => DateOnly.FromDateTime(NowInSwitzerland.DateTime);

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.Utc;

    public DateTimeOffset NowInSwitzerland => UtcNow.ToOffset(TimeSpan.FromHours(1));
}

/// <summary>Helios-Benutzer mit festen Rechten.</summary>
internal sealed class PortalTestUser(params string[] permissions) : ICurrentUser
{
    public UserId? Id { get; } = new UserId(Guid.Parse("0190a000-0000-7000-8000-000000000001"));

    public string? UserName => "muster";

    public TenantId? TenantId => null;

    public bool IsAuthenticated => true;

    public IReadOnlyCollection<string> Permissions { get; } = permissions;

    public bool HasPermission(string permission) => Permissions.Contains(permission);
}

/// <summary>Ausgangsliste im Speicher.</summary>
internal sealed class MemoryPortalNotifications : IPortalNotificationRepository
{
    public List<PortalNotification> Items { get; } = [];

    public Task<IReadOnlyList<PortalNotification>> ListDueAsync(DateTimeOffset now, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PortalNotification>>(Items
            .Where(item => item.Status == PortalNotificationStatus.Pending && item.NextAttemptAt <= now)
            .OrderBy(item => item.CreatedAt)
            .Take(take)
            .ToList());

    public Task<PortalNotification?> GetAsync(PortalNotificationId id, CancellationToken cancellationToken) =>
        Task.FromResult(Items.FirstOrDefault(item => item.Id == id));

    public void Add(PortalNotification notification) => Items.Add(notification);
}

/// <summary>Offene Mails eines Auftrags aus der Ausgangsliste im Speicher (wie die Abfrage der Infrastruktur).</summary>
internal sealed class MemoryPortalOrderNotifications(MemoryPortalNotifications notifications) : IPortalOrderNotifications
{
    public Task<IReadOnlyList<PortalNotification>> ListUnsentAsync(Guid orderId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PortalNotification>>(notifications.Items
            .Where(item => item.OrderId == orderId
                && item.Status is PortalNotificationStatus.Pending or PortalNotificationStatus.Failed
                && item.Kind is PortalNotificationKind.Confirmation or PortalNotificationKind.DispositionNotice)
            .ToList());
}

/// <summary>Protokoll im Speicher.</summary>
internal sealed class MemoryPortalEventLog : IPortalEventLog
{
    public List<(string Kind, Guid? ClientId, PortalAccountId? AccountId, Guid? SubjectId, string? Detail)> Entries { get; } = [];

    public void Append(string kind, Guid? wmsClientId, PortalAccountId? accountId, Guid? subjectId, string? detail) =>
        Entries.Add((kind, wmsClientId, accountId, subjectId, detail));
}

/// <summary>Bausteine der Tests der Portalaufträge: angemeldetes Konto, Teil 1 als Attrappe, Ausgangsliste im Speicher.</summary>
internal sealed class PortalOrderTestKit
{
    public static readonly Guid TenantId = Guid.Parse("0190a000-0000-7000-8000-0000000000a1");
    public static readonly Guid ClientId = Guid.Parse("0190a000-0000-7000-8000-0000000000c1");
    public static readonly Guid OtherClientId = Guid.Parse("0190a000-0000-7000-8000-0000000000c2");
    public static readonly Guid OrderId = Guid.Parse("0190a000-0000-7000-8000-0000000000d1");
    public static readonly Guid TaskId = Guid.Parse("0190a000-0000-7000-8000-0000000000e1");
    public static readonly Guid ResponsibleId = Guid.Parse("0190a000-0000-7000-8000-0000000000f1");
    public static readonly PortalAccountId AccountId = new(Guid.Parse("0190a000-0000-7000-8000-0000000000b1"));

    /// <summary>Dienstag, 15.12.2026, 09:00 Schweizer Zeit.</summary>
    public static readonly DateTimeOffset Now = new(2026, 12, 15, 8, 0, 0, TimeSpan.Zero);

    public static readonly DateOnly Today = new(2026, 12, 15);

    public PortalOrderTestKit(params string[] functions)
    {
        Context = new PortalRequestContext();
        if (functions.Length > 0)
        {
            Context.Set(Principal(functions));
        }

        Guard = new PortalAccessGuard(Context);
        OrderNotifications = new MemoryPortalOrderNotifications(Notifications);
    }

    public PortalRequestContext Context { get; }

    public IPortalAccessGuard Guard { get; }

    public IWmsPortalOrderIntake Intake { get; } = Substitute.For<IWmsPortalOrderIntake>();

    public IWmsPortalOrderDirectory Directory { get; } = Substitute.For<IWmsPortalOrderDirectory>();

    public IPortalOrderReplays Replays { get; } = Substitute.For<IPortalOrderReplays>();

    public IPortalAccountLookup Accounts { get; } = Substitute.For<IPortalAccountLookup>();

    public MemoryPortalNotifications Notifications { get; } = new();

    public MemoryPortalOrderNotifications OrderNotifications { get; }

    public MemoryPortalEventLog Events { get; } = new();

    public PortalSettings Settings { get; } = new() { DispositionMail = "dispo@example.ch" };

    public PortalTestClock Clock { get; } = new(Now);

    public static PortalPrincipal Principal(params string[] functions) => new(
        AccountId,
        TenantId,
        ClientId,
        4711,
        new PortalRoleId(Guid.Parse("0190a000-0000-7000-8000-0000000000aa")),
        "kunde@example.ch",
        "fr",
        new PortalSessionId(Guid.Parse("0190a000-0000-7000-8000-0000000000ab")),
        new HashSet<string>(functions, StringComparer.Ordinal),
        false);

    public CreatePortalOrderHandler CreateHandler() =>
        new(Guard, Intake, Directory, Replays, Notifications, Events, Settings, Clock);

    public UpdatePortalOrderHandler UpdateHandler() =>
        new(Guard, Intake, Directory, Replays, Notifications, Events, Settings, Clock);

    public DeletePortalOrderHandler DeleteHandler() =>
        new(Guard, Intake, Directory, Replays, Notifications, OrderNotifications, Events, Clock);

    public static WmsPortalOrderInput Input(int status = 15, DateOnly? executionDate = null, IReadOnlyList<WmsPortalOrderDocument>? documents = null) => new(
        "Umzug Büro 3. Stock",
        Today,
        status,
        "REF-1",
        "KST 100",
        "Anna Muster",
        "044 000 00 00",
        "079 000 00 00",
        "anna@example.ch",
        executionDate ?? Today.AddDays(3),
        new TimeOnly(8, 0),
        "Beschreibung",
        "Bemerkungen",
        [],
        [new WmsPortalOrderLine(null, "A-100", 2m, 0m, 1, "Raum 1")],
        documents ?? []);

    public static WmsOrderRef Reference(int taskStatus = 15, DateOnly? executionDate = null) => new(
        OrderId,
        TaskId,
        7u,
        "150-00123",
        1,
        2612001L,
        Guid.Parse("0190a000-0000-7000-8000-0000000000dd"),
        ResponsibleId,
        "Umzug Büro 3. Stock",
        "anna@example.ch",
        executionDate ?? Today.AddDays(3),
        taskStatus);

    public static WmsPortalOrderView View(
        int taskStatus = 15,
        bool shown = false,
        DateOnly? closing = null,
        Guid? orderId = null,
        Guid? createdBy = null,
        int? legacyUserId = null) => new(
        orderId ?? OrderId,
        TaskId,
        7u,
        "150-00123",
        1,
        1,
        "Umzug Büro 3. Stock",
        Today,
        taskStatus,
        shown,
        closing,
        2612001L,
        "REF-1",
        "KST 100",
        "Anna Muster",
        "044 000 00 00",
        "079 000 00 00",
        "anna@example.ch",
        Today.AddDays(3),
        new TimeOnly(8, 0),
        "Beschreibung",
        "Bemerkungen",
        createdBy ?? AccountId.Value,
        [],
        [],
        [],
        legacyUserId);

    /// <summary>Teil 1 kennt den Auftrag für den eigenen Lagerkunden.</summary>
    public void KnowsOrder(WmsPortalOrderView? view = null) =>
        Directory.GetAsync(ClientId, (view ?? View()).OrderId, Arg.Any<CancellationToken>()).Returns(view ?? View());

    public void IntakeCreates(WmsOrderRef reference) =>
        Intake.CreateAsync(ClientId, Arg.Any<WmsPortalOrderInput>(), Arg.Any<WmsOrderOrigin>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(reference));

    public void IntakeUpdates(WmsOrderRef reference) =>
        Intake.UpdateAsync(ClientId, reference.OrderId, Arg.Any<uint>(), Arg.Any<WmsPortalOrderInput>(), Arg.Any<WmsOrderOrigin>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(reference));

    public void IntakeDeletes(WmsOrderRef reference) =>
        Intake.DeleteAsync(ClientId, reference.OrderId, Arg.Any<WmsOrderOrigin>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(reference));
}
