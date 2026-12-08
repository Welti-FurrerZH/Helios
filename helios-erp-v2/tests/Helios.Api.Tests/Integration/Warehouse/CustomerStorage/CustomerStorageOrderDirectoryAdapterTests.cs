using FluentAssertions;
using FluentResults;
using Helios.Modules.Order.Application.Integration.CustomerStorage;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common.Ports;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Models;
using MediatR;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Warehouse.CustomerStorage;

/// <summary>
/// Adapter Kundenlager → Auftrag (<c>Integration/Warehouse/CustomerStorage/CustomerStorageOrderDirectoryAdapter.cs</c>;
/// P-W1, Entwurf Kundenlager 6.1, 8.3). Alle Werte frei erfunden.
/// </summary>
public sealed class CustomerStorageOrderDirectoryAdapterTests : IDisposable
{
    private static readonly Guid Department = Guid.Parse("7f400000-0000-4000-8000-0000000000b1");
    private static readonly Guid Branch = Guid.Parse("7f400000-0000-4000-8000-0000000000b2");
    private static readonly Guid Dossier = Guid.Parse("7f400000-0000-4000-8000-0000000000d1");
    private static readonly Guid Customer = Guid.Parse("7f400000-0000-4000-8000-0000000000c1");
    private static readonly Guid Responsible = Guid.Parse("7f400000-0000-4000-8000-0000000000e1");
    private static readonly Guid External = Guid.Parse("7f400000-0000-4000-8000-0000000000e2");
    private static readonly Guid Order = Guid.Parse("7f400000-0000-4000-8000-0000000000a1");
    private static readonly Guid Task1 = Guid.Parse("7f400000-0000-4000-8000-0000000000f1");
    private static readonly Guid Position = Guid.Parse("7f400000-0000-4000-8000-0000000000f2");
    private static readonly Guid Item = Guid.Parse("7f400000-0000-4000-8000-0000000000f3");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly CustomerStorageAdapterTestServices _services;

    public CustomerStorageOrderDirectoryAdapterTests()
    {
        _services = CustomerStorageAdapterTestServices.Create(_sender);
    }

    private ICustomerStorageOrderDirectory Directory => _services.Get<ICustomerStorageOrderDirectory>();

    public void Dispose() => _services.Dispose();

    private static StorageRentOrderDto OrderDto(Guid id, bool isDeleted = false) => new(
        id,
        4711,
        "Einlagerung Muster",
        new DateOnly(2026, 11, 2),
        Department,
        Branch,
        Customer,
        null,
        Dossier,
        "Muster",
        new DateTimeOffset(2026, 11, 2, 8, 0, 0, TimeSpan.Zero),
        "Beispiel",
        new DateTimeOffset(2026, 11, 3, 9, 0, 0, TimeSpan.Zero),
        isDeleted);

