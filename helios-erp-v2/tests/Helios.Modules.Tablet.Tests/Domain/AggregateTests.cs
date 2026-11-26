using FluentAssertions;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Common.Ports;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Modules.Tablet.Domain.Keys;
using Helios.Modules.Tablet.Domain.Outbound;
using Helios.Modules.Tablet.Domain.Runs;
using Helios.Modules.Tablet.Domain.Transfers;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Tablet.Tests.Domain;

/// <summary>Aggregate (Entwurf 3.2), Schlüssel (4.4), Einstellungen (3.3) und Ersatz-Umsetzungen (6.1).</summary>
public sealed class AggregateTests
{
    private static readonly DateTime _now = new(2026, 11, 26, 17, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void XR12_Hindatei_wird_erst_nach_dem_Schreiben_2_und_haengt_nur_einmal()
    {
        var file = TabletOutboundFile.Create(Guid.NewGuid(), Guid.NewGuid(), TabletFileKinds.Order, 200001, "Import_1_200001.xml", [1, 2, 3], 1, isDryRun: false);

        file.State.Should().Be(TabletOutboundFileStates.Created);
        file.ContentHash.Should().Be("039058c6f2c0cb492c533b0a4d14ef77cc0f78abccced5287d84a1a2011cfb81");
        file.MarkWritten(_now);
        file.State.Should().Be(TabletOutboundFileStates.Written);
        file.MarkStuck("Import_1_200001retry.xml").Should().BeTrue();
        file.MarkStuck("Import_1_200001retryretry.xml").Should().BeFalse();
        file.LastSeenName.Should().Be("Import_1_200001retryretry.xml");
        file.MarkPickedUp(_now.AddMinutes(40)).Should().BeTrue();
        file.State.Should().Be(TabletOutboundFileStates.PickedUp);
        FluentActions.Invoking(file.MarkWithdrawn).Should().Throw<InvalidOperationException>();
        file.ClearContent();
        file.Content.Should().BeNull();
        file.ContentHash.Should().HaveLength(64);
    }

    [Fact]
    public void Etappe_mit_Datei_unterwegs_wird_nicht_doppelt_gesendet()
    {
        var transfer = TabletTaskTransfer.Create(Guid.NewGuid(), Guid.NewGuid(), 30000017, 2);
        var fileId = Guid.NewGuid();

        transfer.ExternalOrderId.Should().Be("300-00017-A2");
        transfer.SetPending(fileId);
        transfer.IsPending.Should().BeTrue();
        FluentActions.Invoking(() => transfer.SetPending(Guid.NewGuid())).Should().Throw<InvalidOperationException>();
        transfer.ConfirmSent(_now, "abc");
        transfer.IsPending.Should().BeFalse();
        transfer.LastSentFileId.Should().Be(fileId);
        transfer.SendCount.Should().Be(1);
        FluentActions.Invoking(() => transfer.ConfirmSent(_now, "abc")).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Ereignis_kuerzt_Text_und_Regelname()
    {
        var entry = TabletTransferEvent.Record(Guid.NewGuid(), Guid.NewGuid(), null, " ", _now, TabletTransferEventKinds.NotSent, new string('x', 600), TabletRules.TransferNoLeader);

        entry.Text.Should().HaveLength(TabletTransferEvent.TextMaxLength);
        entry.ExternalOrderId.Should().BeNull();
        entry.Rule.Should().Be(TabletRules.TransferNoLeader);
        TabletTransferEventKinds.Label(TabletTransferEventKinds.Stuck).Should().Be("hängt");
    }

    [Fact]
    public void Lauf_des_Zeitplans_braucht_den_Tag()
    {
        FluentActions.Invoking(() => TabletRun.Start(Guid.NewGuid(), 200000, TabletRunKinds.OrdersNightly, TabletRunTriggers.Schedule, null, _now, null))
            .Should().Throw<ArgumentException>();

        var run = TabletRun.Start(Guid.NewGuid(), 200000, TabletRunKinds.MasterData, TabletRunTriggers.Schedule, new DateOnly(2026, 11, 26), _now, null);
        run.IsRunning.Should().BeTrue();
        run.Finish(_now.AddMinutes(2), new string('r', 500), withErrors: true);
        run.State.Should().Be(TabletRunStates.FinishedWithErrors);
        run.Remarks.Should().HaveLength(TabletRun.RemarksMaxLength);
    }

    [Fact]
    public void Rueckdatei_nimmt_Positionen_Infos_und_Warnungen_auf_ohne_Anhaenge_als_Text()
    {
        var content = new TabletReturn(
            10_000_001,
            "300-00017-A2",
            "Kunde",
            [1],
            null,
            null,
            new TimeOnly(7, 0),
            null,
            true,
            [new TabletReturnPosition(2, 3, "55503", "123456", 8m, null, null, null, [TabletRules.ReturnTimeCapped])],
            [new TabletReturnInfo(5, "Rapport.pdf", null, [1, 2]), new TabletReturnInfo(6, "Notiz", "123456", null)])
        {
            Warnings = [TabletRules.ReturnSignatureUnreadable],
        };

        var message = TabletInboundMessage.Receive(Guid.NewGuid(), Guid.NewGuid(), "export_300-00017-A2.xml", new string('a', 64), content, _now);

        message.State.Should().Be(TabletInboundStates.Read);
        message.Positions.Should().ContainSingle().Which.ResourceKey.Should().Be("123456");
        message.Infos.Should().HaveCount(2);
        message.Infos[0].Answer.Should().BeNull();
        message.Infos[1].EmployeeNumber.Should().Be(123456);
        message.Warnings.Should().Be("tablet.return.signature_unreadable,tablet.return.time_capped");
        message.CanRetry.Should().BeTrue();

        var attachmentId = Guid.NewGuid();
        message.LinkAttachment(1, attachmentId);
        message.Infos[0].AttachmentId.Should().Be(attachmentId);
        message.MarkFailed("Etappe nicht gefunden");
        message.Attempts.Should().Be(1);
        message.MarkBooked(_now, [TabletRules.ReturnRowLocked]);
        message.State.Should().Be(TabletInboundStates.BookedWithWarnings);
        message.LastError.Should().BeNull();
        message.CanRetry.Should().BeFalse();
    }

    [Fact]
    public void Anhang_ohne_Inhalt_wird_nicht_angelegt()
    {
        FluentActions.Invoking(() => TabletAttachment.Create(Guid.NewGuid(), Guid.NewGuid(), null, TabletAttachmentKinds.Document, "a.pdf", "application/pdf", []))
            .Should().Throw<ArgumentException>();

        var attachment = TabletAttachment.Create(Guid.NewGuid(), Guid.NewGuid(), null, TabletAttachmentKinds.Signature, "u.jpg", "image/jpeg", [1, 2, 3]);
        attachment.Sha256.Should().HaveLength(64);
        attachment.SizeBytes.Should().Be(3);
    }

    [Fact]
    public void XR16_Zaehler_ueber_den_alten_Schluesseln_und_Fahrzeuge_unter_100000()
    {
        var starts = ExternalKeyRules.ComputeCounterStarts(new ExternalKeyLegacyMaxima(812, 95, 2300, 50172, 7_900_000));

        starts.IsSuccess.Should().BeTrue();
        starts.Value.Should().Equal(
            new ExternalKeyCounterStart(ExternalKeyKinds.Vehicle, 813),
            new ExternalKeyCounterStart(ExternalKeyKinds.AgencyVehicle, 96),
            new ExternalKeyCounterStart(ExternalKeyKinds.Item, 50173),
            new ExternalKeyCounterStart(ExternalKeyKinds.Assignment, 7_900_001));

        var tooHigh = ExternalKeyRules.ComputeCounterStarts(new ExternalKeyLegacyMaxima(99_999, 0, 0, 0, 0));
        tooHigh.IsFailed.Should().BeTrue();
        tooHigh.Rule.Should().Be(TabletRules.KeysVehicleRange);
    }

    [Fact]
    public void XR15_Alter_Schluessel_gilt_sonst_der_Zaehler()
    {
        ExternalKeyRules.Choose(4711, () => 99).Should().Be((4711, true));
        ExternalKeyRules.Choose(null, () => 99).Should().Be((99, false));
        ExternalKeyRules.Choose(0, () => 99).Should().Be((99, false));
        ExternalKeyRules.OrderVehicleKey(true, 4).Should().Be(100004);
        ExternalKeyRules.FromReturnVehicleKey(100004).Should().Be((ExternalKeyKinds.AgencyVehicle, 4));
        ExternalKeyRules.FromReturnVehicleKey(17).Should().Be((ExternalKeyKinds.Vehicle, 17));
        ExternalKeyRules.TryParseAssignmentKey("12-34x5", out var key).Should().BeTrue();
        key.Should().Be(345);
        FluentActions.Invoking(() => TabletExternalKey.Create(Guid.NewGuid(), ExternalKeyKinds.Vehicle, Guid.NewGuid(), 100000, false))
            .Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Zaehler_sinkt_nie()
    {
        var counter = TabletKeyCounter.Create(Guid.NewGuid(), ExternalKeyKinds.Item, 100);

        counter.RaiseTo(50).Should().BeFalse();
        counter.RaiseTo(150).Should().BeTrue();
        counter.NextValue.Should().Be(150);
    }

    [Fact]
    public void Einstellungen_Vorgabe_aus_und_Probelauf_ohne_Geheimnisse_im_Text()
    {
        var defaults = new TabletOptions();

        defaults.Enabled.Should().BeFalse();
        defaults.DryRun.Should().BeTrue();
        defaults.RaiseStatusOnReturn.Should().BeFalse("Reg. C-075");
        defaults.NightlyTime.Should().Be(new TimeOnly(18, 0));
        defaults.ShareUserName.Should().BeEmpty();
        defaults.SharePassword.Should().BeEmpty();
        defaults.Validate().Should().BeEmpty();
        defaults.OutboundTarget.Should().Be(TabletFolderKind.DryRun);

        var secret = defaults with { ShareUserName = "FIRMA\\konto", SharePassword = "geheim-123", RootPassword = "portal-xyz" };
        secret.ToString().Should().NotContain("geheim-123").And.NotContain("konto").And.NotContain("portal-xyz");
        secret.Validate().Should().BeEmpty();
        secret.HasShareAccount.Should().BeTrue();
    }

    [Fact]
    public void Einstellungen_pruefen_Pfade_Zahlen_und_Pflichtangaben()
    {
        var options = new TabletOptions
        {
            Enabled = true,
            OutboundEnabled = true,
            InboundEnabled = true,
            DryRun = false,
            OutboundFolder = "relativ\\Dispo2XOR",
            InboundFolder = "C:\\Ablage\\XOR2Dispo",
            ArchiveFolder = "C:\\Ablage\\XOR2Dispo\\",
            CompanyFileKey = "1/2",
            StuckAfterMinutes = 0,
            ShareUserName = "konto",
        };

        var problems = options.Validate();

        problems.Should().Contain(problem => problem.Contains("OutboundFolder muss ein vollständiger Pfad sein"));
        problems.Should().Contain(problem => problem.Contains("InboundFolder, ArchiveFolder zeigen auf denselben Ordner"));
        problems.Should().Contain(problem => problem.Contains("CompanyFileKey"));
        problems.Should().Contain(problem => problem.Contains("PortalCompanyId fehlt"));
        problems.Should().Contain(problem => problem.Contains("ErrorFolder fehlt"));
        problems.Should().Contain(problem => problem.Contains("StuckAfterMinutes"));
        problems.Should().Contain(problem => problem.Contains("SharePassword fehlt"));
        problems.Should().NotContain(problem => problem.Contains("konto"));
    }

    [Fact]
    public async Task Ersatz_Umsetzungen_lesen_leer_und_schreiben_mit_Regelnamen()
    {
        var source = new UnavailableTabletOrderSource();
        var writer = new UnavailableTabletOrderWriter();
        var resources = new UnavailableTabletResourceSource();
        var items = new UnavailableTabletItemSource();
        var sink = new UnavailableTabletDocumentSink();

        source.IsAvailable.Should().BeFalse();
        (await source.ListMarkedTaskIdsAsync(CancellationToken.None)).Value.Should().BeEmpty();
        (await source.GetTasksAsync([Guid.NewGuid()], CancellationToken.None)).Value.Should().BeEmpty();
        (await source.FindTaskAsync(30000017, 2, CancellationToken.None)).Value.Should().BeNull();
        (await source.ListAutoCloseTaskIdsAsync(new DateOnly(2026, 9, 26), CancellationToken.None)).Value.Should().BeEmpty();
        (await resources.ListEmployeesAsync(CancellationToken.None)).Value.Should().BeEmpty();
        (await resources.FindAsync(new TabletResourceLookup([1], [], [], []), CancellationToken.None)).Value.Matches.Should().BeEmpty();
        (await items.ListItemsAsync(CancellationToken.None)).Value.Should().BeEmpty();

        Rule((await writer.SetTransferStatusAsync([], CancellationToken.None)).Errors[0]).Should().Be("integration.tablet_order_writer.unavailable");
        Rule((await writer.ApplyReturnAsync(new TabletBooking(Guid.NewGuid(), [], [], false), CancellationToken.None)).Errors[0]).Should().Be("integration.tablet_order_writer.unavailable");
        Rule((await sink.StoreAsync(Guid.NewGuid(), "a.pdf", "application/pdf", [1], CancellationToken.None)).Errors[0]).Should().Be("integration.tablet_document_sink.unavailable");
    }

    [Fact]
    public void Buchung_aus_dem_Plan_uebernimmt_alle_Zeilen()
    {
        var plan = new Helios.Modules.Tablet.Domain.Returns.TabletReturnPlan(
            Guid.NewGuid(),
            [new Helios.Modules.Tablet.Domain.Returns.TabletPlannedResource(1, null, 1, Guid.NewGuid(), null, new DateOnly(2026, 11, 26), new DateOnly(2026, 11, 26), null, null, 8m, null, 0.5m)],
            [new Helios.Modules.Tablet.Domain.Returns.TabletPlannedMaterial(Guid.NewGuid(), 3m, null)],
            [],
            [],
            null,
            null,
            null,
            null,
            null,
            []);

        var booking = TabletBooking.FromPlan(plan, raiseStatus: false);

        booking.TaskId.Should().Be(plan.TaskId);
        booking.Resources.Should().ContainSingle().Which.Hours.Should().Be(8m);
        booking.Materials.Should().ContainSingle().Which.Quantity.Should().Be(3m);
        booking.RaiseStatus.Should().BeFalse();
    }

    private static string? Rule(FluentResults.IError error) =>
        error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var value) ? value as string : null;
}
