using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Wms.Tracking;
using Helios.Modules.Warehouse.Domain.Wms.Tracking.Rules;
using static Helios.Modules.Warehouse.Tests.Wms.Tracking.Domain.TrackingTestData;

namespace Helios.Modules.Warehouse.Tests.Wms.Tracking.Domain;

/// <summary>Stufen des Trackings (Entwurf «WMS-Tracking» 4.1, 4.8; WR-T51 bis WR-T57, WR-T69, WR-T73).</summary>
public sealed class TrackingStageRulesTests
{
    private static readonly TrackingDirection In = TrackingDirection.Inbound;
    private static readonly TrackingDirection Out = TrackingDirection.Outbound;

    [Theory]
    [InlineData(TrackingDirection.Inbound, 20, true)]
    [InlineData(TrackingDirection.Inbound, 29, true)]
    [InlineData(TrackingDirection.Inbound, 30, false)]
    [InlineData(TrackingDirection.Inbound, 19, false)]
    [InlineData(TrackingDirection.Outbound, 30, true)]
    [InlineData(TrackingDirection.Outbound, 39, true)]
    [InlineData(TrackingDirection.Outbound, 29, false)]
    [InlineData(TrackingDirection.Outbound, 40, false)]
    public void Bereiche_der_Richtungen(TrackingDirection direction, int stage, bool expected)
    {
        TrackingStageRules.IsInRange(direction, stage).Should().Be(expected);
    }

    [Fact]
    public void Grundstufen_und_Richtung_einer_Stufe()
    {
        TrackingStageRules.IsBaseStage(In, 20).Should().BeTrue();
        TrackingStageRules.IsBaseStage(Out, 30).Should().BeTrue();
        TrackingStageRules.IsBaseStage(In, 30).Should().BeFalse();
        TrackingStageRules.IsBaseStage(Out, 31).Should().BeFalse();
        TrackingStageRules.DirectionOf(20).Should().Be(In);
        TrackingStageRules.DirectionOf(29).Should().Be(In);
        TrackingStageRules.DirectionOf(30).Should().Be(Out);
        TrackingStageRules.DirectionOf(39).Should().Be(Out);
        TrackingStageRules.DirectionOf(19).Should().BeNull();
        TrackingStageRules.DirectionOf(40).Should().BeNull();
        WmsTrackingKeys.ToOrderTyp(In).Should().Be(2);
        WmsTrackingKeys.ToOrderTyp(Out).Should().Be(1);
    }

    [Fact]
    public void Auslagerung_ohne_Eintrag_31_bis_39_Vorgabe_31()
    {
        TrackingStageRules.SelectableStages(Out, [], null).Should().Equal(31, 32, 33, 34, 35, 36, 37, 38, 39);
        TrackingStageRules.DefaultStage(Out, [], null).Should().Be(31);
        TrackingStageRules.CurrentStage(Out, []).Should().BeNull();
    }

    [Fact]
    public void Auslagerung_nach_30_und_33_von_33_bis_39_Vorgabe_34()
    {
        int[] recorded = [30, 33];

        TrackingStageRules.CurrentStage(Out, recorded).Should().Be(33);
        TrackingStageRules.SelectableStages(Out, recorded, null).Should().Equal(33, 34, 35, 36, 37, 38, 39);
        TrackingStageRules.DefaultStage(Out, recorded, null).Should().Be(34);
    }

    [Fact]
    public void Auslagerung_nur_mit_Grundstufe_30_beginnt_bei_31()
    {
        TrackingStageRules.SelectableStages(Out, [30], null).Should().Equal(31, 32, 33, 34, 35, 36, 37, 38, 39);
        TrackingStageRules.DefaultStage(Out, [30], null).Should().Be(31);
    }

    [Fact]
    public void TF_02_Einlagerung_ohne_Eintrag_beginnt_bei_29()
    {
        // Original: ISNULL(MIN(…), 29) - 1 = 28; Stufe 29 war nie wählbar.
        TrackingStageRules.SelectableStages(In, [], null).Should().Equal(29, 28, 27, 26, 25, 24, 23, 22, 21);
        TrackingStageRules.DefaultStage(In, [], null).Should().Be(29);
    }

    [Fact]
    public void Einlagerung_nach_25_von_25_bis_21_Vorgabe_24()
    {
        TrackingStageRules.CurrentStage(In, [27, 25]).Should().Be(25);
        TrackingStageRules.SelectableStages(In, [27, 25], null).Should().Equal(25, 24, 23, 22, 21);
        TrackingStageRules.DefaultStage(In, [27, 25], null).Should().Be(24);
    }

    [Fact]
    public void Einlagerung_nach_20_keine_Stufe()
    {
        TrackingStageRules.SelectableStages(In, [25, 20], null).Should().BeEmpty();
        TrackingStageRules.DefaultStage(In, [25, 20], null).Should().BeNull();
    }

