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

/// <summary>Warteschlange: Abholung überwachen (5.4), Wiederanlauf (5.2 Schritte 5 und 6), Inhalte leeren (5.7).</summary>
public sealed class OutboundQueueTests
{
    private static async Task<OutboundTestHost> SentAsync()
    {
        var host = new OutboundTestHost().KnowAllEmployees();
        host.Orders.Put(OutboundSamples.Task());
        await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);
        return host;
    }

    private static Task<FluentResults.Result<int>> RunQueue(OutboundTestHost host) =>
        host.Queue().Handle(new ProcessOutboundQueue(), CancellationToken.None);

    [Fact]
    public async Task Abgeholte_Datei_wird_3_mit_Ereignis_zur_Etappe()
    {
        var host = await SentAsync();
        host.XorPicksUpAll();
        host.Advance(TimeSpan.FromMinutes(1));

        var changes = await RunQueue(host);

        changes.Value.Should().Be(1);
        var file = host.Files.Items.Single();
        file.State.Should().Be(TabletOutboundFileStates.PickedUp);
        file.PickedUpAt.Should().Be(host.Clock.Now);
        var pickedUp = host.Events.OfKind(TabletTransferEventKinds.PickedUp).Single();
        pickedUp.TaskId.Should().Be(OutboundSamples.TaskId);
        pickedUp.ExternalOrderId.Should().Be(OutboundSamples.OrderId);
    }

    [Fact]
    public async Task Datei_in_Bearbeitung_bleibt_2()
    {
        var host = await SentAsync();
        await host.Folder.MoveAsync(TabletFolderKind.Outbound, "Import_1_200001.xml", TabletFolderKind.Outbound, "Import_1_200001.xml.imp", CancellationToken.None);
        host.Advance(TimeSpan.FromMinutes(2));

        await RunQueue(host);

        var file = host.Files.Items.Single();
        file.State.Should().Be(TabletOutboundFileStates.Written);
        file.LastSeenName.Should().Be("Import_1_200001.xml.imp");
    }

    [Fact]
    public async Task Nach_StuckAfterMinutes_haengt_die_Datei_Ereignis_nur_einmal()
    {
        var host = await SentAsync();
        host.Advance(TimeSpan.FromMinutes(31));

        await RunQueue(host);
        await RunQueue(host);

        host.Files.Items.Single().State.Should().Be(TabletOutboundFileStates.Stuck);
        host.Events.OfKind(TabletTransferEventKinds.Stuck).Should().ContainSingle();
    }

    [Fact]
    public async Task Eine_retry_Form_haengt_sofort_und_wird_gemerkt()
    {
        var host = await SentAsync();
        await host.Folder.MoveAsync(TabletFolderKind.Outbound, "Import_1_200001.xml", TabletFolderKind.Outbound, "Import_1_200001retry.xml.imp", CancellationToken.None);
        host.Advance(TimeSpan.FromMinutes(1));

        await RunQueue(host);

        var file = host.Files.Items.Single();
        file.State.Should().Be(TabletOutboundFileStates.Stuck);
        file.LastSeenName.Should().Be("Import_1_200001retry.xml.imp");
    }

    [Fact]
    public async Task Status_5_wird_nachgeholt_wenn_der_Auftrag_ihn_nicht_setzen_konnte()
    {
        var host = new OutboundTestHost().KnowAllEmployees();
        host.Orders.Put(OutboundSamples.Task());
        host.Writer.Fail = true;
        await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);
        host.Transfers.Items.Single().IsPending.Should().BeTrue();

        host.Writer.Fail = false;
        await RunQueue(host);

        host.Orders.Tasks[OutboundSamples.TaskId].TransferStatus.Should().Be(TabletTransferStatuses.InPortal);
        host.Transfers.Items.Single().IsPending.Should().BeFalse();
        host.Events.OfKind(TabletTransferEventKinds.Sent).Should().ContainSingle();
    }

    [Fact]
    public async Task Wiederanlauf_schreibt_erzeugte_Dateien_und_setzt_Status_5()
    {
        var host = new OutboundTestHost();
        host.Orders.Put(OutboundSamples.Task());
        var (file, _) = await CreatedAsync(host);

        await RunQueue(host);

        file.State.Should().Be(TabletOutboundFileStates.Written);
        host.OutboundNames.Should().Equal(file.FileName);
        host.Orders.Tasks[OutboundSamples.TaskId].TransferStatus.Should().Be(TabletTransferStatuses.InPortal);
    }

    [Fact]
    public async Task Liegt_die_Datei_nach_einem_Abbruch_schon_im_Ordner_wird_sie_nicht_nochmals_geschrieben()
    {
        var host = new OutboundTestHost();
        host.Orders.Put(OutboundSamples.Task());
        var (file, _) = await CreatedAsync(host);
        host.Folder.Put(TabletFolderKind.Outbound, file.FileName, file.Content!);

        await RunQueue(host);

        file.State.Should().Be(TabletOutboundFileStates.Written);
        host.OutboundNames.Should().ContainSingle();
        host.Orders.Tasks[OutboundSamples.TaskId].TransferStatus.Should().Be(TabletTransferStatuses.InPortal);
    }

    [Fact]
    public async Task Fremde_Datei_haelt_den_Wiederanlauf_an()
    {
        var host = new OutboundTestHost();
        host.Orders.Put(OutboundSamples.Task());
        var (file, _) = await CreatedAsync(host);
        host.Folder.Put(TabletFolderKind.Outbound, "Userlist_1_113352.xml", [1]);

        await RunQueue(host);

        file.State.Should().Be(TabletOutboundFileStates.Created);
        host.Orders.Tasks[OutboundSamples.TaskId].TransferStatus.Should().Be(TabletTransferStatuses.Marked);
    }

    [Fact]
    public async Task Im_Probelauf_werden_erzeugte_echte_Dateien_nicht_geschrieben()
    {
        var host = new OutboundTestHost(dryRun: true);
        host.Orders.Put(OutboundSamples.Task());
        var (file, _) = await CreatedAsync(host);

        await RunQueue(host);

        file.State.Should().Be(TabletOutboundFileStates.Created);
        host.OutboundNames.Should().BeEmpty();
    }

    [Fact]
    public async Task Inhalt_wird_nach_KeepContentDays_geleert_Hash_bleibt()
    {
        var host = await SentAsync();
        host.Advance(TimeSpan.FromDays(91));

        await RunQueue(host);

        var file = host.Files.Items.Single();
        file.Content.Should().BeNull();
        file.ContentHash.Should().HaveLength(64);
    }

    [Fact]
    public async Task Nur_der_Systembenutzer_fuehrt_die_Warteschlange()
    {
        var host = new OutboundTestHost(false, true, TabletPermissions.Send);

        var result = await RunQueue(host);

        result.Errors.Single().Should().BeOfType<ForbiddenError>();
    }

    /// <summary>Stand nach 5.2 Schritt 4 (gespeichert, noch nicht geschrieben), wie nach einem Abbruch.</summary>
    private static async Task<(TabletOutboundFile File, TabletTaskTransfer Transfer)> CreatedAsync(OutboundTestHost host)
    {
        var run = await host.Engine.StartRunAsync(2, 2, null, null, CancellationToken.None);
        var keys = await OutboundKeys.ResolveAsync(new StoredOutboundKeyResolver(host.Keys), OutboundFileBuilder.KeyRequests(host.Orders.Tasks[OutboundSamples.TaskId]), CancellationToken.None);
        var bytes = ImportXmlWriter.WriteOrders(host.Options.FileHeader, [OutboundFileBuilder.BuildOrderFile(host.Orders.Tasks[OutboundSamples.TaskId], keys)]);
        var file = TabletOutboundFile.Create(Guid.NewGuid(), run.Id, TabletFileKinds.Order, 200_100, "Import_1_200100.xml", bytes, 1, isDryRun: false);
        await host.Files.AddAsync(file, CancellationToken.None);
        var transfer = TabletTaskTransfer.Create(Guid.NewGuid(), OutboundSamples.TaskId, OutboundSamples.OrderNumber, OutboundSamples.TaskNumber);
        transfer.SetPending(file.Id);
        await host.Transfers.AddAsync(transfer, CancellationToken.None);
        return (file, transfer);
    }
}

