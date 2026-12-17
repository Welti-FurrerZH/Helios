using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Info;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Tests.Wms.Devices.Drafts;
using Helios.Shared.Application.Errors;
using NSubstitute;
#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Devices;
#endif

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Info;

/// <summary>Lagerinformation am Scanner (Entwurf «Scanner-App» 5.10, WR-S11, WR-S44, WR-S45) mit Ersatz der Verträge von Teil 1.</summary>
public sealed class ScannerInfoHandlerTests
{
    private static readonly Guid UserId = Guid.Parse("5f410000-0000-4000-8000-000000000001");
    private static readonly Guid ClientId = Guid.Parse("5f410000-0000-4000-8000-0000000000c1");
    private static readonly Guid ItemId = Guid.Parse("5f410000-0000-4000-8000-0000000000a1");
    private static readonly Guid QuantityItemId = Guid.Parse("5f410000-0000-4000-8000-0000000000a2");
    private static readonly Guid BinId = Guid.Parse("5f410000-0000-4000-8000-0000000000b1");

    private readonly TestClassifier classifier = new();
    private readonly IWmsScanLookup lookup = Substitute.For<IWmsScanLookup>();
    private readonly IWmsItemCatalog catalog = Substitute.For<IWmsItemCatalog>();

    public ScannerInfoHandlerTests()
    {
        catalog.GetItemCardAsync(ItemId, WmsValues.DefaultLanguage, Arg.Any<CancellationToken>()).Returns(Card(ItemId, "A-100", "Vitrine", true));
    }

    private static ScannerTestUser User(params string[] permissions) =>
        new(UserId, permissions.Length == 0 ? [WmsScannerPermissions.View] : permissions);

    private static WmsItemCard Card(Guid itemId, string number, string name, bool picture) =>
        new(itemId, number, name, "Kunde AG", null, 120.5m, 80m, "eiche", "Holz", picture);

    private static WmsCodeInfo Code(string code) =>
        new(Guid.NewGuid(), code, ItemId, "A-100", "Vitrine", ClientId, true, SerialState.Issued, BinId, "L1-1-A-01", null);

    private LookupScannerInfoHandler Handler(IScanClassifier? with = null, params string[] permissions) =>
        new(with ?? classifier, lookup, catalog, User(permissions));

    private Task<Result<ScannerInfoDto>> Lookup(string code, string? symbology = "QR_CODE", IScanClassifier? with = null) =>
        Handler(with).Handle(new LookupScannerInfo(code, symbology), CancellationToken.None);

    [Fact]
    public async Task Code_shows_card_number_and_location_of_the_number_WR_S44()
    {
        var code = Code("SN-1");
        classifier.Classify = (input, _) => new ScanClass(ScanClassKind.KnownCode, input.Text, ScanSymbology.QrCode, null, code, null, []);

        var info = (await Lookup("SN-1")).Value;

        info.Kind.Should().Be(LookupScannerInfoHandler.KindCode);
        info.SerialNumber.Should().Be("SN-1");
        info.LocationCode.Should().Be("L1-1-A-01", "der Lagerort der Nummer, wie GetItemInfo.sql:33-34");
        info.Item.Should().Be(new ScannerItemCardDto(ItemId, "A-100", "Vitrine", "Kunde AG", "0/120.5/80", "eiche", "Holz", true));
        info.BinItems.Should().BeEmpty();
    }

