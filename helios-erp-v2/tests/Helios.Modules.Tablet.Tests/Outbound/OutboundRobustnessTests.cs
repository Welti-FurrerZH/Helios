using FluentAssertions;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Outbound;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Keys;
using Helios.Modules.Tablet.Domain.Outbound;
using Helios.Modules.Tablet.Domain.Runs;
using Helios.Modules.Tablet.Domain.Transfers;
using Helios.Modules.Tablet.Tests.Outbound.Fakes;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Tablet.Tests.Outbound;

// Berichtigungen nach der Schlussprüfung der Welle 8 (Ausgang): Jeder Test scheitert ohne die
// Berichtigung. Alle Werte sind erfunden.

/// <summary>Eine wiederverwendete Etappennummer und ein gescheitertes Speichern legen den Abendlauf nicht lahm.</summary>
public sealed class OrderIdReuseAndFailedSaveTests
{
    private static readonly DateOnly _today = new(2026, 11, 26);
    private static readonly Guid _deletedTask = Guid.Parse("11111111-0000-4000-8000-0000000000d1");
    private static readonly Guid _other = Guid.Parse("11111111-0000-4000-8000-000000000002");

    /// <summary>A2 wurde gesendet und gelöscht; eine neue Etappe erhält wieder die Nummer 2 (der Stand von A2 bleibt).</summary>
    private static OutboundTestHost ReusedNumberHost()
    {
        var host = new OutboundTestHost().KnowAllEmployees();
        host.Transfers.Items.Add(TabletTaskTransfer.Create(Guid.NewGuid(), _deletedTask, OutboundSamples.OrderNumber, OutboundSamples.TaskNumber));
        host.Orders.Put(OutboundSamples.Task());
        host.Orders.Put(OutboundSamples.Task(_other, taskNumber: 3));

        // Wie der eindeutige Index (tenant_id, external_order_id): Ein zweiter Stand mit derselben Kennung
        // lässt jedes Speichern scheitern, bis die Änderungen verworfen sind.
        host.UnitOfWork.FailWhen = () => host.Transfers.Items.GroupBy(transfer => transfer.ExternalOrderId).Any(group => group.Count() > 1);
        host.UnitOfWork.OnDiscard = () => host.Transfers.Items.RemoveAll(transfer => transfer.TaskId == OutboundSamples.TaskId);
        return host;
    }

    private static Task<FluentResults.Result<Guid>> Nightly(OutboundTestHost host) =>
        host.Nightly().Handle(new RunNightlyTransfer(_today), CancellationToken.None);

    [Fact]
    public async Task Transfer_manuell_lehnt_eine_schon_vergebene_Kennung_mit_Regel_ab()
    {
        var host = ReusedNumberHost();

        var result = await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Sent.Should().BeFalse();
        result.Value.Rule.Should().Be(TabletOutboundRules.OrderIdTaken);
        result.Value.Message.Should().StartWith(OutboundSamples.OrderId);
        host.Transfers.Items.Count(transfer => transfer.ExternalOrderId == OutboundSamples.OrderId).Should().Be(1, "kein zweiter Stand mit derselben Kennung");
        host.Files.Items.Should().BeEmpty();
        host.UnitOfWork.Poisoned.Should().BeFalse();
        host.Orders.Tasks[OutboundSamples.TaskId].TransferStatus.Should().Be(TabletTransferStatuses.Marked);
    }

    [Fact]
    public async Task Der_Abendlauf_sendet_trotz_vergebener_Kennung_die_uebrigen_Etappen_und_endet()
    {
        var host = ReusedNumberHost();
        await Nightly(host);
        host.Advance(TimeSpan.FromMinutes(5));

        var result = await Nightly(host);

        result.IsSuccess.Should().BeTrue();
        host.Orders.Tasks[_other].TransferStatus.Should().Be(TabletTransferStatuses.InPortal);
        var nightly = host.Runs.Items.Single(run => run.Kind == TabletRunKinds.OrdersNightly);
        nightly.State.Should().Be(TabletRunStates.Finished);
        nightly.Remarks.Should().Be("Abendlauf 26.11.2026: gesendet 1, Kennung schon vergeben 1");
    }

