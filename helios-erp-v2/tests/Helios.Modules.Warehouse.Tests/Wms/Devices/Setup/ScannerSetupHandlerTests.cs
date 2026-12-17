using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Setup;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Domain.Wms.Devices.Rules;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;
using static Helios.Modules.Warehouse.Tests.Wms.Clients.WmsMasterDataKit;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Setup;

/// <summary>
/// Verwaltung der Handscanner (Paket S5, Entwurf «Scanner-App» 8.6): Barcode-Regeln mit Probe, offene Scanlisten,
/// Freigabe der Etappe durch die Lagerleitung (F-S9), auch ohne Scanliste; Hinweis auf alte Listen (8.2). Alle Werte frei
/// erfunden.
/// </summary>
public sealed class ScannerSetupHandlerTests
{
    private static readonly Guid ClientId = Guid.Parse("5e000000-0000-4000-8000-000000000001");
    private static readonly Guid DeletedClientId = Guid.Parse("5e000000-0000-4000-8000-000000000002");
    private static readonly Guid TaskId = Guid.Parse("5e000000-0000-4000-8000-000000000010");
    private static readonly Guid OrderId = Guid.Parse("5e000000-0000-4000-8000-000000000011");
    private static readonly Guid OtherTaskId = Guid.Parse("5e000000-0000-4000-8000-000000000012");
    private static readonly Guid OtherUserId = Guid.Parse("5e000000-0000-4000-8000-000000000020");
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 9, 0, 0, TimeSpan.Zero);

    private readonly IBarcodeRuleRepository _rules = Substitute.For<IBarcodeRuleRepository>();
    private readonly IScanDraftRepository _drafts = Substitute.For<IScanDraftRepository>();
    private readonly IWmsDeviceOrders _orders = Substitute.For<IWmsDeviceOrders>();
    private readonly IWmsTaskDirectory _tasks = Substitute.For<IWmsTaskDirectory>();
    private readonly IWmsClientDirectory _clients = Substitute.For<IWmsClientDirectory>();
    private readonly IScannerSetupReader _reader = Substitute.For<IScannerSetupReader>();
    private readonly IDateTimeProvider _clock = Substitute.For<IDateTimeProvider>();

    public ScannerSetupHandlerTests()
    {
        _clock.UtcNow.Returns(Now);
        WmsClientInfo[] known =
        [
            new(ClientId, 7, "MUS", "Muster Lager", string.Empty, Guid.Empty, Guid.Empty, Guid.Empty, "ZH", true, false, null),
            new(DeletedClientId, 8, "ALT", "Alt Lager", string.Empty, Guid.Empty, Guid.Empty, Guid.Empty, "ZH", true, true, null),
        ];
        _clients.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(known.FirstOrDefault(client => client.Id == call.Arg<Guid>())));
        _clients.GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<WmsClientInfo>>([.. known.Where(client => call.Arg<IReadOnlyCollection<Guid>>().Contains(client.Id))]));
    }

    [Fact]
    public async Task Regeln_ohne_Recht_verboten_mit_Recht_nach_Reihenfolge_mit_Lagerkunde()
    {
        var general = BarcodeRule.Create(Guid.CreateVersion7(), null, 20, BarcodeMatchKind.Contains, "ima", BarcodeTransform.SecondSegmentAndTwo, "Etikett");
        var own = BarcodeRule.Create(Guid.CreateVersion7(), ClientId, 10, BarcodeMatchKind.LastSegmentStartsWith, "87", BarcodeTransform.None, string.Empty);
        var gone = BarcodeRule.Create(Guid.CreateVersion7(), DeletedClientId, 30, BarcodeMatchKind.Contains, "x", BarcodeTransform.None, string.Empty);
        _rules.ListAllAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<BarcodeRule>>([general, gone, own]));

        var denied = await new ListBarcodeRulesHandler(_rules, _clients, User()).Handle(new ListBarcodeRules(), CancellationToken.None);
        var result = await new ListBarcodeRulesHandler(_rules, _clients, User(WmsScannerPermissions.SetupView)).Handle(new ListBarcodeRules(), CancellationToken.None);

        denied.HasError<ForbiddenError>().Should().BeTrue();
        result.Value.Select(rule => rule.Pattern).Should().Equal("87", "ima", "x");
        result.Value[0].ClientName.Should().Be("MUS – Muster Lager");
        result.Value[1].ClientName.Should().BeEmpty("die Regel gilt für alle (F-S5)");
        result.Value[2].ClientName.Should().Be("ALT – Alt Lager (gelöscht)");
    }

    [Fact]
    public async Task Neue_Regel_wird_angelegt_auch_inaktiv_und_braucht_das_Recht_Aendern()
    {
        BarcodeRule? added = null;
        _rules.When(rules => rules.Add(Arg.Any<BarcodeRule>())).Do(call => added = call.Arg<BarcodeRule>());
        var command = new SaveBarcodeRule(null, ClientId, 5, BarcodeMatchKind.Contains, " uzh ", BarcodeTransform.SecondSegmentAndTwo, false, "Etikett UZH");

        var denied = await new SaveBarcodeRuleHandler(_rules, _clients, User(WmsScannerPermissions.SetupView)).Handle(command, CancellationToken.None);
        var result = await new SaveBarcodeRuleHandler(_rules, _clients, User(WmsScannerPermissions.SetupEdit)).Handle(command, CancellationToken.None);

        denied.HasError<ForbiddenError>().Should().BeTrue();
        result.IsSuccess.Should().BeTrue();
        added.Should().NotBeNull();
        added!.Id.Should().Be(result.Value);
        added.Pattern.Should().Be("uzh");
        added.ClientId.Should().Be(ClientId);
        added.IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Regel_mit_unbekanntem_oder_geloeschtem_Lagerkunden_wird_abgelehnt_bestehende_Zuordnung_bleibt_erlaubt()
    {
        var handler = new SaveBarcodeRuleHandler(_rules, _clients, User(WmsScannerPermissions.SetupEdit));
        var existing = BarcodeRule.Create(Guid.CreateVersion7(), DeletedClientId, 10, BarcodeMatchKind.Contains, "ima", BarcodeTransform.None, string.Empty);
        _rules.GetAsync(existing.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<BarcodeRule?>(existing));

        var unknown = await handler.Handle(new SaveBarcodeRule(null, Guid.NewGuid(), 1, BarcodeMatchKind.Contains, "a", BarcodeTransform.None, true, string.Empty), CancellationToken.None);
        var deleted = await handler.Handle(new SaveBarcodeRule(null, DeletedClientId, 1, BarcodeMatchKind.Contains, "a", BarcodeTransform.None, true, string.Empty), CancellationToken.None);
        var kept = await handler.Handle(new SaveBarcodeRule(existing.Id, DeletedClientId, 15, BarcodeMatchKind.Contains, "imb", BarcodeTransform.None, true, "neu"), CancellationToken.None);
        var missing = await handler.Handle(new SaveBarcodeRule(Guid.NewGuid(), null, 1, BarcodeMatchKind.Contains, "a", BarcodeTransform.None, true, string.Empty), CancellationToken.None);

        RuleOf(unknown).Should().Be(ScannerSetupRuleNames.RuleClientUnknown);
        RuleOf(deleted).Should().Be(ScannerSetupRuleNames.RuleClientUnknown);
        kept.IsSuccess.Should().BeTrue();
        existing.Pattern.Should().Be("imb");
        existing.SortOrder.Should().Be(15);
        missing.HasError<NotFoundError>().Should().BeTrue();
        _rules.DidNotReceive().Add(Arg.Any<BarcodeRule>());
    }

    [Fact]
    public async Task Regel_mit_ungueltiger_Reihenfolge_meldet_die_Regel_der_Domaene()
    {
        var result = await new SaveBarcodeRuleHandler(_rules, _clients, User(WmsScannerPermissions.SetupEdit))
            .Handle(new SaveBarcodeRule(null, null, 10_000, BarcodeMatchKind.Contains, "ima", BarcodeTransform.None, true, string.Empty), CancellationToken.None);

        RuleOf(result).Should().Be(ScanRuleNames.RuleSortOrderInvalid);
        _rules.DidNotReceive().Add(Arg.Any<BarcodeRule>());
    }

    [Fact]
    public async Task Regel_loeschen_verlangt_das_Recht_Loeschen()
    {
        var rule = BarcodeRule.Create(Guid.CreateVersion7(), null, 10, BarcodeMatchKind.Contains, "ima", BarcodeTransform.None, string.Empty);
        _rules.GetAsync(rule.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<BarcodeRule?>(rule));

        var denied = await new DeleteBarcodeRuleHandler(_rules, User(WmsScannerPermissions.SetupEdit)).Handle(new DeleteBarcodeRule(rule.Id, rule.Version), CancellationToken.None);
        var result = await new DeleteBarcodeRuleHandler(_rules, User(WmsScannerPermissions.SetupDelete)).Handle(new DeleteBarcodeRule(rule.Id, rule.Version), CancellationToken.None);
        var missing = await new DeleteBarcodeRuleHandler(_rules, User(WmsScannerPermissions.SetupDelete)).Handle(new DeleteBarcodeRule(Guid.NewGuid(), 1), CancellationToken.None);

        denied.HasError<ForbiddenError>().Should().BeTrue();
        result.IsSuccess.Should().BeTrue();
        missing.HasError<NotFoundError>().Should().BeTrue();
        _rules.Received(1).Remove(rule);
    }

    [Theory]
    [InlineData("ima_123 45_87001", "12345-87")]
    [InlineData("uzh-4711-71x", "4711-71")]
    [InlineData(" IMA 99\r\n", "IMA99")]
    [InlineData("0000045600000005", null)]
    public async Task Probe_bereinigt_wie_Hinzufuegen_und_wendet_die_aktiven_Regeln_an(string code, string? expected)
    {
        BarcodeRuleData[] active =
        [
            new(Guid.CreateVersion7(), null, 10, BarcodeMatchKind.Contains, "ima", BarcodeTransform.SecondSegmentAndTwo),
            new(Guid.CreateVersion7(), null, 20, BarcodeMatchKind.Contains, "uzh", BarcodeTransform.SecondSegmentAndTwo),
            new(Guid.CreateVersion7(), ClientId, 30, BarcodeMatchKind.LastSegmentStartsWith, "87", BarcodeTransform.SecondSegmentAndTwo),
            new(Guid.CreateVersion7(), ClientId, 40, BarcodeMatchKind.LastSegmentStartsWith, "71", BarcodeTransform.SecondSegmentAndTwo),
        ];
        _rules.ListActiveAsync(ClientId, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<BarcodeRuleData>>(active));

        var result = await new TestBarcodeRulesHandler(_rules, User(WmsScannerPermissions.SetupView)).Handle(new TestBarcodeRules(code, ClientId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(expected);
    }

    [Fact]
    public async Task Probe_ohne_Code_wird_abgelehnt()
    {
        var result = await new TestBarcodeRulesHandler(_rules, User(WmsScannerPermissions.SetupView)).Handle(new TestBarcodeRules(" \n ", null), CancellationToken.None);

        RuleOf(result).Should().Be(ScannerSetupRuleNames.ProbeCodeInvalid);
        await _rules.DidNotReceive().ListActiveAsync(Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Lagerkunden_zur_Auswahl_wie_am_Geraet()
    {
        _clients.ListForDevicesAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<WmsClientOption>>([new WmsClientOption(ClientId, "MUS", "Muster Lager")]));

        var denied = await new ListScannerSetupClientsHandler(_clients, User()).Handle(new ListScannerSetupClients(), CancellationToken.None);
        var result = await new ListScannerSetupClientsHandler(_clients, User(WmsScannerPermissions.SetupView)).Handle(new ListScannerSetupClients(), CancellationToken.None);

        denied.HasError<ForbiddenError>().Should().BeTrue();
        result.Value.Should().ContainSingle(client => client.Abbreviation == "MUS");
    }

    [Fact]
    public async Task Offene_Scanlisten_mit_Benutzer_und_Auftrag_geblaettert()
    {
        var free = ScanDraft.OpenFree(ScanDraftId.New(), UserId, ScanFunction.StoreIn);
        var onTask = ScanDraft.OpenForTask(ScanDraftId.New(), Guid.NewGuid(), ScanFunction.OrderIssue, OrderId, TaskId);
        _drafts.SearchOpenAsync(null, null, 50, 50, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<(IReadOnlyList<ScanDraft> Items, int Total)>(([free, onTask], 52)));
        _tasks.GetTasksAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<WmsTaskView>>([TaskView(150_00123, 2)]));
        var handler = new ListOpenScanDraftsHandler(_drafts, Names(), _tasks, Settings(), _clock, User(WmsScannerPermissions.SetupView));

        var result = await handler.Handle(new ListOpenScanDrafts(null, 2, 50), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.TotalCount.Should().Be(52);
        result.Value.Page.Should().Be(2);
        result.Value.Items.Should().HaveCount(2);
        result.Value.Items[0].UserName.Should().Be("Muster Hans");
        result.Value.Items[0].OrderNumber.Should().BeNull("freie Funktion");
        result.Value.Items[1].OrderNumber.Should().Be(BookingFormat.OrderTask(150_00123, 2));
        result.Value.Items[1].UserName.Should().BeEmpty("unbekannter Benutzer");
    }

    [Fact]
    public async Task Offene_Scanlisten_ohne_Recht_verboten()
    {
        var result = await new ListOpenScanDraftsHandler(_drafts, Names(), _tasks, Settings(), _clock, User(WmsScannerPermissions.View))
            .Handle(new ListOpenScanDrafts(null, 1, 50), CancellationToken.None);

        result.HasError<ForbiddenError>().Should().BeTrue("das Recht am Gerät genügt nicht");
        await _drafts.DidNotReceive().SearchOpenAsync(Arg.Any<ScanFunction?>(), Arg.Any<Guid?>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Offene_Scanlisten_ab_der_eingestellten_Zahl_Tage_ohne_Aenderung_markiert()
    {
        // Nachprüfung W6: WmsScannerSettings.OpenDraftNoticeDays (Entwurf 8.2) wird gelesen; Grenze eingeschlossen.
        var fresh = ScanDraft.OpenFree(ScanDraftId.New(), UserId, ScanFunction.StoreIn);
        fresh.SetCreated(Now.AddDays(-10), "muster");
        fresh.SetModified(Now.AddDays(-2), "muster");
        var old = ScanDraft.OpenFree(ScanDraftId.New(), UserId, ScanFunction.Dispose);
        old.SetCreated(Now.AddDays(-10), "muster");
        old.SetModified(Now.AddDays(-3), "muster");
        _drafts.SearchOpenAsync(null, null, 0, 50, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<(IReadOnlyList<ScanDraft> Items, int Total)>(([fresh, old], 2)));

        var marked = await new ListOpenScanDraftsHandler(_drafts, Names(), _tasks, Settings(3), _clock, User(WmsScannerPermissions.SetupView))
            .Handle(new ListOpenScanDrafts(null, 1, 50), CancellationToken.None);
        var off = await new ListOpenScanDraftsHandler(_drafts, Names(), _tasks, Settings(0), _clock, User(WmsScannerPermissions.SetupView))
            .Handle(new ListOpenScanDrafts(null, 1, 50), CancellationToken.None);

        marked.Value.Items.Select(draft => draft.IsStale).Should().Equal(false, true);
        off.Value.Items.Should().OnlyContain(draft => !draft.IsStale, "0 Tage schaltet den Hinweis aus");
    }

    [Fact]
    public async Task Gesperrte_Etappen_ohne_Scanliste_mit_Auftrag_Benutzer_und_Hinweis()
    {
        // Nachprüfung W6 (F-S9): Sperren ohne Liste, etwa aus der Übernahme laufender Etappen (WU), erscheinen in der Maske.
        LockedScanTaskRow[] rows =
        [
            new(TaskId, WmsDirection.Issue, UserId, Now.AddDays(-5)),
            new(OtherTaskId, WmsDirection.Receipt, OtherUserId, Now.AddHours(-2)),
        ];
        _reader.SearchLockedWithoutDraftAsync(50, 50, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<(IReadOnlyList<LockedScanTaskRow> Items, int Total)>((rows, 52)));
        _tasks.GetTasksAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<WmsTaskView>>([TaskView(150_00123, 2)]));
        var handler = new ListLockedScanTasksHandler(_reader, Names(), _tasks, Settings(), _clock, User(WmsScannerPermissions.SetupView));

        var denied = await new ListLockedScanTasksHandler(_reader, Names(), _tasks, Settings(), _clock, User(WmsScannerPermissions.View))
            .Handle(new ListLockedScanTasks(1, 50), CancellationToken.None);
        var result = await handler.Handle(new ListLockedScanTasks(2, 50), CancellationToken.None);

        denied.HasError<ForbiddenError>().Should().BeTrue("das Recht am Gerät genügt nicht");
        result.IsSuccess.Should().BeTrue();
        result.Value.TotalCount.Should().Be(52);
        result.Value.Items.Should().HaveCount(2);
        result.Value.Items[0].OrderNumber.Should().Be(BookingFormat.OrderTask(150_00123, 2));
        result.Value.Items[0].UserName.Should().Be("Muster Hans");
        result.Value.Items[0].Direction.Should().Be(WmsDirection.Issue);
        result.Value.Items[0].IsStale.Should().BeTrue("seit 5 Tagen gesperrt");
        result.Value.Items[1].OrderNumber.Should().BeEmpty("Etappe nicht gefunden");
        result.Value.Items[1].UserName.Should().BeEmpty("unbekannter Benutzer");
        result.Value.Items[1].IsStale.Should().BeFalse();
    }

    [Fact]
    public async Task Gesperrte_Etappe_ohne_Scanliste_gibt_die_Lagerleitung_als_Administrator_frei()
    {
        _orders.ReleaseAsync(TaskId, WmsDirection.Issue, UserId, true, Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok()));
        _orders.ReleaseAsync(OtherTaskId, WmsDirection.Receipt, UserId, true, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail(new NotFoundError("Etappe", OtherTaskId))));

        var denied = await new ReleaseScanTaskLockHandler(_orders, User(WmsScannerPermissions.SetupEdit))
            .Handle(new ReleaseScanTaskLock(TaskId, WmsDirection.Issue), CancellationToken.None);
        await _orders.DidNotReceiveWithAnyArgs().ReleaseAsync(default, default, default, default, default);
        var handler = new ReleaseScanTaskLockHandler(_orders, User(WmsScannerPermissions.SetupDelete));
        var released = await handler.Handle(new ReleaseScanTaskLock(TaskId, WmsDirection.Issue), CancellationToken.None);
        var missing = await handler.Handle(new ReleaseScanTaskLock(OtherTaskId, WmsDirection.Receipt), CancellationToken.None);

        denied.HasError<ForbiddenError>().Should().BeTrue();
        released.IsSuccess.Should().BeTrue();
        await _orders.Received(1).ReleaseAsync(TaskId, WmsDirection.Issue, UserId, true, Arg.Any<CancellationToken>());
        missing.HasError<NotFoundError>().Should().BeTrue();
    }

    [Fact]
    public async Task Freie_Scanliste_verwerfen_gibt_keine_Etappe_frei()
    {
        var draft = ScanDraft.OpenFree(ScanDraftId.New(), Guid.NewGuid(), ScanFunction.Dispose);
        _drafts.GetAsync(draft.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<ScanDraft?>(draft));

        var result = await new DiscardOpenScanDraftHandler(_drafts, _orders, User(WmsScannerPermissions.SetupDelete)).Handle(new DiscardOpenScanDraft(draft.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _drafts.Received(1).Remove(draft);
        await _orders.DidNotReceiveWithAnyArgs().ReleaseAsync(default, default, default, default, default);
    }

    [Fact]
    public async Task Scanliste_eines_Auftrags_verwerfen_gibt_die_Etappe_als_Administrator_frei()
    {
        var draft = ScanDraft.OpenForTask(ScanDraftId.New(), Guid.NewGuid(), ScanFunction.OrderReceipt, OrderId, TaskId);
        _drafts.GetAsync(draft.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<ScanDraft?>(draft));
        _orders.ReleaseAsync(TaskId, WmsDirection.Receipt, UserId, true, Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok()));

        var denied = await new DiscardOpenScanDraftHandler(_drafts, _orders, User(WmsScannerPermissions.SetupEdit)).Handle(new DiscardOpenScanDraft(draft.Id.Value), CancellationToken.None);
        var result = await new DiscardOpenScanDraftHandler(_drafts, _orders, User(WmsScannerPermissions.SetupDelete)).Handle(new DiscardOpenScanDraft(draft.Id.Value), CancellationToken.None);

        denied.HasError<ForbiddenError>().Should().BeTrue();
        result.IsSuccess.Should().BeTrue();
        await _orders.Received(1).ReleaseAsync(TaskId, WmsDirection.Receipt, UserId, true, Arg.Any<CancellationToken>());
        _drafts.Received(1).Remove(draft);
    }

    [Fact]
    public async Task Fehlende_Etappe_hindert_das_Verwerfen_nicht_andere_Fehler_schon()
    {
        var draft = ScanDraft.OpenForTask(ScanDraftId.New(), Guid.NewGuid(), ScanFunction.OrderIssue, OrderId, TaskId);
        _drafts.GetAsync(draft.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<ScanDraft?>(draft));
        var handler = new DiscardOpenScanDraftHandler(_drafts, _orders, User(WmsScannerPermissions.SetupDelete));

        _orders.ReleaseAsync(TaskId, WmsDirection.Issue, UserId, true, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail(new BusinessRuleError("wms.order.locked", "gesperrt"))));
        var refused = await handler.Handle(new DiscardOpenScanDraft(draft.Id.Value), CancellationToken.None);
        _drafts.DidNotReceive().Remove(Arg.Any<ScanDraft>());

        _orders.ReleaseAsync(TaskId, WmsDirection.Issue, UserId, true, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail(new NotFoundError("Etappe", TaskId))));
        var gone = await handler.Handle(new DiscardOpenScanDraft(draft.Id.Value), CancellationToken.None);

        refused.IsFailed.Should().BeTrue();
        gone.IsSuccess.Should().BeTrue();
        _drafts.Received(1).Remove(draft);
    }

    [Fact]
    public async Task Fehlende_Scanliste_meldet_die_Regel()
    {
        var result = await new DiscardOpenScanDraftHandler(_drafts, _orders, User(WmsScannerPermissions.SetupDelete)).Handle(new DiscardOpenScanDraft(Guid.NewGuid()), CancellationToken.None);

        RuleOf(result).Should().Be(ScanRuleNames.DraftNotFound);
    }

    [Fact]
    public void Eingaben_werden_vor_dem_Handler_geprueft()
    {
        new SaveBarcodeRuleValidator().Validate(new SaveBarcodeRule(null, null, 1, (BarcodeMatchKind)9, new string('x', 51), BarcodeTransform.None, true, new string('n', 201)))
            .Errors.Should().HaveCount(3);
        new SaveBarcodeRuleValidator().Validate(new SaveBarcodeRule(null, null, 1, BarcodeMatchKind.Contains, "ima", BarcodeTransform.SecondSegmentAndTwo, true, string.Empty))
            .IsValid.Should().BeTrue();
        new ListOpenScanDraftsValidator().Validate(new ListOpenScanDrafts((ScanFunction)42, 0, 500)).Errors.Should().HaveCount(3);
        new ListOpenScanDraftsValidator().Validate(new ListOpenScanDrafts(null, 1, 50)).IsValid.Should().BeTrue();
        new TestBarcodeRulesValidator().Validate(new TestBarcodeRules(string.Empty, null)).IsValid.Should().BeFalse();
        new ListLockedScanTasksValidator().Validate(new ListLockedScanTasks(0, 500)).Errors.Should().HaveCount(2);
        new ListLockedScanTasksValidator().Validate(new ListLockedScanTasks(1, 50)).IsValid.Should().BeTrue();
        new ReleaseScanTaskLockValidator().Validate(new ReleaseScanTaskLock(Guid.Empty, (WmsDirection)9)).Errors.Should().HaveCount(2);
        new ReleaseScanTaskLockValidator().Validate(new ReleaseScanTaskLock(TaskId, WmsDirection.Receipt)).IsValid.Should().BeTrue();
    }

    private static WmsScannerSettings Settings(int noticeDays = 3) => new() { OpenDraftNoticeDays = noticeDays };

    private static WmsTaskView TaskView(int orderNumber, int taskNumber) =>
        new(TaskId, OrderId, orderNumber, taskNumber, "Etappe", new DateOnly(2026, 12, 1), true, 21, "Umzug", string.Empty, string.Empty,
            null, null, null, string.Empty, false, ClientId, "Muster Lager", null, null, null, null);
}
