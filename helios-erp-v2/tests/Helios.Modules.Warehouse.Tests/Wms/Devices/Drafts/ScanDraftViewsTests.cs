using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Drafts;

/// <summary>Sicht der Scanliste (Entwurf «Scanner-App» 8.2; WR-S25, WR-S32, WR-S34, WR-S37) mit Ersatz der Verträge von Teil 1.</summary>
public sealed class ScanDraftViewsTests
{
    private static readonly Guid UserId = Guid.Parse("5ce00000-0000-4000-8000-000000000001");
    private static readonly Guid Client = Guid.Parse("5ce00000-0000-4000-8000-0000000000c1");
    private static readonly Guid Chair = Guid.Parse("5ce00000-0000-4000-8000-0000000000a1");
    private static readonly Guid Table = Guid.Parse("5ce00000-0000-4000-8000-0000000000a2");
    private static readonly Guid Lamp = Guid.Parse("5ce00000-0000-4000-8000-0000000000a3");
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 11, 0, 0, TimeSpan.Zero);

    private readonly IWmsItemReader items = Substitute.For<IWmsItemReader>();
    private readonly IWmsItemReadStore itemStore = Substitute.For<IWmsItemReadStore>();
    private readonly IWmsClientDirectory clients = Substitute.For<IWmsClientDirectory>();
    private readonly IWmsTaskDirectory tasks = Substitute.For<IWmsTaskDirectory>();
    private readonly IWmsDeviceOrders deviceOrders = Substitute.For<IWmsDeviceOrders>();

    public ScanDraftViewsTests()
    {
        items.GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(
        [
            new WmsItemSummary(Chair, Client, "A-100", "Bürostuhl", true),
            new WmsItemSummary(Table, Client, "A-200", "Tisch", false),
            new WmsItemSummary(Lamp, Client, "A-300", "Lampe", true),
        ]);
        itemStore.ListByIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns([Item(Chair, "A-100")]);
        clients.GetAsync(Client, Arg.Any<CancellationToken>()).Returns(new WmsClientInfo(
            Client, 4711, "KD", "Kunde AG", string.Empty, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "ZH", true, false, null));
    }

    private static WmsItem Item(Guid id, string number) => WmsItem.Create(WmsItemId.From(id), new WmsItemData(
        WmsClientId.From(Client), number, string.Empty, string.Empty, string.Empty, string.Empty, "Bürostuhl", string.Empty, null,
        null, null, null, 1, 0m, 0m, 0m, 120m, 80.5m, 75m, 0m, 0m, 0m, 0m, "schwarz", "Stoff", string.Empty,
        false, false, false, true, false, true));

    private ScanDraftViews Views() => new(items, itemStore, clients, tasks, deviceOrders);

    [Fact]
    public async Task Freie_Funktion_zeigt_Artikel_mit_BLH_Farbe_Material_neuester_zuerst()
    {
        var draft = ScanDraft.OpenFree(ScanDraftId.New(), UserId, ScanFunction.StoreIn);
        draft.AddLine(Guid.NewGuid(), "SN-1", null, Chair, true, 1, false, false, Now, 2000);
        draft.AddLine(Guid.NewGuid(), "M-1", null, Table, false, 4, false, false, Now, 2000);

        var view = await Views().BuildAsync(draft, Now, CancellationToken.None);

        view.Title.Should().Be("Einlagern");
        view.Items.Select(item => item.ItemNumber).Should().Equal("A-200", "A-100");
        view.Items[1].Should().BeEquivalentTo(new
        {
            ItemName = "Bürostuhl",
            IsSerial = true,
            Scanned = 1m,
            Dimensions = "80.5/120/75",
            Color = "schwarz",
            Material = "Stoff",
            State = OrderLineState.Open,
        });
        view.CanComplete.Should().BeFalse("Einlagern verlangt einen Platz");
        view.UpdatedAt.Should().Be(Now);
    }

    [Fact]
    public async Task Hinzufuegen_zeigt_Lagerkunde_und_gewaehlten_Artikel()
    {
        var draft = ScanDraft.OpenFree(ScanDraftId.New(), UserId, ScanFunction.AddSerials);
        draft.SelectItem(Client, Chair);
        draft.AddLine(Guid.NewGuid(), "NEU-1", null, Chair, true, 1, false, false, Now, 2000);

        var view = await Views().BuildAsync(draft, null, CancellationToken.None);

        (view.ClientName, view.ItemName, view.CanComplete).Should().Be(("Kunde AG", "A-100 Bürostuhl", true));
    }

    [Fact]
    public async Task Auftrag_zeigt_Soll_Ist_Farbe_Faecher_und_Fremdartikel()
    {
        var taskId = Guid.NewGuid();
        var draft = ScanDraft.OpenForTask(ScanDraftId.New(), UserId, ScanFunction.OrderIssue, Guid.NewGuid(), taskId);
        draft.AddLine(Guid.NewGuid(), "SN-1", null, Chair, true, 1, false, false, Now, 2000);
        draft.AddLine(Guid.NewGuid(), "SN-2", null, Chair, true, 1, false, false, Now, 2000);
        draft.AddLine(Guid.NewGuid(), "SN-9", null, Lamp, true, 1, true, false, Now, 2000);
        tasks.GetTaskAsync(taskId, Arg.Any<CancellationToken>()).Returns(new WmsTaskView(
            taskId, draft.OrderId!.Value, 15_000_123, 2, "Etappe", new DateOnly(2026, 12, 16), true, 20, "Umzug", string.Empty,
            string.Empty, null, null, null, string.Empty, false, Client, "Kunde AG", null, UserId, "Hans Muster", WmsDirection.Issue));
        deviceOrders.GetLinesAsync(taskId, WmsDirection.Issue, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new WmsTaskLines(
            taskId, draft.OrderId!.Value, Client, "Umzug",
            [
                Line(taskId, Chair, "A-100", true, 2, [new WmsLocationHint("ZH-1-A-01", 3)]),
                Line(taskId, Table, "A-200", false, 5, []),
            ]));

        var view = await Views().BuildAsync(draft, null, CancellationToken.None);

        view.Title.Should().StartWith("Auftrag Auslagern ").And.EndWith("-M2");
        view.ClientName.Should().Be("Kunde AG");
        view.Items.Select(item => (item.ItemNumber, item.Ordered, item.Scanned, item.State)).Should().Equal(
            ("A-100", (decimal?)2m, 2m, OrderLineState.Complete),
            ("A-200", (decimal?)5m, 0m, OrderLineState.Open),
            ("A-300", (decimal?)null, 1m, OrderLineState.Foreign));
        view.Items[0].LocationHints.Should().Equal("ZH-1-A-01 (3)");
        view.CanComplete.Should().BeTrue();
    }

    [Fact]
    public async Task Auftrag_Einlagern_zwischengespeichert_und_Abschluss_erst_ohne_offene_Zeilen()
    {
        var taskId = Guid.NewGuid();
        var draft = ScanDraft.OpenForTask(ScanDraftId.New(), UserId, ScanFunction.OrderReceipt, Guid.NewGuid(), taskId);
        draft.AddLine(Guid.NewGuid(), "SN-1", null, Chair, true, 1, false, false, Now, 2000);
        draft.SetTarget(Guid.NewGuid(), "ZH-1-A-01");
        draft.CommitBatch();
        deviceOrders.GetLinesAsync(taskId, WmsDirection.Receipt, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new WmsTaskLines(
            taskId, draft.OrderId!.Value, Client, "Umzug", [Line(taskId, Chair, "A-100", true, 2, [])]));

        var committed = await Views().BuildAsync(draft, null, CancellationToken.None);
        draft.AddLine(Guid.NewGuid(), "SN-2", null, Chair, true, 1, false, false, Now, 2000);
        var open = await Views().BuildAsync(draft, null, CancellationToken.None);

        committed.Items[0].State.Should().Be(OrderLineState.Committed);
        committed.Items[0].Lines.Should().ContainSingle().Which.TargetCode.Should().Be("ZH-1-A-01");
        committed.CanComplete.Should().BeTrue();
        open.UncommittedCount.Should().Be(1);
        open.CanComplete.Should().BeFalse();
    }

    [Fact]
    public async Task Auftrag_zeigt_nur_offene_Positionen_abgeschlossene_ohne_Soll()
    {
        // Original zeigt nur Stand 15 bis 21 (usp_WMS_SD_ORDE_GetOrderDetailList.sql:92); S3 rechnet ebenso.
        var taskId = Guid.NewGuid();
        var draft = ScanDraft.OpenForTask(ScanDraftId.New(), UserId, ScanFunction.OrderIssue, Guid.NewGuid(), taskId);
        draft.AddLine(Guid.NewGuid(), "SN-9", null, Lamp, true, 1, true, false, Now, 2000);
        deviceOrders.GetLinesAsync(taskId, WmsDirection.Issue, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new WmsTaskLines(
            taskId, draft.OrderId!.Value, Client, "Umzug",
            [
                Line(taskId, Chair, "A-100", true, 2, [], WmsProcessingState.Completed),
                Line(taskId, Table, "A-200", false, 5, [], WmsProcessingState.Open),
                Line(taskId, Table, "A-200", false, 3, [], WmsProcessingState.Completed),
                Line(taskId, Lamp, "A-300", true, 1, [], WmsProcessingState.Completed),
            ]));

        var view = await Views().BuildAsync(draft, null, CancellationToken.None);

        view.Items.Select(item => (item.ItemNumber, item.Ordered, item.Scanned, item.State)).Should().Equal(
            ("A-200", (decimal?)5m, 0m, OrderLineState.Open),
            ("A-300", (decimal?)null, 1m, OrderLineState.Foreign));
    }

    private static WmsTaskLineView Line(
        Guid taskId,
        Guid itemId,
        string number,
        bool serial,
        decimal quantity,
        IReadOnlyList<WmsLocationHint> hints,
        WmsProcessingState state = WmsProcessingState.InProgress) =>
        new(Guid.NewGuid(), taskId, itemId, number, "Artikel " + number, serial, false, 1, quantity, 0m, 0m, string.Empty,
            state, false, hints);
}
