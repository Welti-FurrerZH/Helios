using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.DeskBookings;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;

namespace Helios.Modules.Warehouse.Tests.Wms.DeskBookings;

/// <summary>Buchungsart, Richtung und Zeilen des Buchungsdienstes einer Handbuchung (WR-93, WR-45, WR-96; 4.11).</summary>
public sealed class WmsDeskBookingPlanTests
{
    private static readonly Guid Item = Guid.Parse("0193f1a0-0000-7000-8000-0000000000a1");
    private static readonly Guid Source = Guid.Parse("0193f1a0-0000-7000-8000-0000000000b1");
    private static readonly Guid Target = Guid.Parse("0193f1a0-0000-7000-8000-0000000000b2");

    [Theory]
    [InlineData(BookingMode.Store, false, WmsBookingKind.Store)]
    [InlineData(BookingMode.Store, true, WmsBookingKind.ReceiveForOrder)]
    [InlineData(BookingMode.Remove, false, WmsBookingKind.Dispose)]
    [InlineData(BookingMode.Remove, true, WmsBookingKind.IssueForOrder)]
    [InlineData(BookingMode.Move, false, WmsBookingKind.Relocate)]
    public void Buchungsart_je_Unterreiter_und_Etappe(BookingMode mode, bool hasTask, WmsBookingKind expected) =>
        WmsDeskBookingPlan.KindFor(mode, hasTask).Should().Be(expected);

    [Fact]
    public void Umlagern_mit_Etappe_hat_keine_Buchungsart() =>
        WmsDeskBookingPlan.KindFor(BookingMode.Move, true).Should().BeNull();

    [Theory]
    [InlineData(BookingMode.Store, WmsDirection.Receipt)]
    [InlineData(BookingMode.Remove, WmsDirection.Issue)]
    public void Richtung_der_Etappe_je_Unterreiter(BookingMode mode, WmsDirection expected) =>
        WmsDeskLinePlan.DirectionOf(mode).Should().Be(expected);

    [Fact]
    public void Umlagern_hat_keine_Richtung_und_ein_unbekannter_Unterreiter_wirft()
    {
        WmsDeskLinePlan.DirectionOf(BookingMode.Move).Should().BeNull();

        var act = () => WmsDeskLinePlan.DirectionOf((BookingMode)9);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Serienartikel_ergibt_je_Nummer_eine_Zeile_mit_Menge_1_Zeilennummer_und_Beschreibung_der_Maske()
    {
        var line = new WmsDeskLineInput(4, Item, 3m, [" SN-1 ", "SN-2", "SN-3"], Source, Target, "  Lieferung Museum  ");

        var lines = WmsDeskLinePlan.EngineLines(BookingMode.Store, [line]);

        lines.Should().HaveCount(3);
        lines.Select(entry => entry.SerialNumber).Should().Equal("SN-1", "SN-2", "SN-3");
        lines.Should().OnlyContain(entry =>
            entry.LineNumber == 4
            && entry.ItemId == Item
            && entry.Quantity == 1m
            && entry.Description == "Lieferung Museum"
            && entry.TargetLocationId == Target
            && entry.SourceLocationId == null
            && entry.ItemCode == null
            && entry.SourceLocationCode == null
            && entry.TargetLocationCode == null);
    }

    [Fact]
    public void Mengenartikel_ergibt_eine_Zeile_mit_der_Menge()
    {
        var line = new WmsDeskLineInput(2, Item, 12.5m, [], Source, null, "Kartons");

        var lines = WmsDeskLinePlan.EngineLines(BookingMode.Remove, [line]);

        lines.Should().ContainSingle();
        lines[0].Should().BeEquivalentTo(new
        {
            LineNumber = 2,
            SerialNumber = (string?)null,
            ItemId = (Guid?)Item,
            Quantity = 12.5m,
            SourceLocationId = (Guid?)Source,
            TargetLocationId = (Guid?)null,
            Description = "Kartons",
        });
    }

    [Theory]
    [InlineData(BookingMode.Store, false, true)]
    [InlineData(BookingMode.Remove, true, false)]
    [InlineData(BookingMode.Move, true, true)]
    public void Quelle_und_Ziel_nur_wo_der_Unterreiter_sie_verlangt(BookingMode mode, bool withSource, bool withTarget)
    {
        var line = new WmsDeskLineInput(1, Item, 1m, ["SN-9"], Source, Target, "x");

        var single = WmsDeskLinePlan.EngineLines(mode, [line]).Should().ContainSingle().Subject;

        single.SourceLocationId.Should().Be(withSource ? Source : null);
        single.TargetLocationId.Should().Be(withTarget ? Target : null);
    }

    [Fact]
    public void Zeilen_in_der_Reihenfolge_der_Eingabe_ohne_Zeilen_ohne_Ziel_oder_Text()
    {
        var lines = WmsDeskLinePlan.EngineLines(
            BookingMode.Move,
            [
                new WmsDeskLineInput(1, Item, 2m, ["A", "B"], Source, Target, "eins"),
                new WmsDeskLineInput(2, Item, 5m, null, Source, Target, null!),
            ]);

        lines.Select(entry => (entry.LineNumber, entry.SerialNumber, entry.Quantity, entry.Description))
            .Should().Equal((1, "A", 1m, "eins"), (1, "B", 1m, "eins"), (2, null, 5m, string.Empty));
    }

    [Fact]
    public void Nummern_in_der_Form_des_Kerns()
    {
        var number = SerialNumberText.Normalize("  SN-77 ").Number;

        WmsDeskLinePlan.EngineLines(BookingMode.Store, [new WmsDeskLineInput(1, Item, 1m, ["  SN-77 "], null, Target, "x")])
            .Single().SerialNumber.Should().Be(number);
    }
}
