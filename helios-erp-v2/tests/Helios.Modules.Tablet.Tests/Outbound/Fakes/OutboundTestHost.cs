using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Common.Ports;
using Helios.Modules.Tablet.Application.Outbound;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Returns;
using Helios.Modules.Tablet.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helios.Modules.Tablet.Tests.Outbound.Fakes;

/// <summary>Erfundene Etappen, Ressourcen und Artikel (keine Werte aus Originaldateien).</summary>
internal static class OutboundSamples
{
    public const int OrderNumber = 30000017;
    public const int TaskNumber = 2;
    public const string OrderId = "300-00017-A2";
    public const int LeaderNumber = 123456;

    /// <summary>Der eingestellte Mandant (<c>Helios:Tablet:TenantId</c>).</summary>
    public static readonly Guid TenantId = Guid.Parse("99999999-0000-4000-8000-000000000001");

    /// <summary>Eine zweite Firma der Anmeldung.</summary>
    public static readonly Guid OtherTenantId = Guid.Parse("99999999-0000-4000-8000-000000000002");

    public static readonly Guid TaskId = Guid.Parse("11111111-0000-4000-8000-000000000001");
    public static readonly Guid LeaderAssignment = Guid.Parse("22222222-0000-4000-8000-000000000001");
    public static readonly Guid HelperAssignment = Guid.Parse("22222222-0000-4000-8000-000000000002");
    public static readonly Guid AgencyAssignment = Guid.Parse("22222222-0000-4000-8000-000000000003");
    public static readonly Guid VehicleAssignment = Guid.Parse("22222222-0000-4000-8000-000000000004");
    public static readonly Guid AgencyVehicleAssignment = Guid.Parse("22222222-0000-4000-8000-000000000005");
    public static readonly Guid PartnerAssignment = Guid.Parse("22222222-0000-4000-8000-000000000006");
    public static readonly Guid Leader = Guid.Parse("33333333-0000-4000-8000-000000000001");
    public static readonly Guid Helper = Guid.Parse("33333333-0000-4000-8000-000000000002");
    public static readonly Guid AgencyEmployee = Guid.Parse("33333333-0000-4000-8000-000000000003");
    public static readonly Guid Truck = Guid.Parse("44444444-0000-4000-8000-000000000001");
    public static readonly Guid AgencyVan = Guid.Parse("44444444-0000-4000-8000-000000000002");
    public static readonly Guid PartnerTruck = Guid.Parse("44444444-0000-4000-8000-000000000003");
    public static readonly Guid Boxes = Guid.Parse("55555555-0000-4000-8000-000000000001");
    public static readonly Guid Paper = Guid.Parse("55555555-0000-4000-8000-000000000002");
    public static readonly Guid Storage = Guid.Parse("55555555-0000-4000-8000-000000000003");
    public static readonly Guid Service = Guid.Parse("55555555-0000-4000-8000-000000000004");
    public static readonly Guid Function = Guid.Parse("66666666-0000-4000-8000-000000000001");

