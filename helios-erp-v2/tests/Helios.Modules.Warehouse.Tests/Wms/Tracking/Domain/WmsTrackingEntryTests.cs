using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Wms.Tracking;
using static Helios.Modules.Warehouse.Tests.Wms.Tracking.Domain.TrackingTestData;

namespace Helios.Modules.Warehouse.Tests.Wms.Tracking.Domain;

/// <summary>Eintrag des Trackings (Entwurf «WMS-Tracking» 3.3, 8.2; WR-T51, WR-T52, WR-T64, WR-T69).</summary>
public sealed class WmsTrackingEntryTests
{
    [Theory]
    [InlineData(TrackingDirection.Inbound, 20)]
    [InlineData(TrackingDirection.Outbound, 30)]
    public void Grundstufe_aus_der_Buchung(TrackingDirection direction, int stage)
    {
        var result = WmsTrackingEntry.RecordBaseStage(Data(direction, stage, Serial1));

        result.IsSuccess.Should().BeTrue();
        var entry = result.Value;
        entry.Id.IsEmpty.Should().BeFalse();
        entry.Stage.Should().Be(stage);
        entry.Direction.Should().Be(direction);
        entry.Source.Should().Be(TrackingSource.Booking);
        entry.OperationId.Should().BeNull();
        entry.SerialNumberId.Should().Be(Serial1);
        entry.Quantity.Should().Be(1m);
        entry.RecordedAt.Should().Be(Now);
        entry.RecordedByUserId.Should().Be(User);
        entry.RecordedByName.Should().Be("Anna Muster");
        entry.IsCancelled.Should().BeFalse();
        entry.LegacyId.Should().BeNull();
    }

    [Fact]
    public void Grundstufe_nur_mit_der_Stufe_der_Richtung()
    {
        WmsTrackingEntry.RecordBaseStage(Data(TrackingDirection.Inbound, 30)).Rule.Should().Be(WmsTrackingRuleNames.StageOutOfRange);
        WmsTrackingEntry.RecordBaseStage(Data(TrackingDirection.Outbound, 33)).Rule.Should().Be(WmsTrackingRuleNames.StageOutOfRange);
    }

    [Fact]
    public void Erfassung_am_Geraet_mit_Vorgang()
    {
        var result = WmsTrackingEntry.RecordCapture(Data(TrackingDirection.Outbound, 33, quantity: 2.5m), Operation);

        result.IsSuccess.Should().BeTrue();
        result.Value.Source.Should().Be(TrackingSource.Device);
        result.Value.OperationId.Should().Be(Operation);
        result.Value.Quantity.Should().Be(2.5m);
        result.Value.SerialNumberId.Should().BeNull();
    }

    [Theory]
    [InlineData(TrackingDirection.Inbound, 20)]
    [InlineData(TrackingDirection.Outbound, 30)]
    public void TF_03_Grundstufe_am_Geraet_abgelehnt(TrackingDirection direction, int stage)
    {
        WmsTrackingEntry.RecordCapture(Data(direction, stage), Operation).Rule.Should().Be(WmsTrackingRuleNames.BaseStageReserved);
    }

