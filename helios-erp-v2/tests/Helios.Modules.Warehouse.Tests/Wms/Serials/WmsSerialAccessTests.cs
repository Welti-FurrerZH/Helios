using FluentAssertions;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Tests.Structure;
using Helios.Modules.Warehouse.Tests.Wms.Locations;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Models;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.Serials;

/// <summary>
/// Rechte und Sichtbereich der Lagerkunden (WR-03) in den Abfragen und Befehlen der Seriennummern (Entwurf «WMS-Kern»
/// 8.5; Teil 2 WR-M60): Suche, Einzelansicht, Etiketten, «gedruckt», Etikettennummern und Inhalt eines Fachs.
/// </summary>
public sealed class WmsSerialAccessTests
{
    private static readonly Guid ClientK = Guid.Parse("0f000000-0000-4000-8000-0000000000c1");
    private static readonly Guid ClientL = Guid.Parse("0f000000-0000-4000-8000-0000000000c2");

    private readonly StructureFixture _structure = new();
    private readonly IWmsSerialQueries _queries = Substitute.For<IWmsSerialQueries>();
    private readonly IWmsSerialReader _reader = Substitute.For<IWmsSerialReader>();
    private readonly IWmsScanLookup _lookup = Substitute.For<IWmsScanLookup>();
    private readonly IWmsClientDirectory _clients = Substitute.For<IWmsClientDirectory>();

