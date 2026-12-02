using FluentAssertions;
using Helios.Modules.Order.Application.Integration.CustomerStorage;
using Helios.Modules.Order.Tests.Orders;
using Helios.Shared.Application.Models;
using NSubstitute;

namespace Helios.Modules.Order.Tests.Integration.CustomerStorage;

/// <summary>
/// Abfragen des Auftrags für das Kundenlager (Entwurf Kundenlager 6.2, 8.3): Einschränkungen der Suche
/// wie im Original (nur «von» = genau dieser Wert, F-KL-18 Etappendatum), Grenzen der Listen und die
/// Weitergabe an den Datenzugriff.
/// </summary>
public sealed class StorageRentOrderQueriesTests
{
    private readonly IOrderCustomerStorageStore _store = Substitute.For<IOrderCustomerStorageStore>();

    private static OrderTestUser User => OrderTestUser.SignedInOnly();

    private static List<Guid> Ids(int count) => Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToList();

    [Fact]
    public void Nur_von_ist_genau_diese_Nummer_und_genau_dieser_Tag()
    {
        var day = new DateOnly(2026, 12, 2);

        var criteria = SearchStorageRentOrdersHandler.Criteria(new SearchStorageRentOrders { OrderNumberFrom = 15_000_123, TaskDateFrom = day });

        (criteria.OrderNumberMin, criteria.OrderNumberMax).Should().Be((15_000_123, 15_000_123));
        (criteria.TaskDateMin, criteria.TaskDateMax).Should().Be((day, day));
    }

    [Fact]
    public void Von_und_bis_ist_ein_Bereich_und_bis_allein_eine_obere_Grenze()
    {
        var from = new DateOnly(2026, 12, 1);
        var to = new DateOnly(2026, 12, 31);

        var range = SearchStorageRentOrdersHandler.Criteria(new SearchStorageRentOrders
        {
            OrderNumberFrom = 100,
            OrderNumberTo = 200,
            TaskDateFrom = from,
            TaskDateTo = to,
        });
        var upper = SearchStorageRentOrdersHandler.Criteria(new SearchStorageRentOrders { OrderNumberTo = 200, TaskDateTo = to });

        (range.OrderNumberMin, range.OrderNumberMax, range.TaskDateMin, range.TaskDateMax).Should().Be((100, 200, from, to));
        (upper.OrderNumberMin, upper.OrderNumberMax, upper.TaskDateMin, upper.TaskDateMax).Should().Be((null, 200, null, to));
    }

    [Fact]
    public void Leere_Ids_und_leerer_Text_schraenken_nicht_ein()
    {
        var dossier = Guid.NewGuid();

        var criteria = SearchStorageRentOrdersHandler.Criteria(new SearchStorageRentOrders
        {
            DepartmentId = Guid.Empty,
            BranchId = Guid.Empty,
            ResponsibleUserId = Guid.Empty,
            ExternalUserId = Guid.Empty,
            Title = "   ",
            DossierIds = [dossier, dossier],
        });

        criteria.DepartmentId.Should().BeNull();
        criteria.BranchId.Should().BeNull();
        criteria.ResponsibleUserId.Should().BeNull();
        criteria.ExternalUserId.Should().BeNull();
        criteria.TitleContains.Should().BeNull();
        criteria.DossierIds.Should().Equal(dossier);
        criteria.CustomerIds.Should().BeNull();
        criteria.FindsNothing.Should().BeFalse();
    }

    [Fact]
    public async Task Eine_leere_Liste_findet_nichts_ohne_die_Datenbank_zu_fragen()
    {
        var result = await new SearchStorageRentOrdersHandler(_store, User)
            .Handle(new SearchStorageRentOrders { OrderIds = [], Page = 2 }, default);

        result.Value.Items.Should().BeEmpty();
        result.Value.Page.Should().Be(2);
        await _store.DidNotReceiveWithAnyArgs().SearchOrdersAsync(default!, default, default, default);
    }

