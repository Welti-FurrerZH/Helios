using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Application.CustomerStorage.Corrections;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Tests.CustomerStorage.Domain;
using Helios.Modules.Warehouse.Tests.CustomerStorage.Goods;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.CustomerStorage.Corrections;

/// <summary>Maske «Kunden-Güter Buchungen korrigieren» (R-KL-40 bis R-KL-42; F-KL-16, F-KL-17).</summary>
public sealed class GoodsCorrectionTests
{
    private static readonly Guid ItemSofa = Guid.Parse("6b000000-0000-4000-8000-0000000000a9");

    private static string? RuleOf(IResultBase result) =>
        result.Errors.OfType<BusinessRuleError>().Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null).FirstOrDefault();

    [Fact]
    public async Task Suche_verlangt_Kunde_Auftrags_Nr_oder_Bereich()
    {
        var store = new FakeCorrectionReadStore();
        var handler = new SearchCorrectionGoodsHandler(store, Names(null), Users.Viewer());

        var result = await handler.Handle(new SearchCorrectionGoods(null, Guid.NewGuid(), Guid.Empty, 0, 1, 50), default);

        RuleOf(result).Should().Be(SearchCorrectionGoodsHandler.CriterionRequiredRule);
        store.LastFilter.Should().BeNull();
    }

    [Fact]
    public async Task Suche_gibt_Bereich_Sparte_Kunde_und_Auftrags_Nr_weiter_F_KL_16()
    {
        var store = new FakeCorrectionReadStore();
        var good = StorageSamples.StoredGood(quantity: 4m);
        store.Goods.Add(good);
        var department = Guid.NewGuid();
        var branch = Guid.NewGuid();
        var handler = new SearchCorrectionGoodsHandler(store, Names(null), Users.Viewer());

        var result = await handler.Handle(new SearchCorrectionGoods(department, branch, StorageSamples.CustomerId, 30000001, 0, 999), default);

        result.IsSuccess.Should().BeTrue();
        store.LastFilter.Should().Be(new CorrectionGoodsFilter(department, branch, StorageSamples.CustomerId, 30000001));
        store.LastPage.Should().Be((1, GoodsCorrectionLimits.MaxPageSize));
        result.Value.Items.Should().ContainSingle().Which.Should().Be(new CorrectionGoodRowDto(good.Id.Value, 12, "Sofa", 4m));
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    [InlineData(false, false, false)]
    public async Task Suche_eines_Nicht_Administrators_gilt_immer_im_eigenen_Bereich_A_KL_12(bool withCustomer, bool withOrder, bool withForeignDepartment)
    {
        // Original: Bereich im Suchdialog auf den eigenen gesetzt und für Nicht-Administratoren gesperrt
        // (CustomerGoodsCorrBooking.resolved.xml:5, :89, :141); nur die Prozedur wertete ihn nicht aus (F-KL-16).
        var store = new FakeCorrectionReadStore();
        var own = Guid.Parse("6b000000-0000-4000-8000-0000000000d1");
        var handler = new SearchCorrectionGoodsHandler(store, Names(own), Users.Viewer());
        var query = new SearchCorrectionGoods(
            withForeignDepartment ? Guid.NewGuid() : null,
            null,
            withCustomer ? StorageSamples.CustomerId : null,
            withOrder ? 30000001 : null,
            1,
            50);

        var result = await handler.Handle(query, default);

        result.IsSuccess.Should().BeTrue();
        store.LastFilter.Should().Be(new CorrectionGoodsFilter(own, null, query.CustomerId, query.OrderNumber));
    }

    [Fact]
    public async Task Suche_eines_Administrators_waehlt_den_Bereich_frei()
    {
        var store = new FakeCorrectionReadStore();
        var foreign = Guid.NewGuid();
        var administrator = GoodsTestKit.User(CustomerStoragePermissions.CorrectionsView, WarehousePermissions.Administrator);
        var handler = new SearchCorrectionGoodsHandler(store, Names(Guid.NewGuid()), administrator);

        var withDepartment = await handler.Handle(new SearchCorrectionGoods(foreign, null, null, null, 1, 50), default);
        withDepartment.IsSuccess.Should().BeTrue();
        store.LastFilter.Should().Be(new CorrectionGoodsFilter(foreign, null, null, null));

        var allDepartments = await handler.Handle(new SearchCorrectionGoods(null, null, StorageSamples.CustomerId, null, 1, 50), default);
        allDepartments.IsSuccess.Should().BeTrue();
        store.LastFilter.Should().Be(new CorrectionGoodsFilter(null, null, StorageSamples.CustomerId, null));
    }

    [Fact]
    public async Task Suche_eines_Benutzers_ohne_bekannten_Bereich_wirkt_wie_bisher()
    {
        var store = new FakeCorrectionReadStore();
        var department = Guid.NewGuid();
        var handler = new SearchCorrectionGoodsHandler(store, Names(null), Users.Viewer());

        var result = await handler.Handle(new SearchCorrectionGoods(department, null, null, null, 1, 50), default);

        result.IsSuccess.Should().BeTrue();
        store.LastFilter.Should().Be(new CorrectionGoodsFilter(department, null, null, null));
    }

    [Fact]
    public async Task Suche_zeigt_den_Saldo_nur_fuer_Gueter_an_Lager()
    {
        var store = new FakeCorrectionReadStore();
        store.Goods.Add(StorageSamples.NewGood(quantity: 3m));
        var handler = new SearchCorrectionGoodsHandler(store, Names(null), Users.Viewer());

        var result = await handler.Handle(new SearchCorrectionGoods(null, null, StorageSamples.CustomerId, null, 1, 50), default);

        result.Value.Items.Single().Balance.Should().Be(0m);
    }

    [Fact]
    public async Task Suche_ohne_Recht_ist_verboten()
    {
        var handler = new SearchCorrectionGoodsHandler(new FakeCorrectionReadStore(), Names(null), GoodsTestKit.User(CustomerStoragePermissions.GoodsView));

        var result = await handler.Handle(new SearchCorrectionGoods(null, null, StorageSamples.CustomerId, null, 1, 50), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Laden_summiert_je_Auftrag_und_Artikel_und_zeigt_das_Journal_neueste_zuerst_R_KL_41()
    {
        var store = new FakeCorrectionReadStore();
        var first = StorageSamples.StoredGood(quantity: 4m);
        var second = StorageSamples.NewGood(quantity: 2m, uniqueNumber: 1002, label: 13);
        second.Place(StorageSamples.LocationB, StorageSamples.OtherLine, StorageSamples.Day);
        store.Goods.AddRange([second, first]);
        store.Lines.Add(new CorrectionLine(StorageSamples.Line, StorageSamples.OrderId, ItemSofa, 30000001, StorageSamples.Day, 4711, 10m, 3m));
        store.Lines.Add(new CorrectionLine(StorageSamples.OtherLine, StorageSamples.OrderId, ItemSofa, 30000001, StorageSamples.Day, null, 5m, 0m));
        var older = Entry(first, StorageSamples.Now.AddDays(-2));
        var newer = Entry(first, StorageSamples.Now);
        var ofSecond = Entry(second, StorageSamples.Now.AddDays(-1));
        store.Journal.AddRange([older, ofSecond, newer]);
        var items = Substitute.For<IWarehouseItemCatalog>();
        items.IsAvailable.Returns(true);
        items.GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Is("de"), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<WarehouseItem>>([new WarehouseItem(ItemSofa, "LM-1", "Lagermiete m3", 3, true, null, null, false, false, false, true)]));
        var kit = new GoodsTestKit();
        var handler = new LoadGoodsCorrectionHandler(store, kit.Locations, items, Users.Viewer());

        var result = await handler.Handle(new LoadGoodsCorrection([second.Id.Value, first.Id.Value]), default);

        result.IsSuccess.Should().BeTrue();
        var group = result.Value.RentGroups.Should().ContainSingle().Subject;
        group.Should().Be(new CorrectionRentGroupDto(StorageSamples.OrderId, 4711, 30000001, StorageSamples.Day, "LM-1 Lagermiete m3", 15m, 3m, 12m));
        result.Value.Goods.Select(good => good.Id).Should().Equal(first.Id.Value, second.Id.Value);
        result.Value.Journal.Select(row => row.Id).Should().Equal(newer.Id.Value, older.Id.Value, ofSecond.Id.Value);
        result.Value.Journal[0].ToPath.Should().Be("Zürich/EG/F01");
    }

    [Fact]
    public async Task Laden_eines_fehlenden_Guts_meldet_nicht_gefunden()
    {
        var kit = new GoodsTestKit();
        var handler = new LoadGoodsCorrectionHandler(new FakeCorrectionReadStore(), kit.Locations, Substitute.For<IWarehouseItemCatalog>(), Users.Viewer());

        var result = await handler.Handle(new LoadGoodsCorrection([Guid.NewGuid()]), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public void Laden_hoechstens_200_verschiedene_Gueter()
    {
        var validator = new LoadGoodsCorrectionValidator();
        var id = Guid.NewGuid();

        validator.Validate(new LoadGoodsCorrection([.. Enumerable.Range(0, 201).Select(_ => Guid.NewGuid())])).IsValid.Should().BeFalse();
        validator.Validate(new LoadGoodsCorrection([id, id])).IsValid.Should().BeFalse();
        validator.Validate(new LoadGoodsCorrection([id])).IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Speichern_aendert_nur_Valuta_und_Text_geaenderter_Zeilen_F_KL_17()
    {
        var journal = new FakeJournalRepository();
        var good = StorageSamples.NewGood(quantity: 4m);
        var changed = Entry(good, StorageSamples.Now);
        var unchanged = Entry(good, StorageSamples.Now.AddDays(-1));
        journal.Items.AddRange([changed, unchanged]);
        var quantityBefore = changed.Quantity;
        var handler = new CorrectGoodsJournalHandler(journal, Users.Editor());

        var result = await handler.Handle(
            new CorrectGoodsJournal(
            [
                new GoodsJournalCorrection(changed.Id.Value, 0, new DateOnly(2026, 11, 1), "Einlagerung korrigiert"),
                new GoodsJournalCorrection(unchanged.Id.Value, 0, unchanged.ValueDate, unchanged.Text),
            ]),
            default);

        result.IsSuccess.Should().BeTrue();
        changed.ValueDate.Should().Be(new DateOnly(2026, 11, 1));
        changed.Text.Should().Be("Einlagerung korrigiert");
        changed.Quantity.Should().Be(quantityBefore);
        changed.FromLocationId.Should().BeNull();
        changed.ToLocationId.Should().Be(StorageSamples.LocationA);
        journal.Updated.Should().Equal(changed);
        good.Quantity.Should().Be(4m);
    }

    [Fact]
    public async Task Speichern_mit_veralteter_Versionsmarke_aendert_nichts()
    {
        var journal = new FakeJournalRepository();
        var entry = Entry(StorageSamples.NewGood(), StorageSamples.Now);
        journal.Items.Add(entry);
        var handler = new CorrectGoodsJournalHandler(journal, Users.Editor());

        var result = await handler.Handle(new CorrectGoodsJournal([new GoodsJournalCorrection(entry.Id.Value, 9, StorageSamples.Day, "neu")]), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        entry.Text.Should().Be("Einlagerung: Sofa");
    }

    [Fact]
    public async Task Speichern_ohne_Valuta_scheitert_mit_Regel()
    {
        var journal = new FakeJournalRepository();
        var entry = Entry(StorageSamples.NewGood(), StorageSamples.Now);
        journal.Items.Add(entry);
        var handler = new CorrectGoodsJournalHandler(journal, Users.Editor());

        var result = await handler.Handle(new CorrectGoodsJournal([new GoodsJournalCorrection(entry.Id.Value, 0, default, "neu")]), default);

        RuleOf(result).Should().Be(CustomerStorageRuleNames.CorrectionValueDateRequired);
    }

    [Fact]
    public async Task Speichern_einer_fehlenden_Zeile_und_ohne_Recht()
    {
        var journal = new FakeJournalRepository();

        var missing = await new CorrectGoodsJournalHandler(journal, Users.Editor())
            .Handle(new CorrectGoodsJournal([new GoodsJournalCorrection(Guid.NewGuid(), 0, StorageSamples.Day, "x")]), default);
        var forbidden = await new CorrectGoodsJournalHandler(journal, Users.Viewer())
            .Handle(new CorrectGoodsJournal([new GoodsJournalCorrection(Guid.NewGuid(), 0, StorageSamples.Day, "x")]), default);

        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    /// <summary>Kundenstamm und Benutzer: der Benutzer gehört zum Bereich (<c>null</c> = unbekannt).</summary>
    private static IWarehouseNames Names(Guid? userDepartment)
    {
        var names = Substitute.For<IWarehouseNames>();
        names.IsAvailable.Returns(true);
        names.GetUserDepartmentIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(userDepartment));
        return names;
    }

    /// <summary>Einlagerung an Ort A als Journalzeile des Guts zum Zeitpunkt.</summary>
    private static GoodsJournalEntry Entry(CustomerGood good, DateTimeOffset movedAt) =>
        GoodsJournalEntry.Record(
            good,
            StorageSamples.OrderId,
            new GoodsMovementResult(GoodsMovement.StoreIn, 1m, null, StorageSamples.LocationA, false),
            "Einlagerung: Sofa",
            StorageSamples.Day,
            movedAt,
            StorageSamples.UserId);

    private static class Users
    {
        public static ICurrentUser Viewer() => GoodsTestKit.User(CustomerStoragePermissions.CorrectionsView);

        public static ICurrentUser Editor() =>
            GoodsTestKit.User(CustomerStoragePermissions.CorrectionsView, CustomerStoragePermissions.CorrectionsEdit);
    }
}

/// <summary>Lesesicht der Korrektur im Speicher.</summary>
internal sealed class FakeCorrectionReadStore : ICorrectionReadStore
{
    public List<CustomerGood> Goods { get; } = [];

    public List<CorrectionLine> Lines { get; } = [];

    public List<GoodsJournalEntry> Journal { get; } = [];

    public CorrectionGoodsFilter? LastFilter { get; private set; }

    public (int Page, int PageSize)? LastPage { get; private set; }

    public Task<CorrectionGoodsPage> SearchAsync(CorrectionGoodsFilter filter, int page, int pageSize, CancellationToken ct = default)
    {
        LastFilter = filter;
        LastPage = (page, pageSize);
        return Task.FromResult(new CorrectionGoodsPage([.. Goods], Goods.Count));
    }

    public Task<IReadOnlyList<CustomerGood>> ListGoodsAsync(IReadOnlyCollection<CustomerGoodId> ids, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<CustomerGood>>([.. Goods.Where(good => ids.Contains(good.Id))]);

    public Task<IReadOnlyList<CorrectionLine>> ListLinesAsync(IReadOnlyCollection<RentAccountLineId> lineIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<CorrectionLine>>([.. Lines.Where(line => lineIds.Contains(line.Id))]);

    public Task<IReadOnlyList<GoodsJournalEntry>> ListJournalAsync(IReadOnlyCollection<CustomerGoodId> goodIds, int maxRows, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<GoodsJournalEntry>>([.. Journal.Where(entry => goodIds.Contains(entry.GoodId)).Take(maxRows)]);
}
