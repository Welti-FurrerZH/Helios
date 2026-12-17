using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Application.Wms.Devices.Functions;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Tests.Wms.Devices.Drafts;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;
using static Helios.Modules.Warehouse.Tests.Wms.Devices.Functions.ScannerFunctionTestKit;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Functions;

/// <summary>
/// Auswahllisten und Artikelwahl am Scanner (Entwurf «Scanner-App» 5.6, 5.9, WR-S06, WR-S40)
/// und der Weg eines Scans und Abschlusses durch die Befehle von S1 mit den Regeln von S4.
/// </summary>
public sealed class ScannerFunctionHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);

    private readonly ScannerFunctionTestKit kit = new();
    private readonly MemoryScanDrafts drafts = new();
    private readonly PlainScanDraftViews views = new();
    private readonly IWmsClientDirectory clients = Substitute.For<IWmsClientDirectory>();
    private readonly IWmsItemCatalog catalog = Substitute.For<IWmsItemCatalog>();
    private readonly IDateTimeProvider clock = Substitute.For<IDateTimeProvider>();

    public ScannerFunctionHandlerTests()
    {
        clock.UtcNow.Returns(Now);
        clients.GetAsync(default, default).ReturnsForAnyArgs((WmsClientInfo?)null);
        clients.GetAsync(ClientId, Arg.Any<CancellationToken>()).Returns(Client(ClientId, "KUA"));
        clients.GetAsync(OtherClientId, Arg.Any<CancellationToken>()).Returns(Client(OtherClientId, string.Empty));
    }

    private static WmsClientInfo Client(Guid id, string abbreviation) =>
        new(id, 4711, abbreviation, "Kunde AG", string.Empty, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "ZH", true, false, null);

    private ScanDraft Stored(ScanFunction function)
    {
        var draft = Draft(function);
        drafts.Add(draft);
        return draft;
    }

    private SelectScannerItemHandler Select(ICurrentUser user) => new(drafts, views, clients, kit.Items, clock, user);

    [Fact]
    public async Task Client_list_shows_the_device_clients_by_name_and_needs_edit_WR_S06()
    {
        clients.ListForDevicesAsync(Arg.Any<CancellationToken>()).Returns(
            [new WmsClientOption(OtherClientId, "ZZ", "Zürcher Museum"), new WmsClientOption(ClientId, "AA", "Archiv AG")]);

        var listed = await new ListScannerClientsHandler(clients, User()).Handle(new ListScannerClients(), CancellationToken.None);
        var refused = await new ListScannerClientsHandler(clients, User(WmsScannerPermissions.View)).Handle(new ListScannerClients(), CancellationToken.None);

        listed.Value.Should().Equal(new ScannerOptionDto(ClientId, "Archiv AG"), new ScannerOptionDto(OtherClientId, "Zürcher Museum"));
        refused.Errors[0].Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Group_list_is_sorted_by_name()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        catalog.ListGroupOptionsAsync(ClientId, WmsValues.DefaultLanguage, Arg.Any<CancellationToken>())
            .Returns([new WmsGroupOption(second, "Vitrinen"), new WmsGroupOption(first, "Bilder")]);

        var listed = await new ListScannerGroupsHandler(catalog, User()).Handle(new ListScannerGroups(ClientId), CancellationToken.None);

        listed.Value.Select(option => option.Label).Should().Equal("Bilder", "Vitrinen");
    }

    // Die Artikelliste von «Hinzufügen» (nur mit Seriennummern, Filter vor der Grenze) prüft SourceChoiceItemListTests.

    [Fact]
    public async Task Selecting_an_item_sets_client_and_item_and_a_change_clears_the_list_WR_S40()
    {
        var draft = Stored(ScanFunction.AddSerials);

        var first = await Select(User()).Handle(new SelectScannerItem(draft.Id.Value, ClientId, SerialItemId), CancellationToken.None);
        Scanned(draft, "SN-1", SerialItemId);
        var same = await Select(User()).Handle(new SelectScannerItem(draft.Id.Value, ClientId, SerialItemId), CancellationToken.None);
        var changed = await Select(User()).Handle(new SelectScannerItem(draft.Id.Value, ClientId, OtherSerialItemId), CancellationToken.None);

        first.Value.ClientId.Should().Be(ClientId);
        first.Value.ItemId.Should().Be(SerialItemId);
        same.Value.Items.Should().ContainSingle("dieselbe Wahl ändert nichts");
        changed.Value.ItemId.Should().Be(OtherSerialItemId);
        changed.Value.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Client_alone_lets_the_item_number_scan_choose_the_item_and_a_group_change_drops_it_WR_S40()
    {
        // Abgleich W6: Heute genügt der Mandant für das Artikel-Etikett (AddViewModel.cs:328-341); ein Wechsel von
        // Mandant oder Gruppe nimmt Artikel und Seriennummern weg (:383-398). Vorher verlangte der Server einen Artikel.
        var draft = Stored(ScanFunction.AddSerials);
        var classifier = new TestClassifier
        {
            Classify = (_, _) => ItemNumber("A-110", new WmsItemOption(OtherSerialItemId, Guid.Empty, "A-110", "Sockel", true)),
        };
        var submit = new SubmitScanHandler(
            drafts, classifier, kit.Policies, views, Substitute.For<IWmsTaskDirectory>(), new WmsScannerSettings(), clock, User());

        var chosen = await Select(User()).Handle(new SelectScannerItem(draft.Id.Value, ClientId, null), CancellationToken.None);
        var selected = await submit.Handle(new SubmitScan(draft.Id.Value, Guid.NewGuid(), "ART-110", "QR_CODE", null, ScanConfirmation.None), CancellationToken.None);
        Scanned(draft, "SN-1", OtherSerialItemId);
        var groupChanged = await Select(User()).Handle(new SelectScannerItem(draft.Id.Value, ClientId, null), CancellationToken.None);
        var refused = await Select(User()).Handle(new SelectScannerItem(draft.Id.Value, OtherClientId, null), CancellationToken.None);

        chosen.Value.ClientId.Should().Be(ClientId);
        chosen.Value.ItemId.Should().BeNull();
        classifier.LastContext.Should().Be(new ScanContext(ScanFunction.AddSerials, ClientId));
        selected.Value.Verdict.Should().Be(ScanVerdict.ItemSelected);
        selected.Value.Draft.ItemId.Should().Be(OtherSerialItemId);
        groupChanged.Value.ClientId.Should().Be(ClientId);
        groupChanged.Value.ItemId.Should().BeNull();
        groupChanged.Value.Items.Should().BeEmpty();
        refused.Errors[0].Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(ScannerFunctionRuleNames.ClientNotAvailable);
        draft.ClientId.Should().Be(ClientId);
    }

    [Fact]
    public void Item_may_be_left_out_but_not_empty()
    {
        var validator = new SelectScannerItemValidator();

        validator.Validate(new SelectScannerItem(Guid.NewGuid(), ClientId, null)).IsValid.Should().BeTrue();
        validator.Validate(new SelectScannerItem(Guid.NewGuid(), ClientId, Guid.Empty)).IsValid.Should().BeFalse();
        validator.Validate(new SelectScannerItem(Guid.NewGuid(), Guid.Empty, null)).IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData("quantity")]
    [InlineData("foreign")]
    [InlineData("unknown")]
    public async Task Selecting_refuses_items_that_cannot_take_serial_numbers(string which)
    {
        var draft = Stored(ScanFunction.AddSerials);
        var itemId = which switch
        {
            "quantity" => QuantityItemId,
            "foreign" => ForeignItemId,
            _ => Guid.NewGuid(),
        };

        var refused = await Select(User()).Handle(new SelectScannerItem(draft.Id.Value, ClientId, itemId), CancellationToken.None);

        refused.IsFailed.Should().BeTrue();
        refused.Errors[0].Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(ScannerFunctionRuleNames.ItemNotSelectable);
        draft.ItemId.Should().BeNull();
    }

    [Fact]
    public async Task Selecting_refuses_clients_without_abbreviation_and_other_functions()
    {
        var addDraft = Stored(ScanFunction.AddSerials);
        var storeDraft = Stored(ScanFunction.StoreIn);

        var noAbbreviation = await Select(User()).Handle(new SelectScannerItem(addDraft.Id.Value, OtherClientId, ForeignItemId), CancellationToken.None);
        var otherFunction = await Select(User()).Handle(new SelectScannerItem(storeDraft.Id.Value, ClientId, SerialItemId), CancellationToken.None);
        var foreignDraft = Draft(ScanFunction.AddSerials, Guid.NewGuid());
        drafts.Add(foreignDraft);
        var notMine = await Select(User()).Handle(new SelectScannerItem(foreignDraft.Id.Value, ClientId, SerialItemId), CancellationToken.None);

        noAbbreviation.Errors[0].Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(ScannerFunctionRuleNames.ClientNotAvailable);
        otherFunction.Errors[0].Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(ScanRuleNames.FunctionInvalid);
        notMine.Errors[0].Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Add_serials_runs_through_the_scan_and_completion_commands_of_S1()
    {
        var draft = Stored(ScanFunction.AddSerials);
        draft.SelectItem(ClientId, SerialItemId);
        var classifier = new TestClassifier
        {
            Classify = (input, _) => input.Text == "ART-110"
                ? ItemNumber("A-110", new WmsItemOption(OtherSerialItemId, Guid.Empty, "A-110", "Sockel", true))
                : Unknown(input.Text),
        };
        var submit = new SubmitScanHandler(
            drafts, classifier, kit.Policies, views, Substitute.For<IWmsTaskDirectory>(), new WmsScannerSettings(), clock, User());

        var selected = await submit.Handle(new SubmitScan(draft.Id.Value, Guid.NewGuid(), "ART-110", "QR_CODE", null, ScanConfirmation.None), CancellationToken.None);
        var added = await submit.Handle(new SubmitScan(draft.Id.Value, Guid.NewGuid(), "SN-1", "QR_CODE", null, ScanConfirmation.None), CancellationToken.None);
        var session = Substitute.For<IStockBookingSession>();
        var complete = new CompleteScanDraftHandler(
            drafts, kit.Policies, kit.Engine, Substitute.For<IWmsBookingRepository>(), Substitute.For<IWmsTaskDirectory>(), session, User());
        var completed = await complete.Handle(new CompleteScanDraft(draft.Id.Value, Guid.NewGuid()), CancellationToken.None);

        selected.Value.Verdict.Should().Be(ScanVerdict.ItemSelected);
        selected.Value.Draft.ItemId.Should().Be(OtherSerialItemId);
        added.Value.Verdict.Should().Be(ScanVerdict.Added);
        completed.Value.Booked.Should().BeTrue();
        completed.Value.Created.Should().Be(1);
        drafts.Removed.Should().ContainSingle().Which.Should().BeSameAs(draft);
        session.DidNotReceive().DiscardUnsavedChanges();
    }

    [Fact]
    public async Task Refused_completion_keeps_the_list_and_discards_everything_unsaved_WR_S27()
    {
        var draft = Stored(ScanFunction.Dispose);
        Scanned(draft, "S-1", SerialItemId);
        Scanned(draft, "B-1", ForeignItemId);
        var calls = 0;
        kit.Engine.BookAsync(default, default!, default, default, default).ReturnsForAnyArgs(call =>
        {
            var input = call.ArgAt<WmsBookingInput>(1);
            return ++calls == 1
                ? Result.Ok(Applied(input))
                : Result.Ok(new WmsBookingResult(input.BookingId, false, false, 0, 0m, [new WmsBookingIssue(2, WmsRuleNames.SerialState, "Zeile 2: abgelehnt.", false)], []));
        });
        var session = Substitute.For<IStockBookingSession>();
        var complete = new CompleteScanDraftHandler(
            drafts, kit.Policies, kit.Engine, Substitute.For<IWmsBookingRepository>(), Substitute.For<IWmsTaskDirectory>(), session, User());

        var completed = await complete.Handle(new CompleteScanDraft(draft.Id.Value, Guid.NewGuid()), CancellationToken.None);

        completed.Value.Booked.Should().BeFalse();
        completed.Value.Issues.Should().ContainSingle().Which.Code.Should().Be("B-1");
        drafts.Drafts.Should().Contain(draft);
        session.Received(1).DiscardUnsavedChanges();
    }
}
