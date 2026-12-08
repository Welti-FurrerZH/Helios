using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Shared.Application.Errors;
using MediatR;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Warehouse.Rental;

/// <summary>
/// Adapter anderer Module zum Mietkonto: Rechnung (<c>Invoice/Rental/InvoiceRentSourceAdapter.cs</c>, Gesamtplan 3.6),
/// Auftrag (<c>Order/Orders/OrderRentGoodsAdapter.cs</c>, VM-5) und Abschluss des Dossiers
/// (<c>Project/Business/DossierClosingFactsAdapter.cs</c> mit <c>DossierRentLink</c>, R-43).
/// </summary>
public sealed class RentLinkAdaptersTests : IDisposable
{
    private static readonly Guid Dossier = Guid.Parse("7f330000-0000-4000-8000-0000000000d1");
    private static readonly Guid Order = Guid.Parse("7f330000-0000-4000-8000-0000000000a1");
    private static readonly Guid Invoice = Guid.Parse("7f330000-0000-4000-8000-0000000000f1");
    private static readonly DateOnly PeriodEnd = new(2026, 11, 30);

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly RentalAdapterTestServices _services;

    public RentLinkAdaptersTests()
    {
        _services = RentalAdapterTestServices.Create(_sender);
    }

    private IInvoiceRentSource Source => _services.Get<IInvoiceRentSource>();

    public void Dispose() => _services.Dispose();

    private static RentPeriodDto Period(Guid line) =>
        new(Order, Guid.NewGuid(), line, Guid.NewGuid(), 3m, 1.5m, new DateOnly(2026, 11, 1), PeriodEnd, true, true);