    private static StorageRentOrderCriteria Criteria(
        IReadOnlyList<Guid>? dossierIds = null,
        IReadOnlyList<Guid>? customerIds = null,
        IReadOnlyList<Guid>? orderIds = null) =>
        new(Department, Branch, 100, 200, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), "Muster", dossierIds, customerIds, Responsible, External, orderIds);

    private void SearchReturns(Result<PagedResult<StorageRentOrderDto>> result) =>
        _sender.Send(Arg.Any<SearchStorageRentOrders>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(result));

    private List<T> Sent<T>() => [.. _sender.ReceivedCalls().Select(call => call.GetArguments()[0]).OfType<T>()];

    [Fact]
    public void Der_Adapter_meldet_verfuegbar()
    {
        Directory.IsAvailable.Should().BeTrue();
        Directory.GetType().Name.Should().Be("CustomerStorageOrderDirectoryAdapter");
    }

    [Fact]
    public async Task Die_Suche_uebergibt_jedes_Kriterium_und_die_Seite()
    {
        SearchReturns(Result.Ok(PagedResult<StorageRentOrderDto>.Create([OrderDto(Order)], 2, 25, 26)));

        var page = await Directory.SearchRentOrdersAsync(Criteria([Dossier], [Customer], [Order]), 2, 25, CancellationToken.None);

        page.IsSuccess.Should().BeTrue();
        var query = Sent<SearchStorageRentOrders>().Should().ContainSingle().Subject;
        query.DepartmentId.Should().Be(Department);
        query.BranchId.Should().Be(Branch);
        query.OrderNumberFrom.Should().Be(100);
        query.OrderNumberTo.Should().Be(200);
        query.TaskDateFrom.Should().Be(new DateOnly(2026, 1, 1));
        query.TaskDateTo.Should().Be(new DateOnly(2026, 12, 31));
        query.Title.Should().Be("Muster");
        query.DossierIds.Should().Equal(Dossier);
        query.CustomerIds.Should().Equal(Customer);
        query.ResponsibleUserId.Should().Be(Responsible);
        query.ExternalUserId.Should().Be(External);
        query.OrderIds.Should().Equal(Order);
        query.Page.Should().Be(2);
        query.PageSize.Should().Be(25);

        page.Value.Page.Should().Be(2);
        page.Value.PageSize.Should().Be(25);
        page.Value.TotalCount.Should().Be(26);
        page.Value.Items.Should().ContainSingle().Which.Should().Be(new StorageRentOrder(
            Order,
            4711,
            "Einlagerung Muster",
            new DateOnly(2026, 11, 2),
            Department,
            Branch,
            Customer,
            null,
            Dossier,
            "Muster",
            new DateTimeOffset(2026, 11, 2, 8, 0, 0, TimeSpan.Zero),
            "Beispiel",
            new DateTimeOffset(2026, 11, 3, 9, 0, 0, TimeSpan.Zero),
            false));
    }

    [Fact]
    public async Task Listen_ohne_leere_und_doppelte_Ids_ohne_Liste_bleibt_ohne_Liste()
    {
        SearchReturns(Result.Ok(PagedResult<StorageRentOrderDto>.Empty()));

        await Directory.SearchRentOrdersAsync(Criteria([Dossier, Guid.Empty, Dossier], [Guid.Empty], null), 1, 50, CancellationToken.None);

        var query = Sent<SearchStorageRentOrders>().Should().ContainSingle().Subject;
        query.DossierIds.Should().Equal(Dossier);
        query.CustomerIds.Should().NotBeNull().And.BeEmpty("eine angegebene, aber leere Liste findet nichts");
        query.OrderIds.Should().BeNull("ohne Liste schränkt die Suche nicht ein");
    }

    [Fact]
    public async Task Fehler_der_Suche_kommen_unveraendert_zurueck()
    {
        var error = new ValidationError(nameof(SearchStorageRentOrders.DossierIds), "Höchstens 200 Dossiers, keines leer.");
        SearchReturns(Result.Fail<PagedResult<StorageRentOrderDto>>(error));

        var page = await Directory.SearchRentOrdersAsync(Criteria(), 1, 50, CancellationToken.None);

        page.IsFailed.Should().BeTrue();
        page.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }

    [Fact]
    public async Task Koepfe_in_Abschnitten_zu_200_Ids_auch_geloeschte()
    {
        var ids = Enumerable.Range(1, 450).Select(_ => Guid.NewGuid()).ToList();
        _sender.Send(Arg.Any<ListStorageRentOrders>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(Result.Ok<IReadOnlyList<StorageRentOrderDto>>(
                [.. call.Arg<ListStorageRentOrders>().OrderIds.Select(id => OrderDto(id, isDeleted: true))])));

        var orders = await Directory.GetRentOrdersAsync([.. ids, ids[0], Guid.Empty], CancellationToken.None);

        Sent<ListStorageRentOrders>().Select(query => query.OrderIds.Count).Should().Equal(200, 200, 50);
        orders.Select(order => order.Id).Should().Equal(ids);
        orders.Should().OnlyContain(order => order.IsDeleted);
    }

    [Fact]
    public async Task Ohne_Ids_keine_Abfrage()
    {
        (await Directory.GetRentOrdersAsync([], CancellationToken.None)).Should().BeEmpty();
        (await Directory.ListRentPositionsAsync([Guid.Empty], CancellationToken.None)).Should().BeEmpty();
        _sender.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Lagermiete_Positionen_mit_allen_Angaben()
    {
        var dto = new StorageRentPositionDto(Position, Order, Task1, 2, Department, Item, "LM-01", "Lagermiete m3", 3, true, 4.5m, false);
        _sender.Send(Arg.Any<ListStorageRentPositions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<StorageRentPositionDto>>([dto])));

        var positions = await Directory.ListRentPositionsAsync([Order], CancellationToken.None);

        positions.Should().ContainSingle().Which.Should().Be(
            new StorageRentPosition(Position, Order, Task1, 2, Department, Item, "LM-01", "Lagermiete m3", 3, true, 4.5m, false));
        Sent<ListStorageRentPositions>().Should().ContainSingle().Which.OrderIds.Should().Equal(Order);
    }

    [Fact]
    public async Task Ein_Fehler_beim_Lesen_bricht_ab_statt_nichts_zu_melden()
    {
        _sender.Send(Arg.Any<ListStorageRentOrders>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<StorageRentOrderDto>>(new UnauthorizedError())));
        _sender.Send(Arg.Any<ListStorageRentPositions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<StorageRentPositionDto>>(new UnauthorizedError())));

        var orders = () => Directory.GetRentOrdersAsync([Order], CancellationToken.None);
        var positions = () => Directory.ListRentPositionsAsync([Order], CancellationToken.None);

        await orders.Should().ThrowAsync<InvalidOperationException>().WithMessage("*ListStorageRentOrders*");
        await positions.Should().ThrowAsync<InvalidOperationException>().WithMessage("*ListStorageRentPositions*");
    }
}
