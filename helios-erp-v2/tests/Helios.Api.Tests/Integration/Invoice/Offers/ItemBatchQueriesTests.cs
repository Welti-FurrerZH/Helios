using FluentAssertions;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Domain.Prices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Invoice.Offers;

/// <summary>
/// Gebündelte Abfragen der Artikel für die Rechnung (Entwurf Rechnung 6.3, VR-3; Vertrag K-2, K-6):
/// Artikel nach Ids und nach Nummern (Standardpositionen, R-09), Preise mehrerer Artikel und der
/// Artikel je Funktion für die rückgemeldeten Stunden (R-20, Stufe 1). Je Abfrage ein Zugriff je
/// Tabelle, höchstens 200 Ids. Alle Artikel sind erfunden.
/// </summary>
public sealed class ItemBatchQueriesTests
{
    private static readonly DateOnly Day = new(2026, 11, 26);
    private static readonly Guid Packer = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7701");
    private static readonly Guid Truck = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7702");

    private readonly IItemBatchReader _reader = Substitute.For<IItemBatchReader>();
    private readonly IItemGroupRepository _groups = Substitute.For<IItemGroupRepository>();
    private readonly IPriceListRepository _lists = Substitute.For<IPriceListRepository>();
    private readonly IPriceListPeriodRepository _periods = Substitute.For<IPriceListPeriodRepository>();
    private readonly List<ItemDefinition> _items = [];
    private readonly ItemGroup _sales = ItemGroup.Create(ItemGroupId.New(), 1, "V", "Verkauf", 1, true, false, false);