    [Fact]
    public void TF_03_Grundstufen_sind_am_Geraet_nie_waehlbar()
    {
        TrackingStageRules.SelectableStages(In, [21], null).Should().NotContain(20);
        TrackingStageRules.SelectableStages(Out, [], null).Should().NotContain(30);
    }

    [Fact]
    public void Am_Ende_bleibt_nur_der_Nachtrag_ohne_Vorgabe()
    {
        TrackingStageRules.SelectableStages(Out, [39], null).Should().Equal(39);
        TrackingStageRules.DefaultStage(Out, [39], null).Should().BeNull();
        TrackingStageRules.SelectableStages(In, [21], null).Should().Equal(21);
        TrackingStageRules.DefaultStage(In, [21], null).Should().BeNull();
    }

    [Fact]
    public void WR_T57_Stufen_ohne_Text_fallen_weg()
    {
        int[] defined = [31, 33, 35, 20, 29];

        TrackingStageRules.SelectableStages(Out, [], defined).Should().Equal(31, 33, 35);
        TrackingStageRules.DefaultStage(Out, [], defined).Should().Be(31);
        TrackingStageRules.DefaultStage(Out, [31], defined).Should().Be(33);
        TrackingStageRules.SelectableStages(In, [], defined).Should().Equal(29);
        TrackingStageRules.SelectableStages(In, [], []).Should().BeEmpty();
    }

    [Fact]
    public void Stufen_der_anderen_Richtung_zaehlen_nicht()
    {
        TrackingStageRules.CurrentStage(Out, [25, 33]).Should().Be(33);
        TrackingStageRules.CurrentStage(In, [25, 33]).Should().Be(25);
    }

    [Fact]
    public void Zurueckgenommene_zaehlen_nicht()
    {
        var kept = Capture(Out, 33, Serial1);
        var cancelled = Capture(Out, 35, Serial1);
        cancelled.Cancel(User, Now).IsSuccess.Should().BeTrue();

        var recorded = TrackingStageRules.RecordedStages([kept, cancelled], TaskA, Out);

        recorded.Should().Equal(33);
        TrackingStageRules.CurrentStage(Out, recorded).Should().Be(33);
        TrackingStageRules.DefaultStage(Out, recorded, null).Should().Be(34);
    }

    [Fact]
    public void TF_01_Aktuelle_Stufe_je_Etappe_nicht_je_Auftrag()
    {
        // Zwei Etappen desselben Auftrags: Etappe B auf 36 sperrt Etappe A nicht.
        var entries = new[] { Capture(Out, 32, Serial1, task: TaskA), Capture(Out, 36, Serial2, task: TaskB) };

        var stagesA = TrackingStageRules.RecordedStages(entries, TaskA, Out);

        TrackingStageRules.CurrentStage(Out, stagesA).Should().Be(32);
        TrackingStageRules.DefaultStage(Out, stagesA, null).Should().Be(33);
    }

    [Fact]
    public void TF_10_Zuruecknehmen_nur_auf_der_aktuellen_Stufe_danach_gilt_die_vorherige()
    {
        var baseStage = Base(Out, Serial1);
        var older = Capture(Out, 33, Serial1);
        var wrong = Capture(Out, 35, Serial2);
        var entries = new[] { baseStage, older, wrong };

        TrackingStageRules.CheckCancellation(older, TrackingStageRules.RecordedStages(entries, TaskA, Out)).Rule
            .Should().Be(WmsTrackingRuleNames.NotCurrentStage);
        TrackingStageRules.CheckCancellation(baseStage, TrackingStageRules.RecordedStages(entries, TaskA, Out)).Rule
            .Should().Be(WmsTrackingRuleNames.BaseStageNotCancellable);
        TrackingStageRules.CheckCancellation(wrong, TrackingStageRules.RecordedStages(entries, TaskA, Out)).IsSuccess.Should().BeTrue();

        wrong.Cancel(User, Now).IsSuccess.Should().BeTrue();
        var after = TrackingStageRules.RecordedStages(entries, TaskA, Out);

        TrackingStageRules.CurrentStage(Out, after).Should().Be(33);
        TrackingStageRules.SelectableStages(Out, after, null).Should().StartWith(new[] { 33, 34 });
        TrackingStageRules.CheckCancellation(wrong, after).Rule.Should().Be(WmsTrackingRuleNames.AlreadyCancelled);
        TrackingStageRules.CheckCancellation(older, after).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void WR_T73_Beschriftung()
    {
        TrackingStageRules.Label(33, "Unterwegs").Should().Be("33 Unterwegs");
        TrackingStageRules.Label(33, "  ").Should().Be("Stufe 33");
        TrackingStageRules.Label(21, null).Should().Be("Stufe 21");
    }
}