    public WmsSerialAccessTests()
    {
        // Der Benutzer sieht nur den Lagerkunden K.
        _clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns(new HashSet<Guid> { ClientK });
        _queries.SearchAsync(Arg.Any<SerialSearch>(), Arg.Any<IReadOnlySet<Guid>?>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(PagedResult<WmsSerialRowDto>.Create([], 1, 50, 0));
    }

    // ---- Suche und Einzelansicht ----------------------------------------------------------------

    [Fact]
    public async Task Suche_mit_verborgenem_Lagerkunden_ist_nicht_gefunden_sonst_im_Sichtbereich()
    {
        var handler = new SearchSerialNumbersHandler(_queries, _clients, _structure.With(WmsPermissions.ItemsView));

        var hidden = await handler.Handle(new SearchSerialNumbers(new SerialSearch(ClientL, null, null, null, null, null)), CancellationToken.None);
        var byNumber = await handler.Handle(new SearchSerialNumbers(new SerialSearch(null, null, " SN-1 ", null, null, null)), CancellationToken.None);
        var forbidden = await new SearchSerialNumbersHandler(_queries, _clients, _structure.With(WarehousePermissions.StockView))
            .Handle(new SearchSerialNumbers(new SerialSearch(ClientK, null, null, null, null, null)), CancellationToken.None);

        hidden.ShouldFailWith<NotFoundError>();
        byNumber.IsSuccess.Should().BeTrue();
        forbidden.ShouldFailWith<ForbiddenError>();
        await _queries.Received(1).SearchAsync(
            Arg.Is<SerialSearch>(criteria => criteria.Number == "SN-1"),
            Arg.Is<IReadOnlySet<Guid>?>(visible => visible != null && visible.SetEquals(new[] { ClientK })),
            1,
            50,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Einzelansicht_eines_verborgenen_Lagerkunden_ist_nicht_gefunden()
    {
        var visibleId = Guid.NewGuid();
        var hiddenId = Guid.NewGuid();
        _queries.GetAsync(visibleId, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(Detail(visibleId, ClientK));
        _queries.GetAsync(hiddenId, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(Detail(hiddenId, ClientL));
        var handler = new GetSerialNumberHandler(_queries, _clients, _structure.With(WmsPermissions.ItemsView));

        var visible = await handler.Handle(new GetSerialNumber(visibleId), CancellationToken.None);
        var hidden = await handler.Handle(new GetSerialNumber(hiddenId), CancellationToken.None);
        var unknown = await handler.Handle(new GetSerialNumber(Guid.NewGuid()), CancellationToken.None);

        visible.Value.Serial.Id.Should().Be(visibleId);
        await _queries.Received().GetAsync(visibleId, WmsSerialLimits.MaxJournalRows, Arg.Any<CancellationToken>());
        hidden.ShouldFailWith<NotFoundError>();
        unknown.ShouldFailWith<NotFoundError>();
    }

    // ---- Etiketten und «gedruckt» ---------------------------------------------------------------

    [Fact]
    public async Task Etiketten_nur_fuer_sichtbare_Seriennummern_in_der_Reihenfolge_der_Anfrage()
    {
        var (first, second, hidden, unknown) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        Codes((first, ClientK), (second, ClientK), (hidden, ClientL));
        _reader.ListLabelsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<IReadOnlyCollection<Guid>>().Select(id => new WmsSerialLabelDto(id, "SN", "X", "Stuhl", "K", false)).ToList());
        var handler = new ListSerialLabelDataHandler(_reader, _lookup, _clients, _structure.With(WmsPermissions.ItemsView));

        var result = await handler.Handle(new ListSerialLabelData([second, hidden, unknown, first, second]), CancellationToken.None);

        result.Value.Select(label => label.SerialId).Should().Equal(second, first);
        await _reader.Received(1).ListLabelsAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 2 && ids.Contains(first) && ids.Contains(second)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Gedruckt_nur_fuer_sichtbare_Seriennummern_und_mit_dem_Recht_bearbeiten()
    {
        var (visible, hidden) = (Guid.NewGuid(), Guid.NewGuid());
        Codes((visible, ClientK), (hidden, ClientL));
        _reader.MarkPrintedAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<IReadOnlyCollection<Guid>>().Count);
        var editor = _structure.With(WmsPermissions.ItemsView, WmsPermissions.ItemsEdit);

        var marked = await new MarkSerialsPrintedHandler(_reader, _lookup, _clients, editor)
            .Handle(new MarkSerialsPrinted([visible, hidden]), CancellationToken.None);
        var onlyHidden = await new MarkSerialsPrintedHandler(_reader, _lookup, _clients, editor)
            .Handle(new MarkSerialsPrinted([hidden]), CancellationToken.None);
        var forbidden = await new MarkSerialsPrintedHandler(_reader, _lookup, _clients, _structure.With(WmsPermissions.ItemsView))
            .Handle(new MarkSerialsPrinted([visible]), CancellationToken.None);

        marked.Value.Should().Be(1);
        onlyHidden.Value.Should().Be(0);
        forbidden.ShouldFailWith<ForbiddenError>();
        await _reader.Received(1).MarkPrintedAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
        await _reader.Received(1).MarkPrintedAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 1 && ids.Contains(visible)),
            Arg.Any<CancellationToken>());
    }

    // ---- Etikettennummern -----------------------------------------------------------------------

    [Fact]
    public async Task Etikettennummern_1_bis_1000_nur_fuer_sichtbare_nicht_geloeschte_Lagerkunden()
    {
        var deletedId = Guid.NewGuid();
        _clients.GetAsync(ClientK, Arg.Any<CancellationToken>()).Returns(Client(ClientK, 301, isDeleted: false));
        _clients.GetAsync(ClientL, Arg.Any<CancellationToken>()).Returns(Client(ClientL, 302, isDeleted: false));
        _clients.GetAsync(deletedId, Arg.Any<CancellationToken>()).Returns(Client(deletedId, 303, isDeleted: true));
        _clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns(new HashSet<Guid> { ClientK, deletedId });
        var counter = Substitute.For<IWmsCounter>();
        counter.ReserveSerialLabelsAsync(301, 2, Arg.Any<CancellationToken>()).Returns(["00000301-00000001", "00000301-00000002"]);
        var handler = new ReserveSerialLabelNumbersHandler(counter, _clients, _structure.With(WmsPermissions.ItemsView, WmsPermissions.ItemsEdit));

        var reserved = await handler.Handle(new ReserveSerialLabelNumbers(ClientK, 2), CancellationToken.None);
        var none = await handler.Handle(new ReserveSerialLabelNumbers(ClientK, 0), CancellationToken.None);
        var tooMany = await handler.Handle(new ReserveSerialLabelNumbers(ClientK, 1_001), CancellationToken.None);
        var hidden = await handler.Handle(new ReserveSerialLabelNumbers(ClientL, 1), CancellationToken.None);
        var deleted = await handler.Handle(new ReserveSerialLabelNumbers(deletedId, 1), CancellationToken.None);
        var unknown = await handler.Handle(new ReserveSerialLabelNumbers(Guid.NewGuid(), 1), CancellationToken.None);
        var forbidden = await new ReserveSerialLabelNumbersHandler(counter, _clients, _structure.With(WmsPermissions.ItemsView))
            .Handle(new ReserveSerialLabelNumbers(ClientK, 1), CancellationToken.None);

        reserved.Value.Should().Equal("00000301-00000001", "00000301-00000002");
        none.ShouldFailWithRule(WmsRuleNames.SerialLabelCount);
        tooMany.ShouldFailWithRule(WmsRuleNames.SerialLabelCount);
        hidden.ShouldFailWith<NotFoundError>();
        deleted.ShouldFailWith<NotFoundError>();
        unknown.ShouldFailWith<NotFoundError>();
        forbidden.ShouldFailWith<ForbiddenError>();
        await counter.Received(1).ReserveSerialLabelsAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
        new ReserveSerialLabelNumbersValidator().Validate(new ReserveSerialLabelNumbers(ClientK, 1_000)).IsValid.Should().BeTrue();
        new ReserveSerialLabelNumbersValidator().Validate(new ReserveSerialLabelNumbers(ClientK, 1_001)).IsValid.Should().BeFalse();
    }

    // ---- Inhalt eines Fachs ---------------------------------------------------------------------

    [Fact]
    public async Task Inhalt_eines_Fachs_im_Sichtbereich_ohne_verborgene_Lagerkunden()
    {
        var chain = WmsChains.Coded(_structure);
        var foreign = WmsChains.Coded(_structure, "B9", StructureFixture.DepartmentB);
        _lookup.GetBinContentAsync(chain.Bin.Id.Value, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new WmsBinContentDto(chain.Bin.Id.Value, "H1-00-R01-01-00", "Lager H1/EG/R1/F1", [Line("X", ClientK), Line("Y", ClientL)]));
        var handler = new GetBinContentHandler(_lookup, _structure.Store, _structure.Names, _clients, _structure.With(WmsPermissions.ItemsView));

        var content = await handler.Handle(new GetBinContent(chain.Bin.Id.Value), CancellationToken.None);
        var notVisible = await handler.Handle(new GetBinContent(foreign.Bin.Id.Value), CancellationToken.None);
        var unknown = await handler.Handle(new GetBinContent(Guid.NewGuid()), CancellationToken.None);
        var forbidden = await new GetBinContentHandler(_lookup, _structure.Store, _structure.Names, _clients, _structure.With(WarehousePermissions.StockView))
            .Handle(new GetBinContent(chain.Bin.Id.Value), CancellationToken.None);

        content.Value.Items.Should().ContainSingle().Which.ItemNumber.Should().Be("X");
        content.Value.Items[0].Card.ClientName.Should().Be("Kunde");
        notVisible.ShouldFailWithRule(WarehouseRuleNames.LocationNotVisible);
        unknown.ShouldFailWith<NotFoundError>();
        forbidden.ShouldFailWith<ForbiddenError>();
        await _lookup.DidNotReceive().GetBinContentAsync(foreign.Bin.Id.Value, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // ---- Hilfen ---------------------------------------------------------------------------------

    private void Codes(params (Guid SerialId, Guid ClientId)[] codes) =>
        _lookup.FindManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var wanted = call.Arg<IReadOnlyCollection<Guid>>();
                return codes
                    .Where(code => wanted.Contains(code.SerialId))
                    .Select(code => new WmsCodeInfo(code.SerialId, "SN", Guid.NewGuid(), "X", "Stuhl", code.ClientId, true, SerialState.InStock, null, string.Empty, null))
                    .ToList();
            });

    private static WmsSerialDetailDto Detail(Guid id, Guid clientId) =>
        new(
            new WmsSerialRowDto(id, DataOrigin.Wms, SerialKind.Serial, "SN-1", Guid.NewGuid(), "X", "Stuhl", clientId, SerialState.InStock, "eingelagert", null, string.Empty, null, null, false),
            [],
            false);

    private static WmsClientInfo Client(Guid id, int number, bool isDeleted) =>
        new(id, number, "K" + number, "Kunde " + number, string.Empty, Guid.NewGuid(), StructureFixture.DepartmentA, Guid.NewGuid(), string.Empty, true, isDeleted, null);

    private static WmsBinItemDto Line(string number, Guid clientId)
    {
        var itemId = Guid.NewGuid();
        return new WmsBinItemDto(
            itemId,
            number,
            "Artikel " + number,
            clientId,
            true,
            1m,
            1,
            ["SN-" + number],
            new WmsItemCard(itemId, number, "Artikel " + number, "Kunde", null, null, null, string.Empty, string.Empty, false));
    }
}
