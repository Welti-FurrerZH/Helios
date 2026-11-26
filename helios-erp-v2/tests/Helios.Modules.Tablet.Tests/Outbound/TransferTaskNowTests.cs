using FluentAssertions;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Outbound;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Outbound;
using Helios.Modules.Tablet.Domain.Transfers;
using Helios.Modules.Tablet.Tests.Outbound.Fakes;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Tablet.Tests.Outbound;

/// <summary>«Transfer manuell» und «Neu senden» (5.2, XR-02 bis XR-12, XF-03 bis XF-05, XF-11).</summary>
public sealed class TransferTaskNowTests
{
    private static OutboundTestHost Host(bool dryRun = false)
    {
        var host = new OutboundTestHost(dryRun).KnowAllEmployees();
        host.Orders.Put(OutboundSamples.Task());
        return host;
    }

    [Fact]
    public async Task Sendet_eine_Datei_je_Etappe_und_setzt_danach_Status_5()
    {
        var host = Host();

        var result = await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new TaskTransferResultDto(true, OutboundSamples.OrderId, "300-00017-A2 erfolgreich übermittelt!", null));
        host.OutboundNames.Should().Equal("Import_1_200001.xml");
        host.Orders.Tasks[OutboundSamples.TaskId].TransferStatus.Should().Be(TabletTransferStatuses.InPortal);
        host.Writer.Changes.Should().ContainSingle().Which.OnlyIfIn.Should().Equal(TabletTransferStatuses.Marked);