    public static TabletTaskSource Task(
        Guid? taskId = null,
        int orderNumber = OrderNumber,
        int taskNumber = TaskNumber,
        int transferStatus = 1,
        int leaderNumber = LeaderNumber,
        DateOnly? dateFrom = null) => new(
        taskId ?? TaskId,
        Guid.Parse("77777777-0000-4000-8000-000000000001"),
        orderNumber,
        taskNumber,
        25,
        transferStatus,
        ShowInScheduling: true,
        AssignmentCount: 8,
        IsDossierActive: true,
        IsOpportunitySlip: false,
        dateFrom ?? new DateOnly(2026, 11, 27),
        null,
        new TimeOnly(7, 0),
        new TimeOnly(16, 30),
        new TimeOnly(8, 0),
        0.5m,
        301,
        "4711",
        new TabletCustomerSource("Muster", "Anna", "12345"),
        new TabletPersonSource("Sachbearbeiterin", "044 000 00 01"),
        new TabletPersonSource("Berater", "044 000 00 02"),
        new TabletPersonSource("Kontakt", "079 000 00 03"),
        "kontakt@example.invalid",
        "Bestellung 9",
        "20 m3",
        "Bemerkung der Disposition",
        "Decken",
        "Lift reservieren",
        "Klavier",
        string.Empty,
        string.Empty,
        "1 LKW",
        "3 Mitarbeiter",
        [
            new TabletTaskAddressSource(2, 2, string.Empty, "Neu", "Anna", "Seeweg 2", string.Empty, "8800", "Thalwil", "CH", "3. Stock", string.Empty, string.Empty, string.Empty),
            new TabletTaskAddressSource(1, 1, string.Empty, "Alt", "Anna", "Bahnhofstrasse 1", string.Empty, "8000", "Zürich", string.Empty, "EG", string.Empty, string.Empty, string.Empty),
        ],
        [
            Person(LeaderAssignment, Leader, 1, leaderNumber, "Muster, Hans", "Chauffeur", 1, isLeader: true, legacyId: 7_000_001),
            Person(HelperAssignment, Helper, 1, 234567, "Beispiel, Eva", "Packer", 2),
            Person(AgencyAssignment, AgencyEmployee, 3, 345678, "Kurz", "Packer", 2, legacyId: 7_000_003),
            Person(Guid.NewGuid(), Guid.NewGuid(), 1, 456789, "Ohne, Funktion", string.Empty, 3, withFunction: false),
            Person(Guid.NewGuid(), Guid.NewGuid(), 1, 567890, "Nicht, Disponiert", "Packer", 2, scheduled: false),
            Vehicle(VehicleAssignment, Truck, 2, 10017, 17, "LKW gross", "ZH 1", legacyId: 7_000_004),
            Vehicle(AgencyVehicleAssignment, AgencyVan, 4, 4, 4, string.Empty, string.Empty, name: "Agenturwagen", legacyId: 7_000_005),
            Vehicle(PartnerAssignment, PartnerTruck, 2, 99999, 99, "Partner AG", string.Empty, legacyId: 7_000_006),
        ],
        [
            new TabletTaskPositionSource(Guid.NewGuid(), Boxes, 901, "1001", "Umzugskarton", "Stk", 3, false, 12m),
            new TabletTaskPositionSource(Guid.NewGuid(), Paper, 902, "1002", "Packpapier", "kg", 1, false, 1.5m),
            new TabletTaskPositionSource(Guid.NewGuid(), Storage, 903, "1003", "Lagermiete", "Mt", 3, true, 1m),
            new TabletTaskPositionSource(Guid.NewGuid(), Service, 904, "2001", "Dienstleistung", "Std", 2, false, 8m),
        ]);

    public static TabletTaskAssignmentSource Person(
        Guid assignmentId,
        Guid resourceId,
        int kind,
        int number,
        string name,
        string function,
        int sort,
        bool isLeader = false,
        bool scheduled = true,
        bool withFunction = true,
        int? legacyId = null) => new(
        assignmentId,
        legacyId,
        kind,
        resourceId,
        withFunction ? Function : null,
        function,
        sort,
        isLeader,
        scheduled,
        new TimeOnly(7, 0),
        new TimeOnly(16, 30),
        number,
        null,
        name,
        false,
        string.Empty,
        string.Empty);

    public static TabletTaskAssignmentSource Vehicle(
        Guid assignmentId,
        Guid resourceId,
        int kind,
        int number,
        int resourceLegacyId,
        string description,
        string plate,
        string? name = null,
        int? legacyId = null) => new(
        assignmentId,
        legacyId,
        kind,
        resourceId,
        Function,
        "Lastwagen",
        1,
        false,
        true,
        null,
        null,
        number,
        resourceLegacyId,
        name ?? description,
        false,
        description,
        plate);

    public static List<TabletEmployeeSource> Employees() =>
    [
        new(Leader, TabletResourceKinds.Employee, LeaderNumber, "Hans", "Muster", 301, "Festangestellter", false, true),
        new(Helper, TabletResourceKinds.Employee, 234567, "Eva", "Beispiel", 301, "Taglöhner", false, true),
        new(AgencyEmployee, TabletResourceKinds.AgencyEmployee, 345678, "Agentur Nord", "Kurz", 302, string.Empty, false, false),
        new(Guid.NewGuid(), TabletResourceKinds.Employee, 0, "Ohne", "Nummer", null, "Festangestellter", false, true),
    ];

    public static List<TabletVehicleSource> Vehicles() =>
    [
        new(Truck, TabletResourceKinds.Vehicle, 17, 10017, "LKW gross", "ZH 1", 301, "Lastwagen", false, true),
        new(PartnerTruck, TabletResourceKinds.Vehicle, 99, 99999, "Partner AG", string.Empty, 301, "Lastwagen", false, true),
        new(AgencyVan, TabletResourceKinds.AgencyVehicle, 4, 4, "Agenturwagen", string.Empty, null, "Lieferwagen", false, true),
    ];

    public static List<TabletItemSource> Items() =>
    [
        new(Boxes, 901, "1001", "Umzugskarton", "Stk", 3, "Miete", true),
        new(Paper, 902, "1002", "Packpapier", "kg", 1, "Verkauf", true),
    ];
}