    [Fact]
    public async Task Suche_gibt_Einschraenkungen_und_begrenzte_Seite_weiter()
    {
        var department = Guid.NewGuid();
        var expected = PagedResult<StorageRentOrderDto>.Empty(1, 200);
        _store.SearchOrdersAsync(Arg.Any<StorageRentOrderCriteria>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(expected);

        var result = await new SearchStorageRentOrdersHandler(_store, User)
            .Handle(new SearchStorageRentOrders { DepartmentId = department, Title = " Muster ", Page = 0, PageSize = 999 }, default);

        result.Value.Should().BeSameAs(expected);
        await _store.Received(1).SearchOrdersAsync(
            Arg.Is<StorageRentOrderCriteria>(criteria => criteria.DepartmentId == department && criteria.TitleContains == "Muster"),
            1,
            PagedQuery.MaxPageSize,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Suche_prueft_Bereiche_und_Listen()
    {
        var validator = new SearchStorageRentOrdersValidator();

        validator.Validate(new SearchStorageRentOrders()).IsValid.Should().BeTrue();
        validator.Validate(new SearchStorageRentOrders { OrderIds = Ids(500), DossierIds = Ids(200), CustomerIds = [] }).IsValid.Should().BeTrue();
        validator.Validate(new SearchStorageRentOrders { OrderIds = Ids(501) }).IsValid.Should().BeFalse();
        validator.Validate(new SearchStorageRentOrders { DossierIds = Ids(201) }).IsValid.Should().BeFalse();
        validator.Validate(new SearchStorageRentOrders { CustomerIds = [Guid.Empty] }).IsValid.Should().BeFalse();
        validator.Validate(new SearchStorageRentOrders { OrderNumberFrom = 200, OrderNumberTo = 100 }).IsValid.Should().BeFalse();
        validator.Validate(new SearchStorageRentOrders { OrderNumberFrom = 0 }).IsValid.Should().BeFalse();
        validator.Validate(new SearchStorageRentOrders { TaskDateFrom = new DateOnly(2026, 12, 2), TaskDateTo = new DateOnly(2026, 12, 1) })
            .IsValid.Should().BeFalse();
        validator.Validate(new SearchStorageRentOrders { Title = new string('a', 201) }).IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Listen_nach_Ids_umfassen_1_bis_200_Auftraege_ohne_Doppel()
    {
        var order = Guid.NewGuid();
        _store.ListOrdersAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns([]);
        _store.ListPositionsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns([]);

        await new ListStorageRentOrdersHandler(_store, User).Handle(new ListStorageRentOrders([order, order]), default);
        await new ListStorageRentPositionsHandler(_store, User).Handle(new ListStorageRentPositions([order, order]), default);

        await _store.Received(1).ListOrdersAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 1), Arg.Any<CancellationToken>());
        await _store.Received(1).ListPositionsAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 1), Arg.Any<CancellationToken>());
        new ListStorageRentOrdersValidator().Validate(new ListStorageRentOrders([])).IsValid.Should().BeFalse();
        new ListStorageRentPositionsValidator().Validate(new ListStorageRentPositions(Ids(201))).IsValid.Should().BeFalse();
        new ListStorageRentPositionsValidator().Validate(new ListStorageRentPositions(Ids(200))).IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Ohne_Anmeldung_wird_abgelehnt()
    {
        var anonymous = OrderTestUser.Anonymous();

        (await new SearchStorageRentOrdersHandler(_store, anonymous).Handle(new SearchStorageRentOrders(), default)).IsFailed.Should().BeTrue();
        (await new ListStorageRentOrdersHandler(_store, anonymous).Handle(new ListStorageRentOrders([Guid.NewGuid()]), default)).IsFailed.Should().BeTrue();
        (await new ListStorageRentPositionsHandler(_store, anonymous).Handle(new ListStorageRentPositions([Guid.NewGuid()]), default)).IsFailed.Should().BeTrue();
    }
}