    [Fact]
    public async Task Nach_einem_gescheiterten_Speichern_gehen_die_uebrigen_Etappen_hinaus()
    {
        var host = new OutboundTestHost().KnowAllEmployees();
        host.Orders.Put(OutboundSamples.Task());
        host.Orders.Put(OutboundSamples.Task(_other, taskNumber: 3));
        await Nightly(host);
        host.Advance(TimeSpan.FromMinutes(5));

        // Das Speichern der ersten Auftragsdatei scheitert an der Datenbank; verworfen entfallen Datei und Stand.
        host.UnitOfWork.FailWhen = () => host.Files.Items.Any(file => file.FileKind == TabletFileKinds.Order);
        host.UnitOfWork.OnDiscard = () =>
        {
            host.Files.Items.RemoveAll(file => file.FileKind == TabletFileKinds.Order);
            host.Transfers.Items.RemoveAll(transfer => transfer.TaskId == OutboundSamples.TaskId);
        };

        var result = await Nightly(host);

        result.IsSuccess.Should().BeTrue();
        host.UnitOfWork.Discards.Should().BeGreaterThan(0);
        host.Orders.Tasks[OutboundSamples.TaskId].TransferStatus.Should().Be(TabletTransferStatuses.Marked, "nur diese Etappe scheitert");
        host.Orders.Tasks[_other].TransferStatus.Should().Be(TabletTransferStatuses.InPortal);
        host.Events.OfKind(TabletTransferEventKinds.Error).Should().ContainSingle().Which.TaskId.Should().Be(OutboundSamples.TaskId);
        host.Runs.Items.Single(run => run.Kind == TabletRunKinds.OrdersNightly).State.Should().Be(TabletRunStates.FinishedWithErrors);
    }
}

/// <summary>Die Schnittstelle arbeitet nur für den eingestellten Mandanten (<c>Helios:Tablet:TenantId</c>).</summary>
public sealed class OutboundTenantScopeTests
{
    [Fact]
    public async Task Transfer_manuell_einer_anderen_Firma_schreibt_nichts()
    {
        var host = new OutboundTestHost().KnowAllEmployees();
        host.Orders.Put(OutboundSamples.Task());
        host.Tenant.Tenant = OutboundSamples.OtherTenantId;

        var result = await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(TabletOutboundRules.OtherTenant);
        host.Runs.Items.Should().BeEmpty();
        host.OutboundNames.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_eingestellten_Mandanten_schreibt_und_loescht_der_Ausgang_nichts()
    {
        var host = new OutboundTestHost();
        host.Options = host.Options with { TenantId = Guid.Empty };

        var list = await host.SendMasterData().Handle(new SendMasterData(TabletFileKinds.Users), CancellationToken.None);
        var withdraw = await host.Withdraw().Handle(new WithdrawOutboundFile(Guid.NewGuid()), CancellationToken.None);

        list.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(TabletOutboundRules.OtherTenant);
        withdraw.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(TabletOutboundRules.OtherTenant);
        host.OutboundNames.Should().BeEmpty();
        host.Options.IsTenant(Guid.Empty).Should().BeFalse();
        host.Options.ToString().Should().Contain("TenantId = 00000000-0000-0000-0000-000000000000");
    }
}

/// <summary>Ein fehlender oder unerreichbarer Ordner «Dispo2XOR» gilt nie als «abgeholt».</summary>
public sealed class OutboundFolderUnreachableTests
{
    private static async Task<OutboundTestHost> SentAsync()
    {
        var host = new OutboundTestHost().KnowAllEmployees();
        host.Orders.Put(OutboundSamples.Task());
        await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);
        return host;
    }