        var file = host.Files.Items.Single();
        file.State.Should().Be(TabletOutboundFileStates.Written);
        file.ElementCount.Should().Be(1);
        var transfer = host.Transfers.Items.Single();
        transfer.IsPending.Should().BeFalse();
        transfer.LastSentFileId.Should().Be(file.Id);
        transfer.LastSentHash.Should().Be(file.ContentHash);
        transfer.SendCount.Should().Be(1);
        host.Events.OfKind(TabletTransferEventKinds.Sent).Should().ContainSingle().Which.TaskId.Should().Be(OutboundSamples.TaskId);
        host.Runs.Items.Single().Remarks.Should().Be("300-00017-A2 erfolgreich übermittelt!");
    }

    [Fact]
    public async Task Die_Datei_ist_UTF8_ohne_Kennung_und_traegt_keine_Zugangsdaten_XF01()
    {
        var host = Host();

        await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);

        var bytes = host.Folder.Get(TabletFolderKind.Outbound, "Import_1_200001.xml")!;
        bytes.Take(3).Should().NotEqual(new byte[] { 0xEF, 0xBB, 0xBF });
        var text = OutboundTestHost.Text(bytes);
        text.Should().StartWith(ImportXmlWriter.Declaration);
        text.Should().Contain("loginname=\"\" password=\"\"");
        text.Should().Contain("ORDER_ID=\"300-00017-A2\"");
    }

    [Fact]
    public async Task Status_5_erst_nach_dem_Schreiben_XF03()
    {
        var host = Host();
        host.FolderPort.FailNextWrite = new IOException("Ablage nicht erreichbar");

        var result = await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);

        result.Value.Sent.Should().BeFalse();
        result.Value.Rule.Should().Be(TabletOutboundRules.WriteFailed);
        host.Orders.Tasks[OutboundSamples.TaskId].TransferStatus.Should().Be(TabletTransferStatuses.Marked, "die Datei liegt nicht im Ordner");
        host.Writer.Changes.Should().BeEmpty();
        host.Files.Items.Single().State.Should().Be(TabletOutboundFileStates.Failed);
        host.Files.Items.Single().ErrorText.Should().NotContain("Ablage", "Fehlertexte ohne Meldung und Pfad");
        host.Transfers.Items.Single().IsPending.Should().BeFalse();
        host.Events.OfKind(TabletTransferEventKinds.Error).Should().ContainSingle();
    }

    [Theory]
    [InlineData(0, TabletRules.TransferNotMarked)]
    [InlineData(54, TabletRules.TransferFinished)]
    public async Task Nicht_markierte_oder_abgeschlossene_Etappen_werden_nicht_gesendet(int transferStatus, string rule)
    {
        var host = Host();
        host.Orders.SetStatus(OutboundSamples.TaskId, transferStatus);

        var result = await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);

        result.Value.Sent.Should().BeFalse();
        result.Value.Rule.Should().Be(rule);
        host.OutboundNames.Should().BeEmpty();
        var notSent = host.Events.OfKind(TabletTransferEventKinds.NotSent).Single();
        notSent.Rule.Should().Be(rule);
        notSent.Text.Should().StartWith(OutboundSamples.OrderId);
    }

    [Fact]
    public async Task Ohne_Teamleiter_bleibt_die_Etappe_markiert_mit_Grund_XR04()
    {
        var host = Host();
        host.Orders.Put(OutboundSamples.Task(leaderNumber: 0));

        var result = await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);

        result.Value.Rule.Should().Be(TabletRules.TransferNoLeader);
        host.Orders.Tasks[OutboundSamples.TaskId].TransferStatus.Should().Be(TabletTransferStatuses.Marked);
        host.Transfers.Items.Single().LastError.Should().Contain("Teamleiter");
    }

    [Fact]
    public async Task Eine_Etappe_mit_Datei_unterwegs_wird_nicht_doppelt_gesendet()
    {
        var host = Host();
        host.Writer.Fail = true;
        await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);

        var second = await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);

        second.Value.Rule.Should().Be(TabletRules.TransferPending);
        host.Files.Items.Should().ContainSingle();
    }

    [Fact]
    public async Task Eine_fremde_Datei_im_Ordner_verhindert_das_Schreiben()
    {
        var host = Host();
        host.Folder.Put(TabletFolderKind.Outbound, "Import_1_113365.xml.imp", [1, 2, 3]);

        var result = await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);

        result.Value.Rule.Should().Be(TabletRules.TransferForeignWriter);
        host.Files.Items.Should().BeEmpty();
        host.OutboundNames.Should().Equal("Import_1_113365.xml.imp");
    }

    [Fact]
    public async Task Probelauf_schreibt_nur_in_den_Probeordner_und_laesst_den_Status()
    {
        var host = Host(dryRun: true);

        var result = await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);

        result.Value.Sent.Should().BeFalse("die Tafel darf nicht P zeigen");
        result.Value.Message.Should().StartWith("Probelauf");
        host.OutboundNames.Should().BeEmpty();
        host.Folder.Names(TabletFolderKind.DryRun).Should().Equal("Import_1_200001.xml");
        host.Writer.Changes.Should().BeEmpty();
        host.Files.Items.Single().IsDryRun.Should().BeTrue();
        host.Transfers.Items.Single().LastSentFileId.Should().BeNull();
    }

    [Fact]
    public async Task Unbekannter_Teamleiter_zuerst_Mitarbeiterliste_Auftrag_nach_Abholung_XR06_XF11()
    {
        var host = new OutboundTestHost();
        host.Orders.Put(OutboundSamples.Task());

        var result = await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);

        result.Value.Sent.Should().BeFalse();
        result.Value.Message.Should().Contain("Mitarbeiterliste");
        host.OutboundNames.Should().Equal("Userlist_1_200001.xml");
        host.Files.Items.Should().HaveCount(2);
        host.Files.Items[1].State.Should().Be(TabletOutboundFileStates.Created);
        host.Transfers.Items.Single().IsPending.Should().BeTrue();
        host.Known.Items.Keys.Should().NotContain(OutboundSamples.LeaderNumber, "bekannt ist der Teamleiter erst, wenn XOR die Liste abgeholt hat");

        // Die Liste liegt noch ungelesen im Ordner: Der Auftrag wartet.
        host.Advance(TimeSpan.FromMinutes(1));
        await host.Queue().Handle(new ProcessOutboundQueue(), CancellationToken.None);
        host.OutboundNames.Should().Equal("Userlist_1_200001.xml");

        // XOR holt die Liste ab: Im nächsten Schritt geht der Auftrag hinaus und wird 5.
        host.XorPicksUpAll();
        host.Advance(TimeSpan.FromMinutes(1));
        await host.Queue().Handle(new ProcessOutboundQueue(), CancellationToken.None);

        host.OutboundNames.Should().Equal("Import_1_200002.xml");
        host.Orders.Tasks[OutboundSamples.TaskId].TransferStatus.Should().Be(TabletTransferStatuses.InPortal);
        host.Transfers.Items.Single().IsPending.Should().BeFalse();
        host.Events.OfKind(TabletTransferEventKinds.Sent).Should().Contain(entry => entry.TaskId == OutboundSamples.TaskId);
        host.Known.Items.Keys.Should().Contain(OutboundSamples.LeaderNumber);
    }

    [Fact]
    public async Task Ohne_Abholung_folgt_der_Auftrag_nach_MasterDataLeadMinutes()
    {
        var host = new OutboundTestHost();
        host.Orders.Put(OutboundSamples.Task());
        await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);

        host.Advance(TimeSpan.FromMinutes(5));
        await host.Queue().Handle(new ProcessOutboundQueue(), CancellationToken.None);

        host.OutboundNames.Should().Contain("Import_1_200002.xml");
    }

    [Fact]
    public async Task Ausgeschaltet_scheitert_mit_Regel()
    {
        var host = new OutboundTestHost(enabled: false);
        host.Orders.Put(OutboundSamples.Task());

        var result = await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(TabletRules.TransferDisabled);
        host.Runs.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_Recht_scheitert_mit_verboten()
    {
        var host = Host();
        host.User = new FakeCurrentUser(TabletPermissions.View);

        var result = await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);

        result.Errors.Single().Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Ohne_Adapter_scheitert_mit_nicht_verfuegbar()
    {
        var host = Host();
        host.Orders.IsAvailable = false;

        var result = await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);

        result.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("integration.tablet_order_source.unavailable");
    }

    [Fact]
    public async Task Unbekannte_Etappe_ist_nicht_gefunden()
    {
        var host = Host();

        var result = await host.TransferTaskNow().Handle(new TransferTaskNow(Guid.NewGuid()), CancellationToken.None);

        result.Errors.Single().Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Ohne_Zaehler_fuer_neue_Schluessel_wird_mit_Regel_abgelehnt()
    {
        var host = Host();
        host.Keys.Counters.Clear();

        var result = await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);

        result.Value.Rule.Should().Be(TabletRules.KeysCounterMissing);
        host.Files.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Neu_senden_setzt_5_auf_1_und_sendet_erneut()
    {
        var host = Host();
        await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);

        var result = await host.ResendTask().Handle(new ResendTask(OutboundSamples.TaskId), CancellationToken.None);

        result.Value.Sent.Should().BeTrue();
        host.Writer.Changes.Select(change => change.NewStatus).Should().Equal(TabletTransferStatuses.InPortal, TabletTransferStatuses.Marked, TabletTransferStatuses.InPortal);
        host.OutboundNames.Should().HaveCount(2);
        host.Transfers.Items.Single().SendCount.Should().Be(2);
    }

    [Fact]
    public async Task Neu_senden_im_Probelauf_aendert_keinen_Status()
    {
        var host = Host(dryRun: true);
        host.Orders.SetStatus(OutboundSamples.TaskId, TabletTransferStatuses.InPortal);

        var result = await host.ResendTask().Handle(new ResendTask(OutboundSamples.TaskId), CancellationToken.None);

        result.Value.Message.Should().StartWith("Probelauf");
        host.Writer.Changes.Should().BeEmpty();
        host.Folder.Names(TabletFolderKind.DryRun).Should().ContainSingle();
    }
}
