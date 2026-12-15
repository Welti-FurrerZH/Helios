using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Wms.Tracking;
using Helios.Modules.Warehouse.Domain.Wms.Tracking.Rules;
using static Helios.Modules.Warehouse.Tests.Wms.Tracking.Domain.TrackingTestData;

namespace Helios.Modules.Warehouse.Tests.Wms.Tracking.Domain;

/// <summary>Prüfung der Erfassung je Zeile (Entwurf «WMS-Tracking» 4.2, 4.8; WR-T59 bis WR-T64, WR-T66).</summary>
public sealed class TrackingCaptureRulesTests
{
    private static readonly TrackingCaptureContext Outbound = new(TaskA, Client, TrackingDirection.Outbound, ConfirmForeign: false);
    private static readonly TrackingCaptureContext Inbound = new(TaskA, Client, TrackingDirection.Inbound, ConfirmForeign: false);

    private static TrackingCaptureCandidate SerialLine(
        Guid? serial = null,
        Guid? item = null,
        Guid? itemClient = null,
        bool hasSerials = true,
        bool inStock = false,
        bool issuedOnTask = true,
        bool hasPosition = true,
        bool alreadyRecorded = false,
        bool unknownItem = false) =>
        new("SN-1", IsSerialLine: true, serial ?? Serial1, unknownItem ? null : item ?? SomeItem, itemClient ?? Client, hasSerials, 1m,
            inStock, issuedOnTask, hasPosition, alreadyRecorded);

    private static TrackingCaptureCandidate QuantityLine(decimal quantity = 4m, bool hasSerials = false, bool hasPosition = true, Guid? item = null) =>
        new("A-100", IsSerialLine: false, null, item ?? OtherItem, Client, hasSerials, quantity, false, false, hasPosition, false);

    [Fact]
    public void Erfasst_ohne_Rueckfrage()
    {
        var verdict = TrackingCaptureRules.Evaluate(Outbound, SerialLine());

        verdict.Outcome.Should().Be(TrackingCaptureOutcome.Saved);
        verdict.IsSaved.Should().BeTrue();
        verdict.IsForeign.Should().BeFalse();
        verdict.Rule.Should().BeNull();
    }

    [Fact]
    public void TF_09_Unbekannte_Seriennummer_wird_mit_Grund_abgelehnt_statt_still_gestrichen()
    {
        var unknown = SerialLine() with { SerialNumberId = null };

        var verdict = TrackingCaptureRules.Evaluate(Inbound, unknown);

        verdict.Outcome.Should().Be(TrackingCaptureOutcome.Rejected);
        verdict.Rule.Should().Be(WmsTrackingRuleNames.SerialUnknown);
        verdict.Message.Should().Contain("Hinzufügen");
        TrackingCaptureRules.Evaluate(Inbound, SerialLine(unknownItem: true)).Rule.Should().Be(WmsTrackingRuleNames.SerialUnknown);
    }

    [Fact]
    public void TF_05_Artikel_ohne_Lagerkunde_eigene_Meldung()
    {
        var line = SerialLine() with { ItemClientId = null };

        TrackingCaptureRules.Evaluate(Outbound, line).Rule.Should().Be(WmsTrackingRuleNames.ItemWithoutClient);
    }

    [Fact]
    public void WR_T59_Fremder_Lagerkunde_abgelehnt()
    {
        TrackingCaptureRules.Evaluate(Outbound, SerialLine(itemClient: OtherClient)).Rule.Should().Be(WmsTrackingRuleNames.SerialWrongClient);
        TrackingCaptureRules.Evaluate(Outbound, QuantityLine() with { ItemClientId = OtherClient }).Rule
            .Should().Be(WmsTrackingRuleNames.SerialWrongClient);
    }

    [Fact]
    public void Unbekannter_Mengenartikel_abgelehnt()
    {
        TrackingCaptureRules.Evaluate(Outbound, QuantityLine() with { ItemId = null }).Rule.Should().Be(WmsTrackingRuleNames.ItemUnknown);
    }

