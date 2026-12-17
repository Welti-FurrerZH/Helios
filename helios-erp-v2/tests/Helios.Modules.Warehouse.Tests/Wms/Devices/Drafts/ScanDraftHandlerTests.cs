using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Drafts;

/// <summary>
/// Befehle der Scanlisten (Entwurf «Scanner-App» 8.2, 8.7): Scan mit Wiederholung (WR-S23), gemeinsame Abweisungen,
/// Mengen-Code, Rechte, Sperre der Etappe (WR-S36), Abschluss alles oder nichts mit Ersatz der Verträge von Teil 1
/// (WR-S27), Verwerfen, Kontext; «Menge ändern» nur über erneuten Scan (C-097).
/// </summary>
public sealed class ScanDraftHandlerTests
{
    private static readonly Guid UserId = Guid.Parse("5cd00000-0000-4000-8000-000000000001");
    private static readonly Guid OtherUser = Guid.Parse("5cd00000-0000-4000-8000-000000000002");
    private static readonly Guid Client = Guid.Parse("5cd00000-0000-4000-8000-0000000000c1");
    private static readonly Guid Chair = Guid.Parse("5cd00000-0000-4000-8000-0000000000a1");
    private static readonly Guid Screws = Guid.Parse("5cd00000-0000-4000-8000-0000000000a2");
    private static readonly Guid Bin = Guid.Parse("5cd00000-0000-4000-8000-0000000000b1");
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);

    private readonly MemoryScanDrafts drafts = new();
    private readonly TestClassifier classifier = new();
    private readonly PlainScanDraftViews views = new();
    private readonly IWmsTaskDirectory tasks = Substitute.For<IWmsTaskDirectory>();
    private readonly IWmsBookingEngine engine = Substitute.For<IWmsBookingEngine>();
    private readonly IWmsBookingRepository bookings = Substitute.For<IWmsBookingRepository>();
    private readonly IStockBookingSession session = Substitute.For<IStockBookingSession>();
    private readonly IDateTimeProvider clock = Substitute.For<IDateTimeProvider>();
    private readonly WmsScannerSettings settings = new();
    private readonly TestPolicy storeIn = new(ScanFunction.StoreIn, WmsScannerPermissions.Edit);

    public ScanDraftHandlerTests()
    {
        clock.UtcNow.Returns(Now);
        engine.FindAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((WmsBookingResult?)null);
    }

    private static ScannerTestUser Worker(params string[] permissions) =>
        new(UserId, permissions.Length == 0 ? [WmsScannerPermissions.View, WmsScannerPermissions.Edit] : permissions);

    private ScanDraft Draft(ScanFunction function = ScanFunction.StoreIn, Guid? user = null)
    {
        var draft = ScanDraft.OpenFree(ScanDraftId.New(), user ?? UserId, function);
        drafts.Add(draft);
        return draft;
    }

    private ScanDraft TaskDraft(Guid taskId, Guid? lockedBy, ScanFunction function = ScanFunction.OrderIssue)
    {
        var draft = ScanDraft.OpenForTask(ScanDraftId.New(), UserId, function, Guid.NewGuid(), taskId);
        drafts.Add(draft);
        tasks.GetTaskAsync(taskId, Arg.Any<CancellationToken>()).Returns(new WmsTaskView(
            taskId, draft.OrderId!.Value, 150_00123, 2, "Etappe", new DateOnly(2026, 12, 16), true, 20, "Umzug", string.Empty,
            string.Empty, null, null, null, string.Empty, false, Client, "Kunde AG", null, lockedBy, lockedBy is null ? null : "Hans Muster",
            lockedBy is null ? null : (function == ScanFunction.OrderIssue ? WmsDirection.Issue : WmsDirection.Receipt)));
        return draft;
    }

    private SubmitScanHandler Submit(ICurrentUser user, params IScanFunctionPolicy[] policies) =>
        new(drafts, classifier, policies.Length == 0 ? [storeIn] : policies, views, tasks, settings, clock, user);

    private static SubmitScan Scan(ScanDraft draft, string text, Guid? scanId = null, decimal? quantity = null, string? symbology = null) =>
        new(draft.Id.Value, scanId ?? Guid.NewGuid(), text, symbology, quantity, ScanConfirmation.None);

    private static ScanClass Known(string code, Guid item, bool serial) => new(
        ScanClassKind.KnownCode, code, ScanSymbology.QrCode, null,
        new WmsCodeInfo(Guid.NewGuid(), code, item, "A-1", "Artikel", Client, serial, SerialState.Captured, null, string.Empty, null),
        null, []);

    private static string? RuleOf(IResultBase result) =>
        result.Errors[0].Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null;

    // ---- Scan --------------------------------------------------------------------------------

    [Fact]
    public async Task Scan_wird_ueber_die_Regel_der_Funktion_aufgenommen_und_gespeichert()
    {
        var draft = Draft();
        storeIn.Evaluate = (_, scan, _) => ScanDecision.Added("Aufgenommen.", new ScanLinePlan(scan.Code, Guid.NewGuid(), Chair, true, 1));

        var result = await Submit(Worker()).Handle(Scan(draft, "SN-1\r\n"), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Verdict.Should().Be(ScanVerdict.Added);
        result.Value.Draft.UpdatedAt.Should().Be(Now);
        draft.Lines.Should().ContainSingle().Which.Code.Should().Be("SN-1");
        draft.Lines[0].ScannedAt.Should().Be(Now);
    }

    [Fact]
    public async Task Derselbe_Scan_noch_einmal_aendert_nichts()
    {
        var draft = Draft();
        var scanId = Guid.NewGuid();
        storeIn.Evaluate = (_, scan, _) => ScanDecision.Added("Aufgenommen.", new ScanLinePlan(scan.Code, null, Chair, true, 1));
        var handler = Submit(Worker());

        await handler.Handle(Scan(draft, "SN-1", scanId), CancellationToken.None);
        var again = await handler.Handle(Scan(draft, "SN-1", scanId), CancellationToken.None);

        again.Value.Verdict.Should().Be(ScanVerdict.Added);
        again.Value.Message.Should().Be("Scan bereits aufgenommen.");
        storeIn.Evaluations.Should().Be(1);
        draft.Lines.Should().ContainSingle();
    }

    [Fact]
    public async Task Seriennummer_schon_in_der_Liste_ist_kein_Fehler_und_geht_nicht_an_die_Regel()
    {
        var draft = Draft();
        draft.AddLine(Guid.NewGuid(), "SN-1", null, Chair, true, 1, false, false, Now, 2000);
        classifier.Classify = (input, _) => Known(input.Text, Chair, serial: true);

        var result = await Submit(Worker()).Handle(Scan(draft, "SN-1"), CancellationToken.None);

        result.Value.Verdict.Should().Be(ScanVerdict.Duplicate);
        result.Value.Message.Should().Be("SN-1 bereits erfasst.");
        storeIn.Evaluations.Should().Be(0);
    }

    [Theory]
    [InlineData(ScanClassKind.Empty, null, ScanRuleNames.ScanEmpty)]
    [InlineData(ScanClassKind.UnknownCode, ScanSymbology.Code39, ScanRuleNames.SymbologyNotAccepted)]
    public async Task Leerer_Scan_und_Code_39_werden_abgewiesen(ScanClassKind kind, ScanSymbology? symbology, string rule)
    {
        var draft = Draft();
        classifier.Classify = (input, _) => new ScanClass(kind, kind == ScanClassKind.Empty ? string.Empty : "C39", symbology, null, null, null, []);

        var result = await Submit(Worker()).Handle(Scan(draft, "x"), CancellationToken.None);

        result.Value.Verdict.Should().Be(ScanVerdict.Rejected);
        result.Value.Rule.Should().Be(rule);
        storeIn.Evaluations.Should().Be(0);
    }

    [Fact]
    public async Task Zu_langer_Code_und_ungueltige_Menge_werden_abgewiesen()
    {
        var draft = Draft();

        var tooLong = await Submit(Worker()).Handle(Scan(draft, new string('X', 201)), CancellationToken.None);
        var badQuantity = await Submit(Worker()).Handle(Scan(draft, "M-1", quantity: 10_000), CancellationToken.None);

        tooLong.Value.Rule.Should().Be(ScanRuleNames.CodeInvalid);
        badQuantity.Value.Rule.Should().Be(ScanRuleNames.QuantityInvalid);
    }

    [Fact]
    public async Task Mengen_Code_noch_einmal_ersetzt_die_Menge()
    {
        var draft = Draft();
        var first = draft.AddLine(Guid.NewGuid(), "M-1", null, Screws, false, 5, false, false, Now, 2000);
        classifier.Classify = (input, _) => Known(input.Text, Screws, serial: false);
        storeIn.Evaluate = (_, scan, request) => request.Quantity is { } quantity
            ? ScanDecision.Added("Menge geändert.", new ScanLinePlan(scan.Code, null, Screws, false, quantity))
            : ScanDecision.NeedsQuantity("Menge?", draft.FindCode(scan.Code)?.Quantity ?? 1);

        var ask = await Submit(Worker()).Handle(Scan(draft, "M-1"), CancellationToken.None);
        var set = await Submit(Worker()).Handle(Scan(draft, "M-1", quantity: 12), CancellationToken.None);

        ask.Value.Verdict.Should().Be(ScanVerdict.QuantityRequired);
        ask.Value.SuggestedQuantity.Should().Be(5);
        set.Value.Verdict.Should().Be(ScanVerdict.Added);
        draft.Lines.Should().ContainSingle().Which.Should().BeSameAs(first);
        first.Quantity.Should().Be(12);
    }

    [Fact]
    public async Task Platz_der_Antwort_gilt_fuer_die_Liste()
    {
        var draft = Draft();
        storeIn.Evaluate = (_, scan, _) => ScanDecision.TargetSet("Platz gesetzt.", new ScanTargetPlan(Bin, scan.Code));

        var result = await Submit(Worker()).Handle(Scan(draft, "ZH-1-A-01"), CancellationToken.None);

        result.Value.Verdict.Should().Be(ScanVerdict.TargetSet);
        (draft.TargetLocationId, draft.TargetCode).Should().Be((Bin, "ZH-1-A-01"));
    }

    [Fact]
    public async Task Volle_Liste_weist_neue_Codes_ab()
    {
        settings.MaxLinesPerDraft = 1;
        var draft = Draft();
        draft.AddLine(Guid.NewGuid(), "SN-1", null, Chair, true, 1, false, false, Now, 2000);

        var result = await Submit(Worker()).Handle(Scan(draft, "SN-2"), CancellationToken.None);

        result.Value.Rule.Should().Be(ScanRuleNames.DraftFull);
        storeIn.Evaluations.Should().Be(0);
    }

    [Fact]
    public async Task Regelverletzung_der_Domaene_wird_Fehler_ohne_Speichern()
    {
        var draft = Draft();
        draft.AddLine(Guid.NewGuid(), "SN-1", null, Chair, true, 1, false, false, Now, 2000);
        storeIn.Evaluate = (_, _, _) => ScanDecision.Added("x", new ScanLinePlan("sn-1", null, Chair, true, 1));

        var result = await Submit(Worker()).Handle(Scan(draft, "SN-1-andere-Schreibweise"), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        RuleOf(result).Should().Be(ScanRuleNames.SerialDuplicate);
    }

    [Fact]
    public async Task Fremde_Liste_gibt_es_nicht_Entsorgen_verlangt_das_Recht_loeschen()
    {
        var foreign = Draft(user: OtherUser);
        var dispose = Draft(ScanFunction.Dispose);
        var disposePolicy = new TestPolicy(ScanFunction.Dispose, WmsScannerPermissions.Delete);

        var notFound = await Submit(Worker()).Handle(Scan(foreign, "SN-1"), CancellationToken.None);
        var forbidden = await Submit(Worker(), disposePolicy).Handle(Scan(dispose, "SN-1"), CancellationToken.None);

        notFound.Errors[0].Should().BeOfType<NotFoundError>();
        forbidden.Errors[0].Should().BeOfType<ForbiddenError>();
        disposePolicy.Evaluations.Should().Be(0);
    }

    [Fact]
    public async Task Ohne_Regel_der_Funktion_ist_sie_nicht_verfuegbar()
    {
        var draft = Draft(ScanFunction.TransferOut);

        var result = await Submit(Worker()).Handle(Scan(draft, "SN-1"), CancellationToken.None);

        RuleOf(result).Should().Be(ScanRuleNames.FunctionUnavailable);
    }

    [Fact]
    public async Task Auftragsliste_nur_mit_eigener_Sperre_und_mit_dem_Lagerkunden_des_Auftrags()
    {
        var policy = new TestPolicy(ScanFunction.OrderIssue, WmsScannerPermissions.Edit);
        var taskId = Guid.NewGuid();
        var draft = TaskDraft(taskId, lockedBy: OtherUser);

        var locked = await Submit(Worker(), policy).Handle(Scan(draft, "SN-1"), CancellationToken.None);
        TaskDraft(taskId, lockedBy: UserId);
        drafts.Drafts.Remove(drafts.Drafts[^1]);
        var allowed = await Submit(Worker(), policy).Handle(Scan(draft, "SN-1"), CancellationToken.None);

        RuleOf(locked).Should().Be(WmsRuleNames.TaskLocked);
        locked.Errors[0].Message.Should().Contain("Hans Muster");
        allowed.IsSuccess.Should().BeTrue();
        classifier.LastContext.Should().Be(new ScanContext(ScanFunction.OrderIssue, Client));
    }

    [Fact]
    public async Task Nicht_angenommene_Auftragsliste_nennt_dieselbe_Regel_wie_die_Auftraege_Abgleich_W6()
    {
        // Abgleich W6 (S3 Nachprüfung 4): «nicht angenommen» heisst überall TaskNotLocked mit demselben Text; nur eine
        // fremde Sperre ist TaskLocked.
        var policy = new TestPolicy(ScanFunction.OrderIssue, WmsScannerPermissions.Edit);
        var draft = TaskDraft(Guid.NewGuid(), lockedBy: null);

        var refused = await Submit(Worker(), policy).Handle(Scan(draft, "SN-1"), CancellationToken.None);

        RuleOf(refused).Should().Be(WmsRuleNames.TaskNotLocked);
        refused.Errors[0].Message.Should().Be("Dieser Auftrag ist nicht angenommen. Bitte zuerst annehmen.");
        policy.Evaluations.Should().Be(0);
    }

    // ---- Öffnen, Verwerfen, Löschen -------------------------------------------------------------

    [Fact]
    public async Task Oeffnen_setzt_die_offene_Liste_fort_oder_legt_eine_an()
    {
        var handler = new OpenScanDraftHandler(drafts, views, clock, Worker());

        var created = await handler.Handle(new OpenScanDraft(ScanFunction.StoreIn), CancellationToken.None);
        var again = await handler.Handle(new OpenScanDraft(ScanFunction.StoreIn), CancellationToken.None);
        var forbidden = await handler.Handle(new OpenScanDraft(ScanFunction.Dispose), CancellationToken.None);

        created.Value.Id.Should().Be(again.Value.Id);
        drafts.Drafts.Should().ContainSingle().Which.UserId.Should().Be(UserId);
        forbidden.Errors[0].Should().BeOfType<ForbiddenError>();
        new OpenScanDraftValidator().Validate(new OpenScanDraft(ScanFunction.OrderIssue)).IsValid.Should().BeFalse();
        new OpenScanDraftValidator().Validate(new OpenScanDraft((ScanFunction)42)).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Verwerfen_nur_bei_freien_Funktionen()
    {
        var free = Draft();
        var task = TaskDraft(Guid.NewGuid(), UserId);
        var handler = new DiscardScanDraftHandler(drafts, Worker());

        (await handler.Handle(new DiscardScanDraft(free.Id.Value), CancellationToken.None)).IsSuccess.Should().BeTrue();
        var refused = await handler.Handle(new DiscardScanDraft(task.Id.Value), CancellationToken.None);

        drafts.Removed.Should().ContainSingle().Which.Should().BeSameAs(free);
        RuleOf(refused).Should().Be(ScanRuleNames.DraftOfTask);
    }

    [Fact]
    public void Ohne_Fundstelle_entfallen_Menge_aendern_und_Uebersicht_der_eigenen_Listen_C_097()
    {
        // ChangeAmountCommand des Originals ist in keiner Seite gebunden; die Menge ändert ein erneuter Scan
        // (Mengen_Code_noch_einmal_ersetzt_die_Menge). Die offenen Listen stehen im Kontext.
        var names = typeof(OpenScanDraft).Assembly.GetTypes().Select(type => type.Name).ToHashSet(StringComparer.Ordinal);

        names.Should().NotContain(["SetScanLineQuantity", "SetScanLineQuantityHandler", "ListMyScanDrafts", "ListMyScanDraftsHandler"]);
        names.Should().Contain(["GetScannerContext", "SubmitScan"]);
    }

    [Fact]
    public async Task Zeile_und_Artikel_loeschen()
    {
        var draft = Draft();
        var first = draft.AddLine(Guid.NewGuid(), "SN-1", null, Chair, true, 1, false, false, Now, 2000);
        draft.AddLine(Guid.NewGuid(), "SN-2", null, Chair, true, 1, false, false, Now, 2000);
        draft.AddLine(Guid.NewGuid(), "M-1", null, Screws, false, 3, false, false, Now, 2000);

        var line = await new RemoveScanLineHandler(drafts, views, tasks, clock, Worker())
            .Handle(new RemoveScanLine(draft.Id.Value, first.Id), CancellationToken.None);
        var item = await new RemoveScanItemHandler(drafts, views, tasks, clock, Worker())
            .Handle(new RemoveScanItem(draft.Id.Value, Chair), CancellationToken.None);
        var missing = await new RemoveScanLineHandler(drafts, views, tasks, clock, Worker())
            .Handle(new RemoveScanLine(draft.Id.Value, first.Id), CancellationToken.None);

        line.Value.Items.Sum(entry => entry.Lines.Count).Should().Be(2);
        item.Value.Items.Should().ContainSingle().Which.ItemId.Should().Be(Screws);
        RuleOf(missing).Should().Be(ScanRuleNames.LineNotFound);
    }

    // ---- Abschluss ----------------------------------------------------------------------------

    private CompleteScanDraftHandler Completer(ICurrentUser user, params IScanFunctionPolicy[] policies) =>
        new(drafts, policies.Length == 0 ? [storeIn] : policies, engine, bookings, tasks, session, user);

    [Fact]
    public async Task Abschluss_bucht_und_loescht_die_Liste()
    {
        var draft = Draft();
        draft.AddLine(Guid.NewGuid(), "SN-1", null, Chair, true, 1, false, false, Now, 2000);
        var bookingId = Guid.NewGuid();

        var result = await Completer(Worker()).Handle(new CompleteScanDraft(draft.Id.Value, bookingId), CancellationToken.None);

        result.Value.Should().Be(new ScanCompletionDto(bookingId, true, false, 1, 0, []) with { Issues = result.Value.Issues });
        result.Value.Issues.Should().BeEmpty();
        drafts.Removed.Should().ContainSingle().Which.Should().BeSameAs(draft);
        session.DidNotReceive().DiscardUnsavedChanges();
    }

    [Fact]
    public async Task Abschluss_mit_Meldungen_bucht_nichts_und_die_Liste_bleibt()
    {
        var draft = Draft();
        draft.AddLine(Guid.NewGuid(), "SN-1", null, Chair, true, 1, false, false, Now, 2000);
        storeIn.Complete = (_, bookingId) => Result.Ok(new ScanCompletionDto(
            bookingId, false, false, 0, 0, [new ScanIssueDto(1, "SN-1", "A-1", WmsRuleNames.SerialState, "bereits an Lager (Fach ZH-1-A-01)")]));

        var result = await Completer(Worker()).Handle(new CompleteScanDraft(draft.Id.Value, Guid.NewGuid()), CancellationToken.None);

        result.Value.Booked.Should().BeFalse();
        result.Value.Issues.Should().ContainSingle();
        drafts.Drafts.Should().Contain(draft);
        drafts.Removed.Should().BeEmpty();
        session.Received(1).DiscardUnsavedChanges();
    }

    [Fact]
    public async Task Gebucht_mit_Warnungen_von_Teil_1_loescht_die_Liste_und_meldet_die_Warnungen_Abgleich_W6()
    {
        // Abgleich W6 (S3 Nachprüfung 3): Vorher galt jede Meldung als Ablehnung; die Warnungen einer gelungenen
        // Buchung gingen verloren (die Regeln lieferten darum leere Meldungen).
        var draft = Draft();
        draft.AddLine(Guid.NewGuid(), "SN-1", null, Chair, true, 1, false, false, Now, 2000);
        var bookingId = Guid.NewGuid();
        storeIn.Complete = (_, id) => Result.Ok(new ScanCompletionDto(
            id, true, false, 1, 0, [new ScanIssueDto(1, "SN-1", "A-1", WmsRuleNames.SerialState, "Seriennummer hat kein Fach; der Bestand bleibt unverändert.")]));

        var result = await Completer(Worker()).Handle(new CompleteScanDraft(draft.Id.Value, bookingId), CancellationToken.None);

        result.Value.Booked.Should().BeTrue();
        result.Value.MovementCount.Should().Be(1);
        result.Value.Issues.Should().ContainSingle().Which.Message.Should().StartWith("Seriennummer hat kein Fach");
        drafts.Removed.Should().ContainSingle().Which.Should().BeSameAs(draft);
        session.DidNotReceive().DiscardUnsavedChanges();
    }

    [Fact]
    public async Task Abschluss_Fehler_der_Regel_verwirft_alles()
    {
        var draft = Draft();
        storeIn.Complete = (_, _) => throw new BusinessRuleViolationException(WmsRuleNames.StockInsufficient, "Bestand reicht nicht.");

        var result = await Completer(Worker()).Handle(new CompleteScanDraft(draft.Id.Value, Guid.NewGuid()), CancellationToken.None);

        RuleOf(result).Should().Be(WmsRuleNames.StockInsufficient);
        drafts.Removed.Should().BeEmpty();
        session.Received(1).DiscardUnsavedChanges();
    }

    [Fact]
    public async Task Wiederholung_des_Abschlusses_liefert_das_Ergebnis_der_ersten_Buchung()
    {
        var bookingId = Guid.NewGuid();
        engine.FindAsync(bookingId, Arg.Any<CancellationToken>())
            .Returns(new WmsBookingResult(bookingId, true, true, 3, 3, [], [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()]));
        bookings.FindAsync(bookingId, Arg.Any<CancellationToken>()).Returns(
            WmsBooking.Record(Guid.NewGuid(), bookingId, WmsBookingKind.Register, null, null, UserId, 2, Now, 3, "{}"));

        var mine = await Completer(Worker()).Handle(new CompleteScanDraft(Guid.NewGuid(), bookingId), CancellationToken.None);
        var others = await Completer(new ScannerTestUser(OtherUser, WmsScannerPermissions.Edit))
            .Handle(new CompleteScanDraft(Guid.NewGuid(), bookingId), CancellationToken.None);

        mine.Value.Should().BeEquivalentTo(new { BookingId = bookingId, Booked = true, AlreadyBooked = true, MovementCount = 3, Created = 3 });
        others.Errors[0].Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Vorgangsschluessel_einer_anderen_Buchung_wird_abgewiesen()
    {
        var draft = Draft();
        var bookingId = Guid.NewGuid();
        engine.FindAsync(bookingId, Arg.Any<CancellationToken>()).Returns(new WmsBookingResult(bookingId, true, false, 0, 1, [], []));

        var result = await Completer(Worker()).Handle(new CompleteScanDraft(draft.Id.Value, bookingId), CancellationToken.None);

        RuleOf(result).Should().Be(WmsBookingRuleNames.BookingIdUsed);
        drafts.Removed.Should().BeEmpty();
    }

    // ---- Kontext ------------------------------------------------------------------------------

    [Fact]
    public async Task Kontext_mit_Name_Standort_Rechten_am_Geraet_Umgebung_und_offenen_Listen()
    {
        var names = Substitute.For<IWarehouseNames>();
        names.GetUsersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([new WarehouseUserName(UserId, "Hans Muster", "HM", null, 4711)]);
        var userSettings = Substitute.For<IWmsUserSettings>();
        userSettings.GetAsync(UserId, Arg.Any<CancellationToken>()).Returns(new WmsUserSettingInfo(UserId, "IET"));
        settings.EnvironmentLabel = "Test";
        var draft = Draft();
        Draft(user: OtherUser);
        var user = new ScannerTestUser(
            UserId, WmsScannerPermissions.View, WmsScannerPermissions.Edit, "warehouse.wms.tracking.view", "orders.view");

        var result = await new GetScannerContextHandler(drafts, names, userSettings, settings, user)
            .Handle(new GetScannerContext(), CancellationToken.None);
        var refused = await new GetScannerContextHandler(drafts, names, userSettings, settings, new ScannerTestUser(UserId))
            .Handle(new GetScannerContext(), CancellationToken.None);

        result.Value.Should().BeEquivalentTo(new
        {
            DisplayName = "Hans Muster",
            PersonnelNumber = (int?)4711,
            OrderGroup = "IET",
            EnvironmentLabel = "Test",
        });
        result.Value.Permissions.Should().Equal("warehouse.wms.scanner.edit", "warehouse.wms.scanner.view", "warehouse.wms.tracking.view");
        result.Value.OpenDrafts.Should().ContainSingle().Which.Id.Should().Be(draft.Id.Value);
        refused.Errors[0].Should().BeOfType<ForbiddenError>();
    }
}