/// <summary>Abendlauf (5.1, XR-06, XR-14, XF-04, XF-05, XF-11, XF-19).</summary>
public sealed class NightlyTransferTests
{
    private static readonly DateOnly _today = new(2026, 11, 26);
    private static readonly Guid _second = Guid.Parse("11111111-0000-4000-8000-000000000002");
    private static readonly Guid _old = Guid.Parse("11111111-0000-4000-8000-000000000003");

    private static OutboundTestHost Host(bool dryRun = false)
    {
        var host = new OutboundTestHost(dryRun);
        host.Orders.Put(OutboundSamples.Task());
        host.Orders.Put(OutboundSamples.Task(_second, taskNumber: 3, leaderNumber: 0));
        host.Orders.Put(OutboundSamples.Task(_old, taskNumber: 4, dateFrom: new DateOnly(2026, 9, 1)));
        return host;
    }

    private static Task<FluentResults.Result<Guid>> Run(OutboundTestHost host) =>
        host.Nightly().Handle(new RunNightlyTransfer(_today), CancellationToken.None);

    [Fact]
    public async Task Zuerst_die_drei_Listen_in_der_Reihenfolge_der_Ablage_dann_automatisch_schliessen()
    {
        var host = Host();

        var result = await Run(host);

        host.OutboundNames.Should().Equal("Itemlist_1_200003.xml", "Userlist_1_200002.xml", "Vehicle_1_200001.xml");
        host.Files.Items.Select(file => file.FileKind).Should().Equal(TabletFileKinds.Vehicles, TabletFileKinds.Users, TabletFileKinds.Items);
        var master = host.Runs.Items.Single(run => run.Kind == 3);
        result.Value.Should().Be(master.Id);
        master.Remarks.Should().Be("Abendlauf 26.11.2026: Fahrzeugliste 3, Mitarbeiterliste 3, Artikelliste 2");
        host.Known.Items.Should().BeEmpty("bekannt sind die Nummern erst nach der Abholung");

        host.Orders.Tasks[_old].TransferStatus.Should().Be(TabletTransferStatuses.AutoClosed, "XR-14: älter als zwei Monate");
        host.Events.OfKind(TabletTransferEventKinds.AutoClosed).Should().ContainSingle().Which.TaskId.Should().Be(_old);
        host.Runs.Items.Single(run => run.Kind == 5).Remarks.Should().Be("Abendlauf 26.11.2026: automatisch geschlossen 1.");
    }

