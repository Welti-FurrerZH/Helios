using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Bookings;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Shared.Application.Errors;
using Xunit;
using static Helios.Modules.Warehouse.Tests.Wms.Bookings.WmsBookingFixture;

namespace Helios.Modules.Warehouse.Tests.Wms.Bookings;

/// <summary>Befehle, Prüfungen der Eingaben und Abfragen des Buchungsdienstes (8.6).</summary>
public sealed class WmsBookingHandlerTests
{
    // ---- Befehle -----------------------------------------------------------------------------------

    [Fact]
    public async Task Commands_need_the_rights_of_the_scanner_mask()
    {
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var viewer = fixture.Lb.Structure.With(WmsPermissions.ItemsView);
        var editor = fixture.Lb.Structure.With(WmsPermissions.ScannerEdit);
        var input = Input(SerialLine(1, "SN-001", source: bin));
        var clients = new FakeClientDirectory().With(ClientId);

        (await new StoreWmsHandler(fixture.Engine(), clients, viewer).Handle(new StoreWms(input), CancellationToken.None)).ShouldFailWith<ForbiddenError>();
        (await new RelocateOutHandler(fixture.Engine(), clients, viewer).Handle(new RelocateOut(input), CancellationToken.None)).ShouldFailWith<ForbiddenError>();
        (await new RelocateInHandler(fixture.Engine(), clients, viewer).Handle(new RelocateIn(input), CancellationToken.None)).ShouldFailWith<ForbiddenError>();
        (await new DisposeWmsHandler(fixture.Engine(), clients, editor).Handle(new DisposeWms(input), CancellationToken.None)).ShouldFailWith<ForbiddenError>();
        (await new RegisterSerialNumbersHandler(fixture.Engine(), clients, viewer).Handle(new RegisterSerialNumbers(Guid.NewGuid(), ClientId, Guid.NewGuid(), ["SN-1"]), CancellationToken.None))
            .ShouldFailWith<ForbiddenError>();
        fixture.Bookings.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Commands_need_an_existing_visible_client()
    {
        // Entwurf 4 (Kopf): Recht und Lagerkunde. Ohne Prüfung ging eine Buchung auf einen gelöschten Lagerkunden durch,
        // solange seine Kundenartikel bestanden (Nachprüfung W5).
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var item = fixture.Item("Kabel");
        var serialItem = fixture.Item("Bildschirm", serials: true);
        fixture.Put(bin, item, 3m);
        var user = fixture.Lb.Structure.With(WmsPermissions.ScannerEdit, WmsPermissions.ScannerDelete);
        var deleted = new FakeClientDirectory().With(ClientId, deleted: true);
        var unknown = new FakeClientDirectory();
        var hidden = new FakeClientDirectory { Visible = [OtherClientId] }.With(ClientId);
        var dispose = new DisposeWms(Input(QuantityLine(1, item, 1m, source: bin)));
        var store = new StoreWms(Input(QuantityLine(1, item, 1m, target: bin)));
        var register = new RegisterSerialNumbers(Guid.NewGuid(), ClientId, serialItem, ["SN-NEU"]);

        foreach (var clients in new[] { deleted, unknown, hidden })
        {
            var refused = await new DisposeWmsHandler(fixture.Engine(), clients, user).Handle(dispose, CancellationToken.None);
            refused.ShouldFailWith<NotFoundError>();
            refused.Errors[0].Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(WmsRuleNames.ClientNotFound);
            (await new StoreWmsHandler(fixture.Engine(), clients, user).Handle(store, CancellationToken.None)).ShouldFailWith<NotFoundError>();
            (await new RelocateOutHandler(fixture.Engine(), clients, user).Handle(new RelocateOut(dispose.Input), CancellationToken.None)).ShouldFailWith<NotFoundError>();
            (await new RelocateInHandler(fixture.Engine(), clients, user).Handle(new RelocateIn(store.Input), CancellationToken.None)).ShouldFailWith<NotFoundError>();
            (await new RegisterSerialNumbersHandler(fixture.Engine(), clients, user).Handle(register, CancellationToken.None)).ShouldFailWith<NotFoundError>();
        }

        fixture.QuantityAt(bin, item).Should().Be(3m);
        fixture.Bookings.All.Should().BeEmpty();
        fixture.Serials.All.Should().BeEmpty();
        fixture.Stock.Movements.Should().BeEmpty();
    }

    [Fact]
    public async Task Repeated_command_returns_the_stored_result_even_if_the_client_was_deleted_since()
    {
        // WR-40: die Wiederholung (z. B. nach einem Netzabbruch) liefert das gespeicherte Ergebnis vor der Prüfung des Lagerkunden.
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var item = fixture.Item("Kabel");
        fixture.Put(bin, item, 3m);
        var user = fixture.Lb.Structure.With(WmsPermissions.ScannerDelete);
        var clients = new FakeClientDirectory().With(ClientId);
        var command = new DisposeWms(Input(QuantityLine(1, item, 1m, source: bin)));

        var first = (await new DisposeWmsHandler(fixture.Engine(), clients, user).Handle(command, CancellationToken.None)).ShouldApply();
        clients.With(ClientId, deleted: true);
        var again = (await new DisposeWmsHandler(fixture.Engine(), clients, user).Handle(command, CancellationToken.None)).ShouldApply();

        again.WasRepeated.Should().BeTrue();
        again.MovementIds.Should().Equal(first.MovementIds);
        fixture.QuantityAt(bin, item).Should().Be(2m);
    }

    [Fact]
    public async Task Register_command_registers_the_numbers()
    {
        var fixture = new WmsBookingFixture();
        var item = fixture.Item("Bildschirm", serials: true);
        var user = fixture.Lb.Structure.With(WmsPermissions.ScannerEdit);

        var result = await new RegisterSerialNumbersHandler(fixture.Engine(), new FakeClientDirectory().With(ClientId), user)
            .Handle(new RegisterSerialNumbers(Guid.NewGuid(), ClientId, item, ["SN-A", "SN-B"]), CancellationToken.None);

        result.ShouldApply().SerialCount.Should().Be(2);
        fixture.Bookings.All.Single().Origin.Should().Be(WmsBookingEngine.OriginDevice);
        fixture.Bookings.All.Single().UserId.Should().Be(user.Id!.Value.Value);
    }

    [Fact]
    public async Task Dispose_command_books_with_the_delete_right()
    {
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var item = fixture.Item("Kabel");
        fixture.Put(bin, item, 3m);
        var user = fixture.Lb.Structure.With(WmsPermissions.ScannerDelete);

        (await new DisposeWmsHandler(fixture.Engine(), new FakeClientDirectory().With(ClientId), user).Handle(new DisposeWms(Input(QuantityLine(1, item, 3m, source: bin))), CancellationToken.None))
            .ShouldApply();

        fixture.QuantityAt(bin, item).Should().Be(0m);
    }

    // ---- Prüfungen der Eingaben --------------------------------------------------------------------

    [Fact]
    public void Input_validator()
    {
        var validator = new WmsBookingInputValidator();
        var line = SerialLine(1, "SN-1");

        validator.Validate(Input(line)).IsValid.Should().BeTrue();
        validator.Validate(Input()).IsValid.Should().BeFalse();
        validator.Validate(Input(line) with { Origin = 9 }).IsValid.Should().BeFalse();
        validator.Validate(Input(line) with { ClientId = Guid.Empty }).IsValid.Should().BeFalse();
        validator.Validate(Input(line with { LineNumber = 0 })).IsValid.Should().BeFalse();
        validator.Validate(Input(line with { SerialNumber = new string('S', 201) })).IsValid.Should().BeFalse();
        validator.Validate(Input(line with { Description = new string('d', 1001) })).IsValid.Should().BeFalse();
        validator.Validate(Input(Enumerable.Range(1, 2001).Select(number => SerialLine(number, $"S{number}")).ToArray())).IsValid.Should().BeFalse();
        new StoreWmsValidator().Validate(new StoreWms(null!)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Query_validators()
    {
        new ListOpenRelocationsValidator().Validate(new ListOpenRelocations(null, null, 1, 50)).IsValid.Should().BeTrue();
        new ListOpenRelocationsValidator().Validate(new ListOpenRelocations(Guid.Empty, null, 1, 50)).IsValid.Should().BeFalse();
        new ListOpenRelocationsValidator().Validate(new ListOpenRelocations(null, -1, 1, 50)).IsValid.Should().BeFalse();
        new ListOpenRelocationsValidator().Validate(new ListOpenRelocations(null, null, 1, 201)).IsValid.Should().BeFalse();
        new ListWmsStockValidator().Validate(new ListWmsStock(Guid.Empty, null, null, 1, 50)).IsValid.Should().BeFalse();
        new ListWmsStockValidator().Validate(new ListWmsStock(ClientId, null, null, 0, 50)).IsValid.Should().BeFalse();
        new ListReservedItemsValidator().Validate(new ListReservedItems(Guid.Empty)).IsValid.Should().BeFalse();
        new RegisterSerialNumbersValidator().Validate(new RegisterSerialNumbers(Guid.NewGuid(), ClientId, Guid.NewGuid(), [])).IsValid.Should().BeFalse();
    }

    // ---- Abfragen ----------------------------------------------------------------------------------

    [Fact]
    public async Task Booking_document_with_names_paths_and_visibility()
    {
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var item = fixture.Item("Bildschirm", serials: true);
        fixture.Serial("SN-001", item);
        var booked = (await fixture.Book(WmsBookingKind.Store, SerialLine(1, "SN-001", target: bin))).ShouldApply();
        var entry = fixture.Bookings.All.Single();
        var store = new FakeWmsBookingReadStore();
        store.Bookings.Add(new WmsBookingView(entry.BookingId, entry.Kind, entry.ClientId?.Value, entry.TaskId, entry.UserId, entry.Origin, entry.BookedAt, entry.LineCount, entry.ResultJson));
        var clients = new FakeClientDirectory();
        var user = fixture.Lb.Structure.With(WmsPermissions.ItemsView);
        var handler = new GetWmsBookingHandler(store, fixture.Items, fixture.Lb.Structure.Store, clients, user);

        var document = (await handler.Handle(new GetWmsBooking(booked.BookingId), CancellationToken.None)).Value;

        document.KindText.Should().Be("Einlagerung");
        document.SerialCount.Should().Be(1);
        document.MovementIds.Should().Equal(booked.MovementIds);
        var line = document.Lines.Should().ContainSingle().Subject;
        line.SerialNumber.Should().Be("SN-001");
        line.ItemNumber.Should().Be(fixture.Items.Items[item].Number);
        line.TargetPath.Should().Contain("F1");
        line.SourcePath.Should().BeEmpty();

        clients.Visible = [OtherClientId];
        (await handler.Handle(new GetWmsBooking(booked.BookingId), CancellationToken.None)).ShouldFailWith<NotFoundError>();
        (await new GetWmsBookingHandler(store, fixture.Items, fixture.Lb.Structure.Store, new FakeClientDirectory(), fixture.Lb.Structure.With())
            .Handle(new GetWmsBooking(booked.BookingId), CancellationToken.None)).ShouldFailWith<ForbiddenError>();
    }

    [Fact]
    public async Task Open_relocations_with_age_and_warning()
    {
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var now = fixture.Lb.Clock.UtcNow;
        var store = new FakeWmsBookingReadStore();
        store.Relocations.Add(Relocation(ClientId, bin.Id.Value, now.AddDays(-5)));
        store.Relocations.Add(Relocation(ClientId, bin.Id.Value, now.AddHours(-30)));
        store.Relocations.Add(Relocation(OtherClientId, bin.Id.Value, now.AddDays(-9)));
        var clients = new FakeClientDirectory { Visible = [ClientId] };
        var handler = new ListOpenRelocationsHandler(store, fixture.Lb.Structure.Store, clients, WmsSettings.Default, fixture.Lb.Structure.With(WmsPermissions.ItemsView), fixture.Lb.Clock);

        var page = (await handler.Handle(new ListOpenRelocations(null, null, 1, 50), CancellationToken.None)).Value;

        page.Items.Select(row => row.OpenDays).Should().Equal(5, 1);
        page.Items.Select(row => row.IsOverdue).Should().Equal(true, false);
        page.Items[0].FromPath.Should().Contain("F1");
        store.LastRelocationQuery!.Value.Clients.Should().BeEquivalentTo([ClientId]);

        (await handler.Handle(new ListOpenRelocations(null, 3, 1, 50), CancellationToken.None)).Value.Items.Should().ContainSingle();
        store.LastRelocationQuery!.Value.Before.Should().Be(now.AddDays(-3));
        (await handler.Handle(new ListOpenRelocations(OtherClientId, null, 1, 50), CancellationToken.None)).Value.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Stock_list_counts_serials_only_for_serial_items()
    {
        var fixture = new WmsBookingFixture();
        var bin = fixture.Bin();
        var screen = Guid.NewGuid();
        var cable = Guid.NewGuid();
        var since = fixture.Lb.Clock.UtcNow;
        var store = new FakeWmsBookingReadStore();
        store.Stock.Add(new WmsStockView(screen, "K001", "Bildschirm", true, bin.Id.Value, 3m, since));
        store.Stock.Add(new WmsStockView(cable, "K002", "Kabel", false, bin.Id.Value, 7.5m, since));
        store.SerialCounts[(screen, bin.Id.Value)] = 2;
        var handler = new ListWmsStockHandler(store, fixture.Lb.Structure.Store, new FakeClientDirectory(), fixture.Lb.Structure.With(WmsPermissions.ItemsView));

        var page = (await handler.Handle(new ListWmsStock(ClientId, null, null, 1, 50), CancellationToken.None)).Value;

        page.Items.Select(row => row.SerialCount).Should().Equal(2, null);
        page.Items[0].LocationPath.Should().Contain("F1");
        page.TotalCount.Should().Be(2);
        (await new ListWmsStockHandler(store, fixture.Lb.Structure.Store, new FakeClientDirectory { Visible = [] }, fixture.Lb.Structure.With(WmsPermissions.ItemsView))
            .Handle(new ListWmsStock(ClientId, null, null, 1, 50), CancellationToken.None)).ShouldFailWith<NotFoundError>();
    }

    [Fact]
    public async Task Reserved_items_show_available_quantity()
    {
        var fixture = new WmsBookingFixture();
        var store = new FakeWmsBookingReadStore();
        store.Reserved.Add(new WmsReservedView(Guid.NewGuid(), "K001", "Kabel", 5m, 8m));
        var handler = new ListReservedItemsHandler(store, new FakeClientDirectory(), fixture.Lb.Structure.With(WmsPermissions.ItemsView));

        var rows = (await handler.Handle(new ListReservedItems(ClientId), CancellationToken.None)).Value;

        rows.Should().ContainSingle().Which.Available.Should().Be(-3m);
    }

    private static WmsRelocationView Relocation(Guid client, Guid from, DateTimeOffset startedAt) =>
        new(Guid.NewGuid(), Guid.NewGuid(), client, Guid.NewGuid(), "K001", "Kabel", null, null, 2m, 2m, from, startedAt, null);
}
