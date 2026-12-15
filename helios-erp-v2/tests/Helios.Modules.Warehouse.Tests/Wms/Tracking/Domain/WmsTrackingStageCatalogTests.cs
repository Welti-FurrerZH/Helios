using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Tracking.Common;
using Helios.Modules.Warehouse.Application.Wms.Tracking.Common.Ports;
using Helios.Modules.Warehouse.Domain.Wms.Tracking;
using Helios.Shared.Application.Errors;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.Tracking.Domain;

/// <summary>Stufentexte (Entwurf «WMS-Tracking» 3.4, 6.1; WR-T57, WR-T73) und Fehler des Trackings.</summary>
public sealed class WmsTrackingStageCatalogTests
{
    [Fact]
    public void Ohne_Texte_alle_Stufen_als_Stufe_n()
    {
        var catalog = WmsTrackingStageCatalog.From([]);

        catalog.DefinedStages.Should().BeNull();
        catalog.Label(33).Should().Be("Stufe 33");
    }

    [Fact]
    public void Geloeschte_Werte_beschriften_alte_Eintraege_sind_aber_nicht_waehlbar()
    {
        var catalog = WmsTrackingStageCatalog.From(
        [
            new WmsTrackingStageText(31, "Verladen", IsDeleted: false),
            new WmsTrackingStageText(33, "Unterwegs (alt)", IsDeleted: true),
            new WmsTrackingStageText(33, "Unterwegs", IsDeleted: false),
            new WmsTrackingStageText(35, "Montiert", IsDeleted: true),
            new WmsTrackingStageText(1, "kein Wert einer Stufe", IsDeleted: false),
            new WmsTrackingStageText(29, "Abgeholt", IsDeleted: false),
        ]);

        catalog.DefinedStages.Should().Equal(29, 31, 33);
        catalog.Label(33).Should().Be("33 Unterwegs");
        catalog.Label(35).Should().Be("35 Montiert");
        catalog.Label(36).Should().Be("Stufe 36");
        catalog.Label(1).Should().Be("Stufe 1");
    }

    [Fact]
    public void Nur_Werte_ausserhalb_der_Stufen_gelten_als_ohne_Texte()
    {
        WmsTrackingStageCatalog.From([new WmsTrackingStageText(5, "anderes", false)]).DefinedStages.Should().BeNull();
    }

    [Fact]
    public async Task Ohne_Anbieter_leer_ohne_Aufruf()
    {
        var port = Substitute.For<IWmsTrackingStageTexts>();
        port.IsAvailable.Returns(false);

        var catalog = await WmsTrackingStageCatalog.LoadAsync(port, "fr", CancellationToken.None);

        catalog.DefinedStages.Should().BeNull();
        await port.DidNotReceive().ListAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        (await new UnavailableWmsTrackingStageTexts().ListAsync("de", CancellationToken.None)).Should().BeEmpty();
        new UnavailableWmsTrackingStageTexts().IsAvailable.Should().BeFalse();
    }

    [Fact]
    public async Task Laedt_in_der_Sprache_sonst_Deutsch()
    {
        var port = Substitute.For<IWmsTrackingStageTexts>();
        port.IsAvailable.Returns(true);
        port.ListAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<WmsTrackingStageText>>([new WmsTrackingStageText(31, "Chargé", false)]));

        var french = await WmsTrackingStageCatalog.LoadAsync(port, " fr ", CancellationToken.None);
        await WmsTrackingStageCatalog.LoadAsync(port, "", CancellationToken.None);

        french.Label(31).Should().Be("31 Chargé");
        await port.Received(1).ListAsync("fr", Arg.Any<CancellationToken>());
        await port.Received(1).ListAsync("de", Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Ablehnungen_der_Domaene_mit_Regelname()
    {
        var failed = WmsTrackingEntry.RecordCapture(TrackingTestData.Data(TrackingDirection.Inbound, 20), TrackingTestData.Operation);

        var error = WmsTrackingErrors.From(failed);

        error.Code.Should().Be(ErrorCodes.BusinessRule.Violated);
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(WmsTrackingRuleNames.BaseStageReserved);
        error.Message.Should().Contain("20");
        var fromSuccess = () => WmsTrackingErrors.From(WmsTrackingResult.Ok());
        fromSuccess.Should().Throw<ArgumentException>();
        WmsTrackingErrors.TaskNotFound().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(WmsTrackingRuleNames.TaskNotFound);
        WmsTrackingPermissions.View.Should().Be("warehouse.wms.tracking.view");
        WmsTrackingPermissions.Edit.Should().Be("warehouse.wms.tracking.edit");
        WmsTrackingPermissions.Delete.Should().Be("warehouse.wms.tracking.delete");
    }
}