    [Fact]
    public async Task Auftraege_warten_bis_die_Listen_abgeholt_sind()
    {
        var host = Host();
        var master = (await Run(host)).Value;
        host.Advance(TimeSpan.FromMinutes(1));

        var again = await Run(host);

        again.Value.Should().Be(master);
        host.OutboundNames.Should().NotContain(name => name.StartsWith("Import_", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Nach_der_Abholung_gehen_alle_markierten_Etappen_je_in_eigener_Datei_XR07()
    {
        var host = Host();
        await Run(host);
        host.XorPicksUpAll();
        host.Advance(TimeSpan.FromMinutes(1));
        await host.Queue().Handle(new ProcessOutboundQueue(), CancellationToken.None);

        var result = await Run(host);

        var nightly = host.Runs.Items.Single(run => run.Kind == 1);
        result.Value.Should().Be(nightly.Id);
        host.Known.Items.Keys.Should().BeEquivalentTo(new[] { 123456, 234567, 345678 }, "die Warteschlange hat die Abholung der Liste gesehen");
        host.OutboundNames.Should().Equal("Import_1_200004.xml");
        host.Orders.Tasks[OutboundSamples.TaskId].TransferStatus.Should().Be(TabletTransferStatuses.InPortal);
        host.Orders.Tasks[_second].TransferStatus.Should().Be(TabletTransferStatuses.Marked, "XF-04: ohne Teamleiter nur diese Etappe nicht");
        nightly.Remarks.Should().Be("Abendlauf 26.11.2026: gesendet 1, ohne Teamleiter 1");
    }

    [Fact]
    public async Task Spaetestens_nach_MasterDataLeadMinutes_auch_ohne_Abholung()
    {
        var host = Host();
        await Run(host);
        host.Advance(TimeSpan.FromMinutes(5));

        await Run(host);

        host.OutboundNames.Should().Contain("Import_1_200004.xml");
    }

    [Fact]
    public async Task Der_Abendlauf_entsteht_je_Tag_genau_einmal()
    {
        var host = Host();
        await Run(host);
        host.Advance(TimeSpan.FromMinutes(6));
        var first = await Run(host);
        var files = host.Files.Items.Count;

        host.Advance(TimeSpan.FromMinutes(10));
        var second = await Run(host);

        second.Value.Should().Be(first.Value);
        host.Files.Items.Should().HaveCount(files);
        host.Runs.Items.Count(run => run.Kind == 3).Should().Be(1);
    }

    [Fact]
    public async Task Ein_Fehler_an_einer_Etappe_haelt_die_uebrigen_nicht_auf_XF05()
    {
        var host = Host();
        var broken = Guid.Parse("11111111-0000-4000-8000-000000000009");
        host.Orders.Put(OutboundSamples.Task(broken, taskNumber: 9) with { Positions = null! });
        await Run(host);
        host.Advance(TimeSpan.FromMinutes(5));

        await Run(host);

        host.Orders.Tasks[OutboundSamples.TaskId].TransferStatus.Should().Be(TabletTransferStatuses.InPortal);
        host.Events.OfKind(TabletTransferEventKinds.Error).Should().ContainSingle().Which.TaskId.Should().Be(broken);
        host.Runs.Items.Single(run => run.Kind == 1).State.Should().Be(3, "beendet mit Fehlern");
    }

    [Fact]
    public async Task Fremde_Datei_im_Ordner_laesst_Listen_und_Auftraege_aus()
    {
        var host = Host();
        host.Folder.Put(TabletFolderKind.Outbound, "Import_1_113365.xml", [1]);

        await Run(host);
        host.Advance(TimeSpan.FromMinutes(5));
        await Run(host);

        host.Files.Items.Should().BeEmpty();
        host.Runs.Items.Single(run => run.Kind == 3).State.Should().Be(4);
        host.Runs.Items.Single(run => run.Kind == 1).State.Should().Be(4);
        host.Orders.Tasks[OutboundSamples.TaskId].TransferStatus.Should().Be(TabletTransferStatuses.Marked);
    }

    [Fact]
    public async Task Probelauf_aendert_keinen_Status_und_schreibt_nur_in_den_Probeordner()
    {
        var host = Host(dryRun: true);

        await Run(host);
        host.Advance(TimeSpan.FromMinutes(5));
        await Run(host);

        host.OutboundNames.Should().BeEmpty();
        host.Folder.Names(TabletFolderKind.DryRun).Should().HaveCount(5, "drei Listen und zwei Etappen");
        host.Writer.Changes.Should().BeEmpty();
        host.Known.Items.Should().BeEmpty();
        host.Orders.Tasks[_old].TransferStatus.Should().Be(TabletTransferStatuses.Marked);
        host.Runs.Items.Single(run => run.Kind == 5).Remarks.Should().StartWith("Probelauf");
    }

    [Fact]
    public async Task Nur_der_Systembenutzer_startet_den_Abendlauf()
    {
        var host = new OutboundTestHost(false, true, TabletPermissions.Send);

        var result = await Run(host);

        result.Errors.Single().Should().BeOfType<ForbiddenError>();
    }
}
