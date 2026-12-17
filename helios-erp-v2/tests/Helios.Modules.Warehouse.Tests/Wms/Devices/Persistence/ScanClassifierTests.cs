#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Domain.Wms.Devices.Rules;
using Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Devices;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Persistence;

/// <summary>Erkennung eines Scans (Entwurf «Scanner-App» WR-S10 bis WR-S15) mit Ersatz der Verträge von Teil 1.</summary>
public sealed class ScanClassifierTests
{
    private static readonly Guid Client = Guid.Parse("5cc00000-0000-4000-8000-0000000000c1");
    private static readonly Guid Bin = Guid.Parse("5cc00000-0000-4000-8000-0000000000b1");
    private static readonly Guid Item = Guid.Parse("5cc00000-0000-4000-8000-0000000000a1");

    private readonly IWmsScanLookup lookup = Substitute.For<IWmsScanLookup>();
    private readonly IBarcodeRuleRepository rules = Substitute.For<IBarcodeRuleRepository>();
    private readonly IWmsItemCatalog catalog = Substitute.For<IWmsItemCatalog>();
    private readonly WmsScannerSettings settings = new();

    public ScanClassifierTests()
    {
        lookup.ResolveLocationCodeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => new WmsBinRefDto(call.Arg<string>(), null, string.Empty, WmsRuleNames.LocationUnknown, "Lagerplatz unbekannt"));
        lookup.ResolveLocationCodeAsync("ZH-1-A-01", Arg.Any<CancellationToken>())
            .Returns(new WmsBinRefDto("ZH-1-A-01", Bin, "Zürich / 1 / A / 01", null, string.Empty));
        lookup.FindCodeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((WmsCodeInfo?)null);
        lookup.FindCodeAsync("SN-4711", Arg.Any<CancellationToken>()).Returns(Code("SN-4711"));
        rules.ListActiveAsync(Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(
        [
            new BarcodeRuleData(Guid.NewGuid(), null, 10, BarcodeMatchKind.Contains, "ima", BarcodeTransform.SecondSegmentAndTwo),
            new BarcodeRuleData(Guid.NewGuid(), null, 30, BarcodeMatchKind.LastSegmentStartsWith, "87", BarcodeTransform.SecondSegmentAndTwo),
        ]);
        catalog.FindByItemNumberAsync(Client, "12345-87", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns([new WmsItemOption(Item, Guid.Empty, "12345-87", "Bürostuhl", true)]);
    }

    private ScanClassifier Classifier() => new(lookup, rules, catalog, settings);

    private static WmsCodeInfo Code(string code) => new(
        Guid.NewGuid(), code, Item, "A-100", "Bürostuhl", Client, true, SerialState.InStock, Bin, "ZH-1-A-01", null);

    private Task<ScanClass> Classify(string text, string? symbology = null, ScanFunction function = ScanFunction.StoreIn, Guid? client = null) =>
        Classifier().ClassifyAsync(new ScanInput(text, symbology), new ScanContext(function, client), CancellationToken.None);

    [Fact]
    public async Task Code_128_ist_ein_Lagerplatz_auch_ohne_Treffer()
    {
        var known = await Classify("ZH-1-A-01", "CODE_128");
        var unknown = await Classify("XX-9", "CODE_128");

        known.Kind.Should().Be(ScanClassKind.Location);
        known.IsResolvedLocation.Should().BeTrue();
        known.Location!.LocationId.Should().Be(Bin);
        unknown.Kind.Should().Be(ScanClassKind.Location);
        unknown.IsResolvedLocation.Should().BeFalse();
        unknown.Location!.Rule.Should().Be(WmsRuleNames.LocationUnknown);
    }

    [Fact]
    public async Task AIM_Kennung_bestimmt_die_Symbologie()
    {
        var scan = await Classify("]C0ZH-1-A-01\r\n");

        scan.Kind.Should().Be(ScanClassKind.Location);
        scan.Code.Should().Be("ZH-1-A-01");
        scan.Symbology.Should().Be(ScanSymbology.Code128);
    }

    [Fact]
    public async Task Ohne_Symbologie_entscheidet_das_Muster()
    {
        var bin = await Classify("ZH-1-A-01");
        var notABin = await Classify("AB-CD-EF-GH");

        bin.Kind.Should().Be(ScanClassKind.Location);
        notABin.Kind.Should().Be(ScanClassKind.UnknownCode, "vier Teile ohne Fach sind ein Code");
    }

    [Fact]
    public async Task Bekannter_Code_geht_auf_Buchungsseiten_vor()
    {
        var scan = await Classify("]Q1SN-4711");

        scan.Kind.Should().Be(ScanClassKind.KnownCode);
        scan.CodeInfo!.ItemNumber.Should().Be("A-100");
        scan.Symbology.Should().Be(ScanSymbology.QrCode);
    }

    [Fact]
    public async Task Unbekannte_Artikelnummer_auf_Buchungsseiten()
    {
        var scan = await Classify("ima_12345_87001", "QR_CODE");

        scan.Kind.Should().Be(ScanClassKind.ItemNumber);
        scan.ItemNumber.Should().Be("12345-87");
        scan.Items.Should().BeEmpty("ohne Lagerkunde wird nicht gesucht");
    }

    [Fact]
    public async Task Hinzufuegen_Artikelnummer_beim_gewaehlten_Lagerkunden()
    {
        var scan = await Classify("ima_12345_87001", "QR_CODE", ScanFunction.AddSerials, Client);

        scan.Kind.Should().Be(ScanClassKind.ItemNumber);
        scan.Items.Should().ContainSingle().Which.Id.Should().Be(Item);
        await rules.Received().ListActiveAsync(Client, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Hinzufuegen_neue_Seriennummer_ohne_Leerzeichen_und_ohne_Umformung()
    {
        var scan = await Classify(" NEU 0001_A_B ", "QR_CODE", ScanFunction.AddSerials, Client);

        scan.Kind.Should().Be(ScanClassKind.UnknownCode);
        scan.Code.Should().Be("NEU0001_A_B");
    }

    [Fact]
    public async Task Leer_und_zu_lang()
    {
        (await Classify("\r\n")).Kind.Should().Be(ScanClassKind.Empty);

        var tooLong = await Classify(new string('X', 201));

        tooLong.Kind.Should().Be(ScanClassKind.UnknownCode);
        await lookup.DidNotReceive().FindCodeAsync(Arg.Is<string>(text => text.Length > 200), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AIM_Kennung_bleibt_wenn_ausgeschaltet()
    {
        settings.AcceptAimPrefix = false;

        var scan = await Classify("]Q1SN-4711");

        scan.Kind.Should().Be(ScanClassKind.UnknownCode);
        scan.Code.Should().Be("]Q1SN-4711");
    }
}
#endif
