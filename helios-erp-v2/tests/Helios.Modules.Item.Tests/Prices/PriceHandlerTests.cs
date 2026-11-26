using FluentAssertions;
using Helios.Modules.Item.Application.Prices;
using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Domain.Prices;
using Helios.Modules.Item.Tests.Items;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Item.Tests.Prices;

public sealed class PriceHandlerTests
{
    private static readonly DateOnly Jan1 = new(2026, 1, 1);
    private static readonly DateOnly Dec31 = new(2026, 12, 31);
    private static readonly DateOnly Mid = new(2026, 6, 15);

    private readonly ItemTestGroups _groups = new();
    private readonly InMemoryItemRepository _items;
    private readonly InMemoryPriceListRepository _lists = new();
    private readonly InMemoryPriceListPeriodRepository _periods = new();
    private readonly InMemoryItemPriceRepository _prices;

    public PriceHandlerTests()
    {
        _items = new InMemoryItemRepository(_groups);
        _prices = new InMemoryItemPriceRepository(_items);
    }

    // ----- Hilfen ----------------------------------------------------------------------------

    private async Task<PriceList> SeedListAsync(string name, Guid? departmentId = null, int? legacyId = null)
    {
        var list = PriceList.Create(PriceListId.New(), name, departmentId, legacyId);
        await _lists.AddAsync(list);
        return list;
    }

    private async Task<PriceListPeriod> SeedPeriodAsync(PriceList list, DateOnly? from = null, DateOnly? to = null, string? name = null)
    {
        var period = PriceListPeriod.Create(PriceListPeriodId.New(), list.Id, name, from ?? Jan1, to ?? Dec31);
        await _periods.AddAsync(period);
        return period;
    }

    private async Task<ItemDefinition> SeedItemAsync(
        string number,
        string name,
        bool isActive = true,
        ItemGroup? group = null,
        bool isFlatPrice = false)
    {
        var item = ItemDefinition.Create(
            ItemId.New(),
            new ItemValues
            {
                Name = name,
                Number = number,
                IsActive = isActive,
                GroupId = group?.Id,
                IsFlatPrice = isFlatPrice,
                IsDiscountAllowed = true,
            });
        await _items.AddAsync(item);
        return item;
    }

    private async Task<ItemPrice> SeedPriceAsync(PriceListPeriod period, ItemDefinition item, decimal amount)
    {
        var price = ItemPrice.Create(ItemPriceId.New(), period.Id, item.Id, amount);
        await _prices.AddAsync(price);
        return price;
    }

