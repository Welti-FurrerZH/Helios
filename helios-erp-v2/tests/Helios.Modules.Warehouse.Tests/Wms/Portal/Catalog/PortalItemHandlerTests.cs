using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Application.Wms.Pricing;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Application.Errors;
using NSubstitute;
using Xunit;
using static Helios.Modules.Warehouse.Tests.Wms.Portal.Catalog.PortalCatalogTestKit;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Catalog;

/// <summary>Kundenartikel, Bilder, Gruppen, Kategorien und Hersteller im Portal (WR-P17, WR-P23, WR-P30 bis WR-P35; Paket WP3).</summary>
public sealed class PortalItemHandlerTests
{
    private const string PortalCode = Helios.Shared.Application.Errors.Error.CodeMetadataKey;

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13];
    private static readonly byte[] Gif = [0x47, 0x49, 0x46, 0x38, 0x39, 0x61, 1, 0, 1, 0];

    private static SearchPortalItemsHandler Search(PortalCatalogTestKit kit) => new(kit.Guard, kit.Store, kit.Prices, kit.ClientSettings);

    private static GetPortalItemHandler Get(PortalCatalogTestKit kit) => new(kit.Guard, kit.Store, kit.Prices, kit.ClientSettings);

    private static SavePortalItemHandler SaveItem(PortalCatalogTestKit kit) => new(kit.Guard, kit.Store, kit.Catalog);

    private static AddPortalItemPictureHandler AddPicture(PortalCatalogTestKit kit) => new(kit.Guard, kit.Store, kit.Catalog, kit.Settings);

    private static RemovePortalItemPictureHandler RemovePicture(PortalCatalogTestKit kit) => new(kit.Guard, kit.Store, kit.Catalog);

    private static OpenPortalItemPictureHandler OpenPicture(PortalCatalogTestKit kit) => new(kit.Guard, kit.Store, kit.Catalog);

    private static SavePortalManufacturerHandler SaveManufacturer(PortalCatalogTestKit kit) => new(kit.Guard, kit.Catalog, kit.Countries);

    private static WmsManufacturerInput Manufacturer(Guid? countryId = null, string? fax = null) =>
        new("Vitra AG", string.Empty, "Klünenfeldstrasse 22", string.Empty, "4127", "Birsfelden", "BL", countryId,
            string.Empty, string.Empty, string.Empty, Fax: fax);

    [Fact]
    public async Task Search_shows_only_active_items_of_the_own_client()
    {
        // Original nur IsActive = 1 (usp_WEBAPI_ITEM_GetItem.sql:160); Teil 1 (Maske) zeigt auch inaktive.
        var kit = new PortalCatalogTestKit(PortalFunctions.ItemsRead);
        var own = kit.Item(number: "A-1");
        var inactive = kit.Item(number: "A-2", active: false);
        var foreign = kit.Item(OtherClientId, "A-3");
        WmsItemQuery? query = null;
        kit.Store.SearchAsync(Arg.Do<WmsItemQuery>(value => query = value), 0, 100, Arg.Any<CancellationToken>())
            .Returns(new WmsItemIdPage([own.Id.Value, inactive.Id.Value, foreign.Id.Value], 3));
        kit.Store.ListByIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns([own, inactive, foreign]);

        var result = await Search(kit).Handle(new PortalItemQuery(Search: "Stuhl"), default);

        result.IsSuccess.Should().BeTrue();
        query.Should().NotBeNull();
        query!.ClientId.Should().Be(kit.ClientId);
        query.OnlyActive.Should().BeTrue();
        query.Search.Should().Be("Stuhl");
        result.Value.Items.Should().ContainSingle().Which.Item.Id.Should().Be(own.Id.Value);
    }

    [Fact]
    public async Task Search_sorts_only_by_the_fixed_list()
    {
        // WR-P31 (S8): das Original setzt Sortierfeld und Richtung als Text in dynamisches SQL.
        var kit = new PortalCatalogTestKit(PortalFunctions.ItemsRead);

        var rejected = await Search(kit).Handle(new PortalItemQuery(SortBy: "strItemNo; DROP TABLE tblItem"), default);
        var accepted = await Search(kit).Handle(new PortalItemQuery(SortBy: "Available", Descending: true), default);

        rejected.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>();
        accepted.IsSuccess.Should().BeTrue();
        await kit.Store.Received(1).SearchAsync(
            Arg.Is<WmsItemQuery>(value => value.Sort == WmsItemSort.Available && value.Descending),
            Arg.Any<int>(),
            Arg.Any<int>(),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(true, false, WmsAvailabilityFilter.Available)]
    [InlineData(false, true, WmsAvailabilityFilter.Reserved)]
    [InlineData(true, true, WmsAvailabilityFilter.Reserved)]
    [InlineData(false, false, WmsAvailabilityFilter.None)]
    public async Task Search_maps_the_availability_like_the_original(bool onlyAvailable, bool onlyReserved, WmsAvailabilityFilter expected)
    {
        // usp_WEBAPI_ITEM_GetItem.sql:250-266: beide zusammen = «reserviert» (Bestand > 0 und reserviert > 0).
        var kit = new PortalCatalogTestKit(PortalFunctions.ItemsRead);

        await Search(kit).Handle(new PortalItemQuery(OnlyAvailable: onlyAvailable, OnlyReserved: onlyReserved), default);

        await kit.Store.Received(1).SearchAsync(
            Arg.Is<WmsItemQuery>(value => value.Availability == expected), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Search_needs_the_read_function()
    {
        var kit = new PortalCatalogTestKit(PortalFunctions.AddressesRead);

        var result = await Search(kit).Handle(new PortalItemQuery(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Prices_only_when_the_client_shows_them()
    {
        // WR-P34: das Original liefert Preise, sobald die Anfrage es verlangt (intPriceID = 1), ohne Einstellung.
        var kit = new PortalCatalogTestKit(PortalFunctions.ItemsRead);
        var item = kit.Item();
        kit.Prices.ListItemPricesAsync(kit.ClientId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([new WmsItemPrice(item.Id.Value, "Stadt", "Lieferung", 12.5m)]);

        kit.ShowPrices(false);
        var hidden = await Get(kit).Handle(new GetPortalItem(item.Id.Value), default);
        kit.ShowPrices(true);
        var shown = await Get(kit).Handle(new GetPortalItem(item.Id.Value), default);

        hidden.Value.Prices.Should().BeNull();
        shown.Value.Prices.Should().ContainSingle().Which.Price.Should().Be(12.5m);
        await kit.Prices.Received(1).ListItemPricesAsync(kit.ClientId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Get_of_a_foreign_unknown_or_inactive_item_is_not_found()
    {
        // WR-P23: das Original liefert jeden Artikel, dessen Id es bekommt.
        var kit = new PortalCatalogTestKit(PortalFunctions.ItemsRead);
        var foreign = kit.Item(OtherClientId);
        var inactive = kit.Item(number: "A-9", active: false);

        var results = new[]
        {
            await Get(kit).Handle(new GetPortalItem(foreign.Id.Value), default),
            await Get(kit).Handle(new GetPortalItem(inactive.Id.Value), default),
            await Get(kit).Handle(new GetPortalItem(Guid.Parse("0190b000-0000-7000-8000-0000000000f9")), default),
        };

        results.Should().OnlyContain(result => result.Errors.Count == 1 && result.Errors[0] is NotFoundError);
    }

    [Fact]
    public async Task Save_passes_only_the_fields_of_the_portal_and_takes_serials_from_the_input()
    {
        // WR-P33: «mit Seriennummer» nach Eingabe (Original legt jeden neuen Artikel mit Seriennummer an); Preis, Nummern 2-4,
        // Paletten, Anlage-Nr., Lagerbox und «aktiv» pflegt nur die Maske; Bilder bleiben unberührt (WF-P14).
        var kit = new PortalCatalogTestKit(PortalFunctions.ItemsEdit);
        var id = Guid.Parse("0190b000-0000-7000-8000-0000000000f1");
        WmsItemInput? passed = null;
        kit.Catalog.SaveAsync(kit.ClientId, null, null, Arg.Do<WmsItemInput>(input => passed = input), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(id));

        var result = await SaveItem(kit).Handle(new SavePortalItem(null, null, ItemInput(serials: false)), default);

        result.Value.Should().Be(id);
        passed.Should().NotBeNull();
        passed!.HasSerialNumbers.Should().BeFalse();
        passed.Number2.Should().BeNull();
        passed.Price.Should().BeNull();
        passed.QuantityOnPallet.Should().BeNull();
        passed.HasAssetNumber.Should().BeNull();
        passed.IsWarehouseBox.Should().BeNull();
        passed.IsActive.Should().BeNull();
        passed.Name.It.Should().BeNull();
        passed.Name.De.Should().Be("Stuhl");
        await kit.Catalog.DidNotReceiveWithAnyArgs().RemovePictureAsync(default, default, default, default);
    }

    [Fact]
    public async Task Save_of_a_foreign_unknown_or_inactive_item_is_not_found_and_changes_nothing()
    {
        // WR-P23: Teil 1 prüft nur den Lagerkunden; ein inaktiver Artikel ist beim Lesen 404 und darf beim Schreiben nicht
        // gespeichert werden (das Original aktiviert ihn wieder, usp_WEBAPI_ITEM_SaveItem.sql:337).
        var kit = new PortalCatalogTestKit(PortalFunctions.ItemsEdit);
        var foreign = kit.Item(OtherClientId);
        var inactive = kit.Item(number: "A-9", active: false);
        Guid[] ids = [foreign.Id.Value, inactive.Id.Value, Guid.Parse("0190b000-0000-7000-8000-0000000000f2")];

        foreach (var id in ids)
        {
            var result = await SaveItem(kit).Handle(new SavePortalItem(id, 3u, ItemInput()), default);

            result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>()
                .Which.Metadata[PortalCode].Should().Be("warehouse.wms.portal.not_found");
        }

        await kit.Catalog.DidNotReceiveWithAnyArgs().SaveAsync(default, default, default, default!, default);
    }

    [Fact]
    public async Task Save_of_an_own_active_item_translates_not_found_of_part_one_to_the_portal_code()
    {
        var kit = new PortalCatalogTestKit(PortalFunctions.ItemsEdit);
        var item = kit.Item();
        var id = item.Id.Value;
        kit.Catalog.SaveAsync(kit.ClientId, id, 3u, Arg.Any<WmsItemInput>(), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<Guid>(new NotFoundError("Kundenartikel", id)));

        var result = await SaveItem(kit).Handle(new SavePortalItem(id, 3u, ItemInput()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>()
            .Which.Metadata[PortalCode].Should().Be("warehouse.wms.portal.not_found");
        await kit.Catalog.Received(1).SaveAsync(kit.ClientId, id, 3u, Arg.Any<WmsItemInput>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Save_of_an_own_active_item_passes_id_and_version()
    {
        var kit = new PortalCatalogTestKit(PortalFunctions.ItemsEdit);
        var id = kit.Item().Id.Value;
        kit.Catalog.SaveAsync(kit.ClientId, id, 4u, Arg.Any<WmsItemInput>(), Arg.Any<CancellationToken>()).Returns(Result.Ok(id));

        var result = await SaveItem(kit).Handle(new SavePortalItem(id, 4u, ItemInput()), default);

        result.Value.Should().Be(id);
    }

    [Fact]
    public async Task Save_needs_the_edit_function()
    {
        var kit = new PortalCatalogTestKit(PortalFunctions.ItemsRead);

        var result = await SaveItem(kit).Handle(new SavePortalItem(null, null, ItemInput()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        await kit.Catalog.DidNotReceiveWithAnyArgs().SaveAsync(default, default, default, default!, default);
    }

    [Fact]
    public async Task Picture_accepts_png_and_detects_the_type_from_the_content()
    {
        // WR-P32: nur JPEG oder PNG, an den Bytes erkannt (die Angabe des Browsers zählt nicht).
        var kit = new PortalCatalogTestKit(PortalFunctions.ItemsEdit);
        var itemId = kit.Item().Id.Value;
        var pictureId = Guid.Parse("0190b000-0000-7000-8000-0000000000f4");
        kit.Catalog.AddPictureAsync(kit.ClientId, itemId, Arg.Any<WmsPictureUpload>(), Arg.Any<CancellationToken>()).Returns(Result.Ok(pictureId));

        var result = await AddPicture(kit).Handle(new AddPortalItemPicture(itemId, "foto.jpg", "image/jpeg", "Vorne", Png), default);

        result.Value.Should().Be(pictureId);
        await kit.Catalog.Received(1).AddPictureAsync(
            kit.ClientId, itemId, Arg.Is<WmsPictureUpload>(upload => upload.ContentType == "image/png"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Picture_rejects_other_formats()
    {
        // Teil 1 nimmt auch GIF und BMP; das Portal kennt nur JPEG und PNG (WR-P32).
        var kit = new PortalCatalogTestKit(PortalFunctions.ItemsEdit);

        var result = await AddPicture(kit)
            .Handle(new AddPortalItemPicture(Guid.Parse("0190b000-0000-7000-8000-0000000000f3"), "bild.gif", "image/gif", string.Empty, Gif), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Which.Code.Should().Be("warehouse.wms.portal.upload_type");
        await kit.Catalog.DidNotReceiveWithAnyArgs().AddPictureAsync(default, default, default!, default);
    }

    [Fact]
    public async Task Picture_larger_than_the_setting_is_rejected()
    {
        var kit = new PortalCatalogTestKit(PortalFunctions.ItemsEdit);
        var content = new byte[(1024 * 1024) + 1];
        Png.CopyTo(content, 0);

        var result = await AddPicture(kit)
            .Handle(new AddPortalItemPicture(Guid.Parse("0190b000-0000-7000-8000-0000000000f3"), "gross.png", "image/png", string.Empty, content), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Which.Code.Should().Be("warehouse.wms.portal.upload_too_large");
        PortalCatalogResults.IsUploadTooLarge(result).Should().BeTrue();
    }

    [Fact]
    public void Only_a_too_large_upload_becomes_413()
    {
        // WR-P58: «Datei zu gross» als 413 (PortalCatalogHttp.Failure), alle übrigen Fehler wie ResultProblem.
        PortalCatalogResults.IsUploadTooLarge(Result.Fail(PortalErrors.UploadTooLarge("zu gross"))).Should().BeTrue();
        PortalCatalogResults.IsUploadTooLarge(Result.Fail(PortalErrors.UploadType("falsche Art"))).Should().BeFalse();
        PortalCatalogResults.IsUploadTooLarge(Result.Fail(PortalErrors.NotFound("Bild", Guid.Parse("0190b000-0000-7000-8000-0000000000f4"))))
            .Should().BeFalse();
        PortalCatalogResults.IsUploadTooLarge(Result.Fail(new FluentResults.Error("ohne Code"))).Should().BeFalse();
        PortalCatalogResults.IsUploadTooLarge(Result.Ok()).Should().BeFalse();
    }

    [Fact]
    public async Task Pictures_of_a_foreign_unknown_or_inactive_item_are_not_found_and_part_one_is_not_called()
    {
        // WR-P23: Teil 1 prüft bei den Bildern nur den Lagerkunden; das Portal kennt inaktive Artikel nicht (GetItem.sql:160).
        var kit = new PortalCatalogTestKit(PortalFunctions.ItemsRead, PortalFunctions.ItemsEdit);
        var foreign = kit.Item(OtherClientId);
        var inactive = kit.Item(number: "A-9", active: false);
        var pictureId = Guid.Parse("0190b000-0000-7000-8000-0000000000f4");
        Guid[] ids = [foreign.Id.Value, inactive.Id.Value, Guid.Parse("0190b000-0000-7000-8000-0000000000f3")];

        foreach (var itemId in ids)
        {
            var added = await AddPicture(kit).Handle(new AddPortalItemPicture(itemId, "foto.png", "image/png", string.Empty, Png), default);
            var removed = await RemovePicture(kit).Handle(new RemovePortalItemPicture(itemId, pictureId), default);
            var opened = await OpenPicture(kit).Handle(new OpenPortalItemPicture(itemId, pictureId, WmsPictureSize.Original), default);

            IResultBase[] results = [added, removed, opened];
            foreach (var result in results)
            {
                result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>()
                    .Which.Metadata[PortalCode].Should().Be("warehouse.wms.portal.not_found");
            }
        }

        await kit.Catalog.DidNotReceiveWithAnyArgs().AddPictureAsync(default, default, default!, default);
        await kit.Catalog.DidNotReceiveWithAnyArgs().RemovePictureAsync(default, default, default, default);
        await kit.Catalog.DidNotReceiveWithAnyArgs().OpenPictureAsync(default, default, default, default, default);
    }

    [Fact]
    public async Task Picture_of_another_item_is_not_found_with_the_portal_code()
    {
        // Teil 1 meldet ein fremdes Bild (anderer Artikel) als «nicht gefunden»; das Portal übersetzt es (WR-P23).
        var kit = new PortalCatalogTestKit(PortalFunctions.ItemsRead, PortalFunctions.ItemsEdit);
        var itemId = kit.Item().Id.Value;
        var pictureId = Guid.Parse("0190b000-0000-7000-8000-0000000000f4");
        kit.Catalog.RemovePictureAsync(kit.ClientId, itemId, pictureId, Arg.Any<CancellationToken>())
            .Returns(Result.Fail(new NotFoundError("Bild", pictureId)));
        kit.Catalog.OpenPictureAsync(kit.ClientId, itemId, pictureId, WmsPictureSize.Preview, Arg.Any<CancellationToken>())
            .Returns((WmsPictureContent?)null);

        var opened = await OpenPicture(kit).Handle(new OpenPortalItemPicture(itemId, pictureId, WmsPictureSize.Preview), default);
        var removed = await RemovePicture(kit).Handle(new RemovePortalItemPicture(itemId, pictureId), default);

        opened.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>()
            .Which.Metadata[PortalCode].Should().Be("warehouse.wms.portal.not_found");
        removed.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>()
            .Which.Metadata[PortalCode].Should().Be("warehouse.wms.portal.not_found");
        await kit.Catalog.Received(1).RemovePictureAsync(kit.ClientId, itemId, pictureId, Arg.Any<CancellationToken>());
        await kit.Catalog.Received(1).OpenPictureAsync(kit.ClientId, itemId, pictureId, WmsPictureSize.Preview, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Picture_of_an_own_active_item_opens_and_removes()
    {
        var kit = new PortalCatalogTestKit(PortalFunctions.ItemsRead, PortalFunctions.ItemsEdit);
        var itemId = kit.Item().Id.Value;
        var pictureId = Guid.Parse("0190b000-0000-7000-8000-0000000000f4");
        using var stream = new MemoryStream(Png, writable: false);
        var content = new WmsPictureContent("foto.png", "image/png", stream);
        kit.Catalog.OpenPictureAsync(kit.ClientId, itemId, pictureId, WmsPictureSize.Original, Arg.Any<CancellationToken>()).Returns(content);
        kit.Catalog.RemovePictureAsync(kit.ClientId, itemId, pictureId, Arg.Any<CancellationToken>()).Returns(Result.Ok());

        var opened = await OpenPicture(kit).Handle(new OpenPortalItemPicture(itemId, pictureId, WmsPictureSize.Original), default);
        var removed = await RemovePicture(kit).Handle(new RemovePortalItemPicture(itemId, pictureId), default);

        opened.Value.Should().BeSameAs(content);
        removed.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Pictures_need_read_to_open_and_edit_to_remove()
    {
        var reader = new PortalCatalogTestKit(PortalFunctions.ItemsRead);
        var editor = new PortalCatalogTestKit(PortalFunctions.ItemsEdit);
        var readerItem = reader.Item().Id.Value;
        var editorItem = editor.Item().Id.Value;
        var pictureId = Guid.Parse("0190b000-0000-7000-8000-0000000000f4");

        var removed = await RemovePicture(reader).Handle(new RemovePortalItemPicture(readerItem, pictureId), default);
        var opened = await OpenPicture(editor).Handle(new OpenPortalItemPicture(editorItem, pictureId, WmsPictureSize.Original), default);

        removed.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        opened.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        await reader.Catalog.DidNotReceiveWithAnyArgs().RemovePictureAsync(default, default, default, default);
        await editor.Catalog.DidNotReceiveWithAnyArgs().OpenPictureAsync(default, default, default, default, default);
    }

    [Fact]
    public async Task Manufacturers_need_their_own_read_function()
    {
        // WR-P17: das Original verlangt zum Lesen das Schreibrecht EditManufacturer (IT:777).
        var withEdit = new PortalCatalogTestKit(PortalFunctions.ManufacturersEdit);
        var withRead = new PortalCatalogTestKit(PortalFunctions.ManufacturersRead);
        withRead.Catalog.ListManufacturersAsync(withRead.ClientId, "Vitra", Arg.Any<CancellationToken>()).Returns([]);

        var denied = await new ListPortalManufacturersHandler(withEdit.Guard, withEdit.Catalog).Handle(new ListPortalManufacturers("Vitra"), default);
        var allowed = await new ListPortalManufacturersHandler(withRead.Guard, withRead.Catalog).Handle(new ListPortalManufacturers(" Vitra "), default);

        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        allowed.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Manufacturer_save_keeps_the_fax_of_the_mask()
    {
        var kit = new PortalCatalogTestKit(PortalFunctions.ManufacturersEdit);
        kit.Catalog.SaveManufacturerAsync(kit.ClientId, null, Arg.Any<WmsManufacturerInput>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(Guid.Parse("0190b000-0000-7000-8000-0000000000f5")));

        var result = await SaveManufacturer(kit).Handle(new SavePortalManufacturer(null, Manufacturer(GermanyId, "061 000 00 00")), default);

        result.IsSuccess.Should().BeTrue();
        await kit.Catalog.Received(1).SaveManufacturerAsync(
            kit.ClientId,
            null,
            Arg.Is<WmsManufacturerInput>(passed => passed.Fax == null && passed.Company == "Vitra AG" && passed.CountryId == GermanyId),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Manufacturer_without_country_gets_switzerland()
    {
        // WR-P25 wie bei den Adressen; Original Vorgabe 756 (usp_WEBAPI_ITEM_SaveItemManufacturer.sql:85).
        var kit = new PortalCatalogTestKit(PortalFunctions.ManufacturersEdit);
        var id = Guid.Parse("0190b000-0000-7000-8000-0000000000f5");
        kit.Catalog.SaveManufacturerAsync(kit.ClientId, id, Arg.Any<WmsManufacturerInput>(), Arg.Any<CancellationToken>()).Returns(Result.Ok(id));

        var result = await SaveManufacturer(kit).Handle(new SavePortalManufacturer(id, Manufacturer()), default);

        result.Value.Should().Be(id);
        await kit.Catalog.Received(1).SaveManufacturerAsync(
            kit.ClientId, id, Arg.Is<WmsManufacturerInput>(passed => passed.CountryId == SwitzerlandId), Arg.Any<CancellationToken>());
        await kit.Countries.Received(1).ListAsync("fr", Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("0190b000-0000-7000-8000-0000000000dd")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task Manufacturer_with_an_unknown_country_is_rejected_and_not_saved(string countryId)
    {
        // Das Original sucht den Text per LIKE und nimmt sonst die Schweiz; das Portal wählt per Id (wie WR-P25).
        var kit = new PortalCatalogTestKit(PortalFunctions.ManufacturersEdit);

        var result = await SaveManufacturer(kit).Handle(new SavePortalManufacturer(null, Manufacturer(Guid.Parse(countryId))), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>()
            .Which.PropertyName.Should().Be("countryId");
        await kit.Catalog.DidNotReceiveWithAnyArgs().SaveManufacturerAsync(default, default, default!, default);
    }

    [Fact]
    public async Task Category_save_of_a_foreign_category_is_not_found_with_the_portal_code()
    {
        // WR-P23 (S9): das Original ändert jede Kategorie, deren Id es bekommt (usp_WEBAPI_ITEM_SaveItemCategory.sql:145).
        var kit = new PortalCatalogTestKit(PortalFunctions.ItemCategoriesEdit);
        var id = Guid.Parse("0190b000-0000-7000-8000-0000000000f7");
        var input = new WmsNamedEntryInput("20", 2, new WmsTexts("Stühle", "Chairs", "Chaises", "Sedie"), TypeNumber: 3);
        kit.Catalog.SaveCategoryAsync(kit.ClientId, id, Arg.Any<WmsNamedEntryInput>(), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<Guid>(new NotFoundError("Kategorie", id)));

        var result = await new SavePortalItemCategoryHandler(kit.Guard, kit.Catalog).Handle(new SavePortalItemCategory(id, input), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>()
            .Which.Metadata[PortalCode].Should().Be("warehouse.wms.portal.not_found");
        await kit.Catalog.Received(1).SaveCategoryAsync(
            kit.ClientId, id, Arg.Is<WmsNamedEntryInput>(passed => passed.TypeNumber == null && passed.Name.It == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Group_save_of_a_foreign_group_is_not_found_and_keeps_the_mask_fields()
    {
        var kit = new PortalCatalogTestKit(PortalFunctions.ItemGroupsEdit);
        var id = Guid.Parse("0190b000-0000-7000-8000-0000000000f6");
        var input = new WmsNamedEntryInput("10", 1, new WmsTexts("Möbel", "Furniture", "Meubles"), TypeNumber: 2, IsAccessories: true, IsOrderable: false);
        kit.Catalog.SaveGroupAsync(kit.ClientId, id, Arg.Any<WmsNamedEntryInput>(), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<Guid>(new NotFoundError("Gruppe", id)));

        var result = await new SavePortalItemGroupHandler(kit.Guard, kit.Catalog).Handle(new SavePortalItemGroup(id, input), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        await kit.Catalog.Received(1).SaveGroupAsync(
            kit.ClientId,
            id,
            Arg.Is<WmsNamedEntryInput>(passed => passed.TypeNumber == null && passed.IsAccessories == null && passed.IsOrderable == null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Categories_and_groups_need_their_functions()
    {
        var kit = new PortalCatalogTestKit(PortalFunctions.ItemsRead);

        var groups = await new ListPortalItemGroupsHandler(kit.Guard, kit.Catalog).Handle(new ListPortalItemGroups(null), default);
        var categories = await new ListPortalItemCategoriesHandler(kit.Guard, kit.Catalog).Handle(new ListPortalItemCategories(null), default);

        groups.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        categories.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public void Item_query_validator_limits_the_page_and_the_sort()
    {
        var validator = new PortalItemQueryValidator();

        validator.Validate(new PortalItemQuery()).IsValid.Should().BeTrue();
        validator.Validate(new PortalItemQuery(PageSize: 201)).IsValid.Should().BeFalse();
        validator.Validate(new PortalItemQuery(SortBy: "1; --")).IsValid.Should().BeFalse();
        validator.Validate(new PortalItemQuery(SortBy: "group")).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Save_validator_reports_the_fields_of_part_one_without_the_client()
    {
        var validator = new SavePortalItemValidator();

        var result = validator.Validate(new SavePortalItem(null, null, ItemInput(number: string.Empty)));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().NotContain(error => error.PropertyName == "ClientId");
        result.Errors.Should().Contain(error => error.PropertyName.Contains("Number", StringComparison.Ordinal));
    }
}