    [Theory]
    [InlineData(TrackingDirection.Inbound, 35)]
    [InlineData(TrackingDirection.Inbound, 19)]
    [InlineData(TrackingDirection.Outbound, 25)]
    [InlineData(TrackingDirection.Outbound, 40)]
    [InlineData(TrackingDirection.Outbound, 0)]
    public void TF_07_Stufe_ausserhalb_des_Bereichs_abgelehnt(TrackingDirection direction, int stage)
    {
        var result = WmsTrackingEntry.RecordCapture(Data(direction, stage), Operation);

        result.IsFailed.Should().BeTrue();
        result.Rule.Should().Be(WmsTrackingRuleNames.StageOutOfRange);
        var read = () => result.Value;
        read.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Erfassung_ohne_Vorgang_oder_Richtung_unvollstaendig()
    {
        WmsTrackingEntry.RecordCapture(Data(TrackingDirection.Outbound, 33), Guid.Empty).Rule.Should().Be(WmsTrackingRuleNames.EntryIncomplete);
        WmsTrackingEntry.RecordCapture(Data((TrackingDirection)3, 33), Operation).Rule.Should().Be(WmsTrackingRuleNames.EntryIncomplete);
    }

    [Fact]
    public void TF_04_nie_Artikel_0()
    {
        var data = Data(TrackingDirection.Outbound, 33) with { ItemId = Guid.Empty };

        WmsTrackingEntry.RecordCapture(data, Operation).Rule.Should().Be(WmsTrackingRuleNames.EntryIncomplete);
        WmsTrackingEntry.RecordBaseStage(data with { Stage = 30 }).Rule.Should().Be(WmsTrackingRuleNames.EntryIncomplete);
        WmsTrackingEntry.Import(data, 7, isCancelled: false).Rule.Should().Be(WmsTrackingRuleNames.EntryIncomplete);
    }

    [Theory]
    [InlineData(true, 2, false)]
    [InlineData(true, 1, true)]
    [InlineData(false, 0, false)]
    [InlineData(false, -1, false)]
    [InlineData(false, 1.234, false)]
    [InlineData(false, 1.23, true)]
    [InlineData(false, 400, true)]
    public void WR_T64_Menge(bool withSerial, decimal quantity, bool valid)
    {
        var result = WmsTrackingEntry.RecordCapture(Data(TrackingDirection.Inbound, 25, withSerial ? Serial1 : null, quantity), Operation);

        result.IsSuccess.Should().Be(valid);
        if (!valid)
        {
            result.Rule.Should().Be(WmsTrackingRuleNames.QuantityInvalid);
        }
    }

    [Fact]
    public void Uebernahme_mit_Grundstufe_und_zurueckgenommen()
    {
        var imported = WmsTrackingEntry.Import(Data(TrackingDirection.Inbound, 20, Serial1, 3m), 4711, isCancelled: true);

        imported.IsSuccess.Should().BeTrue();
        imported.Value.Source.Should().Be(TrackingSource.Import);
        imported.Value.LegacyId.Should().Be(4711);
        imported.Value.IsCancelled.Should().BeTrue();
        imported.Value.Quantity.Should().Be(3m);
    }

    [Fact]
    public void Uebernahme_prueft_Richtung_Schluessel_und_Menge()
    {
        WmsTrackingEntry.Import(Data(TrackingDirection.Inbound, 35), 1, false).Rule.Should().Be(WmsTrackingRuleNames.StageOutOfRange);
        WmsTrackingEntry.Import(Data(TrackingDirection.Outbound, 41), 1, false).Rule.Should().Be(WmsTrackingRuleNames.StageOutOfRange);
        WmsTrackingEntry.Import(Data(TrackingDirection.Outbound, 35), 0, false).Rule.Should().Be(WmsTrackingRuleNames.EntryIncomplete);
        WmsTrackingEntry.Import(Data(TrackingDirection.Outbound, 35, quantity: 0m), 1, false).Rule.Should().Be(WmsTrackingRuleNames.QuantityInvalid);
    }

    [Fact]
    public void Leere_Ids_werden_leer_und_der_Name_gekuerzt()
    {
        var data = Data(TrackingDirection.Outbound, 31) with
        {
            PositionId = Guid.Empty,
            SerialNumberId = Guid.Empty,
            RecordedByUserId = Guid.Empty,
            RecordedByName = "  " + new string('x', 250) + "  ",
        };

        var entry = WmsTrackingEntry.RecordCapture(data, Operation).Value;

        entry.PositionId.Should().BeNull();
        entry.SerialNumberId.Should().BeNull();
        entry.RecordedByUserId.Should().BeNull();
        entry.RecordedByName.Should().HaveLength(WmsTrackingLimits.RecordedByNameMaxLength);
    }

    [Fact]
    public void WR_T69_Zuruecknehmen_einer_Erfassung()
    {
        var entry = Capture(TrackingDirection.Outbound, 34, Serial1);
        var at = Now.AddMinutes(5);

        entry.Cancel(User, at).IsSuccess.Should().BeTrue();

        entry.IsCancelled.Should().BeTrue();
        entry.CancelledAt.Should().Be(at);
        entry.CancelledByUserId.Should().Be(User);
        entry.Cancel(User, at).Rule.Should().Be(WmsTrackingRuleNames.AlreadyCancelled);
    }

    [Fact]
    public void WR_T69_Grundstufen_folgen_der_Buchung()
    {
        Base(TrackingDirection.Inbound, Serial1).Cancel(User, Now).Rule.Should().Be(WmsTrackingRuleNames.BaseStageNotCancellable);
        WmsTrackingEntry.Import(Data(TrackingDirection.Outbound, 30), 9, false).Value.Cancel(User, Now).Rule
            .Should().Be(WmsTrackingRuleNames.BaseStageNotCancellable);
        WmsTrackingEntry.Import(Data(TrackingDirection.Outbound, 34), 10, false).Value.Cancel(User, Now).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Storno_nimmt_nur_Grundstufen_der_Buchung_zurueck()
    {
        var booked = Base(TrackingDirection.Outbound, Serial1);

        booked.WithdrawBaseStage(null, Now).Should().BeTrue();
        booked.IsCancelled.Should().BeTrue();
        booked.CancelledByUserId.Should().BeNull();
        booked.WithdrawBaseStage(User, Now).Should().BeFalse();

        var captured = Capture(TrackingDirection.Outbound, 33, Serial1);
        var withdraw = () => captured.WithdrawBaseStage(User, Now);
        withdraw.Should().Throw<InvalidOperationException>();
    }
}