    [Fact]
    public void TF_04_Seriennummernpflicht_nur_ueber_Seriennummern_sonst_nur_ueber_Menge()
    {
        TrackingCaptureRules.Evaluate(Outbound, QuantityLine(hasSerials: true)).Rule.Should().Be(WmsTrackingRuleNames.SerialRequired);
        TrackingCaptureRules.Evaluate(Outbound, SerialLine(hasSerials: false)).Rule.Should().Be(WmsTrackingRuleNames.QuantityRequired);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    [InlineData(1.001)]
    public void WR_T64_Menge_ungueltig(decimal quantity)
    {
        TrackingCaptureRules.Evaluate(Outbound, QuantityLine(quantity)).Rule.Should().Be(WmsTrackingRuleNames.QuantityInvalid);
    }

    [Fact]
    public void WR_T62_Schon_erfasst_ist_kein_Fehler()
    {
        var verdict = TrackingCaptureRules.Evaluate(Outbound, SerialLine(alreadyRecorded: true));

        verdict.Outcome.Should().Be(TrackingCaptureOutcome.AlreadyRecorded);
        verdict.Rule.Should().Be(WmsTrackingRuleNames.AlreadyRecorded);
    }

    [Fact]
    public void WR_T60_Einlagerung_einer_Seriennummer_an_Lager_abgelehnt()
    {
        TrackingCaptureRules.Evaluate(Inbound, SerialLine(inStock: true)).Rule.Should().Be(WmsTrackingRuleNames.SerialInStock);
        TrackingCaptureRules.Evaluate(Outbound, SerialLine(inStock: true)).Outcome.Should().Be(TrackingCaptureOutcome.Saved);
    }

    [Fact]
    public void WR_T60_Auslagerung_nicht_auf_dieser_Etappe_mit_Rueckfrage()
    {
        var line = SerialLine(issuedOnTask: false, hasPosition: false);

        var question = TrackingCaptureRules.Evaluate(Outbound, line);
        var confirmed = TrackingCaptureRules.Evaluate(Outbound with { ConfirmForeign = true }, line);

        question.Outcome.Should().Be(TrackingCaptureOutcome.NeedsConfirmation);
        question.Rule.Should().Be(WmsTrackingRuleNames.SerialNotOnTask);
        confirmed.Outcome.Should().Be(TrackingCaptureOutcome.Saved);
        confirmed.IsForeign.Should().BeTrue();
    }

    [Fact]
    public void WR_T63_Fremdartikel_mit_Rueckfrage()
    {
        var serial = SerialLine(hasPosition: false);
        var quantity = QuantityLine(hasPosition: false);

        TrackingCaptureRules.Evaluate(Inbound, serial).Rule.Should().Be(WmsTrackingRuleNames.ForeignItem);
        TrackingCaptureRules.Evaluate(Inbound, quantity).Outcome.Should().Be(TrackingCaptureOutcome.NeedsConfirmation);
        var confirmed = TrackingCaptureRules.Evaluate(Inbound with { ConfirmForeign = true }, quantity);
        confirmed.Outcome.Should().Be(TrackingCaptureOutcome.Saved);
        confirmed.IsForeign.Should().BeTrue();
    }

    [Fact]
    public void Dasselbe_Stueck_zweimal_in_einer_Erfassung()
    {
        var lines = new[]
        {
            SerialLine(),
            SerialLine(),
            SerialLine(serial: Serial2, itemClient: OtherClient),
            SerialLine(serial: Serial2, itemClient: OtherClient),
            QuantityLine(),
            QuantityLine(2m),
        };

        var verdicts = TrackingCaptureRules.EvaluateAll(Outbound, lines);

        verdicts.Select(verdict => verdict.Outcome).Should().Equal(
            TrackingCaptureOutcome.Saved,
            TrackingCaptureOutcome.AlreadyRecorded,
            TrackingCaptureOutcome.Rejected,
            TrackingCaptureOutcome.Rejected,
            TrackingCaptureOutcome.Saved,
            TrackingCaptureOutcome.AlreadyRecorded);
    }

    [Fact]
    public void Stufe_der_Erfassung()
    {
        int[] recorded = [30, 33];

        TrackingCaptureRules.CheckStage(TrackingDirection.Outbound, 34, recorded, null).IsSuccess.Should().BeTrue();
        TrackingCaptureRules.CheckStage(TrackingDirection.Outbound, 33, recorded, null).IsSuccess.Should().BeTrue();
        TrackingCaptureRules.CheckStage(TrackingDirection.Outbound, 32, recorded, null).Rule.Should().Be(WmsTrackingRuleNames.StageNotSelectable);
        TrackingCaptureRules.CheckStage(TrackingDirection.Outbound, 30, recorded, null).Rule.Should().Be(WmsTrackingRuleNames.BaseStageReserved);
        TrackingCaptureRules.CheckStage(TrackingDirection.Outbound, 25, recorded, null).Rule.Should().Be(WmsTrackingRuleNames.StageOutOfRange);
        TrackingCaptureRules.CheckStage(TrackingDirection.Outbound, 35, recorded, [34, 36]).Rule.Should().Be(WmsTrackingRuleNames.StageNotSelectable);
    }

    [Fact]
    public void TF_08_Geliefert_zaehlt_verschiedene_Seriennummern()
    {
        // Original: «geliefert» = 1 beim ersten Stück, weitere Seriennummern ändern nichts.
        TrackedQuantity[] serials =
        [
            new(Serial1, 1m),
            new(Serial2, 1m),
            new(Serial1, 1m),
            new(Serial3, 1m),
        ];
        TrackedQuantity[] quantities = [new(null, 2m), new(null, 5m), new(null, 3m)];

        TrackingCaptureRules.ForeignItemDeliveredQuantity(serials).Should().Be(3m);
        TrackingCaptureRules.ForeignItemDeliveredQuantity(quantities).Should().Be(5m);
        TrackingCaptureRules.ForeignItemDeliveredQuantity([]).Should().Be(0m);
    }

    [Fact]
    public void TF_08_ueber_Eintraege_ohne_zurueckgenommene_und_ohne_andere_Etappen()
    {
        var cancelled = Capture(TrackingDirection.Inbound, 28, Serial3);
        cancelled.Cancel(User, Now).IsSuccess.Should().BeTrue();
        var entries = new[]
        {
            Capture(TrackingDirection.Inbound, 29, Serial1),
            Capture(TrackingDirection.Inbound, 28, Serial1),
            Capture(TrackingDirection.Inbound, 28, Serial2),
            cancelled,
            Capture(TrackingDirection.Inbound, 29, Serial3, task: TaskB),
            Capture(TrackingDirection.Outbound, 31, Serial3),
            Capture(TrackingDirection.Inbound, 29, OtherItem, item: OtherItem),
        };

        TrackingCaptureRules.ForeignItemDeliveredQuantity(entries, TaskA, TrackingDirection.Inbound, SomeItem).Should().Be(2m);
    }
}
