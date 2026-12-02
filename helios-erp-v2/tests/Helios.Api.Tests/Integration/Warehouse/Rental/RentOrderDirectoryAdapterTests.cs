using FluentAssertions;
using FluentResults;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Shared.Application.Errors;
using MediatR;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Warehouse.Rental;

/// <summary>Adapter Mietkonto → Auftrag (<c>Integration/Warehouse/Rental/RentOrderDirectoryAdapter.cs</c>; ME 6.3, VM-1 bis VM-3).</summary>
public sealed class RentOrderDirectoryAdapterTests : IDisposable
{
    private static readonly Guid Dossier = Guid.Parse("7f300000-0000-4000-8000-0000000000d1");
    private static readonly Guid Order = Guid.Parse("7f300000-0000-4000-8000-0000000000a1");
    private static readonly Guid Task1 = Guid.Parse("7f300000-0000-4000-8000-0000000000e1");
    private static readonly Guid Position = Guid.Parse("7f300000-0000-4000-8000-0000000000f1");
    private static readonly Guid Item = Guid.Parse("7f300000-0000-4000-8000-0000000000c1");
    private static readonly DateOnly SaleDate = new(2026, 11, 30);

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly RentalAdapterTestServices _services;

    public RentOrderDirectoryAdapterTests()
    {
        _services = RentalAdapterTestServices.Create(_sender);
    }

    private IRentOrderDirectory Directory => _services.Get<IRentOrderDirectory>();

    public void Dispose() => _services.Dispose();

    private static OrderSummaryDto Summary(Guid id, bool isDeleted = false) =>
        new(id, 4711, "Umzug", 15, new DateOnly(2026, 11, 1), Guid.NewGuid(), null, null, Dossier, null, null, 1, 1, isDeleted);