    [Fact]
    public async Task Die_Warteschlange_meldet_den_Ordner_und_laesst_die_Zustaende()
    {
        var host = await SentAsync();
        host.Folder.Missing.Add(TabletFolderKind.Outbound);
        host.Advance(TimeSpan.FromMinutes(1));

        var result = await host.Queue().Handle(new ProcessOutboundQueue(), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(TabletOutboundRules.FolderUnreachable);
        var file = host.Files.Items.Single();
        file.State.Should().Be(TabletOutboundFileStates.Written, "ein leerer Blick in einen fehlenden Ordner heisst nicht «abgeholt»");
        host.Events.OfKind(TabletTransferEventKinds.PickedUp).Should().BeEmpty();

        host.Folder.Missing.Clear();
        (await host.Queue().Handle(new ProcessOutboundQueue(), CancellationToken.None)).IsSuccess.Should().BeTrue();
        file.State.Should().Be(TabletOutboundFileStates.Written, "die Datei liegt noch im Ordner");
    }

    [Fact]
    public async Task Transfer_manuell_meldet_den_Ordner_und_erzeugt_keine_Datei()
    {
        var host = new OutboundTestHost().KnowAllEmployees();
        host.Orders.Put(OutboundSamples.Task());
        host.Folder.Missing.Add(TabletFolderKind.Outbound);

        var result = await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);

        result.Value.Sent.Should().BeFalse();
        result.Value.Rule.Should().Be(TabletOutboundRules.FolderUnreachable);
        host.Files.Items.Should().BeEmpty();
        host.Orders.Tasks[OutboundSamples.TaskId].TransferStatus.Should().Be(TabletTransferStatuses.Marked);
    }

    [Fact]
    public async Task Zurueckziehen_meldet_den_Ordner_statt_in_Bearbeitung()
    {
        var host = await SentAsync();
        host.Folder.Missing.Add(TabletFolderKind.Outbound);

        var result = await host.Withdraw().Handle(new WithdrawOutboundFile(host.Files.Items.Single().Id), CancellationToken.None);

        result.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(TabletOutboundRules.FolderUnreachable);
        host.Files.Items.Single().State.Should().Be(TabletOutboundFileStates.Written);
    }
}

/// <summary>Der Probelauf vergibt keine dauerhaften Schlüssel.</summary>
public sealed class DryRunKeyTests
{
    [Fact]
    public async Task Der_Probelauf_legt_keine_Schluessel_an_und_zaehlt_keinen_Zaehler_weiter()
    {
        var host = new OutboundTestHost(dryRun: true);
        host.Orders.Put(OutboundSamples.Task());
        var counters = new Dictionary<int, int>(host.Keys.Counters);

        var result = await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);
        await host.SendMasterData().Handle(new SendMasterData(TabletFileKinds.Vehicles), CancellationToken.None);
        await host.SendMasterData().Handle(new SendMasterData(TabletFileKinds.Items), CancellationToken.None);

        result.Value.Message.Should().StartWith("Probelauf");
        host.Folder.Names(TabletFolderKind.DryRun).Should().HaveCount(3);
        host.Keys.Keys.Should().BeEmpty("im Probelauf wird kein Schlüssel gespeichert");
        host.Keys.Counters.Should().BeEquivalentTo(counters);
    }

    [Fact]
    public async Task Vorschau_nimmt_den_gespeicherten_dann_den_alten_dann_einen_vorlaeufigen_Schluessel()
    {
        var keys = new InMemoryExternalKeys().WithCounters();
        var stored = Guid.NewGuid();
        var legacy = Guid.NewGuid();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        keys.Keys[(ExternalKeyKinds.Assignment, stored)] = (8_100_000, false);
        var resolver = new PreviewOutboundKeyResolver(keys, keys);

        var resolved = await resolver.ResolveAsync(
            ExternalKeyKinds.Assignment,
            [new(stored, 7_000_009), new(legacy, 7_000_001), new(first, null), new(second, null)],
            CancellationToken.None);
        var again = await resolver.ResolveAsync(ExternalKeyKinds.Assignment, [new(first, null)], CancellationToken.None);

        resolved.Should().BeEquivalentTo(new Dictionary<Guid, int> { [stored] = 8_100_000, [legacy] = 7_000_001, [first] = 8_000_000, [second] = 8_000_001 });
        again[first].Should().Be(8_000_000, "vorläufige Werte bleiben je Instanz gleich");
        keys.Counters[ExternalKeyKinds.Assignment].Should().Be(8_000_000);
        keys.Keys.Should().ContainSingle();
    }

    [Fact]
    public async Task Vorschau_lehnt_ab_wie_der_echte_Lauf()
    {
        var keys = new InMemoryExternalKeys();
        var resolver = new PreviewOutboundKeyResolver(keys, keys);

        var missing = () => resolver.ResolveAsync(ExternalKeyKinds.Vehicle, [new(Guid.NewGuid(), null)], CancellationToken.None);
        var range = () => resolver.ResolveAsync(ExternalKeyKinds.Vehicle, [new(Guid.NewGuid(), 100_000)], CancellationToken.None);

        OutboundKeys.RuleOf((await missing.Should().ThrowAsync<InvalidOperationException>()).Which).Should().Be(TabletRules.KeysCounterMissing);
        OutboundKeys.RuleOf((await range.Should().ThrowAsync<InvalidOperationException>()).Which).Should().Be(TabletRules.KeysVehicleRange);
    }
}

