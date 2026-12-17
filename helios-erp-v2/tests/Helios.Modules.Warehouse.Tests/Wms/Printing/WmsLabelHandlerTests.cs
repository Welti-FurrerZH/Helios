using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Application.Wms.Printing;
using Helios.Modules.Warehouse.Application.Wms.Printing.Ports;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Tests.Printing;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;
using NSubstitute;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Printing;

/// <summary>Seriennummer- und Lagerplatz-Etiketten, Infoblatt und Fähigkeiten (WR-M60 bis WR-M65) mit Doppeln. Werte erfunden.</summary>
public sealed class WmsLabelHandlerTests
{
    private static readonly WmsDeskSettings Settings = WmsDeskSettings.Default with { MaxLabelsPerPrint = 4 };

    private readonly RecordingRenderer _renderer = new();
    private readonly RecordingMerger _merger = new();
    private readonly IWmsClientDirectory _clients = Substitute.For<IWmsClientDirectory>();
    private readonly IWmsScanLookup _lookup = Substitute.For<IWmsScanLookup>();
    private readonly IWmsSerialReader _serials = Substitute.For<IWmsSerialReader>();

    public WmsLabelHandlerTests()
    {
        _clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlySet<Guid>?)new HashSet<Guid> { WmsPrintSamples.ClientId });
        _clients.GetAsync(WmsPrintSamples.ClientId, Arg.Any<CancellationToken>()).Returns(new WmsClientInfo(
            WmsPrintSamples.ClientId, 17, "GM", "Galerie Muster", "", Guid.NewGuid(), WmsPrintSamples.ClientDepartmentId, Guid.NewGuid(), "ZH", true, false, null));
        _lookup.FindManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(call =>
            (IReadOnlyList<WmsCodeInfo>)[.. call.Arg<IReadOnlyCollection<Guid>>().Where(_owners.ContainsKey).Select(id => Info(id, _owners[id]))]);
    }

    // ---- Seriennummern ------------------------------------------------------------------------

    [Fact]
    public async Task Seriennummern_in_gewaehlter_Reihenfolge_verborgene_mit_Hinweis_gedruckt_setzen_nur_die_gedruckten()
    {
        var visible = Guid.NewGuid();
        var second = Guid.NewGuid();
        var hidden = Guid.NewGuid();
        var notQr = Guid.NewGuid();
        Code(visible, WmsPrintSamples.ClientId);
        Code(second, WmsPrintSamples.ClientId);
        Code(notQr, WmsPrintSamples.ClientId);
        Code(hidden, Guid.NewGuid());
        _serials.ListLabelsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(
        [
            new WmsSerialLabelDto(visible, "SN-1", "A-1", "Tisch", "GM", false),
            new WmsSerialLabelDto(second, "SN-2", "A-1", "Tisch", "GM", true),
            new WmsSerialLabelDto(notQr, new string('9', 501), "A-1", "Tisch", "GM", false),
        ]);

        var result = await SerialHandler(WmsPrintPermissions.ItemsView, WmsPrintPermissions.ItemsEdit)
            .Handle(new PrintWmsSerialLabels([second, hidden, visible, notQr], MarkPrinted: true), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.FileName.Should().Be("Seriennummer-Etiketten.pdf");
        result.Value.Warnings.Should().HaveCount(2);
        result.Value.Warnings[0].Should().Be("1 Seriennummern nicht gefunden oder nicht sichtbar.");
        result.Value.Warnings[1].Should().StartWith("Seriennummer «999");
        _renderer.Documents.Single().Blocks.OfType<PrintHeading>().Select(heading => heading.Text).Should().Equal("SN-2", "SN-1");
        await _serials.Received(1).MarkPrintedAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 2 && ids.Contains(visible) && ids.Contains(second)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Gedruckt_setzen_verlangt_bearbeiten_ohne_Markierung_genuegt_ansehen()
    {
        var id = Guid.NewGuid();
        Code(id, WmsPrintSamples.ClientId);
        _serials.ListLabelsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns([new WmsSerialLabelDto(id, "SN-1", "A-1", "Tisch", "GM", false)]);

        var denied = await SerialHandler(WmsPrintPermissions.ItemsView).Handle(new PrintWmsSerialLabels([id], MarkPrinted: true), CancellationToken.None);
        var allowed = await SerialHandler(WmsPrintPermissions.ItemsView).Handle(new PrintWmsSerialLabels([id], MarkPrinted: false), CancellationToken.None);

        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        allowed.IsSuccess.Should().BeTrue();
        await _serials.DidNotReceiveWithAnyArgs().MarkPrintedAsync(default!, default);
    }

    [Fact]
    public async Task Mehr_als_die_Obergrenze_Bitte_Auswahl_einschraenken_keine_sichtbare_nicht_gefunden()
    {
        var tooMany = await SerialHandler(WmsPrintPermissions.ItemsView)
            .Handle(new PrintWmsSerialLabels([.. Enumerable.Range(0, 5).Select(_ => Guid.NewGuid())], false), CancellationToken.None);
        var hidden = Guid.NewGuid();
        Code(hidden, Guid.NewGuid());
        var none = await SerialHandler(WmsPrintPermissions.ItemsView).Handle(new PrintWmsSerialLabels([hidden], false), CancellationToken.None);

        Rule(tooMany.Errors).Should().Be(WmsPrintRuleNames.TooManyLabels);
        tooMany.Errors[0].Message.Should().Contain("Bitte Auswahl einschränken");
        none.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Viele_Etiketten_in_Teilen_gesetzt_und_zusammengefuegt()
    {
        var ids = Enumerable.Range(0, 450).Select(_ => Guid.NewGuid()).ToList();
        foreach (var id in ids)
        {
            Code(id, WmsPrintSamples.ClientId);
        }

        _serials.ListLabelsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([.. ids.Select((id, index) => new WmsSerialLabelDto(id, $"SN-{index}", "A-1", "Tisch", "GM", false))]);
        var handler = new PrintWmsSerialLabelsHandler(_lookup, _clients, _serials, _renderer, _merger, WmsDeskSettings.Default, WmsPrintSamples.User(WmsPrintPermissions.ItemsView));

        var result = await handler.Handle(new PrintWmsSerialLabels(ids, false), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _renderer.Documents.Select(document => document.Blocks.OfType<PrintHeading>().Count()).Should().Equal(300, 150);
        _renderer.Documents.Should().AllSatisfy(document => document.Blocks.Count.Should().BeLessThanOrEqualTo(WmsPdfOutput.MaxBlocksPerDocument));
        _merger.Calls.Should().Equal(2);
    }

    [Fact]
    public async Task Viele_Lagerplatz_Etiketten_in_Teilen_je_hoechstens_2000_Bausteine()
    {
        var (tree, warehouse) = Tree();
        var codes = Substitute.For<IWmsLocationCodes>();
        codes.ListBinsUnderAsync(default, default, default).ReturnsForAnyArgs(
            [.. Enumerable.Range(0, 600).Select(index => Bin(tree, warehouse, $"F-01-{index:D3}", $"WF-01-01-{index:D3}"))]);
        var handler = new PrintWmsBinLabelsHandler(
            tree, codes, new PrintNames(), _renderer, _merger, WmsDeskSettings.Default,
            WmsPrintSamples.User(WmsPrintPermissions.StockView, WarehousePermissions.Administrator));

        var result = await handler.Handle(new PrintWmsBinLabels(warehouse.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _renderer.Documents.Select(document => document.Blocks.OfType<PrintBarcode>().Count()).Should().Equal(450, 150);
        _renderer.Documents.Should().AllSatisfy(document => document.Blocks.Count.Should().BeLessThanOrEqualTo(WmsPdfOutput.MaxBlocksPerDocument));
        _merger.Calls.Should().Equal(2);
    }

    // ---- Lagerplatz-Etiketten -----------------------------------------------------------------

    [Fact]
    public async Task Lagerplatz_nur_Faecher_mit_Code_nach_Code_ohne_Code_als_Hinweis()
    {
        var (tree, warehouse) = Tree();
        var codes = Substitute.For<IWmsLocationCodes>();
        codes.ListBinsUnderAsync(warehouse.Id.Value, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(
        [
            Bin(tree, warehouse, "F-02-01", "WF-02-01-02"),
            Bin(tree, warehouse, "F-00-01", "WF-00-01-01"),
            Bin(tree, warehouse, "F-01-01", "", "Lager/Fach ohne Regal"),
            Bin(tree, warehouse, "F-01-02", "WF-01-01-09", deleted: true),
        ]);

        var result = await BinHandler(tree, codes, WmsPrintPermissions.StockView).Handle(new PrintWmsBinLabels(warehouse.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.FileName.Should().Be("Lagerplatz-Etiketten.pdf");
        result.Value.Warnings.Should().Equal("Ohne vollständigen Platzcode: Lager/Fach ohne Regal");
        _renderer.Documents.Single().Blocks.OfType<PrintBarcode>().Select(code => code.Text).Should().Equal("WF-00-01-01", "WF-02-01-02");
        _renderer.Documents.Single().Blocks.OfType<PrintHeading>().First().Text.Should().StartWith(WmsLabelFactory.ArrowDown);
    }

    [Fact]
    public async Task Lagerplatz_ohne_Fach_mit_Code_zu_viele_und_ohne_Recht()
    {
        var (tree, warehouse) = Tree();
        var empty = Substitute.For<IWmsLocationCodes>();
        empty.ListBinsUnderAsync(default, default, default).ReturnsForAnyArgs([Bin(tree, warehouse, "F", "")]);
        var many = Substitute.For<IWmsLocationCodes>();
        many.ListBinsUnderAsync(default, default, default).ReturnsForAnyArgs(
            [.. Enumerable.Range(0, 5).Select(index => Bin(tree, warehouse, $"F-01-0{index}", $"WF-01-01-0{index}"))]);

        var none = await BinHandler(tree, empty, WmsPrintPermissions.StockView).Handle(new PrintWmsBinLabels(warehouse.Id.Value), CancellationToken.None);
        var tooMany = await BinHandler(tree, many, WmsPrintPermissions.StockView).Handle(new PrintWmsBinLabels(warehouse.Id.Value), CancellationToken.None);
        var denied = await BinHandler(tree, many, WmsPrintPermissions.ItemsView).Handle(new PrintWmsBinLabels(warehouse.Id.Value), CancellationToken.None);
        var unknown = await BinHandler(tree, many, WmsPrintPermissions.StockView).Handle(new PrintWmsBinLabels(Guid.NewGuid()), CancellationToken.None);

        Rule(none.Errors).Should().Be(WmsPrintRuleNames.NoBinsWithCode);
        Rule(tooMany.Errors).Should().Be(WmsPrintRuleNames.TooManyLabels);
        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Infoblatt ----------------------------------------------------------------------------

    [Fact]
    public async Task Infoblatt_mit_Seriennummer_nein_filtert_Bild_kein_PNG_mit_Hinweis_Layout_des_Bereichs()
    {
        var serial = Guid.NewGuid();
        var plain = Guid.NewGuid();
        var items = Substitute.For<IWmsItemReadStore>();
        items.SearchAsync(Arg.Any<WmsItemQuery>(), Arg.Is(0), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(new WmsItemIdPage([plain, serial], 2));
        items.ListByIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns([Item(plain, "A-1", false), Item(serial, "A-2", true)]);
        var queries = Substitute.For<IWmsSerialQueries>();
        queries.ListItemSheetsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(
        [
            new WmsItemInfoSheetDto(plain, WmsPrintSamples.ClientId, "A-1", "Galerie Muster", "Tisch", 120m, 80m, 75m, "Rot", "Holz", true),
        ]);
        var catalog = Substitute.For<IWmsItemCatalog>();
        catalog.OpenFirstPictureAsync(plain, Arg.Any<CancellationToken>()).Returns(new WmsPicture(new MemoryStream([0x47, 0x49, 0x46, 0x38]), "image/gif"));
        var layouts = new PrintLayouts { Layout = WmsPrintSamples.Layout() };

        var result = await SheetHandler(items, queries, catalog, layouts).Handle(
            new PrintWmsItemInfoSheets(WmsPrintSamples.ClientId, null, null, WithSerialNumbers: false), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.FileName.Should().Be("Artikelinfoblatt-GM.pdf");
        result.Value.Warnings.Should().Equal("Bild von A-1 ist kein PNG oder JPEG; ohne Bild gedruckt.");
        await queries.Received(1).ListItemSheetsAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 1 && ids.Contains(plain)), Arg.Any<string>(), Arg.Any<CancellationToken>());
        layouts.Requests.Should().Equal(WmsPrintSamples.ClientDepartmentId);
        _renderer.Documents.Single().Blocks.OfType<PrintPicture>().Should().BeEmpty();
        await items.Received(1).SearchAsync(
            Arg.Is<WmsItemQuery>(query => query.ClientId == WmsPrintSamples.ClientId && !query.OnlyActive && query.Sort == WmsItemSort.Number),
            Arg.Is(0),
            Arg.Is(PrintWmsItemInfoSheetsHandler.SearchPageSize),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Infoblatt_Bild_nicht_setzbar_ohne_Bilder_neu_gesetzt_verborgener_Lagerkunde_nicht_gefunden()
    {
        var id = Guid.NewGuid();
        var items = Substitute.For<IWmsItemReadStore>();
        items.SearchAsync(default!, default, default, default).ReturnsForAnyArgs(new WmsItemIdPage([id], 1));
        var queries = Substitute.For<IWmsSerialQueries>();
        queries.ListItemSheetsAsync(default!, default!, default).ReturnsForAnyArgs(
            [new WmsItemInfoSheetDto(id, WmsPrintSamples.ClientId, "A-1", "Galerie Muster", "Tisch", null, null, null, "", "", true)]);
        var catalog = Substitute.For<IWmsItemCatalog>();
        catalog.OpenFirstPictureAsync(id, Arg.Any<CancellationToken>())
            .Returns(new WmsPicture(new MemoryStream([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00]), "image/png"));
        _renderer.FailsWhen = document => document.Blocks.OfType<PrintPicture>().Any();

        var result = await SheetHandler(items, queries, catalog, new PrintLayouts())
            .Handle(new PrintWmsItemInfoSheets(WmsPrintSamples.ClientId, null, null, null), CancellationToken.None);
        var hidden = await SheetHandler(items, queries, catalog, new PrintLayouts())
            .Handle(new PrintWmsItemInfoSheets(Guid.NewGuid(), null, null, null), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Warnings.Should().ContainSingle().Which.Should().Contain("ohne Bilder gedruckt");
        _renderer.Documents.Should().HaveCount(2);
        hidden.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Infoblatt_zu_viele_Artikel()
    {
        var items = Substitute.For<IWmsItemReadStore>();
        items.SearchAsync(default!, default, default, default).ReturnsForAnyArgs(new WmsItemIdPage([Guid.NewGuid()], 5));

        var result = await SheetHandler(items, Substitute.For<IWmsSerialQueries>(), Substitute.For<IWmsItemCatalog>(), new PrintLayouts())
            .Handle(new PrintWmsItemInfoSheets(WmsPrintSamples.ClientId, null, null, null), CancellationToken.None);

        Rule(result.Errors).Should().Be(WmsPrintRuleNames.TooManyLabels);
    }

    [Fact]
    public async Task Infoblatt_Bilder_ueber_dem_Budget_entfallen_mit_einem_Hinweis_danach_wird_keines_mehr_gelesen()
    {
        var ids = Enumerable.Range(1, 5).Select(_ => Guid.NewGuid()).ToList();
        var items = Substitute.For<IWmsItemReadStore>();
        items.SearchAsync(default!, default, default, default).ReturnsForAnyArgs(new WmsItemIdPage(ids, ids.Count));
        var queries = Sheets(ids, hasPicture: true);
        var picture = new byte[9 * 1024 * 1024];
        picture[0] = 0xFF;
        picture[1] = 0xD8;
        picture[2] = 0xFF;
        var catalog = Substitute.For<IWmsItemCatalog>();
        catalog.OpenFirstPictureAsync(default, default)
            .ReturnsForAnyArgs(_ => new WmsPicture(new MemoryStream(picture, writable: false), "image/jpeg"));

        var result = await SheetHandler(items, queries, catalog, new PrintLayouts(), WmsDeskSettings.Default)
            .Handle(new PrintWmsItemInfoSheets(WmsPrintSamples.ClientId, null, null, null), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Warnings.Should().Equal("Ab Artikel A-4 ohne Bild gedruckt (2 Blätter): die Bilder ergäben zusammen mehr als 30 MB.");
        _renderer.Documents.Single().Blocks.OfType<PrintPicture>().Should().HaveCount(3, "3 × 9 MB passen in 30 MB, das vierte nicht");
        await catalog.Received(4).OpenFirstPictureAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await catalog.DidNotReceive().OpenFirstPictureAsync(ids[4], Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Infoblatt_bricht_frueh_ab_wenn_die_Teile_zusammen_ueber_50_MB_laegen()
    {
        var ids = Enumerable.Range(1, WmsPdfOutput.SheetsPerDocument * 3).Select(_ => Guid.NewGuid()).ToList();
        var items = Substitute.For<IWmsItemReadStore>();
        items.SearchAsync(default!, default, default, default).ReturnsForAnyArgs(new WmsItemIdPage(ids, ids.Count));
        _renderer.Content = new byte[30 * 1024 * 1024];

        var result = await SheetHandler(items, Sheets(ids, hasPicture: false), Substitute.For<IWmsItemCatalog>(), new PrintLayouts(), WmsDeskSettings.Default)
            .Handle(new PrintWmsItemInfoSheets(WmsPrintSamples.ClientId, null, null, null), CancellationToken.None);

        Rule(result.Errors).Should().Be(WmsPrintRuleNames.TooLarge);
        result.Errors[0].Message.Should().Contain("Bitte Auswahl einschränken");
        _renderer.Documents.Should().HaveCount(2, "nach dem zweiten Teil steht fest, dass es zu gross wird");
        _merger.Calls.Should().BeEmpty();
    }

    // ---- Fähigkeiten --------------------------------------------------------------------------

    [Fact]
    public async Task Faehigkeiten_mit_Anmeldung()
    {
        var archive = Substitute.For<IWmsDocumentArchive>();
        var gateway = Substitute.For<IWmsOrderGateway>();
        gateway.IsAvailable.Returns(true);
        var handler = new GetWmsDeskCapabilitiesHandler(new UnavailableWmsTaskPaperSource(), archive, gateway, WmsDeskSettings.Default, WmsPrintSamples.User());

        var result = await handler.Handle(new GetWmsDeskCapabilities(), CancellationToken.None);

        result.Value.Should().Be(new WmsDeskCapabilitiesDto(PaperSource: false, DocumentArchive: false, OrderFacts: true, StoreDeliveryNoteByDefault: true));
    }

    // ---- Hilfen -------------------------------------------------------------------------------

    private readonly Dictionary<Guid, Guid> _owners = [];

    private void Code(Guid serialId, Guid clientId) => _owners[serialId] = clientId;

    private PrintWmsSerialLabelsHandler SerialHandler(params string[] permissions) =>
        new(_lookup, _clients, _serials, _renderer, _merger, Settings, WmsPrintSamples.User(permissions));

    private PrintWmsBinLabelsHandler BinHandler(PrintTree tree, IWmsLocationCodes codes, params string[] permissions) =>
        new(tree, codes, new PrintNames(), _renderer, _merger, Settings, WmsPrintSamples.User([.. permissions, WarehousePermissions.Administrator]));

    private PrintWmsItemInfoSheetsHandler SheetHandler(
        IWmsItemReadStore items,
        IWmsSerialQueries queries,
        IWmsItemCatalog catalog,
        PrintLayouts layouts,
        WmsDeskSettings? settings = null) =>
        new(_clients, items, queries, catalog, layouts, _renderer, _merger, settings ?? Settings, WmsPrintSamples.User(WmsPrintPermissions.ItemsView));

    /// <summary>Infoblätter «A-1», «A-2», … für die gegebenen Ids in deren Reihenfolge.</summary>
    private static IWmsSerialQueries Sheets(IReadOnlyList<Guid> ids, bool hasPicture)
    {
        var queries = Substitute.For<IWmsSerialQueries>();
        queries.ListItemSheetsAsync(default!, default!, default).ReturnsForAnyArgs(call =>
            (IReadOnlyList<WmsItemInfoSheetDto>)[.. call.Arg<IReadOnlyCollection<Guid>>().Select(id =>
                new WmsItemInfoSheetDto(id, WmsPrintSamples.ClientId, $"A-{ids.ToList().IndexOf(id) + 1}", "Galerie Muster", "Tisch", null, null, null, "", "", hasPicture))]);
        return queries;
    }

    private static (PrintTree Tree, LocationNode Warehouse) Tree()
    {
        var tree = new PrintTree();
        var warehouse = tree.Add(StorageLocationKind.Warehouse, null, "Lager", "WF");
        return (tree, warehouse);
    }

    private static WmsLocationCodeInfo Bin(PrintTree tree, LocationNode warehouse, string abbreviation, string code, string path = "", bool deleted = false)
    {
        var node = tree.Add(StorageLocationKind.Bin, warehouse, "Fach", abbreviation);
        return new(node.Id.Value, StorageLocationKind.Bin, "Fach", abbreviation, code, path.Length > 0 ? path : $"Lager/{abbreviation}", warehouse.Id.Value, true, deleted);
    }

    private static WmsCodeInfo Info(Guid id, Guid clientId) =>
        new(id, $"SN-{id:N}", Guid.NewGuid(), "A-1", "Tisch", clientId, true, SerialState.Captured, null, "", null);

    private static WmsItem Item(Guid id, string number, bool hasSerials) => WmsItem.Create(WmsItemId.From(id), new WmsItemData(
        WmsClientId.From(WmsPrintSamples.ClientId), number, "", "", "", "", "Tisch", "", null,
        null, null, null, 1, 0m, 0m, 0m, 120m, 80m, 75m, 0m, 0m, 0m, 0m, "Rot", "Holz", "",
        false, false, false, hasSerials, false, true));

    private static string? Rule(IEnumerable<IError> errors) =>
        errors.OfType<BusinessRuleError>().FirstOrDefault()?.Metadata.GetValueOrDefault(BusinessRuleError.RuleMetadataKey) as string;
}