    private RentalSalePositionDto SaleReturns(decimal unitPrice = 12.35m, decimal total = 37.05m)
    {
        var sale = new RentalSalePositionDto(Position, unitPrice, total);
        _sender.Send(Arg.Any<AddRentalSalePosition>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok(sale)));
        return sale;
    }

    private void FallbackPricesAre(Result<IReadOnlyList<ItemPriceQuoteDto>> quotes) =>
        _sender.Send(Arg.Any<FindItemPrices>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(quotes));

    private AddRentalSalePosition SentSale() =>
        _sender.ReceivedCalls().Select(call => call.GetArguments()[0]).OfType<AddRentalSalePosition>().Should().ContainSingle().Subject;

    private static RentSalePositionRequest Request(int? fallbackList = 83) => new(Position, Order, Task1, Item, 3m, SaleDate, fallbackList);

    [Fact]
    public void Der_Adapter_meldet_verfuegbar()
    {
        Directory.IsAvailable.Should().BeTrue();
        Directory.GetType().Name.Should().Be("RentOrderDirectoryAdapter");
    }

    [Fact]
    public async Task Auftraege_des_Dossiers_ohne_geloeschte_ohne_Dossier_keine_Abfrage()
    {
        var open = Summary(Guid.NewGuid());
        _sender.Send(new ListOrdersOfDossier(Dossier), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<OrderSummaryDto>>([open, Summary(Guid.NewGuid(), isDeleted: true)])));

        (await Directory.ListOrderIdsOfDossierAsync(Dossier, CancellationToken.None)).Should().Equal(open.Id);
        (await Directory.ListOrderIdsOfDossierAsync(Guid.Empty, CancellationToken.None)).Should().BeEmpty();
        _sender.ReceivedCalls().Should().ContainSingle();
    }

    [Fact]
    public async Task Ein_Fehler_des_Auftrags_bricht_ab_statt_keine_Auftraege_zu_melden()
    {
        _sender.Send(Arg.Any<ListOrdersOfDossier>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<OrderSummaryDto>>(new UnauthorizedError())));

        var act = () => Directory.ListOrderIdsOfDossierAsync(Dossier, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*ListOrdersOfDossier*");
    }

    [Fact]
    public async Task Etappen_in_Teilen_zu_200_Feld_fuer_Feld()
    {
        var reference = new RentalTaskReferenceDto(
            Task1, Order, 4711, "Umzug", new DateOnly(2026, 11, 1), Dossier, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            2, new DateOnly(2026, 11, 3), Guid.NewGuid(), false, true);
        _sender.Send(Arg.Any<ListRentalTaskReferences>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<RentalTaskReferenceDto>>([reference])));
        var ids = Enumerable.Range(0, 250).Select(_ => Guid.NewGuid()).Append(Guid.Empty).Append(Task1).Append(Task1).ToList();

        var result = await Directory.GetTaskReferencesAsync(ids, CancellationToken.None);

        result.Should().HaveCount(2).And.AllBeEquivalentTo(new RentTaskReference(
            reference.TaskId, reference.OrderId, reference.OrderNumber, reference.OrderTitle, reference.OrderDate, reference.DossierId,
            reference.CustomerId, reference.DepartmentId, reference.BranchId, reference.SchedulingDepartmentId, reference.TaskNumber,
            reference.TaskDateFrom, reference.ResponsibleUserId, reference.IsOrderDeleted, reference.IsTaskDeleted));
        _sender.ReceivedCalls().Select(call => ((ListRentalTaskReferences)call.GetArguments()[0]!).TaskIds.Count).Should().Equal(200, 51);
    }

    [Fact]
    public async Task Positionen_Feld_fuer_Feld()
    {
        var position = new RentalPositionDto(Position, Order, Task1, Item, 12.35m, 30, true);
        _sender.Send(Arg.Any<ListRentalPositions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<RentalPositionDto>>([position])));

        var result = await Directory.GetPositionsAsync([Position], CancellationToken.None);

        result.Should().Equal(new RentPositionReference(Position, Order, Task1, Item, 12.35m, 30, true));
        (await Directory.GetPositionsAsync([], CancellationToken.None)).Should().BeEmpty();
        _sender.ReceivedCalls().Should().ContainSingle();
    }

    [Fact]
    public async Task Verkauf_mit_dem_Preis_der_Rueckfallpreisliste_nach_altem_Schluessel()
    {
        FallbackPricesAre(Result.Ok<IReadOnlyList<ItemPriceQuoteDto>>([new ItemPriceQuoteDto(Item, true, 19.5m, "PriceList", Guid.NewGuid())]));
        SaleReturns();

        var result = await Directory.AddSalePositionAsync(Request(), CancellationToken.None);

        result.Value.Should().Be(new RentSalePosition(Position, 12.35m, 37.05m));
        var prices = _sender.ReceivedCalls().Select(call => call.GetArguments()[0]).OfType<FindItemPrices>().Should().ContainSingle().Subject;
        prices.Should().BeEquivalentTo(new FindItemPrices([Item], SaleDate, PriceListLegacyId: 83));
        SentSale().Should().BeEquivalentTo(new AddRentalSalePosition(Position, Order, Task1, Item, 3m, SaleDate, 83, 19.5m));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Ohne_Preis_oder_ohne_Liste_83_kein_Rueckfallpreis(bool listMissing)
    {
        FallbackPricesAre(listMissing
            ? Result.Fail<IReadOnlyList<ItemPriceQuoteDto>>(new BusinessRuleError("item.price.price_list_not_found", "Die Preisliste ist nicht (mehr) vorhanden."))
            : Result.Ok<IReadOnlyList<ItemPriceQuoteDto>>([new ItemPriceQuoteDto(Item, false, 0m, "None", null)]));
        SaleReturns();

        var result = await Directory.AddSalePositionAsync(Request(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        SentSale().FallbackUnitPrice.Should().BeNull();
    }

    [Fact]
    public async Task Ohne_Rueckfallpreisliste_keine_Preisabfrage()
    {
        SaleReturns();

        await Directory.AddSalePositionAsync(Request(fallbackList: null), CancellationToken.None);

        SentSale().FallbackUnitPrice.Should().BeNull();
        _sender.ReceivedCalls().Should().ContainSingle();
    }

    [Fact]
    public async Task Unerwartete_Fehler_der_Preise_und_Fehler_des_Verkaufs_gehen_unveraendert_zurueck()
    {
        FallbackPricesAre(Result.Fail<IReadOnlyList<ItemPriceQuoteDto>>(new UnauthorizedError()));

        var priceFailure = await Directory.AddSalePositionAsync(Request(), CancellationToken.None);

        priceFailure.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        _sender.ReceivedCalls().Select(call => call.GetArguments()[0]).OfType<AddRentalSalePosition>().Should().BeEmpty();

        _sender.ClearReceivedCalls();
        var notFound = new NotFoundError("Etappe", Task1);
        _sender.Send(Arg.Any<AddRentalSalePosition>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<RentalSalePositionDto>(notFound)));

        var saleFailure = await Directory.AddSalePositionAsync(Request(fallbackList: null), CancellationToken.None);

        saleFailure.Errors.Should().ContainSingle().Which.Should().BeSameAs(notFound);
    }

    [Fact]
    public async Task Transfer_bildet_Anfrage_und_Zuordnung_ab_und_reicht_Fehler_durch()
    {
        var newOrder = Guid.NewGuid();
        var target = Guid.NewGuid();
        var move = new RentalPositionMoveDto(Position, Guid.NewGuid(), Guid.NewGuid(), 1);
        _sender.Send(Arg.Any<TransferRentalOrder>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(new RentalOrderTransferDto(newOrder, 5120, [move]))));

        var result = await Directory.TransferOrderAsync(new RentOrderTransferRequest(newOrder, Order, target, [Position]), CancellationToken.None);

        result.Value.Should().BeEquivalentTo(new RentOrderTransfer(newOrder, 5120, [new RentPositionMove(Position, move.NewPositionId, move.NewTaskId, 1)]));
        _sender.ReceivedCalls().Single().GetArguments()[0].Should().BeEquivalentTo(new TransferRentalOrder(newOrder, Order, target, [Position]));

        var locked = new BusinessRuleError("order.target_dossier_locked", "gesperrt");
        _sender.Send(Arg.Any<TransferRentalOrder>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<RentalOrderTransferDto>(locked)));

        var failed = await Directory.TransferOrderAsync(new RentOrderTransferRequest(newOrder, Order, target, [Position]), CancellationToken.None);

        failed.Errors.Should().ContainSingle().Which.Should().BeSameAs(locked);
    }
}
