using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Wms;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Bookings;

/// <summary>Reine Teile des Buchungsdienstes: Verdichten (WR-45), Texte, gespeichertes Ergebnis (WR-40).</summary>
public sealed class WmsBookingPlanTests
{
    private static readonly Guid ItemA = Guid.Parse("0e000000-0000-4000-8000-0000000000a1");
    private static readonly Guid ItemB = Guid.Parse("0e000000-0000-4000-8000-0000000000b1");
    private static readonly Guid BinA = Guid.Parse("0e000000-0000-4000-8000-0000000000f1");
    private static readonly Guid BinB = Guid.Parse("0e000000-0000-4000-8000-0000000000f2");

    [Fact]
    public void Condense_makes_one_line_per_item_source_target_and_text()
    {
        var lines = WmsStockLineCondenser.Condense(
        [
            new WmsStockPiece(4, ItemA, 1m, BinA, null, "Entsorgung"),
            new WmsStockPiece(2, ItemA, 1m, BinA, null, "Entsorgung"),
            new WmsStockPiece(3, ItemB, 2.5m, BinA, null, "Entsorgung"),
            new WmsStockPiece(5, ItemA, 1m, BinB, null, "Entsorgung"),
            new WmsStockPiece(6, ItemA, 1m, BinA, null, "Defekt"),
        ]);

        lines.Select(line => line.Line.LineNumber).Should().Equal(1, 2, 3, 4);
        lines[0].Line.Quantity.Should().Be(2m);
        lines[0].InputLines.Should().Equal(2, 4);
        lines[1].Line.ItemId.Should().Be(ItemB);
        lines[2].Line.SourceLocationId.Should().Be(BinB);
        lines[3].Line.Description.Should().Be("Defekt");
        lines.Should().OnlyContain(line => line.Line.OrderId == null && line.Line.TaskId == null && line.Line.PositionId == null);
    }

    [Theory]
    [InlineData(WmsBookingKind.Store, BookingMode.Store)]
    [InlineData(WmsBookingKind.RelocateIn, BookingMode.Store)]
    [InlineData(WmsBookingKind.ReceiveForOrder, BookingMode.Store)]
    [InlineData(WmsBookingKind.Dispose, BookingMode.Remove)]
    [InlineData(WmsBookingKind.RelocateOut, BookingMode.Remove)]
    [InlineData(WmsBookingKind.IssueForOrder, BookingMode.Remove)]
    [InlineData(WmsBookingKind.Relocate, BookingMode.Move)]
    public void Kinds_map_to_the_booking_path(WmsBookingKind kind, BookingMode mode) =>
        WmsBookingTexts.ModeOf(kind).Should().Be(mode);

    [Fact]
    public void Register_and_alignment_do_not_book_stock_here()
    {
        WmsBookingTexts.ModeOf(WmsBookingKind.Register).Should().BeNull();
        WmsBookingTexts.ModeOf(WmsBookingKind.AlignStock).Should().BeNull();
    }

    [Fact]
    public void Texts_name_order_and_task()
    {
        WmsBookingTexts.For(WmsBookingKind.IssueForOrder, 15_000_123, 2).Should().Be("Auslagerung auf Auftrag 150-00123-M2");
        WmsBookingTexts.For(WmsBookingKind.ReceiveForOrder).Should().Be("Einlagerung auf Auftrag");
        WmsBookingTexts.For(WmsBookingKind.Relocate).Should().Be("Umlagerung");
        WmsBookingTexts.Prefix(3, "SN-1").Should().Be("Zeile 3, Seriennummer SN-1: ");
        WmsBookingTexts.Prefix(3, null).Should().Be("Zeile 3: ");
    }

    [Fact]
    public void Record_round_trips_and_repeats()
    {
        var bookingId = Guid.Parse("0e000000-0000-4000-8000-0000000000c1");
        var movement = Guid.Parse("0e000000-0000-4000-8000-0000000000c2");
        var record = new WmsBookingRecord(
            1,
            3.5m,
            [new WmsBookingIssue(2, WmsRuleNames.SerialWasDisposed, "Zeile 2: war entsorgt", true)],
            [movement],
            [new WmsBookedLine(1, "SN-1", Guid.NewGuid(), ItemA, 1m, null, BinA, "Einlagerung", null)],
            bookingId);

        var parsed = WmsBookingRecord.TryParse(record.ToJson());

        parsed.Should().NotBeNull();
        parsed!.Lines.Should().ContainSingle().Which.SerialNumber.Should().Be("SN-1");
        parsed.StockBookingId.Should().Be(bookingId);
        var repeated = parsed.ToRepeatedResult(bookingId);
        repeated.Should().Match<WmsBookingResult>(result => result.Applied && result.WasRepeated && result.SerialCount == 1 && result.Quantity == 3.5m);
        repeated.Issues.Should().ContainSingle().Which.IsWarning.Should().BeTrue();
        repeated.MovementIds.Should().Equal(movement);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{kein json")]
    public void Unreadable_record_is_null(string? json) => WmsBookingRecord.TryParse(json).Should().BeNull();

    [Fact]
    public void Record_without_lists_reads_as_empty_lists() =>
        WmsBookingRecord.TryParse("{\"serialCount\":2}")!.Should().Match<WmsBookingRecord>(record =>
            record.SerialCount == 2 && record.Issues.Count == 0 && record.Lines.Count == 0 && record.MovementIds.Count == 0);
}
