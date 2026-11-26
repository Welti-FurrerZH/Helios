using FluentResults;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Common.Ports;
using Helios.Modules.Tablet.Application.Inbound;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Modules.Tablet.Domain.Keys;
using Helios.Modules.Tablet.Domain.Returns;
using Helios.Modules.Tablet.Tests.Domain;
using Helios.Modules.Tablet.Tests.Fakes;

namespace Helios.Modules.Tablet.Tests.Inbound;

/// <summary>
/// Alles, was die Befehle des Eingangs brauchen, im Arbeitsspeicher. Jeder Aufruf von <see cref="Receive"/>,
/// <see cref="Book"/> usw. entspricht einem neuen Scope (neue Lauf-Klammer); die «Datenbank» bleibt.
/// </summary>
internal sealed class InboundHost
{
    public const string OrderId = "300-00017-A2";
    public const string FileName = "export_300-00017-A2.xml";
    public const int OrderNumber = 30_000_017;
    public const int TaskNumber = 2;

    public static readonly Guid TaskId = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    public static readonly Guid Leader = Guid.Parse("00000000-0000-0000-0000-0000000000e1");
    public static readonly Guid Truck = Guid.Parse("00000000-0000-0000-0000-0000000000f1");
    public static readonly Guid LeaderAssignment = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
    public static readonly Guid TruckAssignment = Guid.Parse("00000000-0000-0000-0000-0000000000b3");
    public static readonly Guid Function = Guid.Parse("00000000-0000-0000-0000-0000000000c1");
    public static readonly Guid Box = Guid.Parse("00000000-0000-0000-0000-0000000000d1");
    public static readonly Guid BoxPosition = Guid.Parse("00000000-0000-0000-0000-0000000000d9");
    public static readonly Guid LeaderRow = Guid.Parse("00000000-0000-0000-0000-000000000071");

