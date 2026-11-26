using FluentAssertions;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Common.Ports;
using Helios.Modules.Tablet.Application.Outbound;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Keys;
using Helios.Modules.Tablet.Domain.Outbound;
using Helios.Modules.Tablet.Domain.Returns;
using Helios.Modules.Tablet.Domain.Transfers;
using Helios.Modules.Tablet.Tests.Outbound.Fakes;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Tablet.Tests.Outbound;

/// <summary>Knöpfe «Mitarbeiter», «Fahrzeug», «Artikel» (5.3; XF-02, XF-07, XR-42).</summary>
public sealed class SendMasterDataTests
{
    [Fact]
    public async Task Mitarbeiterliste_mit_Ergebnismeldung_und_bekannten_Nummern()
    {
        var host = new OutboundTestHost();

        var result = await host.SendMasterData().Handle(new SendMasterData(TabletFileKinds.Users), CancellationToken.None);

        var run = host.Runs.Items.Single();
        result.Value.Should().Be(run.Id);
        run.Remarks.Should().Be("Mitarbeiterliste Userlist_1_200001.xml geschrieben (3 Einträge, 1 ohne Personalnummer).");
        host.Known.Items.Should().BeEmpty("die Liste liegt noch ungelesen im Ordner");
        var text = OutboundTestHost.Text(host.Folder.Get(TabletFolderKind.Outbound, "Userlist_1_200001.xml")!);
        text.Should().Contain("PW=\"\"", "XF-02: kein Passwort gleich Personalnummer");
        text.Should().NotContain("USER_ID=\"0\"", "XF-07");
        host.Files.Items.Single().ElementCount.Should().Be(3);

        host.XorPicksUpAll();
        host.Advance(TimeSpan.FromMinutes(1));
        await host.Queue().Handle(new ProcessOutboundQueue(), CancellationToken.None);

        host.Known.Items.Keys.Should().BeEquivalentTo(new[] { 123456, 234567, 345678 }, "XOR hat die Liste abgeholt");
    }

    [Fact]
    public async Task Fahrzeug_und_Artikelliste_mit_alten_Schluesseln()
    {
        var host = new OutboundTestHost();

        await host.SendMasterData().Handle(new SendMasterData(TabletFileKinds.Vehicles), CancellationToken.None);
        await host.SendMasterData().Handle(new SendMasterData(TabletFileKinds.Items), CancellationToken.None);

        var vehicles = OutboundTestHost.Text(host.Folder.Get(TabletFolderKind.Outbound, "Vehicle_1_200001.xml")!);
        vehicles.Should().Contain("VEHICLE_ID=\"17\"").And.Contain("VEHICLE_ID=\"4\"").And.Contain("NOTE=\"Agentur\"");
        var items = OutboundTestHost.Text(host.Folder.Get(TabletFolderKind.Outbound, "Itemlist_1_200002.xml")!);
        items.Should().StartWith("<DocumentElement>", "XOR verlangt die Wurzel als erstes Kind (keine Deklaration)");
        host.Keys.Keys[(ExternalKeyKinds.Vehicle, OutboundSamples.Truck)].Should().Be((17, true));
    }