    private void PeriodsAre(params RentPeriodDto[] periods) =>
        _sender.Send(Arg.Any<ListOpenRentPeriods>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<RentPeriodDto>>(periods)));

    private List<ListOpenRentPeriods> PeriodQueries() =>
        [.. _sender.ReceivedCalls().Select(call => call.GetArguments()[0]).OfType<ListOpenRentPeriods>()];

    private void RentFactsAre(Result<DossierRentFactsDto> facts) =>
        _sender.Send(Arg.Any<GetDossierRentFacts>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(facts));

    [Fact]
    public void Die_Rechnung_meldet_das_Mietkonto_verfuegbar()
    {
        Source.IsAvailable.Should().BeTrue();
        Source.GetType().Name.Should().Be("InvoiceRentSourceAdapter");
    }

    [Fact]
    public async Task Perioden_Feld_fuer_Feld_ohne_Auftraege_ein_Aufruf_fuer_das_Dossier()
    {
        var line = Guid.NewGuid();
        var period = Period(line);
        PeriodsAre(period);

        var result = await Source.ListOpenPeriodsAsync(Dossier, null, PeriodEnd, CancellationToken.None);

        result.Should().Equal(new RentPeriodLine(
            period.OrderId, period.TaskId, period.RentAccountLineId, period.ItemId, period.Quantity, period.Period,
            period.DateFrom, period.DateTo, period.IsFinalInvoice, period.HasReturns));
        PeriodQueries().Should().ContainSingle().Which.Should().Be(new ListOpenRentPeriods(Dossier, null, PeriodEnd));
    }

    [Fact]
    public async Task Festpreis_je_Periode_reist_mit_der_Periode_C091()
    {
        PeriodsAre(Period(Guid.NewGuid()) with { FixedPricePerPeriod = 250m }, Period(Guid.NewGuid()));

        var result = await Source.ListOpenPeriodsAsync(Dossier, null, PeriodEnd, CancellationToken.None);

        result.Select(period => period.FixedPricePerPeriod).Should().Equal(250m, null);
        result.Should().OnlyContain(period => period.Quantity == 3m, "die Menge bleibt die tatsächliche");
    }

    [Fact]
    public async Task Mehr_als_200_Auftraege_in_Teilen_ohne_Auftraege_der_Liste_keine_Abfrage()
    {
        PeriodsAre(Period(Guid.NewGuid()));

        var result = await Source.ListOpenPeriodsAsync(Dossier, [.. Enumerable.Range(0, 250).Select(_ => Guid.NewGuid())], PeriodEnd, CancellationToken.None);
        var none = await Source.ListOpenPeriodsAsync(Dossier, [Guid.Empty], PeriodEnd, CancellationToken.None);

        result.Should().HaveCount(2);
        none.Should().BeEmpty();
        PeriodQueries().Select(query => query.OrderIds!.Count).Should().Equal(200, 50);
    }

    [Fact]
    public async Task Ein_Fehler_der_Perioden_bricht_ab()
    {
        _sender.Send(Arg.Any<ListOpenRentPeriods>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<RentPeriodDto>>(new BusinessRuleError("integration.rent_order_directory.unavailable", "nicht verfügbar"))));

        var act = () => Source.ListOpenPeriodsAsync(Dossier, null, PeriodEnd, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*ListOpenRentPeriods*integration.rent_order_directory.unavailable*");
    }

    [Fact]
    public async Task Nachmeldung_gleichnamig_mit_unveraenderten_Fehlern()
    {
        var line = Guid.NewGuid();
        var invoiced = new InvoicedRentPeriod(line, 3m, 1.5m, new DateOnly(2026, 11, 1), PeriodEnd, true);
        _sender.Send(Arg.Any<ConfirmRentInvoiced>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok()));

        (await Source.ConfirmInvoicedAsync(Invoice, [invoiced], CancellationToken.None)).IsSuccess.Should().BeTrue();
        _sender.ReceivedCalls().Single().GetArguments()[0].Should().BeEquivalentTo(
            new ConfirmRentInvoiced(Invoice, [new RentInvoicedPeriodInput(line, 3m, 1.5m, new DateOnly(2026, 11, 1), PeriodEnd, true)]));

        var unauthorized = new UnauthorizedError();
        _sender.Send(Arg.Any<ConfirmRentInvoiced>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Fail(unauthorized)));

        (await Source.ConfirmInvoicedAsync(Invoice, [invoiced], CancellationToken.None)).Errors.Should().ContainSingle().Which.Should().BeSameAs(unauthorized);
    }

    [Fact]
    public async Task Offene_Mietartikel_fuer_die_Rechnung_bei_Fehler_unbekannt()
    {
        RentFactsAre(Result.Ok(new DossierRentFactsDto(true, 4)));
        (await Source.HasOpenRentItemsAsync(Dossier, CancellationToken.None)).Should().BeTrue();

        RentFactsAre(Result.Fail<DossierRentFactsDto>(new UnauthorizedError()));
        (await Source.HasOpenRentItemsAsync(Dossier, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task Offene_Gueter_des_Auftrags_bei_Fehler_unbekannt_ohne_Auftrag_keine()
    {
        var goods = _services.Get<IOrderRentGoods>();
        goods.IsAvailable.Should().BeTrue();
        goods.GetType().Name.Should().Be("OrderRentGoodsAdapter");

        _sender.Send(new GetOrderRentGoods(Order), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok(true)));
        (await goods.HasOpenGoodsAsync(Order, CancellationToken.None)).Should().BeTrue();

        _sender.Send(new GetOrderRentGoods(Order), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Fail<bool>(new UnauthorizedError())));
        (await goods.HasOpenGoodsAsync(Order, CancellationToken.None)).Should().BeNull();

        (await goods.HasOpenGoodsAsync(Guid.Empty, CancellationToken.None)).Should().BeFalse();
        _sender.ReceivedCalls().Should().HaveCount(2);
    }

    [Fact]
    public async Task Der_Abschluss_des_Dossiers_kennt_mit_dem_Mietkonto_die_offenen_Mietartikel()
    {
        _sender.Send(new GetDossierOrderFacts(Dossier), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(new DossierOrderFactsDto(2, new DateOnly(2026, 11, 20)))));
        RentFactsAre(Result.Ok(new DossierRentFactsDto(true, 3)));
        var closing = _services.Get<IDossierClosingFacts>();

        var facts = await closing.GetAsync(Dossier, CancellationToken.None);

        facts.Should().Be(new DossierClosingFacts(
            LatestOrderTaskDate: new DateOnly(2026, 11, 20),
            LatestInvoiceDate: null,
            HasOpenRentItems: true,
            OrderCount: 2,
            OrdersKnown: true,
            InvoicesKnown: false,
            RentAccountKnown: true));
        _sender.ReceivedCalls().Select(call => call.GetArguments()[0]).OfType<GetDossierRentFacts>().Should().ContainSingle()
            .Which.Should().Be(new GetDossierRentFacts(Dossier));
    }

    [Fact]
    public async Task Scheitert_das_Mietkonto_bleibt_es_fuer_den_Abschluss_unbekannt()
    {
        _sender.Send(new GetDossierOrderFacts(Dossier), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(new DossierOrderFactsDto(1, null))));
        RentFactsAre(Result.Fail<DossierRentFactsDto>(new BusinessRuleError("integration.rent_order_directory.unavailable", "nicht verfügbar")));

        var facts = await _services.Get<IDossierClosingFacts>().GetAsync(Dossier, CancellationToken.None);

        facts.OrdersKnown.Should().BeTrue();
        facts.RentAccountKnown.Should().BeFalse();
        facts.HasOpenRentItems.Should().BeFalse();
    }
}