/// <summary>Zugangsdaten der Wurzel (XF-01) stehen nie im gespeicherten Inhalt.</summary>
public sealed class RootCredentialTests
{
    [Fact]
    public async Task Zugangsdaten_stehen_nur_in_der_Datei_im_Ordner()
    {
        var host = new OutboundTestHost().KnowAllEmployees();
        host.Options = host.Options with { RootLoginName = "portal-login", RootPassword = "geheim-123" };
        host.Orders.Put(OutboundSamples.Task());

        await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);
        await host.SendMasterData().Handle(new SendMasterData(TabletFileKinds.Users), CancellationToken.None);

        host.Files.Items.Should().HaveCount(2);
        foreach (var file in host.Files.Items)
        {
            var stored = OutboundTestHost.Text(file.Content!);
            stored.Should().Contain("loginname=\"\" password=\"\"").And.NotContain("geheim-123").And.NotContain("portal-login");
            var written = OutboundTestHost.Text(host.Folder.Get(TabletFolderKind.Outbound, file.FileName)!);
            written.Should().Be(stored.Replace("loginname=\"\" password=\"\"", "loginname=\"portal-login\" password=\"geheim-123\"", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Ohne_Zugangsdaten_und_bei_der_Artikelliste_bleiben_die_Bytes()
    {
        var options = new TabletOptions { PortalCompanyId = 10_000_001 };
        var order = ImportXmlWriter.WriteUsers(options.ContentFileHeader, []);
        var items = ImportXmlWriter.WriteItems([]);

        OutboundRootCredentials.ForFolder(order, TabletFileKinds.Users, options).Should().BeSameAs(order);
        OutboundRootCredentials.ForFolder(items, TabletFileKinds.Items, options with { RootPassword = "x" }).Should().BeSameAs(items);
        OutboundTestHost.Text(OutboundRootCredentials.ForFolder(order, TabletFileKinds.Users, options with { RootPassword = "p&\"" }))
            .Should().Contain("password=\"p&amp;&quot;\"").And.EndWith(" />");
    }
}

/// <summary>Personalnummern gelten erst als bekannt, wenn XOR die Mitarbeiterliste abgeholt hat (XR-06).</summary>
public sealed class KnownEmployeeNumberTests
{
    private static readonly Guid _second = Guid.Parse("11111111-0000-4000-8000-000000000002");

    [Fact]
    public async Task Nach_einer_haengenden_Liste_loest_der_naechste_Auftrag_wieder_eine_Liste_aus()
    {
        var host = new OutboundTestHost();
        host.Orders.Put(OutboundSamples.Task());
        await host.SendMasterData().Handle(new SendMasterData(TabletFileKinds.Users), CancellationToken.None);
        host.Advance(TimeSpan.FromMinutes(31));
        await host.Queue().Handle(new ProcessOutboundQueue(), CancellationToken.None);
        host.Files.Items.Single().State.Should().Be(TabletOutboundFileStates.Stuck);

        var result = await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);

        result.Value.Sent.Should().BeFalse("XOR kennt den Teamleiter noch nicht");
        result.Value.Message.Should().Contain("Mitarbeiterliste");
        host.Files.Items.Count(file => file.FileKind == TabletFileKinds.Users).Should().Be(2);
        host.Orders.Tasks[OutboundSamples.TaskId].TransferStatus.Should().Be(TabletTransferStatuses.Marked);
    }

    [Fact]
    public async Task Eine_zurueckgezogene_Liste_macht_keine_Nummer_bekannt()
    {
        var host = new OutboundTestHost();
        await host.SendMasterData().Handle(new SendMasterData(TabletFileKinds.Users), CancellationToken.None);

        await host.Withdraw().Handle(new WithdrawOutboundFile(host.Files.Items.Single().Id), CancellationToken.None);
        await host.Queue().Handle(new ProcessOutboundQueue(), CancellationToken.None);

        host.Known.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Ein_zweiter_Auftrag_desselben_Teamleiters_wartet_auf_dieselbe_Liste()
    {
        var host = new OutboundTestHost();
        host.Orders.Put(OutboundSamples.Task());
        host.Orders.Put(OutboundSamples.Task(_second, taskNumber: 3));

        await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);
        var second = await host.TransferTaskNow().Handle(new TransferTaskNow(_second), CancellationToken.None);

        second.Value.Sent.Should().BeFalse();
        host.Files.Items.Count(file => file.FileKind == TabletFileKinds.Users).Should().Be(1);
        host.Transfers.Items.Should().HaveCount(2).And.OnlyContain(transfer => transfer.IsPending);
    }

    // Die Fälschung des Stores sieht wie die Datenbank nur gespeicherte Nummern und lehnt beim Speichern
    // doppelte ab (eindeutiger Index tenant_id, number); ein Aufruf je abgeholte Liste scheiterte hier.

    [Fact]
    public async Task Eine_haengende_Liste_und_ihre_Nachfolgerin_im_selben_Durchgang_abgeholt()
    {
        var host = new OutboundTestHost();
        host.Orders.Put(OutboundSamples.Task());
        await host.SendMasterData().Handle(new SendMasterData(TabletFileKinds.Users), CancellationToken.None);
        host.Advance(TimeSpan.FromMinutes(31));
        await host.Queue().Handle(new ProcessOutboundQueue(), CancellationToken.None);
        await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);
        var lists = host.Files.Items.Where(file => file.FileKind == TabletFileKinds.Users).ToList();
        lists.Should().HaveCount(2, "die Nachfolgerin trägt dieselben, noch unbekannten Nummern");

        // XOR läuft wieder an und verarbeitet beide Listen im selben Lauf.
        host.XorPicksUpAll();
        host.Advance(TimeSpan.FromMinutes(1));
        var result = await host.Queue().Handle(new ProcessOutboundQueue(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        host.UnitOfWork.Poisoned.Should().BeFalse("keine Nummer wird zweimal angelegt");
        lists.Should().OnlyContain(file => file.State == TabletOutboundFileStates.PickedUp);
        host.Known.Items.Keys.Should().BeEquivalentTo(new[] { 123456, 234567, 345678 });
        host.Known.Added.Should().BeEmpty();
        host.Orders.Tasks[OutboundSamples.TaskId].TransferStatus.Should().Be(TabletTransferStatuses.InPortal, "der wartende Auftrag folgt im selben Schritt");
    }

    [Fact]
    public async Task Zwei_Listen_der_Einfuehrung_nach_einem_Unterbruch_des_Ordners_gemeinsam_ausgewertet()
    {
        // Bei der Einführung ist keine Nummer bekannt: Liste des Abendlaufs und Knopf «Mitarbeiter».
        var host = new OutboundTestHost();
        await host.SendMasterData().Handle(new SendMasterData(TabletFileKinds.Users), CancellationToken.None);
        await host.SendMasterData().Handle(new SendMasterData(TabletFileKinds.Users), CancellationToken.None);
        host.Files.Items.Should().HaveCount(2);

        // Während Helios den Ordner nicht erreicht, holt XOR beide Listen ab.
        host.XorPicksUpAll();
        host.Folder.Missing.Add(TabletFolderKind.Outbound);
        host.Advance(TimeSpan.FromMinutes(1));
        (await host.Queue().Handle(new ProcessOutboundQueue(), CancellationToken.None)).IsFailed.Should().BeTrue();
        host.Folder.Missing.Clear();
        host.Advance(TimeSpan.FromMinutes(1));

        var result = await host.Queue().Handle(new ProcessOutboundQueue(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        host.UnitOfWork.Poisoned.Should().BeFalse();
        host.Files.Items.Should().OnlyContain(file => file.State == TabletOutboundFileStates.PickedUp);
        host.Events.OfKind(TabletTransferEventKinds.PickedUp).Should().HaveCount(2);
        host.Known.Items.Keys.Should().BeEquivalentTo(new[] { 123456, 234567, 345678 });
        (await host.Queue().Handle(new ProcessOutboundQueue(), CancellationToken.None)).IsSuccess.Should().BeTrue("die Warteschlange läuft weiter");
    }
}

/// <summary>Bei einem Wiederanlauf geht eine Hindatei nie ein zweites Mal hinaus (5.2 Schritt 5).</summary>
public sealed class RestartWriteTests
{
    private static async Task<OutboundTestHost> AbortedAfterRenameAsync()
    {
        var host = new OutboundTestHost().KnowAllEmployees();
        host.Orders.Put(OutboundSamples.Task());
        host.FolderPort.CancelAfterVisibleXml = true;

        await FluentActions.Awaiting(() => host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None))
            .Should().ThrowAsync<OperationCanceledException>();
        host.Files.Items.Single().State.Should().Be(TabletOutboundFileStates.Created, "der Dienst brach vor dem Speichern ab");
        host.OutboundNames.Should().Equal("Import_1_200001.xml");
        return host;
    }

    [Fact]
    public async Task Hat_XOR_die_Datei_schon_verarbeitet_wird_sie_nicht_neu_geschrieben()
    {
        var host = await AbortedAfterRenameAsync();
        host.XorPicksUpAll();
        var writes = host.FolderPort.Writes;
        host.Advance(TimeSpan.FromMinutes(1));

        await host.Queue().Handle(new ProcessOutboundQueue(), CancellationToken.None);

        host.OutboundNames.Should().BeEmpty("die Datei ging schon hinaus");
        host.FolderPort.Writes.Should().Be(writes);
        host.Orders.Tasks[OutboundSamples.TaskId].TransferStatus.Should().Be(TabletTransferStatuses.InPortal);
        host.Transfers.Items.Single().SendCount.Should().Be(1);

        await host.Queue().Handle(new ProcessOutboundQueue(), CancellationToken.None);
        host.Files.Items.Single().State.Should().Be(TabletOutboundFileStates.PickedUp);
    }

    [Fact]
    public async Task Liest_XOR_die_Datei_noch_bleibt_sie_wie_sie_ist()
    {
        var host = await AbortedAfterRenameAsync();
        await host.Folder.MoveAsync(TabletFolderKind.Outbound, "Import_1_200001.xml", TabletFolderKind.Outbound, "Import_1_200001.xml.imp", CancellationToken.None);

        await host.Queue().Handle(new ProcessOutboundQueue(), CancellationToken.None);

        host.OutboundNames.Should().Equal("Import_1_200001.xml.imp");
        host.Files.Items.Single().State.Should().Be(TabletOutboundFileStates.Written);
    }

    [Fact]
    public async Task Abbruch_vor_dem_Umbenennen_benennt_nur_noch_um()
    {
        var host = new OutboundTestHost().KnowAllEmployees();
        host.Orders.Put(OutboundSamples.Task());
        var run = await host.Engine.StartRunAsync(TabletRunKinds.OrderSingle, TabletRunTriggers.User, null, null, CancellationToken.None);
        var content = ImportXmlWriter.WriteOrders(host.Options.ContentFileHeader, []);
        var file = TabletOutboundFile.Create(Guid.NewGuid(), run.Id, TabletFileKinds.Order, 200_100, "Import_1_200100.xml", content, 0, isDryRun: false);
        file.SeeName(TabletOutboundEngine.StagedName(file.FileName));
        await host.Files.AddAsync(file, CancellationToken.None);
        host.Folder.Put(TabletFolderKind.Outbound, "Import_1_200100.tmp", content);

        await host.Queue().Handle(new ProcessOutboundQueue(), CancellationToken.None);

        host.OutboundNames.Should().Equal("Import_1_200100.xml");
        host.FolderPort.Writes.Should().Be(0);
        file.State.Should().Be(TabletOutboundFileStates.Written);
    }
}
