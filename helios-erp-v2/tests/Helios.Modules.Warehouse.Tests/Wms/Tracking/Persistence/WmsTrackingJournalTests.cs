#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Tracking.Common;
using Helios.Modules.Warehouse.Application.Wms.Tracking.Common.Ports;
using Helios.Modules.Warehouse.Domain.Wms.Tracking;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Tracking;
using Helios.Modules.Warehouse.Tests.Wms.Tracking.Domain;
using Microsoft.Extensions.DependencyInjection;
using static Helios.Modules.Warehouse.Tests.Wms.Tracking.Domain.TrackingTestData;

namespace Helios.Modules.Warehouse.Tests.Wms.Tracking.Persistence;

/// <summary>
/// Grundstufen aus der Buchung (WR-T62, WR-T68), Zusammenfassung des Lesers und Registrierung ohne Datenbank: die reinen
/// Teile von Journal, Repository und Leser.
/// </summary>
public sealed class WmsTrackingJournalTests
{
    private static WmsBaseStageInput Input(
        TrackingDirection direction,
        Guid? serial,
        decimal quantity = 1m,
        Guid? task = null,
        Guid? item = null,
        Guid? client = null) =>
        new(SomeOrder, task ?? TaskA, PositionId: Guid.Empty, client ?? Client, item ?? SomeItem, serial, direction, quantity, Now, User, "Beat Beispiel");

    [Fact]
    public void Je_Stueck_eine_Grundstufe_aus_der_Buchung()
    {
        var plan = WmsBaseStagePlan.Plan(
            [Input(TrackingDirection.Outbound, Serial1), Input(TrackingDirection.Inbound, Serial2), Input(TrackingDirection.Outbound, null, 3m, item: OtherItem)],
            new HashSet<WmsStageKey>());

        plan.Incomplete.Should().BeEmpty();
        plan.Entries.Select(data => (data.Stage, data.SerialNumberId, data.Quantity)).Should().Equal(
            (30, (Guid?)Serial1, 1m),
            (20, (Guid?)Serial2, 1m),
            (30, (Guid?)null, 3m));
        plan.Entries.Should().OnlyContain(data => data.PositionId == null && data.RecordedByUserId == User && data.RecordedByName == "Beat Beispiel");
        plan.Entries.Select(data => WmsTrackingEntry.RecordBaseStage(data).IsSuccess).Should().OnlyContain(ok => ok);
    }

    [Fact]
    public void WR_T62_Vorhandene_und_doppelte_Stuecke_werden_uebergangen()
    {
        var existing = new HashSet<WmsStageKey> { new(TaskA, 30, SomeItem, Serial1) };

        var plan = WmsBaseStagePlan.Plan(
            [
                Input(TrackingDirection.Outbound, Serial1),
                Input(TrackingDirection.Outbound, Serial2),
                Input(TrackingDirection.Outbound, Serial2),
                Input(TrackingDirection.Outbound, Serial1, task: TaskB),
            ],
            existing);

        plan.Entries.Select(data => (data.TaskId, data.SerialNumberId)).Should().Equal((TaskA, (Guid?)Serial2), (TaskB, (Guid?)Serial1));
    }

    [Fact]
    public void Mengenartikel_aus_zwei_Faechern_ergibt_einen_Eintrag_mit_der_Summe()
    {
        var plan = WmsBaseStagePlan.Plan(
            [Input(TrackingDirection.Outbound, null, 2m, item: OtherItem), Input(TrackingDirection.Outbound, Guid.Empty, 1.5m, item: OtherItem)],
            new HashSet<WmsStageKey>());

        plan.Entries.Should().ContainSingle().Which.Quantity.Should().Be(3.5m);
    }

    [Fact]
    public void Seriennummer_zaehlt_immer_ein_Stueck()
    {
        var plan = WmsBaseStagePlan.Plan([Input(TrackingDirection.Inbound, Serial1, 4m)], new HashSet<WmsStageKey>());

        plan.Entries.Single().Quantity.Should().Be(1m);
    }

    [Fact]
    public void Unvollstaendige_Eingaben_werden_genannt_nicht_geschrieben()
    {
        var plan = WmsBaseStagePlan.Plan(
            [Input(TrackingDirection.Outbound, Serial1, item: Guid.Empty), Input(TrackingDirection.Outbound, Serial2, client: Guid.Empty), Input((TrackingDirection)9, Serial3)],
            new HashSet<WmsStageKey>());

        plan.Entries.Should().BeEmpty();
        plan.Incomplete.Should().HaveCount(3);
    }