    public ItemBatchQueriesTests()
    {
        _reader.ListByIdsAsync(Arg.Any<IReadOnlyCollection<ItemId>>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var ids = call.Arg<IReadOnlyCollection<ItemId>>();
            return Task.FromResult<IReadOnlyList<ItemDefinition>>(_items.Where(item => ids.Contains(item.Id)).ToList());
        });
        _reader.ListByNumbersAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var numbers = call.Arg<IReadOnlyCollection<string>>();
            return Task.FromResult<IReadOnlyList<ItemDefinition>>(_items.Where(item => numbers.Contains(item.Number)).ToList());
        });
        _reader.ListActiveByFunctionsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<IReadOnlyList<ItemDefinition>>(_items.ToList()));
        _groups.ListAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<ItemGroup>>([_sales]));
    }

    private static ICurrentUser User(bool authenticated = true)
    {
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(authenticated);
        return user;
    }

    private ItemDefinition AddItem(string number, string name = "Artikel", string? nameFr = null, ItemGroupId? groupId = null,
        Guid? employeeFunction = null, Guid? vehicleFunction = null, bool isActive = true)
    {
        var item = ItemDefinition.Create(ItemId.New(), new ItemValues
        {
            Number = number,
            Name = name,
            NameFr = nameFr,
            GroupId = groupId,
            EmployeeFunctionId = employeeFunction,
            VehicleFunctionId = vehicleFunction,
            IsActive = isActive,
        });
        _items.Add(item);
        return item;
    }

    // ---- Artikel nach Ids und Nummern --------------------------------------------------------

    [Fact]
    public async Task Artikel_nach_Ids_in_der_Reihenfolge_der_Anfrage_mit_Art_und_Sprache()
    {
        var first = AddItem("M-200", "Karton", "Carton", _sales.Id);
        var second = AddItem("D-100", "Mitarbeiter");
        var handler = new ListItemOptionsByIdsHandler(_reader, _groups, User());

        var result = await handler.Handle(new ListItemOptionsByIds([second.Id.Value, Guid.NewGuid(), first.Id.Value, second.Id.Value, Guid.Empty], "fr"), CancellationToken.None);

        result.Value.Select(item => item.Id).Should().Equal(second.Id.Value, first.Id.Value);
        result.Value[1].Name.Should().Be("Carton");
        result.Value[1].GroupTypeNumber.Should().Be(1);
        result.Value[0].Name.Should().Be("Mitarbeiter", "ohne französischen Text gilt der deutsche");
        await _reader.Received(1).ListByIdsAsync(Arg.Any<IReadOnlyCollection<ItemId>>(), Arg.Any<CancellationToken>());
        await _groups.Received(1).ListAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Artikel_nach_Nummern_ohne_Rand_eine_Nummer_kann_mehrere_treffen()
    {
        var first = AddItem("S-001");
        var twin = AddItem("S-001");
        var other = AddItem("S-002");
        AddItem("s-002");
        var handler = new ListItemOptionsByNumbersHandler(_reader, _groups, User());

        var result = await handler.Handle(new ListItemOptionsByNumbers(["S-002", " S-001 ", "", "S-404", "S-002"], "de"), CancellationToken.None);

        result.Value.Select(item => item.Id).Should().Equal(
            new[] { other.Id.Value }.Concat(new[] { first.Id.Value, twin.Id.Value }.Order()),
            "in der Reihenfolge der Anfrage, Gross- und Kleinschreibung zählen");
        await _reader.Received(1).ListByNumbersAsync(
            Arg.Is<IReadOnlyCollection<string>>(numbers => numbers.SequenceEqual(new[] { "S-002", "S-001", "S-404" })),
            Arg.Any<CancellationToken>());
        await _groups.DidNotReceive().ListAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Hoechstens_200_Eintraege_und_nur_mit_Anmeldung()
    {
        var many = Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToList();

        var byIds = await new ListItemOptionsByIdsHandler(_reader, _groups, User()).Handle(new ListItemOptionsByIds(many), CancellationToken.None);
        var byNumbers = await new ListItemOptionsByNumbersHandler(_reader, _groups, User())
            .Handle(new ListItemOptionsByNumbers(many.Select(id => id.ToString()).ToList()), CancellationToken.None);
        var prices = await new FindItemPricesHandler(_reader, _lists, _periods, User()).Handle(new FindItemPrices(many, Day), CancellationToken.None);
        var functions = await new ListServiceItemsByFunctionsHandler(_reader, User()).Handle(new ListServiceItemsByFunctions(many), CancellationToken.None);
        var anonymous = await new ListItemOptionsByNumbersHandler(_reader, _groups, User(authenticated: false))
            .Handle(new ListItemOptionsByNumbers(["S-001"]), CancellationToken.None);

        byIds.HasError<ValidationError>().Should().BeTrue();
        byNumbers.HasError<ValidationError>().Should().BeTrue();
        prices.HasError<ValidationError>().Should().BeTrue();
        functions.HasError<ValidationError>().Should().BeTrue();
        anonymous.HasError<UnauthorizedError>().Should().BeTrue();
        _reader.ReceivedCalls().Should().BeEmpty("abgelehnte Abfragen lesen nichts");
    }

    // ---- Preise ------------------------------------------------------------------------------

    [Fact]
    public async Task Preise_mehrerer_Artikel_aus_der_Preisliste_sonst_aus_der_Standardpreisliste()
    {
        var inList = AddItem("D-100");
        var onlyStandard = AddItem("D-200");
        var withoutPrice = AddItem("D-300");
        var customerList = PriceList.Create(PriceListId.New(), "Kunde", null);
        var standardList = PriceList.Create(PriceListId.New(), "Standard", null);
        var customerPeriod = PriceListPeriod.Create(PriceListPeriodId.New(), customerList.Id, "2026", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        var standardPeriod = PriceListPeriod.Create(PriceListPeriodId.New(), standardList.Id, "2026", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));
        _lists.GetByIdAsync(customerList.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<PriceList?>(customerList));
        _lists.GetByIdAsync(standardList.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<PriceList?>(standardList));
        _periods.ListAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<PriceListPeriod>>([customerPeriod, standardPeriod]));
        _reader.ListPricesByItemsAsync(Arg.Any<IReadOnlyCollection<ItemId>>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<ItemPrice>>(
        [
            ItemPrice.Create(ItemPriceId.New(), customerPeriod.Id, inList.Id, 90m),
            ItemPrice.Create(ItemPriceId.New(), standardPeriod.Id, inList.Id, 99m),
            ItemPrice.Create(ItemPriceId.New(), standardPeriod.Id, onlyStandard.Id, 120m),
        ]));
        var handler = new FindItemPricesHandler(_reader, _lists, _periods, User());

        var result = await handler.Handle(
            new FindItemPrices([withoutPrice.Id.Value, inList.Id.Value, onlyStandard.Id.Value, Guid.NewGuid()], Day, PriceListId: customerList.Id.Value, FallbackPriceListId: standardList.Id.Value),
            CancellationToken.None);
        var missingList = await handler.Handle(new FindItemPrices([inList.Id.Value], Day, PriceListId: Guid.NewGuid()), CancellationToken.None);
        var withoutDate = await handler.Handle(new FindItemPrices([inList.Id.Value], default), CancellationToken.None);

        result.Value.Select(quote => (quote.ItemId, quote.HasPrice, quote.UnitPrice, quote.PriceListId)).Should().Equal(
            (withoutPrice.Id.Value, false, 0m, (Guid?)null),
            (inList.Id.Value, true, 90m, (Guid?)customerList.Id.Value),
            (onlyStandard.Id.Value, true, 120m, (Guid?)standardList.Id.Value));
        missingList.HasError<BusinessRuleError>().Should().BeTrue("eine verlangte, nicht vorhandene Preisliste ist eine Regel, kein «kein Preis»");
        withoutDate.HasError<BusinessRuleError>().Should().BeTrue();
        await _reader.Received(1).ListPricesByItemsAsync(Arg.Any<IReadOnlyCollection<ItemId>>(), Arg.Any<CancellationToken>());
    }

    // ---- Artikel je Funktion (rückgemeldete Stunden) -----------------------------------------

    [Fact]
    public async Task Je_Funktion_der_erste_aktive_Artikel_der_sie_allein_traegt_zuerst_als_Funktion_des_Mitarbeiters()
    {
        AddItem("D-300", employeeFunction: Packer);
        var packer = AddItem("D-100", employeeFunction: Packer);
        AddItem("D-050", employeeFunction: Packer, isActive: false);
        AddItem("D-010", employeeFunction: Packer, vehicleFunction: Truck);
        var truck = AddItem("F-100", vehicleFunction: Truck);
        var handler = new ListServiceItemsByFunctionsHandler(_reader, User());

        var result = await handler.Handle(new ListServiceItemsByFunctions([Truck, Packer, Guid.NewGuid(), Packer]), CancellationToken.None);

        result.Value.Should().Equal(
            new FunctionServiceItemDto(Truck, truck.Id.Value, IsVehicleFunction: true),
            new FunctionServiceItemDto(Packer, packer.Id.Value, IsVehicleFunction: false));
        await _reader.Received(1).ListActiveByFunctionsAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 3), Arg.Any<CancellationToken>());
    }
}
