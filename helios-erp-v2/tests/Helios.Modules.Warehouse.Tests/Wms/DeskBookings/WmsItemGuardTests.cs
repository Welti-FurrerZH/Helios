using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Bookings;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Inventory;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.DeskBookings;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Infrastructure.Wms.DeskBookings;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Shared.Application.Extensions;
using Helios.Shared.Domain.Abstractions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.DeskBookings;

/// <summary>
/// Vorgeschaltete Schritte vor <c>BookStock</c> (WR-98) und <c>BookInventoryCorrections</c> (VW-5): Kundenartikel bucht
/// nur die Handbuchung.
/// </summary>
public sealed class WmsItemGuardTests
{
    private static readonly Guid CustomerSerialItem = DeskFixture.SerialItem;
    private static readonly Guid CustomerQuantityItem = DeskFixture.QuantityItem;
    private static readonly Guid ArticleItem = Guid.Parse("0193f1a0-0000-7000-8000-0000000000f1");
    private static readonly Guid Bin = DeskFixture.BinA;

    private readonly IWmsItemReader _items = Substitute.For<IWmsItemReader>();
    private readonly IInventoryRunRepository _runs = Substitute.For<IInventoryRunRepository>();
    private readonly IWarehouseNames _names = Substitute.For<IWarehouseNames>();
    private readonly InventoryRun _run = CompressedRun();
    private int _nextCalls;

