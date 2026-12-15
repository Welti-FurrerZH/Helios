using FluentAssertions;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Tests.Bookings;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Bookings;

/// <summary>
/// Vertrag des Buchungswegs, auf den der Buchungsdienst baut (VW-1): <see cref="StockBookingService.BookAsync"/>
/// speichert nicht, eine abgelehnte Buchung hinterlässt nichts, dieselbe Id liefert das frühere Ergebnis.
/// </summary>
public sealed class StockBookingContractTests
{
    [Fact]
    public void The_booking_path_has_no_way_to_save()
    {
        var parameters = typeof(StockBookingService).GetConstructors().Single().GetParameters().Select(parameter => parameter.ParameterType.Name).ToList();

        parameters.Should().NotContain(name => name.Contains("UnitOfWork", StringComparison.Ordinal)
            || name.Contains("DbContext", StringComparison.Ordinal)
            || name == "ISender"
            || name == "IMediator");
    }

    [Fact]
    public async Task A_refused_booking_leaves_nothing_and_its_id_can_be_used_again()
    {
        var fixture = new BookingFixture();
        var bin = fixture.BinA();
        var item = fixture.Item("Kabel");
        fixture.Stock.Put(bin, item, 1m);
        var bookingId = Guid.NewGuid();

        (await fixture.BookWith(bookingId, BookingMode.Remove, false, true, BookingFixture.Line(1, item, 5m, source: bin))).ShouldRefuse();
        fixture.Stock.Movements.Should().BeEmpty();
        fixture.Stock.QuantityAt(bin, item).Should().Be(1m);

        var booked = (await fixture.BookWith(bookingId, BookingMode.Remove, false, true, BookingFixture.Line(1, item, 1m, source: bin))).ShouldBook();
        booked.MovementIds.Should().ContainSingle();
        fixture.Stock.QuantityAt(bin, item).Should().Be(0m);
    }

    [Fact]
    public async Task The_same_id_again_returns_the_earlier_movements()
    {
        var fixture = new BookingFixture();
        var bin = fixture.BinA();
        var item = fixture.Item("Kabel");
        var bookingId = Guid.NewGuid();

        var first = (await fixture.BookWith(bookingId, BookingMode.Store, false, true, BookingFixture.Line(1, item, 2m, target: bin))).ShouldBook();
        var again = (await fixture.BookWith(bookingId, BookingMode.Store, false, true, BookingFixture.Line(1, item, 2m, target: bin))).ShouldBook();

        again.MovementIds.Should().Equal(first.MovementIds);
        fixture.Stock.QuantityAt(bin, item).Should().Be(2m);
        (await fixture.Stock.BookingExistsAsync(bookingId)).Should().BeTrue();
    }
}