    [Fact]
    public void Vorhanden_sind_gespeicherte_ausser_den_eben_zurueckgenommenen_und_neue()
    {
        var withdrawn = TrackingTestData.Base(TrackingDirection.Outbound, Serial1);
        withdrawn.WithdrawBaseStage(User, Now).Should().BeTrue();
        var added = TrackingTestData.Base(TrackingDirection.Outbound, Serial2);
        var stored = new[]
        {
            new WmsStageRow(withdrawn.Id, TaskA, 30, SomeItem, Serial1),
            new WmsStageRow(WmsTrackingEntryId.New(), TaskA, 30, SomeItem, Serial3),
        };

        var keys = WmsTrackingJournal.CombineExisting(stored, [withdrawn, added]);

        keys.Should().BeEquivalentTo(new[] { new WmsStageKey(TaskA, 30, SomeItem, Serial3), new WmsStageKey(TaskA, 30, SomeItem, Serial2) });
    }

    [Fact]
    public void Listen_nehmen_den_Zustand_im_Speicher()
    {
        // Verschiedene Zeitpunkte: Die Reihenfolge folgt dem Zeitpunkt, nicht der Reihenfolge des Anlegens (Nachprüfung W5:
        // UUID v7 steigt innerhalb derselben Millisekunde nicht sicher an).
        var first = Capture(TrackingDirection.Outbound, 31, Serial1, at: Now.AddSeconds(1));
        var cancelled = Capture(TrackingDirection.Outbound, 32, Serial1, at: Now.AddSeconds(2));
        cancelled.Cancel(User, Now.AddSeconds(3)).IsSuccess.Should().BeTrue();
        var fresh = Capture(TrackingDirection.Outbound, 32, Serial2, at: Now);

        WmsTrackingRepository.Merge([first, cancelled], [cancelled, fresh], includeCancelled: false).Should().Equal(fresh, first);
        WmsTrackingRepository.Merge([first, cancelled], [cancelled, fresh], includeCancelled: true).Should().Equal(fresh, first, cancelled);
    }

    [Fact]
    public void Listen_bei_gleichem_Zeitpunkt_nach_Id()
    {
        var a = Capture(TrackingDirection.Outbound, 31, Serial1);
        var b = Capture(TrackingDirection.Outbound, 31, Serial2);
        var c = Capture(TrackingDirection.Outbound, 31, Serial3);
        var expected = new[] { a, b, c }.OrderBy(entry => entry.Id.Value).ToList();

        WmsTrackingRepository.Merge([c, a], [b, c], includeCancelled: false).Should().Equal(expected);
        WmsTrackingRepository.Merge([b], [a, c], includeCancelled: true).Should().Equal(expected);
    }

    [Fact]
    public void Zusammenfassung_aktuelle_Stufe_und_Menge_darauf()
    {
        var summaries = WmsTrackingReader.Summarize(
        [
            new WmsStageTotal(TaskA, TrackingDirection.Outbound, 30, 15m),
            new WmsStageTotal(TaskA, TrackingDirection.Outbound, 33, 12m),
            new WmsStageTotal(TaskA, TrackingDirection.Outbound, 31, 15m),
            new WmsStageTotal(TaskA, TrackingDirection.Inbound, 27, 4m),
            new WmsStageTotal(TaskA, TrackingDirection.Inbound, 25, 3m),
            new WmsStageTotal(TaskB, TrackingDirection.Inbound, 20, 2m),
        ]);

        summaries.Should().HaveCount(3);
        summaries.Should().ContainEquivalentOf(new WmsTaskTrackingSummary(TaskA, TrackingDirection.Outbound, 33, 12m));
        summaries.Should().ContainEquivalentOf(new WmsTaskTrackingSummary(TaskA, TrackingDirection.Inbound, 25, 3m));
        summaries.Should().ContainEquivalentOf(new WmsTaskTrackingSummary(TaskB, TrackingDirection.Inbound, 20, 2m));
    }

    [Fact]
    public void Registrierung_traegt_alles_ein_und_ueberschreibt_den_Adapter_nicht()
    {
        var services = new ServiceCollection();
        var adapter = NSubstitute.Substitute.For<IWmsTrackingStageTexts>();
        services.AddScoped(_ => adapter);

        services.AddWmsTrackingFoundation();
        services.AddWmsTrackingFoundation();

        services.Should().ContainSingle(service => service.ServiceType == typeof(IWmsTrackingRepository));
        services.Should().ContainSingle(service => service.ServiceType == typeof(IWmsTrackingJournal));
        services.Should().ContainSingle(service => service.ServiceType == typeof(IWmsTrackingReader));
        services.Should().ContainSingle(service => service.ServiceType == typeof(IWmsTrackingStageTexts))
            .Which.ImplementationFactory.Should().NotBeNull();

        var alone = new ServiceCollection().AddWmsTrackingFoundation();
        alone.Single(service => service.ServiceType == typeof(IWmsTrackingStageTexts)).ImplementationType
            .Should().Be(typeof(UnavailableWmsTrackingStageTexts));
        alone.Should().OnlyContain(service => service.Lifetime == ServiceLifetime.Scoped);
    }
}
#endif