    [Fact]
    public async Task Item_code_of_a_quantity_item_shows_the_bins_with_stock_instead_of_an_empty_location()
    {
        // WU legt Artikelcodes ohne Ort an (WR-24): der Lagerort kommt aus den Fächern mit Bestand (GetItemInfo.sql:28-32).
        var code = new WmsCodeInfo(Guid.NewGuid(), "A-200", QuantityItemId, "A-200", "Schrauben", ClientId, false, SerialState.Captured, null, string.Empty, null);
        classifier.Classify = (input, _) => new ScanClass(ScanClassKind.KnownCode, input.Text, ScanSymbology.QrCode, null, code, null, []);
        lookup.GetItemLocationsAsync(QuantityItemId, Arg.Any<CancellationToken>()).Returns(
        [
            new WmsItemLocationDto(BinId, "L1-1-A-01", 40m, DateTimeOffset.UnixEpoch),
            new WmsItemLocationDto(Guid.NewGuid(), "L1-2-B-03", 2.5m, DateTimeOffset.UnixEpoch),
            new WmsItemLocationDto(Guid.NewGuid(), string.Empty, 1m, DateTimeOffset.UnixEpoch),
        ]);

        var info = (await Lookup("A-200")).Value;

        info.Kind.Should().Be(LookupScannerInfoHandler.KindCode);
        info.SerialNumber.Should().Be("A-200");
        info.LocationCode.Should().Be("L1-1-A-01 (40), L1-2-B-03 (2.5), ? (1)");
        info.Item!.Number.Should().Be("A-200");
    }