    public WmsItemGuardTests()
    {
        _runs.GetAsync(_run.Id, Arg.Any<CancellationToken>()).Returns(_run);
        var known = new[]
        {
            DeskItems.Summary(CustomerSerialItem, DeskFixture.ClientId, "A-100", "Vitrine", true),
            DeskItems.Summary(CustomerQuantityItem, DeskFixture.ClientId, "K-200", "Kartons", false),
        };
        _items.GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<WmsItemSummary>)known.Where(item => call.Arg<IReadOnlyCollection<Guid>>().Contains(item.ItemId)).ToList());
    }

    // ---- BookStock -------------------------------------------------------------------------------

    [Fact]
    public async Task BookStock_mit_Kundenartikel_liefert_je_Zeile_eine_Meldung_und_ruft_den_Handler_nie()
    {
        var guard = new BookStockWmsItemGuard(_items, Editor());
        var request = Stock(Line(1, ArticleItem), Line(2, CustomerQuantityItem), Line(3, CustomerSerialItem));

        var result = await guard.Handle(request, Next, CancellationToken.None);

        _nextCalls.Should().Be(0);
        result.IsSuccess.Should().BeTrue();
        result.Value.BookingId.Should().Be(request.BookingId);
        result.Value.MovementCount.Should().Be(0);
        result.Value.OrderSynced.Should().BeTrue();
        result.Value.MovementIds.Should().BeEmpty();
        result.Value.Issues.Should().Equal(
            new BookingIssue(2, WmsDeskRuleNames.BookingWmsItem,
                "Artikel K-200 Kartons ist ein Kundenartikel: Wählen Sie den Lagerkunden und buchen Sie mit Seriennummern."),
            new BookingIssue(3, WmsDeskRuleNames.BookingWmsItem,
                "Artikel A-100 Vitrine ist ein Kundenartikel: Wählen Sie den Lagerkunden und buchen Sie mit Seriennummern."));
    }

    [Fact]
    public async Task BookStock_mit_Artikeln_des_Moduls_Artikel_bucht_wie_bisher()
    {
        var guard = new BookStockWmsItemGuard(_items, Editor());

        var result = await guard.Handle(Stock(Line(1, ArticleItem)), Next, CancellationToken.None);

        _nextCalls.Should().Be(1);
        result.Value.MovementCount.Should().Be(1);
    }

    [Fact]
    public async Task BookStock_ohne_Recht_antwortet_der_Handler_ohne_Abfrage_der_Kundenartikel()
    {
        var guard = new BookStockWmsItemGuard(_items, StructureUsers.User(null, null, WarehousePermissions.StockView));

        await guard.Handle(Stock(Line(1, CustomerSerialItem)), Next, CancellationToken.None);

        _nextCalls.Should().Be(1);
        await _items.DidNotReceiveWithAnyArgs().GetManyAsync(default!, default!, default);
    }

    [Fact]
    public async Task BookStock_fragt_die_Kundenartikel_in_Teilen_von_200_ab()
    {
        var guard = new BookStockWmsItemGuard(_items, Editor());
        var lines = Enumerable.Range(1, 450).Select(number => Line(number, Guid.NewGuid())).ToArray();

        await guard.Handle(Stock(lines), Next, CancellationToken.None);

        _items.ReceivedCalls().Select(call => ((IReadOnlyCollection<Guid>)call.GetArguments()[0]!).Count).Should().Equal(200, 200, 50);
        _nextCalls.Should().Be(1);
    }

    // ---- BookInventoryCorrections ------------------------------------------------------------------

    [Fact]
    public async Task Inventur_Korrektur_auf_Kundenartikel_mit_Seriennummern_wird_nicht_verbucht()
    {
        var guard = InventoryGuard(Inventory());
        var request = Corrections(Correction(ArticleItem, 1m), Correction(CustomerSerialItem, 3m));

        var result = await guard.Handle(request, Next, CancellationToken.None);

        _nextCalls.Should().Be(0);
        result.Value.MovementCount.Should().Be(0);
        result.Value.OrderSynced.Should().BeTrue();
        result.Value.Issues.Should().ContainSingle().Which.Should().Be(new BookingIssue(
            2,
            WmsDeskRuleNames.InventoryWmsSerialItem,
            "Artikel A-100 Vitrine ist ein Kundenartikel mit Seriennummern: Die Inventur bucht ihn nicht. "
            + "Lassen Sie die Korrektur leer und berichtigen Sie mit der Handbuchung."));
    }

    [Fact]
    public async Task Zwei_betroffene_von_fuenf_Korrekturen_ergeben_zwei_Meldungen_ohne_dieselben_wird_verbucht()
    {
        var guard = InventoryGuard(Inventory());
        var five = Corrections(
            Correction(ArticleItem, 1m),
            Correction(CustomerSerialItem, 2m),
            Correction(CustomerQuantityItem, 4m),
            Correction(CustomerSerialItem, 0m),
            Correction(ArticleItem, 7m));
        var three = Corrections(Correction(ArticleItem, 1m), Correction(CustomerQuantityItem, 4m), Correction(ArticleItem, 7m));

        var refused = await guard.Handle(five, Next, CancellationToken.None);
        refused.Value.Issues.Select(issue => issue.LineNumber).Should().Equal(2, 4);
        _nextCalls.Should().Be(0);

        await guard.Handle(three, Next, CancellationToken.None);
        _nextCalls.Should().Be(1);
    }

    [Fact]
    public async Task Leere_Korrektur_eines_Kundenartikels_mit_Seriennummern_geht_weiter()
    {
        var guard = InventoryGuard(Inventory());

        await guard.Handle(Corrections(Correction(CustomerSerialItem, null), Correction(ArticleItem, 2m)), Next, CancellationToken.None);

        _nextCalls.Should().Be(1);
    }

    [Fact]
    public async Task Mengenartikel_und_Artikel_des_Moduls_Artikel_gehen_weiter()
    {
        var guard = InventoryGuard(Inventory());

        await guard.Handle(Corrections(Correction(CustomerQuantityItem, 5m), Correction(ArticleItem, 2m)), Next, CancellationToken.None);

        _nextCalls.Should().Be(1);
    }

    /// <summary>
    /// Nachprüfung W5: Lauf unbekannt, Version veraltet, Lauf noch nicht komprimiert, abgeschlossen oder aus einem anderen
    /// Bereich – der Handler antwortet (404, 409, Regel), der Schritt meldet keinen Kundenartikel.
    /// </summary>
    [Theory]
    [InlineData("unbekannt")]
    [InlineData("veraltet")]
    [InlineData("erfasst")]
    [InlineData("offene Zaehlung")]
    [InlineData("anderer Bereich")]
    public async Task Ungueltiger_Lauf_geht_an_den_Handler(string state)
    {
        var request = Corrections(Correction(CustomerSerialItem, 1m));
        switch (state)
        {
            case "unbekannt":
                request = request with { Id = Guid.NewGuid() };
                break;
            case "veraltet":
                request = request with { ExpectedVersion = _run.Version + 1 };
                break;
            case "erfasst":
                var captured = InventoryRun.Create(InventoryRunId.New(), 2, "Erfasst", new DateOnly(2026, 12, 15), null, null);
                _runs.GetAsync(captured.Id, Arg.Any<CancellationToken>()).Returns(captured);
                request = request with { Id = captured.Id.Value, ExpectedVersion = captured.Version };
                break;
            case "offene Zaehlung":
                _run.AddCount(InventoryLocation, CustomerSerialItem, 1m, string.Empty, null, InventoryCountOrigin.Hand, DateTimeOffset.UnixEpoch);
                break;
            default:
                // Benutzer im Bereich A (sonst sieht er jeden Lauf), Lauf im Bereich B.
                _names.IsAvailable.Returns(true);
                _names.GetUserDepartmentIdAsync(default, default).ReturnsForAnyArgs((Guid?)StructureFixture.DepartmentA);
                var other = InventoryRun.Create(InventoryRunId.New(), 3, "Bereich B", new DateOnly(2026, 12, 15), StructureFixture.DepartmentB, null);
                other.AddCount(InventoryLocation, CustomerSerialItem, 1m, string.Empty, null, InventoryCountOrigin.Hand, DateTimeOffset.UnixEpoch);
                other.Compress();
                _runs.GetAsync(other.Id, Arg.Any<CancellationToken>()).Returns(other);
                request = request with { Id = other.Id.Value, ExpectedVersion = other.Version };
                break;
        }

        var result = await InventoryGuard(Inventory()).Handle(request, Next, CancellationToken.None);

        _nextCalls.Should().Be(1);
        result.Value.MovementCount.Should().Be(1, "die Antwort kommt vom Handler");
    }

    [Fact]
    public async Task Gueltiger_Lauf_und_nur_Artikel_ohne_Seriennummern_liest_den_Lauf_nicht()
    {
        await InventoryGuard(Inventory()).Handle(Corrections(Correction(ArticleItem, 2m)), Next, CancellationToken.None);

        _nextCalls.Should().Be(1);
        await _runs.DidNotReceiveWithAnyArgs().GetAsync(default, default);
    }

    [Fact]
    public async Task Inventur_ohne_Recht_antwortet_der_Handler()
    {
        var guard = InventoryGuard(StructureUsers.User(null, null, WarehousePermissions.StockView));

        await guard.Handle(Corrections(Correction(CustomerSerialItem, 1m)), Next, CancellationToken.None);

        _nextCalls.Should().Be(1);
        await _items.DidNotReceiveWithAnyArgs().GetManyAsync(default!, default!, default);
    }

    // ---- Registrierung und Reihenfolge ---------------------------------------------------------------

    [Fact]
    public void Beide_Schritte_sind_genau_einmal_und_nach_den_offenen_Schritten_registriert()
    {
        var services = new ServiceCollection();
        services.AddSharedApplication(typeof(BookStock).Assembly);
        services.AddWmsDeskBookings();
        services.AddWmsDeskBookings();

        var stockGuards = IndexesOf(services, typeof(IPipelineBehavior<BookStock, Result<StockBookingResult>>));
        var inventoryGuards = IndexesOf(services, typeof(IPipelineBehavior<BookInventoryCorrections, Result<StockBookingResult>>));
        var lastOpen = IndexesOf(services, typeof(IPipelineBehavior<,>)).Max();

        stockGuards.Should().ContainSingle().Which.Should().BeGreaterThan(lastOpen);
        inventoryGuards.Should().ContainSingle().Which.Should().BeGreaterThan(lastOpen);
        services.Single(descriptor => descriptor.ServiceType == typeof(IPipelineBehavior<BookStock, Result<StockBookingResult>>))
            .ImplementationType.Should().Be<BookStockWmsItemGuard>();
        services.Single(descriptor => descriptor.ServiceType == typeof(IPipelineBehavior<BookInventoryCorrections, Result<StockBookingResult>>))
            .ImplementationType.Should().Be<BookInventoryWmsItemGuard>();
    }

    [Fact]
    public async Task Im_Ablauf_von_MediatR_laeuft_der_Schritt_vor_dem_Handler()
    {
        var handler = Substitute.For<IRequestHandler<BookStock, Result<StockBookingResult>>>();
        handler.Handle(Arg.Any<BookStock>(), Arg.Any<CancellationToken>())
            .Returns(call => Result.Ok(new StockBookingResult(call.Arg<BookStock>().BookingId, 1, [], [], true, [Guid.NewGuid()])));
        var services = new ServiceCollection();
        services.AddMediatR(configuration => configuration.RegisterServicesFromAssembly(typeof(NullLogger).Assembly));
        services.AddSingleton(handler);
        services.AddSingleton(_items);
        services.AddSingleton(Editor());
        services.AddWmsDeskBookings();
        await using var provider = services.BuildServiceProvider();
        var sender = provider.GetRequiredService<ISender>();

        var refused = await sender.Send(Stock(Line(1, CustomerSerialItem)));
        await handler.DidNotReceiveWithAnyArgs().Handle(default!, default);
        var booked = await sender.Send(Stock(Line(1, ArticleItem)));

        refused.Value.Issues.Should().ContainSingle().Which.Rule.Should().Be(WmsDeskRuleNames.BookingWmsItem);
        booked.Value.MovementCount.Should().Be(1);
        await handler.ReceivedWithAnyArgs(1).Handle(default!, default);
    }

    private static List<int> IndexesOf(IServiceCollection services, Type serviceType) =>
        services.Select((descriptor, index) => (descriptor, index))
            .Where(entry => entry.descriptor.ServiceType == serviceType)
            .Select(entry => entry.index)
            .ToList();

    private static StorageLocationId InventoryLocation => StorageLocationId.From(Bin);

    private static InventoryRun CompressedRun()
    {
        var run = InventoryRun.Create(InventoryRunId.New(), 1, "Jahresinventur", new DateOnly(2026, 12, 15), null, null);
        run.AddCount(InventoryLocation, CustomerSerialItem, 3m, string.Empty, null, InventoryCountOrigin.Hand, DateTimeOffset.UnixEpoch);
        run.Compress();
        return run;
    }

    private BookInventoryWmsItemGuard InventoryGuard(ICurrentUser user) => new(_items, _runs, _names, user);

    private static ICurrentUser Editor() =>
        StructureUsers.User(null, null, WarehousePermissions.StockView, WarehousePermissions.StockEdit);

    private static ICurrentUser Inventory() =>
        StructureUsers.User(null, null, WarehousePermissions.StockView, WarehousePermissions.InventoryEdit);

    private static StockBookingLineInput Line(int number, Guid itemId) =>
        new(number, itemId, 1m, null, Bin, "Test", null, null, null);

    private static BookStock Stock(params StockBookingLineInput[] lines) =>
        new(Guid.NewGuid(), BookingMode.Store, null, false, lines);

    private static InventoryCorrectionInput Correction(Guid itemId, decimal? quantity) => new(Bin, itemId, quantity);

    private BookInventoryCorrections Corrections(params InventoryCorrectionInput[] corrections) =>
        new(_run.Id.Value, _run.Version, corrections);

    private Task<Result<StockBookingResult>> Next()
    {
        _nextCalls++;
        return Task.FromResult(Result.Ok(new StockBookingResult(Guid.NewGuid(), 1, [], [], true, [Guid.NewGuid()])));
    }
}