    private static string RuleOf(FluentResults.IResultBase result) =>
        (string)result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey];

    private FindItemPriceHandler FindHandler(PriceTestUser? user = null) =>
        new(_items, _lists, _periods, _prices, user ?? PriceTestUser.WithoutRights());

    // ----- Preislisten -----------------------------------------------------------------------

    [Fact]
    public async Task CreatePriceList_legt_die_Liste_an()
    {
        var department = Guid.NewGuid();
        var handler = new CreatePriceListHandler(_lists, PriceTestUser.Editor());

        var result = await handler.Handle(new CreatePriceList(new PriceListData(" Standard ", department)), default);

        result.IsSuccess.Should().BeTrue();
        var created = _lists.All.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.Name.Should().Be("Standard");
        created.DepartmentId.Should().Be(department);
        created.LegacyId.Should().BeNull();
    }

    [Fact]
    public async Task CreatePriceList_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var handler = new CreatePriceListHandler(_lists, PriceTestUser.Reader());

        var result = await handler.Handle(new CreatePriceList(new PriceListData("Standard", null)), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _lists.All.Should().BeEmpty();
    }

    [Fact]
    public async Task CreatePriceList_gibt_Regelverletzung_der_Domaene_als_Fehler_zurueck()
    {
        var handler = new CreatePriceListHandler(_lists, PriceTestUser.Editor());

        var result = await handler.Handle(
            new CreatePriceList(new PriceListData(new string('x', PriceList.NameMaxLength + 1), null)), default);

        RuleOf(result).Should().Be("item.price_list.name_too_long");
    }

    [Fact]
    public async Task UpdatePriceList_aendert_Bezeichnung_und_Bereich()
    {
        var list = await SeedListAsync("Alt");
        var department = Guid.NewGuid();
        var handler = new UpdatePriceListHandler(_lists, PriceTestUser.Editor());

        var result = await handler.Handle(new UpdatePriceList(list.Id.Value, list.Version, new PriceListData("Neu", department)), default);

        result.IsSuccess.Should().BeTrue();
        list.Name.Should().Be("Neu");
        list.DepartmentId.Should().Be(department);
        _lists.Updates.Should().Be(1);
    }

    [Fact]
    public async Task UpdatePriceList_mit_veralteter_Version_ist_ein_Konflikt()
    {
        var list = await SeedListAsync("Alt");
        var handler = new UpdatePriceListHandler(_lists, PriceTestUser.Editor());

        var result = await handler.Handle(new UpdatePriceList(list.Id.Value, list.Version + 1, new PriceListData("Neu", null)), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        list.Name.Should().Be("Alt");
    }

    [Fact]
    public async Task UpdatePriceList_ohne_Recht_oder_ohne_Liste_scheitert()
    {
        var list = await SeedListAsync("Alt");

        var forbidden = await new UpdatePriceListHandler(_lists, PriceTestUser.Reader())
            .Handle(new UpdatePriceList(list.Id.Value, list.Version, new PriceListData("Neu", null)), default);
        var missing = await new UpdatePriceListHandler(_lists, PriceTestUser.Editor())
            .Handle(new UpdatePriceList(Guid.NewGuid(), 0, new PriceListData("Neu", null)), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task DeletePriceList_loescht_die_Liste_und_ihre_Perioden()
    {
        var list = await SeedListAsync("Standard");
        var other = await SeedListAsync("Andere");
        var period1 = await SeedPeriodAsync(list, Jan1, new DateOnly(2026, 6, 30));
        var period2 = await SeedPeriodAsync(list, new DateOnly(2026, 7, 1), Dec31);
        var foreign = await SeedPeriodAsync(other);
        var handler = new DeletePriceListHandler(_lists, _periods, PriceTestUser.Editor());

        var result = await handler.Handle(new DeletePriceList(list.Id.Value, list.Version), default);

        result.IsSuccess.Should().BeTrue();
        _lists.Removed.Should().ContainSingle().Which.Should().BeSameAs(list);
        _periods.Removed.Should().HaveCount(2).And.Contain(period1).And.Contain(period2);
        _periods.All.Should().ContainSingle().Which.Should().BeSameAs(foreign);
    }

    [Fact]
    public async Task DeletePriceList_braucht_das_Loeschrecht_und_die_aktuelle_Version()
    {
        var list = await SeedListAsync("Standard");

        var forbidden = await new DeletePriceListHandler(_lists, _periods, new PriceTestUser(ItemPricePermissions.View, ItemPricePermissions.Edit))
            .Handle(new DeletePriceList(list.Id.Value, list.Version), default);
        var conflict = await new DeletePriceListHandler(_lists, _periods, PriceTestUser.Editor())
            .Handle(new DeletePriceList(list.Id.Value, list.Version + 1), default);
        var missing = await new DeletePriceListHandler(_lists, _periods, PriceTestUser.Editor())
            .Handle(new DeletePriceList(Guid.NewGuid(), 0), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        conflict.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _lists.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task ListPriceLists_liefert_Listen_nach_Bezeichnung_mit_Perioden_nach_Von_Datum()
    {
        var zebra = await SeedListAsync("Zebra");
        var alpha = await SeedListAsync("alpha", legacyId: 83);
        var later = await SeedPeriodAsync(alpha, new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31), "2027");
        var earlier = await SeedPeriodAsync(alpha, Jan1, Dec31, "2026");
        await SeedPeriodAsync(zebra);
        var handler = new ListPriceListsHandler(_lists, _periods, PriceTestUser.Reader());

        var result = await handler.Handle(new ListPriceLists(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(list => list.Name).Should().Equal("alpha", "Zebra");
        result.Value[0].LegacyId.Should().Be(83);
        result.Value[0].Periods.Select(period => period.Id).Should().Equal(earlier.Id.Value, later.Id.Value);
        result.Value[0].Periods[0].Name.Should().Be("2026");
        result.Value[0].Periods[0].PriceListId.Should().Be(alpha.Id.Value);
        result.Value[1].Periods.Should().ContainSingle();
    }

    [Fact]
    public async Task ListPriceLists_und_GetPriceList_brauchen_das_Leserecht()
    {
        var list = await SeedListAsync("Standard");

        var listed = await new ListPriceListsHandler(_lists, _periods, PriceTestUser.WithoutRights()).Handle(new ListPriceLists(), default);
        var single = await new GetPriceListHandler(_lists, _periods, PriceTestUser.WithoutRights()).Handle(new GetPriceList(list.Id.Value), default);

        listed.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        single.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task GetPriceList_liefert_die_Liste_mit_ihren_Perioden_oder_NotFound()
    {
        var list = await SeedListAsync("Standard");
        var period = await SeedPeriodAsync(list);
        await SeedPeriodAsync(await SeedListAsync("Andere"));
        var handler = new GetPriceListHandler(_lists, _periods, PriceTestUser.Reader());

        var found = await handler.Handle(new GetPriceList(list.Id.Value), default);
        var missing = await handler.Handle(new GetPriceList(Guid.NewGuid()), default);

        found.Value.Name.Should().Be("Standard");
        found.Value.Periods.Should().ContainSingle().Which.Id.Should().Be(period.Id.Value);
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ----- Perioden --------------------------------------------------------------------------

    [Fact]
    public async Task CreatePriceListPeriod_legt_die_Periode_an()
    {
        var list = await SeedListAsync("Standard");
        var handler = new CreatePriceListPeriodHandler(_lists, _periods, PriceTestUser.Editor());

        var result = await handler.Handle(new CreatePriceListPeriod(list.Id.Value, new PriceListPeriodData("2026", Jan1, Dec31)), default);

        result.IsSuccess.Should().BeTrue();
        var created = _periods.All.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.PriceListId.Should().Be(list.Id);
        created.Name.Should().Be("2026");
        created.ValidFrom.Should().Be(Jan1);
        created.ValidTo.Should().Be(Dec31);
    }

    [Fact]
    public async Task CreatePriceListPeriod_lehnt_Ueberschneidung_in_derselben_Liste_ab()
    {
        var list = await SeedListAsync("Standard");
        var other = await SeedListAsync("Andere");
        await SeedPeriodAsync(list);
        var handler = new CreatePriceListPeriodHandler(_lists, _periods, PriceTestUser.Editor());

        var overlapping = await handler.Handle(
            new CreatePriceListPeriod(list.Id.Value, new PriceListPeriodData(null, Dec31, new DateOnly(2027, 12, 31))), default);
        var following = await handler.Handle(
            new CreatePriceListPeriod(list.Id.Value, new PriceListPeriodData(null, new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31))), default);
        var inOtherList = await handler.Handle(
            new CreatePriceListPeriod(other.Id.Value, new PriceListPeriodData(null, Jan1, Dec31)), default);

        RuleOf(overlapping).Should().Be("item.price_period.overlap");
        following.IsSuccess.Should().BeTrue();
        inOtherList.IsSuccess.Should().BeTrue();
        _periods.All.Should().HaveCount(3);
    }

    [Fact]
    public async Task CreatePriceListPeriod_scheitert_ohne_Recht_ohne_Liste_und_bei_ungueltiger_Gueltigkeit()
    {
        var list = await SeedListAsync("Standard");
        var data = new PriceListPeriodData(null, Jan1, Dec31);

        var forbidden = await new CreatePriceListPeriodHandler(_lists, _periods, PriceTestUser.Reader())
            .Handle(new CreatePriceListPeriod(list.Id.Value, data), default);
        var missing = await new CreatePriceListPeriodHandler(_lists, _periods, PriceTestUser.Editor())
            .Handle(new CreatePriceListPeriod(Guid.NewGuid(), data), default);
        var backwards = await new CreatePriceListPeriodHandler(_lists, _periods, PriceTestUser.Editor())
            .Handle(new CreatePriceListPeriod(list.Id.Value, new PriceListPeriodData(null, Dec31, Jan1)), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        RuleOf(backwards).Should().Be("item.price_period.validity_invalid");
        _periods.All.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdatePriceListPeriod_aendert_die_Periode_und_prueft_die_Ueberschneidung_ohne_sich_selbst()
    {
        var list = await SeedListAsync("Standard");
        var first = await SeedPeriodAsync(list, Jan1, new DateOnly(2026, 6, 30));
        var second = await SeedPeriodAsync(list, new DateOnly(2026, 7, 1), Dec31);
        var handler = new UpdatePriceListPeriodHandler(_periods, PriceTestUser.Editor());

        var shortened = await handler.Handle(
            new UpdatePriceListPeriod(first.Id.Value, first.Version, new PriceListPeriodData("H1", Jan1, new DateOnly(2026, 5, 31))), default);
        var overlapping = await handler.Handle(
            new UpdatePriceListPeriod(second.Id.Value, second.Version, new PriceListPeriodData("H2", new DateOnly(2026, 5, 31), Dec31)), default);

        shortened.IsSuccess.Should().BeTrue();
        first.Name.Should().Be("H1");
        first.ValidTo.Should().Be(new DateOnly(2026, 5, 31));
        RuleOf(overlapping).Should().Be("item.price_period.overlap");
        second.ValidFrom.Should().Be(new DateOnly(2026, 7, 1));
        second.Name.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdatePriceListPeriod_laesst_uebernommene_Ueberschneidung_bei_unveraendertem_Zeitraum_speichern()
    {
        var list = await SeedListAsync("Standard");
        var first = await SeedPeriodAsync(list);
        await SeedPeriodAsync(list);
        var handler = new UpdatePriceListPeriodHandler(_periods, PriceTestUser.Editor());

        var result = await handler.Handle(
            new UpdatePriceListPeriod(first.Id.Value, first.Version, new PriceListPeriodData("umbenannt", Jan1, Dec31)), default);

        result.IsSuccess.Should().BeTrue();
        first.Name.Should().Be("umbenannt");
    }

    [Fact]
    public async Task UpdatePriceListPeriod_scheitert_bei_Konflikt_ohne_Recht_und_ohne_Periode()
    {
        var period = await SeedPeriodAsync(await SeedListAsync("Standard"));
        var data = new PriceListPeriodData("x", Jan1, Dec31);

        var conflict = await new UpdatePriceListPeriodHandler(_periods, PriceTestUser.Editor())
            .Handle(new UpdatePriceListPeriod(period.Id.Value, period.Version + 1, data), default);
        var forbidden = await new UpdatePriceListPeriodHandler(_periods, PriceTestUser.Reader())
            .Handle(new UpdatePriceListPeriod(period.Id.Value, period.Version, data), default);
        var missing = await new UpdatePriceListPeriodHandler(_periods, PriceTestUser.Editor())
            .Handle(new UpdatePriceListPeriod(Guid.NewGuid(), 0, data), default);

        conflict.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        period.Name.Should().BeEmpty();
    }

    [Fact]
    public async Task DeletePriceListPeriod_loescht_die_Periode_und_laesst_die_Preise_stehen()
    {
        var period = await SeedPeriodAsync(await SeedListAsync("Standard"));
        var price = await SeedPriceAsync(period, await SeedItemAsync("1000", "Karton"), 5m);
        var handler = new DeletePriceListPeriodHandler(_periods, PriceTestUser.Editor());

        var result = await handler.Handle(new DeletePriceListPeriod(period.Id.Value, period.Version), default);

        result.IsSuccess.Should().BeTrue();
        _periods.Removed.Should().ContainSingle().Which.Should().BeSameAs(period);
        _prices.All.Should().ContainSingle().Which.Should().BeSameAs(price);
    }

    [Fact]
    public async Task DeletePriceListPeriod_braucht_das_Loeschrecht_und_die_aktuelle_Version()
    {
        var period = await SeedPeriodAsync(await SeedListAsync("Standard"));

        var forbidden = await new DeletePriceListPeriodHandler(_periods, PriceTestUser.Reader())
            .Handle(new DeletePriceListPeriod(period.Id.Value, period.Version), default);
        var conflict = await new DeletePriceListPeriodHandler(_periods, PriceTestUser.Editor())
            .Handle(new DeletePriceListPeriod(period.Id.Value, period.Version + 1), default);
        var missing = await new DeletePriceListPeriodHandler(_periods, PriceTestUser.Editor())
            .Handle(new DeletePriceListPeriod(Guid.NewGuid(), 0), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        conflict.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _periods.Removed.Should().BeEmpty();
    }

    // ----- Preise ----------------------------------------------------------------------------

    private CreateItemPriceHandler CreatePriceHandler(PriceTestUser user) => new(_prices, _periods, _items, user);

    [Fact]
    public async Task CreateItemPrice_legt_den_Preis_an()
    {
        var period = await SeedPeriodAsync(await SeedListAsync("Standard"));
        var item = await SeedItemAsync("1000", "Karton");

        var result = await CreatePriceHandler(PriceTestUser.Editor())
            .Handle(new CreateItemPrice(period.Id.Value, item.Id.Value, 4.5m), default);

        result.IsSuccess.Should().BeTrue();
        var created = _prices.All.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.PeriodId.Should().Be(period.Id);
        created.ItemId.Should().Be(item.Id);
        created.Price.Should().Be(4.5m);
    }

    [Fact]
    public async Task CreateItemPrice_lehnt_unbekannte_Periode_unbekannten_Artikel_und_Doppel_ab()
    {
        var list = await SeedListAsync("Standard");
        var period = await SeedPeriodAsync(list, Jan1, new DateOnly(2026, 6, 30));
        var otherPeriod = await SeedPeriodAsync(list, new DateOnly(2026, 7, 1), Dec31);
        var item = await SeedItemAsync("1000", "Karton");
        await SeedPriceAsync(period, item, 4m);
        var handler = CreatePriceHandler(PriceTestUser.Editor());

        var noPeriod = await handler.Handle(new CreateItemPrice(Guid.NewGuid(), item.Id.Value, 1m), default);
        var noItem = await handler.Handle(new CreateItemPrice(period.Id.Value, Guid.NewGuid(), 1m), default);
        var duplicate = await handler.Handle(new CreateItemPrice(period.Id.Value, item.Id.Value, 1m), default);
        var inOtherPeriod = await handler.Handle(new CreateItemPrice(otherPeriod.Id.Value, item.Id.Value, 1m), default);

        RuleOf(noPeriod).Should().Be("item.price.period_not_found");
        RuleOf(noItem).Should().Be("item.price.item_not_found");
        RuleOf(duplicate).Should().Be("item.price.duplicate");
        inOtherPeriod.IsSuccess.Should().BeTrue();
        _prices.All.Should().HaveCount(2);
    }

    [Fact]
    public async Task CreateItemPrice_ohne_Recht_und_mit_ungueltigem_Preis_scheitert()
    {
        var period = await SeedPeriodAsync(await SeedListAsync("Standard"));
        var item = await SeedItemAsync("1000", "Karton");

        var forbidden = await CreatePriceHandler(PriceTestUser.Reader())
            .Handle(new CreateItemPrice(period.Id.Value, item.Id.Value, 1m), default);
        var imprecise = await CreatePriceHandler(PriceTestUser.Editor())
            .Handle(new CreateItemPrice(period.Id.Value, item.Id.Value, 1.005m), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        RuleOf(imprecise).Should().Be("item.price.precision");
        _prices.All.Should().BeEmpty();
    }

    [Fact]
    public async Task AddItemPrices_nimmt_neue_Artikel_auf_und_uebergeht_vorhandene_und_doppelte()
    {
        var period = await SeedPeriodAsync(await SeedListAsync("Standard"));
        var known = await SeedItemAsync("1000", "Karton");
        var new1 = await SeedItemAsync("1001", "Kiste");
        var new2 = await SeedItemAsync("1002", "Decke");
        var existing = await SeedPriceAsync(period, known, 9m);
        var handler = new AddItemPricesHandler(_prices, _periods, _items, PriceTestUser.Editor());

        var result = await handler.Handle(
            new AddItemPrices(period.Id.Value, [known.Id.Value, new1.Id.Value, new2.Id.Value, new1.Id.Value, Guid.Empty], 0m), default);

        result.Value.Should().Be(2);
        _prices.All.Should().HaveCount(3);
        existing.Price.Should().Be(9m);
        _prices.All.Where(price => price != existing).Select(price => price.ItemId).Should().HaveCount(2).And.Contain(new1.Id).And.Contain(new2.Id);
        _prices.All.Where(price => price != existing).Should().OnlyContain(price => price.Price == 0m && price.PeriodId == period.Id);
    }

    [Fact]
    public async Task AddItemPrices_mit_unbekanntem_Artikel_oder_unbekannter_Periode_legt_nichts_an()
    {
        var period = await SeedPeriodAsync(await SeedListAsync("Standard"));
        var item = await SeedItemAsync("1000", "Karton");
        var handler = new AddItemPricesHandler(_prices, _periods, _items, PriceTestUser.Editor());

        var unknownItem = await handler.Handle(new AddItemPrices(period.Id.Value, [item.Id.Value, Guid.NewGuid()], 1m), default);
        var unknownPeriod = await handler.Handle(new AddItemPrices(Guid.NewGuid(), [item.Id.Value], 1m), default);
        var forbidden = await new AddItemPricesHandler(_prices, _periods, _items, PriceTestUser.Reader())
            .Handle(new AddItemPrices(period.Id.Value, [item.Id.Value], 1m), default);

        RuleOf(unknownItem).Should().Be("item.price.item_not_found");
        RuleOf(unknownPeriod).Should().Be("item.price.period_not_found");
        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _prices.All.Should().BeEmpty();
    }

    [Fact]
    public async Task CopyItemPrices_kopiert_Preise_aktiver_Artikel_und_uebergeht_vorhandene()
    {
        var list = await SeedListAsync("Standard");
        var source = await SeedPeriodAsync(list, Jan1, Dec31);
        var target = await SeedPeriodAsync(list, new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31));
        var active = await SeedItemAsync("1000", "Karton");
        var inactive = await SeedItemAsync("1001", "Kiste", isActive: false);
        var present = await SeedItemAsync("1002", "Decke");
        await SeedPriceAsync(source, active, 4.5m);
        await SeedPriceAsync(source, inactive, 7m);
        await SeedPriceAsync(source, present, 3m);
        var kept = await SeedPriceAsync(target, present, 3.5m);
        var handler = new CopyItemPricesHandler(_prices, _periods, PriceTestUser.Editor());

        var first = await handler.Handle(new CopyItemPrices(source.Id.Value, target.Id.Value), default);
        var second = await handler.Handle(new CopyItemPrices(source.Id.Value, target.Id.Value), default);

        first.Value.Should().Be(1);
        second.Value.Should().Be(0, "ein zweites Kopieren legt nichts doppelt an");
        var inTarget = _prices.All.Where(price => price.PeriodId == target.Id).ToList();
        inTarget.Should().HaveCount(2);
        inTarget.Single(price => price.ItemId == active.Id).Price.Should().Be(4.5m);
        kept.Price.Should().Be(3.5m);
        inTarget.Should().NotContain(price => price.ItemId == inactive.Id);
    }

    [Fact]
    public async Task CopyItemPrices_scheitert_bei_gleicher_oder_unbekannter_Periode_und_ohne_Recht()
    {
        var period = await SeedPeriodAsync(await SeedListAsync("Standard"));
        var handler = new CopyItemPricesHandler(_prices, _periods, PriceTestUser.Editor());

        var same = await handler.Handle(new CopyItemPrices(period.Id.Value, period.Id.Value), default);
        var noSource = await handler.Handle(new CopyItemPrices(Guid.NewGuid(), period.Id.Value), default);
        var noTarget = await handler.Handle(new CopyItemPrices(period.Id.Value, Guid.NewGuid()), default);
        var forbidden = await new CopyItemPricesHandler(_prices, _periods, PriceTestUser.Reader())
            .Handle(new CopyItemPrices(period.Id.Value, Guid.NewGuid()), default);

        RuleOf(same).Should().Be("item.price.copy_same_period");
        noSource.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        noTarget.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task UpdateItemPrice_aendert_den_Preis()
    {
        var period = await SeedPeriodAsync(await SeedListAsync("Standard"));
        var price = await SeedPriceAsync(period, await SeedItemAsync("1000", "Karton"), 4m);
        var handler = new UpdateItemPriceHandler(_prices, PriceTestUser.Editor());

        var result = await handler.Handle(new UpdateItemPrice(price.Id.Value, price.Version, 4.75m), default);

        result.IsSuccess.Should().BeTrue();
        price.Price.Should().Be(4.75m);
        _prices.Updates.Should().Be(1);
    }

    [Fact]
    public async Task UpdateItemPrice_scheitert_bei_Konflikt_ohne_Recht_ohne_Preis_und_bei_ungueltigem_Betrag()
    {
        var period = await SeedPeriodAsync(await SeedListAsync("Standard"));
        var price = await SeedPriceAsync(period, await SeedItemAsync("1000", "Karton"), 4m);
        var handler = new UpdateItemPriceHandler(_prices, PriceTestUser.Editor());

        var conflict = await handler.Handle(new UpdateItemPrice(price.Id.Value, price.Version + 1, 5m), default);
        var missing = await handler.Handle(new UpdateItemPrice(Guid.NewGuid(), 0, 5m), default);
        var tooHigh = await handler.Handle(new UpdateItemPrice(price.Id.Value, price.Version, ItemPrice.PriceMax + 1m), default);
        var forbidden = await new UpdateItemPriceHandler(_prices, PriceTestUser.Reader())
            .Handle(new UpdateItemPrice(price.Id.Value, price.Version, 5m), default);

        conflict.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        RuleOf(tooHigh).Should().Be("item.price.out_of_range");
        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        price.Price.Should().Be(4m);
    }

    [Fact]
    public async Task DeleteItemPrice_loescht_den_Preis_nur_mit_Recht_und_aktueller_Version()
    {
        var period = await SeedPeriodAsync(await SeedListAsync("Standard"));
        var price = await SeedPriceAsync(period, await SeedItemAsync("1000", "Karton"), 4m);

        var forbidden = await new DeleteItemPriceHandler(_prices, new PriceTestUser(ItemPricePermissions.View, ItemPricePermissions.Edit))
            .Handle(new DeleteItemPrice(price.Id.Value, price.Version), default);
        var conflict = await new DeleteItemPriceHandler(_prices, PriceTestUser.Editor())
            .Handle(new DeleteItemPrice(price.Id.Value, price.Version + 1), default);
        var missing = await new DeleteItemPriceHandler(_prices, PriceTestUser.Editor())
            .Handle(new DeleteItemPrice(Guid.NewGuid(), 0), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        conflict.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _prices.Removed.Should().BeEmpty();

        var deleted = await new DeleteItemPriceHandler(_prices, PriceTestUser.Editor())
            .Handle(new DeleteItemPrice(price.Id.Value, price.Version), default);

        deleted.IsSuccess.Should().BeTrue();
        _prices.Removed.Should().ContainSingle().Which.Should().BeSameAs(price);
    }

    [Fact]
    public async Task ListItemPrices_liefert_die_Preise_der_Periode_seitenweise_mit_Artikelangaben()
    {
        var group = _groups.Add(1, "Verpackung");
        var list = await SeedListAsync("Standard");
        var period = await SeedPeriodAsync(list, Jan1, new DateOnly(2026, 6, 30));
        var otherPeriod = await SeedPeriodAsync(list, new DateOnly(2026, 7, 1), Dec31);
        var karton = await SeedItemAsync("1000", "Karton", group: group);
        var decke = await SeedItemAsync("2000", "Decke", isActive: false);
        var kiste = await SeedItemAsync("3000", "Kiste");
        await SeedPriceAsync(period, karton, 4.5m);
        await SeedPriceAsync(period, decke, 12m);
        await SeedPriceAsync(period, kiste, 20m);
        await SeedPriceAsync(otherPeriod, karton, 5m);
        var handler = new ListItemPricesHandler(_prices, _groups, PriceTestUser.Reader());

        var firstPage = await handler.Handle(new ListItemPrices(period.Id.Value, Page: 1, PageSize: 2), default);
        var secondPage = await handler.Handle(new ListItemPrices(period.Id.Value, Page: 2, PageSize: 2), default);

        firstPage.Value.TotalCount.Should().Be(3);
        firstPage.Value.Items.Select(row => row.ItemName).Should().Equal("Decke", "Karton");
        firstPage.Value.Items[0].ItemIsActive.Should().BeFalse();
        firstPage.Value.Items[0].GroupName.Should().BeEmpty();
        firstPage.Value.Items[1].ItemNumber.Should().Be("1000");
        firstPage.Value.Items[1].GroupId.Should().Be(group.Id.Value);
        firstPage.Value.Items[1].GroupName.Should().Be("Verpackung");
        firstPage.Value.Items[1].Price.Should().Be(4.5m);
        firstPage.Value.Items[1].PeriodId.Should().Be(period.Id.Value);
        secondPage.Value.Items.Select(row => row.ItemName).Should().Equal("Kiste");
        _prices.LastCriteria.Should().Be(new ItemPriceSearchCriteria(period.Id, null, 2, 2));
    }

    [Fact]
    public async Task ListItemPrices_sucht_in_Bezeichnung_und_Nummer_und_begrenzt_die_Seitengroesse()
    {
        var period = await SeedPeriodAsync(await SeedListAsync("Standard"));
        await SeedPriceAsync(period, await SeedItemAsync("1000", "Karton"), 4.5m);
        await SeedPriceAsync(period, await SeedItemAsync("2000", "Decke"), 12m);
        var handler = new ListItemPricesHandler(_prices, _groups, PriceTestUser.Reader());

        var byName = await handler.Handle(new ListItemPrices(period.Id.Value, "kart"), default);
        var byNumber = await handler.Handle(new ListItemPrices(period.Id.Value, "200", Page: 0, PageSize: 100_000), default);

        byName.Value.Items.Should().ContainSingle().Which.ItemName.Should().Be("Karton");
        byNumber.Value.Items.Should().ContainSingle().Which.ItemName.Should().Be("Decke");
        byNumber.Value.Page.Should().Be(1);
        _prices.LastCriteria!.Take.Should().Be(200);
        _prices.LastCriteria.Skip.Should().Be(0);
    }

    [Fact]
    public async Task ListItemPrices_und_GetItemPrice_brauchen_das_Leserecht()
    {
        var period = await SeedPeriodAsync(await SeedListAsync("Standard"));
        var price = await SeedPriceAsync(period, await SeedItemAsync("1000", "Karton"), 4.5m);

        var listed = await new ListItemPricesHandler(_prices, _groups, PriceTestUser.WithoutRights())
            .Handle(new ListItemPrices(period.Id.Value), default);
        var single = await new GetItemPriceHandler(_prices, _items, _groups, PriceTestUser.WithoutRights())
            .Handle(new GetItemPrice(price.Id.Value), default);

        listed.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        single.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task GetItemPrice_liefert_den_Preis_mit_Artikelangaben_oder_NotFound()
    {
        var group = _groups.Add(1, "Verpackung");
        var period = await SeedPeriodAsync(await SeedListAsync("Standard"));
        var item = await SeedItemAsync("1000", "Karton", group: group);
        var price = await SeedPriceAsync(period, item, 4.5m);
        var orphan = ItemPrice.Create(ItemPriceId.New(), period.Id, ItemId.New(), 1m);
        await _prices.AddAsync(orphan);
        var handler = new GetItemPriceHandler(_prices, _items, _groups, PriceTestUser.Reader());

        var found = await handler.Handle(new GetItemPrice(price.Id.Value), default);
        var withoutItem = await handler.Handle(new GetItemPrice(orphan.Id.Value), default);
        var missing = await handler.Handle(new GetItemPrice(Guid.NewGuid()), default);

        found.Value.ItemId.Should().Be(item.Id.Value);
        found.Value.ItemNumber.Should().Be("1000");
        found.Value.ItemName.Should().Be("Karton");
        found.Value.GroupName.Should().Be("Verpackung");
        found.Value.ItemIsActive.Should().BeTrue();
        found.Value.Price.Should().Be(4.5m);
        withoutItem.Value.ItemName.Should().BeEmpty();
        withoutItem.Value.ItemIsActive.Should().BeFalse();
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ----- Auswahl für andere Masken ---------------------------------------------------------

    [Fact]
    public async Task ListPriceListOptions_braucht_nur_eine_Anmeldung_und_filtert_nach_Bereich()
    {
        var department = Guid.NewGuid();
        await SeedListAsync("Zentral", legacyId: 1);
        await SeedListAsync("Bereich A", department);
        await SeedListAsync("Bereich B", Guid.NewGuid());

        var all = await new ListPriceListOptionsHandler(_lists, PriceTestUser.WithoutRights()).Handle(new ListPriceListOptions(), default);
        var forDepartment = await new ListPriceListOptionsHandler(_lists, PriceTestUser.WithoutRights())
            .Handle(new ListPriceListOptions(department), default);
        var anonymous = await new ListPriceListOptionsHandler(_lists, PriceTestUser.Anonymous()).Handle(new ListPriceListOptions(), default);

        all.Value.Select(option => option.Name).Should().Equal("Bereich A", "Bereich B", "Zentral");
        all.Value[2].LegacyId.Should().Be(1);
        forDepartment.Value.Select(option => option.Name).Should().Equal("Bereich A", "Zentral");
        forDepartment.Value[0].DepartmentId.Should().Be(department);
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    // ----- Preisabfrage ----------------------------------------------------------------------

    [Fact]
    public async Task FindItemPrice_braucht_nur_eine_Anmeldung()
    {
        var list = await SeedListAsync("Standard");
        var item = await SeedItemAsync("1000", "Karton");
        await SeedPriceAsync(await SeedPeriodAsync(list), item, 4.5m);
        var query = new FindItemPrice(item.Id.Value, Mid, PriceListId: list.Id.Value);

        var withoutRights = await FindHandler(PriceTestUser.WithoutRights()).Handle(query, default);
        var anonymous = await FindHandler(PriceTestUser.Anonymous()).Handle(query, default);

        withoutRights.IsSuccess.Should().BeTrue();
        withoutRights.Value.UnitPrice.Should().Be(4.5m);
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task FindItemPrice_liefert_Preis_Betraege_Herkunft_und_Schalter_des_Artikels()
    {
        var list = await SeedListAsync("Kunde Muster");
        var period = await SeedPeriodAsync(list);
        var item = await SeedItemAsync("1000", "Karton", isFlatPrice: true);
        await SeedPriceAsync(period, item, 100m);

        var result = await FindHandler().Handle(
            new FindItemPrice(item.Id.Value, Mid, Quantity: 3m, PriceListId: list.Id.Value, ExchangeRate: 0.95m), default);

        var quote = result.Value;
        quote.ItemId.Should().Be(item.Id.Value);
        quote.Date.Should().Be(Mid);
        quote.HasPrice.Should().BeTrue();
        quote.Source.Should().Be("priceList");
        quote.PriceListId.Should().Be(list.Id.Value);
        quote.PriceListName.Should().Be("Kunde Muster");
        quote.PeriodId.Should().Be(period.Id.Value);
        quote.ValidFrom.Should().Be(Jan1);
        quote.ValidTo.Should().Be(Dec31);
        quote.UnitPrice.Should().Be(100m);
        quote.UnitPriceForeign.Should().Be(105.26m);
        quote.ExchangeRate.Should().Be(0.95m);
        quote.Quantity.Should().Be(3m);
        quote.Amount.Should().Be(300m);
        quote.AmountForeign.Should().Be(315.78m);
        quote.IsFlatPrice.Should().BeTrue();
        quote.IsDiscountAllowed.Should().BeTrue();
        quote.IsOverwritable.Should().BeFalse();
    }

    [Fact]
    public async Task FindItemPrice_faellt_auf_die_Standardpreisliste_zurueck_auch_ueber_den_alten_Schluessel()
    {
        var customerList = await SeedListAsync("Kunde", legacyId: 90);
        var defaultList = await SeedListAsync("Standard", legacyId: 83);
        var item = await SeedItemAsync("1000", "Karton");
        await SeedPeriodAsync(customerList);
        await SeedPriceAsync(await SeedPeriodAsync(defaultList), item, 80m);

        var result = await FindHandler().Handle(
            new FindItemPrice(item.Id.Value, Mid, PriceListLegacyId: 90, FallbackPriceListLegacyId: 83), default);

        result.Value.Source.Should().Be("fallbackPriceList");
        result.Value.PriceListId.Should().Be(defaultList.Id.Value);
        result.Value.PriceListName.Should().Be("Standard");
        result.Value.UnitPrice.Should().Be(80m);
    }

    [Fact]
    public async Task FindItemPrice_ohne_Preis_liefert_null_und_keine_Herkunft()
    {
        var list = await SeedListAsync("Standard");
        var item = await SeedItemAsync("1000", "Karton");
        var other = await SeedItemAsync("2000", "Decke");
        await SeedPriceAsync(await SeedPeriodAsync(list), other, 12m);

        var result = await FindHandler().Handle(new FindItemPrice(item.Id.Value, Mid, PriceListId: list.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.HasPrice.Should().BeFalse();
        result.Value.Source.Should().Be("none");
        result.Value.PriceListId.Should().BeNull();
        result.Value.PriceListName.Should().BeEmpty();
        result.Value.UnitPrice.Should().Be(0m);
        result.Value.Amount.Should().Be(0m);
    }

    [Fact]
    public async Task FindItemPrice_beachtet_Preise_geloeschter_Perioden_nicht()
    {
        var list = await SeedListAsync("Standard");
        var item = await SeedItemAsync("1000", "Karton");
        var period = await SeedPeriodAsync(list);
        await SeedPriceAsync(period, item, 4.5m);
        _periods.Remove(period);

        var result = await FindHandler().Handle(new FindItemPrice(item.Id.Value, Mid, PriceListId: list.Id.Value), default);

        result.Value.HasPrice.Should().BeFalse();
    }

    [Fact]
    public async Task FindItemPrice_meldet_fehlenden_Artikel_fehlende_Preisliste_fehlenden_Stichtag_und_ungueltigen_Kurs()
    {
        var list = await SeedListAsync("Standard");
        var item = await SeedItemAsync("1000", "Karton");
        await SeedPriceAsync(await SeedPeriodAsync(list), item, 4.5m);
        var handler = FindHandler();

        var noItem = await handler.Handle(new FindItemPrice(Guid.NewGuid(), Mid, PriceListId: list.Id.Value), default);
        var noList = await handler.Handle(new FindItemPrice(item.Id.Value, Mid, PriceListId: Guid.NewGuid()), default);
        var noLegacyList = await handler.Handle(new FindItemPrice(item.Id.Value, Mid, PriceListLegacyId: 999), default);
        var noFallback = await handler.Handle(
            new FindItemPrice(item.Id.Value, Mid, PriceListId: list.Id.Value, FallbackPriceListId: Guid.NewGuid()), default);
        var noDate = await handler.Handle(new FindItemPrice(item.Id.Value, default, PriceListId: list.Id.Value), default);
        var badRate = await handler.Handle(new FindItemPrice(item.Id.Value, Mid, PriceListId: list.Id.Value, ExchangeRate: 0m), default);

        noItem.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        RuleOf(noList).Should().Be("item.price.price_list_not_found");
        RuleOf(noLegacyList).Should().Be("item.price.price_list_not_found");
        RuleOf(noFallback).Should().Be("item.price.price_list_not_found");
        RuleOf(noDate).Should().Be("item.price.date_required");
        RuleOf(badRate).Should().Be("item.price.exchange_rate_invalid");
    }

    [Fact]
    public async Task FindItemPrice_kann_fuer_die_Standardpreisliste_ein_anderes_Datum_nehmen()
    {
        var defaultList = await SeedListAsync("Standard");
        var item = await SeedItemAsync("1000", "Karton");
        await SeedPriceAsync(await SeedPeriodAsync(defaultList, new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31)), item, 80m);

        var atDate = await FindHandler().Handle(
            new FindItemPrice(item.Id.Value, Mid, FallbackPriceListId: defaultList.Id.Value), default);
        var atOtherDate = await FindHandler().Handle(
            new FindItemPrice(item.Id.Value, Mid, FallbackPriceListId: defaultList.Id.Value, FallbackDate: new DateOnly(2027, 3, 1)), default);

        atDate.Value.HasPrice.Should().BeFalse();
        atOtherDate.Value.UnitPrice.Should().Be(80m);
    }
}