/// <summary>Alles, was der Ausgang braucht, im Arbeitsspeicher; Zeit und Rechte stellt der Test.</summary>
internal sealed class OutboundTestHost
{
    public OutboundTestHost(bool dryRun = false, bool enabled = true, params string[] permissions)
    {
        Options = new TabletOptions
        {
            Enabled = enabled,
            OutboundEnabled = enabled,
            DryRun = dryRun,
            OutboundFolder = @"C:\helios-test\Dispo2XOR",
            DryRunFolder = @"C:\helios-test\Probe",
            CompareFolder = @"C:\helios-test\Vergleich",
            CompanyFileKey = "1",
            PortalCompanyId = 10_000_001,
            TenantId = OutboundSamples.TenantId,
            MasterDataLeadMinutes = 5,
            StuckAfterMinutes = 30,
            AutoCloseAfterMonths = 2,
            KeepContentDays = 90,
        };
        Clock = new FakeClock(new DateTime(2026, 11, 26, 17, 0, 0, DateTimeKind.Utc));
        Folder = new InMemoryTabletFolder { Now = Clock.Now };
        FolderPort = new FlakyTabletFolder(Folder);
        Orders = new FakeOrderSource();
        Writer = new FakeOrderWriter(Orders);
        User = new FakeCurrentUser(permissions.Length > 0 ? permissions : [TabletPermissions.Send, TabletPermissions.Run, TabletPermissions.Admin]);
        Resources.Employees.AddRange(OutboundSamples.Employees());
        Resources.Vehicles.AddRange(OutboundSamples.Vehicles());
        Items.Items.AddRange(OutboundSamples.Items());
        UnitOfWork.Tracked.Add(Known);
    }

    public TabletOptions Options { get; set; }

    public FakeClock Clock { get; }

    public InMemoryTabletFolder Folder { get; }

    public FlakyTabletFolder FolderPort { get; }

    public InMemoryRuns Runs { get; } = new();

    public InMemoryFiles Files { get; } = new();

    public InMemoryTransfers Transfers { get; } = new();

    public InMemoryEvents Events { get; } = new();

    public InMemoryKnownNumbers Known { get; } = new();

    public InMemoryExternalKeys Keys { get; } = new InMemoryExternalKeys().WithCounters();

    public FakeUnitOfWork UnitOfWork { get; } = new();

    public FakeTenantContext Tenant { get; } = new(OutboundSamples.TenantId);

    public FakeOrderSource Orders { get; }

    public FakeOrderWriter Writer { get; }

    public FakeResourceSource Resources { get; } = new();

    public FakeItemSource Items { get; } = new();

    public FakeCurrentUser User { get; set; }

    public TabletOutboundEngine Engine => new(
        Options,
        Orders,
        Writer,
        Resources,
        Items,
        FolderPort,
        Keys,
        Keys,
        Known,
        Runs,
        Files,
        Transfers,
        Events,
        UnitOfWork,
        UnitOfWork,
        Clock,
        Tenant,
        NullLogger<TabletOutboundEngine>.Instance);

    /// <summary>Alle Personalnummern der Beispiele sind XOR bekannt (eine Liste wurde früher gesendet).</summary>
    public OutboundTestHost KnowAllEmployees()
    {
        Known.MarkSentAsync([OutboundSamples.LeaderNumber, 234567, 345678], Clock.Now.AddDays(-1), CancellationToken.None).GetAwaiter().GetResult();
        Known.AcceptChanges();
        return this;
    }

    public void Advance(TimeSpan span)
    {
        Clock.Advance(span);
        Folder.Now = Clock.Now;
    }

    /// <summary>XOR holt alle Dateien im Ordner «Dispo2XOR» ab (verarbeitet und löscht sie).</summary>
    public void XorPicksUpAll()
    {
        foreach (var name in Folder.Names(TabletFolderKind.Outbound))
        {
            Folder.DeleteAsync(TabletFolderKind.Outbound, name, CancellationToken.None).GetAwaiter().GetResult();
        }
    }

    public TransferTaskNowHandler TransferTaskNow() => new(Engine, User);

    public ResendTaskHandler ResendTask() => new(Engine, Writer, Transfers, User);

    public SendMasterDataHandler SendMasterData() => new(Engine, User);

    public ProcessOutboundQueueHandler Queue() => new(Engine, User);

    public WithdrawOutboundFileHandler Withdraw() => new(Engine, User);

    public RunNightlyTransferHandler Nightly() => new(Engine, Orders, Runs, User);

    public InitializeExternalKeysHandler InitializeKeys() => new(Resources, Items, Keys, User);

    public CompareOutboundFilesHandler Compare() => new(Options, Engine, Orders, Resources, Items, FolderPort, User);

    public IReadOnlyList<string> OutboundNames => Folder.Names(TabletFolderKind.Outbound);

    public static string Text(byte[] bytes) => new System.Text.UTF8Encoding(false).GetString(bytes);

    public static string Prefix(int fileKind) => TabletFileNames.Prefix(fileKind);
}