    [Fact]
    public async Task Probelauf_schreibt_in_den_Probeordner_und_merkt_keine_Nummern()
    {
        var host = new OutboundTestHost(dryRun: true);

        var result = await host.SendMasterData().Handle(new SendMasterData(TabletFileKinds.Users), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        host.OutboundNames.Should().BeEmpty();
        host.Folder.Names(TabletFolderKind.DryRun).Should().Equal("Userlist_1_200001.xml");
        host.Known.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Neues_Fahrzeug_ohne_Zaehler_scheitert_mit_Regel()
    {
        var host = new OutboundTestHost();
        host.Keys.Counters.Clear();
        host.Resources.Vehicles.Add(new TabletVehicleSource(Guid.NewGuid(), TabletResourceKinds.Vehicle, null, 10099, "Neu", string.Empty, 301, "Lastwagen", false, true));

        var result = await host.SendMasterData().Handle(new SendMasterData(TabletFileKinds.Vehicles), CancellationToken.None);

        result.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(TabletRules.KeysCounterMissing);
        host.Runs.Items.Single().State.Should().Be(4);
        host.Files.Items.Should().BeEmpty();
    }

    [Fact]
    public void Nur_Listen_sind_erlaubt()
    {
        var validator = new SendMasterDataValidator();

        validator.Validate(new SendMasterData(TabletFileKinds.Order)).IsValid.Should().BeFalse();
        validator.Validate(new SendMasterData(5)).IsValid.Should().BeFalse();
        validator.Validate(new SendMasterData(TabletFileKinds.Items)).IsValid.Should().BeTrue();
    }
}

/// <summary>«Zurückziehen» einer Hindatei (5.4).</summary>
public sealed class WithdrawOutboundFileTests
{
    private static async Task<OutboundTestHost> SentAsync()
    {
        var host = new OutboundTestHost().KnowAllEmployees();
        host.Orders.Put(OutboundSamples.Task());
        await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);
        return host;
    }

    [Fact]
    public async Task Loescht_alle_Namensformen_und_setzt_Zustand_5()
    {
        var host = await SentAsync();
        var file = host.Files.Items.Single();
        await host.Folder.MoveAsync(TabletFolderKind.Outbound, file.FileName, TabletFolderKind.Outbound, "Import_1_200001retry.xml", CancellationToken.None);
        host.Folder.Put(TabletFolderKind.Outbound, "Import_1_200001retry.xml.imp", [1]);
        host.Folder.Put(TabletFolderKind.Outbound, "Import_1_2000011.xml", [2]);

        var result = await host.Withdraw().Handle(new WithdrawOutboundFile(file.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        file.State.Should().Be(TabletOutboundFileStates.Withdrawn);
        host.OutboundNames.Should().Equal("Import_1_2000011.xml");
        host.Events.OfKind(TabletTransferEventKinds.NotSent).Single().Text.Should().Contain("zurückgezogen");
    }

    [Fact]
    public async Task Eine_abgeholte_Datei_kann_nicht_zurueckgezogen_werden()
    {
        var host = await SentAsync();
        host.XorPicksUpAll();
        await host.Queue().Handle(new ProcessOutboundQueue(), CancellationToken.None);

        var result = await host.Withdraw().Handle(new WithdrawOutboundFile(host.Files.Items.Single().Id), CancellationToken.None);

        result.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(TabletOutboundRules.PickedUp);
    }

    [Fact]
    public async Task Ein_wartender_Auftrag_wird_freigegeben_und_bleibt_markiert()
    {
        var host = new OutboundTestHost();
        host.Orders.Put(OutboundSamples.Task());
        await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);
        var order = host.Files.Items.Single(file => file.FileKind == TabletFileKinds.Order);

        await host.Withdraw().Handle(new WithdrawOutboundFile(order.Id), CancellationToken.None);

        order.State.Should().Be(TabletOutboundFileStates.Withdrawn);
        host.Transfers.Items.Single().IsPending.Should().BeFalse();
        host.Orders.Tasks[OutboundSamples.TaskId].TransferStatus.Should().Be(TabletTransferStatuses.Marked);
        host.Advance(TimeSpan.FromMinutes(10));
        await host.Queue().Handle(new ProcessOutboundQueue(), CancellationToken.None);
        host.OutboundNames.Should().NotContain(order.FileName);
    }

    [Fact]
    public async Task Datei_in_Bearbeitung_meldet_spaeter_erneut()
    {
        var host = await SentAsync();
        host.FolderPort.FailNextDelete = new IOException("in use");

        var result = await host.Withdraw().Handle(new WithdrawOutboundFile(host.Files.Items.Single().Id), CancellationToken.None);

        result.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(TabletOutboundRules.FileInUse);
        host.Files.Items.Single().State.Should().Be(TabletOutboundFileStates.Written);
    }

    [Fact]
    public async Task Unbekannte_Datei_ist_nicht_gefunden()
    {
        var host = new OutboundTestHost();

        var result = await host.Withdraw().Handle(new WithdrawOutboundFile(Guid.NewGuid()), CancellationToken.None);

        result.Errors.Single().Should().BeOfType<NotFoundError>();
    }
}

/// <summary>Zähler der Schlüssel (XR-16).</summary>
public sealed class InitializeExternalKeysTests
{
    private static OutboundTestHost Host()
    {
        var host = new OutboundTestHost();
        host.Keys.Counters.Clear();
        return host;
    }

    [Fact]
    public async Task Beim_ersten_Mal_braucht_es_die_Zahlen_aus_dem_Altsystem()
    {
        var host = Host();

        var result = await host.InitializeKeys().Handle(new InitializeExternalKeys(), CancellationToken.None);

        result.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(TabletOutboundRules.LegacyMaximaMissing);
        host.Keys.Counters.Should().BeEmpty();
    }

    [Fact]
    public async Task Je_Art_hoechster_alter_Schluessel_plus_1_Artikel_ueber_der_Artikelnummer()
    {
        var host = Host();

        var result = await host.InitializeKeys().Handle(
            new InitializeExternalKeys(new ExternalKeyLegacyMaxima(812, 2, 2300, 0, 7_900_000)),
            CancellationToken.None);

        result.Value.Should().BeEquivalentTo(new
        {
            NextVehicle = 813,
            NextAgencyVehicle = 5,
            NextItem = 2301,
            NextAssignment = 7_900_001,
        });
        host.Keys.Counters[ExternalKeyKinds.AgencyVehicle].Should().Be(5, "aus der Liste: Agenturfahrzeug 4 ist grösser als 2");
    }

    [Fact]
    public async Task Rein_numerische_Artikelnummern_heben_den_Artikelzaehler()
    {
        var host = Host();
        host.Items.Items.Add(new TabletItemSource(Guid.NewGuid(), null, "50172", "Karton", "Stk", 3, "Miete", true));

        var result = await host.InitializeKeys().Handle(new InitializeExternalKeys(new ExternalKeyLegacyMaxima(0, 0, 2300, 0, 1)), CancellationToken.None);

        result.Value.NextItem.Should().Be(50_173);
    }

    [Fact]
    public async Task Fahrzeugschluessel_bleiben_unter_100000()
    {
        var host = Host();

        var result = await host.InitializeKeys().Handle(new InitializeExternalKeys(new ExternalKeyLegacyMaxima(99_999, 0, 0, 0, 1)), CancellationToken.None);

        result.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(TabletRules.KeysVehicleRange);
        host.Keys.Counters.Should().BeEmpty();
    }

    [Fact]
    public async Task Zaehler_sinken_nie_und_ein_zweiter_Aufruf_braucht_keine_Zahlen()
    {
        var host = new OutboundTestHost();

        var result = await host.InitializeKeys().Handle(new InitializeExternalKeys(), CancellationToken.None);

        result.Value.NextAssignment.Should().Be(8_000_000);
        result.Value.NextVehicle.Should().Be(900);
    }

    [Fact]
    public async Task Nur_mit_Recht_Einfuehrung()
    {
        var host = Host();
        host.User = new FakeCurrentUser(TabletPermissions.Send);

        var result = await host.InitializeKeys().Handle(new InitializeExternalKeys(new ExternalKeyLegacyMaxima(1, 1, 1, 1, 1)), CancellationToken.None);

        result.Errors.Single().Should().BeOfType<ForbiddenError>();
    }
}