    public static readonly byte[] SignatureBytes = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];
    public static readonly byte[] PdfBytes = [.. "%PDF-1.4 "u8.ToArray(), .. new byte[80]];

    public InboundHost()
    {
        Folder.Now = Clock.UtcNow.UtcDateTime;
        Orders.Tasks[(OrderNumber, TaskNumber)] = TaskState();
        RegisterTruckAssignmentKey();
        Resources.Known.Add(new TabletResourceMatch(TabletResourceKinds.Employee, 123456, Leader));
        Items.Items.Add(new TabletItemSource(Box, 901, "1001", "Umzugskarton", "Stk", 3, "Miete", true));
    }

    public TabletOptions Options { get; set; } = new()
    {
        Enabled = true,
        InboundEnabled = true,
        DryRun = false,
        PortalCompanyId = 10_000_001,
        InboundFolder = @"C:\Probe\XOR2Dispo",
        ArchiveFolder = @"C:\Probe\Archiv",
        ErrorFolder = @"C:\Probe\Fehler",
        CompareFolder = @"C:\Probe\Vergleich",
        MaxInboundAttempts = 3,
    };

    public FakeClock Clock { get; } = new();

    public InMemoryTabletFolder Folder { get; } = new();

    public FakeInboundRepository Inbound { get; } = new();

    public FakeAttachmentRepository Attachments { get; } = new();

    public FakeAttachmentNames AttachmentNames { get; } = new();

    public FakeEventRepository Events { get; } = new();

    public FakeTransferRepository Transfers { get; } = new();

    public FakeRunRepository Runs { get; } = new();

    public FakeUnitOfWork UnitOfWork { get; } = new();

    public FakeStepLock StepLock { get; } = new();

    public FakeExternalKeys Keys { get; } = new();

    public FakeOrderSource Orders { get; } = new();

    public FakeOrderWriter Writer { get; } = new();

    public FakeResourceSource Resources { get; } = new();

    public FakeItemSource Items { get; } = new();

    public FakeReportRowSource RowSource { get; } = new() { IsAvailable = false };

    public FakeCurrentUser User { get; set; } = new(TabletPermissions.Run, TabletPermissions.Send, TabletPermissions.Admin, TabletInboundRules.FeedbackViewPermission);

    /// <summary>Stand der Etappe: Teamleiter (alter Schlüssel der Zuteilung 7777001), Lastwagen (neuer Schlüssel 55501), Karton mit Position.</summary>
    public static TabletTaskState TaskState(params TabletStateReportRow[] reportRows) => new(
        TaskId,
        OrderNumber,
        TaskNumber,
        new DateOnly(2026, 11, 26),
        null,
        5,
        "Muster AG",
        [
            new TabletStateAssignment(LeaderAssignment, 7_777_001, TabletResourceKinds.Employee, Leader, Function, new DateOnly(2026, 11, 26), new DateOnly(2026, 11, 26)),
            new TabletStateAssignment(TruckAssignment, null, TabletResourceKinds.Vehicle, Truck, null, new DateOnly(2026, 11, 26), new DateOnly(2026, 11, 26)),
        ],
        [new TabletStatePosition(BoxPosition, Box, 0m)],
        reportRows);

    /// <summary>Rückdatei: Teamleiter 8.5 Std. (Pause 0.5), Lastwagen 120 km, 10 Kartons, ein Rapporttext, ein PDF, Unterschrift.</summary>
    public static byte[] ReturnFile(string? extraInfo = null, string hours = "8.5", int companyId = 10_000_001)
    {
        var signature = Convert.ToBase64String(SignatureBytes);
        var pdf = Convert.ToBase64String(PdfBytes);
        var body = $"""
            <ORDER ORDER_ID="{OrderId}" SIGNER="Kunde Muster" SIGNATURE="{signature}" FREE1="07:00:00" FREE2="16:30:00" />
            <POSITION ORDER_ID="{OrderId}" POSTYPE_ID="2" POS_ID="3" ITEM_ID="XS-7777001" DESCRIPTION2="123456" QUANTITY_REAL="{hours}" QUANTITY_GET="0.5" FREE1="07:00:00" FREE2="16:30:00" />
            <POSITION ORDER_ID="{OrderId}" POSTYPE_ID="3" POS_ID="1" ITEM_ID="55501" DESCRIPTION2="17" QUANTITY_REAL="120" QUANTITY_GET="" FREE1="" FREE2="" />
            <POSITION ORDER_ID="{OrderId}" POSTYPE_ID="1" POS_ID="5" ITEM_ID="901" DESCRIPTION2="" QUANTITY_REAL="10" QUANTITY_GET="" FREE1="" FREE2="" />
            <INFO ORDER_ID="{OrderId}" INFOTYPE_ID="3" DESCRIPTION1="Alles in Ordnung" DESCRIPTION2="" />
            <INFO ORDER_ID="{OrderId}" INFOTYPE_ID="5" DESCRIPTION1="Bilddokumentation.pdf" DESCRIPTION2="{pdf}" />
            {extraInfo ?? string.Empty}
            """;
        var bytes = TabletSamples.ReturnFile(body);
        return companyId == 10_000_001
            ? bytes
            : System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(bytes).Replace("comp_id=\"10000001\"", $"comp_id=\"{companyId}\"", StringComparison.Ordinal));
    }

    /// <summary>Legt eine Rückdatei in «XOR2Dispo», ruhend seit einer Minute.</summary>
    public void Put(byte[] content, string name = FileName) =>
        Folder.Put(TabletFolderKind.Inbound, name, content, Folder.Now.AddMinutes(-1));

    /// <summary>Der neue Schlüssel des Lastwagens (Art 4: Zuteilung) ist in <c>tablet.external_keys</c> eingetragen.</summary>
    public void RegisterTruckAssignmentKey() => Keys.Keys[(ExternalKeyKinds.Assignment, 55_501)] = TruckAssignment;

    public TabletInboundRunLog RunLog() => new(Runs, Clock);

    public TabletInboundFiles Files() => new(Folder, Clock);

    public TabletReturnBooker Booker(TabletInboundRunLog? log = null) => new(
        Options,
        Orders,
        Writer,
        new TabletReturnLookupResolver(Keys, Resources, Items),
        Inbound,
        Attachments,
        AttachmentNames,
        Events,
        Transfers,
        Files(),
        log ?? RunLog(),
        UnitOfWork,
        Clock);

    public Task<Result<int>> Receive() =>
        new ReceiveReturnFilesHandler(Options, Folder, Inbound, Attachments, Events, Files(), RunLog(), UnitOfWork, Clock, User)
            .Handle(new ReceiveReturnFiles(), CancellationToken.None);

    public Task<Result<ReturnBookingDto>> Book(Guid messageId)
    {
        var log = RunLog();
        return new BookReturnMessageHandler(Options, Inbound, Booker(log), log, User).Handle(new BookReturnMessage(messageId), CancellationToken.None);
    }

    public Task<Result<ReturnBookingDto>> Retry(Guid messageId)
    {
        var log = RunLog();
        return new RetryReturnMessageHandler(Options, Inbound, Booker(log), log, StepLock, UnitOfWork, User).Handle(new RetryReturnMessage(messageId), CancellationToken.None);
    }

    public Task<Result<InboundCompareReportDto>> Compare() =>
        new CompareInboundFilesHandler(Options, Folder, Orders, new TabletReturnLookupResolver(Keys, Resources, Items), RowSource, RunLog(), User)
            .Handle(new CompareInboundFiles(), CancellationToken.None);

    public Task<Result<TaskTabletReturnDto?>> GetReturn(Guid taskId) =>
        new GetTaskTabletReturnHandler(Inbound, Attachments, Transfers, User).Handle(new GetTaskTabletReturn(taskId), CancellationToken.None);

    public Task<Result<TabletAttachmentDto>> GetAttachment(Guid attachmentId) =>
        new GetTabletAttachmentHandler(Attachments, User).Handle(new GetTabletAttachment(attachmentId), CancellationToken.None);

    /// <summary>Einlesen und die eine neue Rückdatei zurückgeben.</summary>
    public async Task<TabletInboundMessage> ReceiveOneAsync(byte[]? content = null)
    {
        var before = Inbound.Messages.Count;
        Put(content ?? ReturnFile());
        var received = await Receive();
        if (received.IsFailed || received.Value != 1 || Inbound.Messages.Count != before + 1)
        {
            throw new InvalidOperationException("Die Rückdatei wurde nicht aufgenommen.");
        }

        return Inbound.Messages[^1];
    }

    /// <summary>Die Zeit läuft (Eingang der nächsten Datei liegt später).</summary>
    public void Advance(TimeSpan span)
    {
        Clock.UtcNow = Clock.UtcNow.Add(span);
        Folder.Now = Clock.UtcNow.UtcDateTime;
    }
}