    [Fact]
    public async Task Item_code_without_stock_has_an_empty_location_and_serials_do_not_read_the_bins()
    {
        var code = new WmsCodeInfo(Guid.NewGuid(), "A-200", QuantityItemId, "A-200", "Schrauben", ClientId, false, SerialState.Captured, null, string.Empty, null);
        classifier.Classify = (input, _) => new ScanClass(
            ScanClassKind.KnownCode, input.Text, ScanSymbology.QrCode, null, input.Text == "SN-1" ? Code("SN-1") : code, null, []);
        lookup.GetItemLocationsAsync(QuantityItemId, Arg.Any<CancellationToken>()).Returns([]);

        var quantity = (await Lookup("A-200")).Value;
        var serial = (await Lookup("SN-1")).Value;

        quantity.LocationCode.Should().BeEmpty();
        serial.LocationCode.Should().Be("L1-1-A-01");
        await lookup.DidNotReceive().GetItemLocationsAsync(ItemId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Bin_shows_items_with_serial_count_and_quantity_items_with_stock_WR_S44()
    {
        classifier.Classify = (input, _) => new ScanClass(
            ScanClassKind.Location, input.Text, ScanSymbology.Code128, new WmsBinRefDto(input.Text, BinId, "Lager 1 / 1 / A / 01", null, string.Empty), null, null, []);
        lookup.GetBinContentAsync(BinId, WmsValues.DefaultLanguage, Arg.Any<CancellationToken>()).Returns(new WmsBinContentDto(
            BinId,
            "L1-1-A-01",
            "Lager 1 / 1 / A / 01",
            [
                new WmsBinItemDto(ItemId, "A-100", "Vitrine", ClientId, true, 3m, 2, ["SN-1", "SN-2"], Card(ItemId, "A-100", "Vitrine", true)),
                new WmsBinItemDto(QuantityItemId, "A-200", "Schrauben", ClientId, false, 40m, 0, [], Card(QuantityItemId, "A-200", "Schrauben", false)),
            ]));

        var info = (await Lookup("L1-1-A-01", "CODE_128")).Value;

        info.Kind.Should().Be(LookupScannerInfoHandler.KindBin);
        info.LocationCode.Should().Be("L1-1-A-01");
        info.BinItems.Select(item => (item.Item.Number, item.Quantity)).Should().Equal(("A-100", 2m), ("A-200", 40m));
        info.BinItems[0].SerialNumbers.Should().Equal("SN-1", "SN-2");
    }

    [Fact]
    public async Task Unknown_code_reports_not_registered_WR_S44()
    {
        var info = (await Lookup("NEU-1")).Value;

        info.Kind.Should().Be(LookupScannerInfoHandler.KindUnknown);
        info.Message.Should().Be("Seriennummer wurde noch nicht erfasst");
    }

    [Fact]
    public async Task Unresolved_label_names_the_cause_instead_of_breaking_B_S04()
    {
        classifier.Classify = (input, _) => new ScanClass(
            ScanClassKind.Location, input.Text, ScanSymbology.Code128,
            new WmsBinRefDto(input.Text, null, string.Empty, WmsRuleNames.LocationCodeInvalid, "«L1-1» ist kein Platzcode «Lager-Geschoss-Regal-Fach»."),
            null, null, []);

        var info = (await Lookup("L1-1", "CODE_128")).Value;

        info.Kind.Should().Be(LookupScannerInfoHandler.KindUnknown);
        info.Message.Should().Be("«L1-1» ist kein Platzcode «Lager-Geschoss-Regal-Fach».");
    }

    [Fact]
    public async Task Lookup_classifies_like_a_booking_page_without_client()
    {
        await Lookup("SN-1", "CODE_39");

        classifier.LastContext.Should().Be(new ScanContext(ScanFunction.StoreIn, null));
    }

    [Fact]
    public async Task Lookup_needs_the_view_right_WR_S06()
    {
        var refused = await Handler(null, WmsScannerPermissions.Edit).Handle(new LookupScannerInfo("SN-1", null), CancellationToken.None);

        refused.Errors[0].Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Item_card_of_a_missing_item_is_not_found()
    {
        var handler = new GetScannerItemCardHandler(catalog, User());

        var found = await handler.Handle(new GetScannerItemCard(ItemId), CancellationToken.None);
        var missing = await handler.Handle(new GetScannerItemCard(Guid.NewGuid()), CancellationToken.None);

        found.Value.Dimensions.Should().Be("0/120.5/80");
        missing.Errors[0].Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Without_picture_the_route_answers_not_found_instead_of_placeholder_bytes_VF_S20()
    {
        using var content = new MemoryStream([0xFF, 0xD8, 0xFF]);
        catalog.OpenFirstPictureAsync(ItemId, Arg.Any<CancellationToken>()).Returns(new WmsPicture(content, "image/jpeg"));
        var handler = new GetScannerItemPictureHandler(catalog, User());

        var picture = await handler.Handle(new GetScannerItemPicture(ItemId), CancellationToken.None);
        var none = await handler.Handle(new GetScannerItemPicture(QuantityItemId), CancellationToken.None);

        picture.Value.ContentType.Should().Be("image/jpeg");
        picture.Value.Content.Should().BeSameAs(content);
        none.Errors[0].Should().BeOfType<NotFoundError>();
    }

#if HELIOS_WAREHOUSE_INFRASTRUCTURE
    [Fact]
    public async Task Code_39_is_a_serial_number_in_the_lookup_and_a_short_label_is_unknown_WR_S11_B_S04()
    {
        var rules = Substitute.For<IBarcodeRuleRepository>();
        rules.ListActiveAsync(Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns([]);
        lookup.FindCodeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((WmsCodeInfo?)null);
        lookup.FindCodeAsync("SN-39", Arg.Any<CancellationToken>()).Returns(Code("SN-39"));
        lookup.ResolveLocationCodeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => new WmsBinRefDto(call.Arg<string>(), null, string.Empty, WmsRuleNames.LocationCodeInvalid, $"«{call.Arg<string>()}» ist kein Platzcode «Lager-Geschoss-Regal-Fach»."));
        var real = new ScanClassifier(lookup, rules, catalog, new WmsScannerSettings());

        var code39 = (await Lookup("SN-39", "CODE_39", real)).Value;
        var shortLabel = (await Lookup("L1", "CODE_128", real)).Value;

        code39.Kind.Should().Be(LookupScannerInfoHandler.KindCode);
        code39.SerialNumber.Should().Be("SN-39");
        shortLabel.Kind.Should().Be(LookupScannerInfoHandler.KindUnknown);
        shortLabel.Message.Should().Be("«L1» ist kein Platzcode «Lager-Geschoss-Regal-Fach».");
    }
#endif
}
