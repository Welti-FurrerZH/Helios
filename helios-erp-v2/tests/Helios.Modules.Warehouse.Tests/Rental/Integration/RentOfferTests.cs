using FluentAssertions;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Integration;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Rental.Integration;

public sealed class RentOfferTests
{
    private readonly RentTestDatabase _database = new();
    private readonly RentTestOrders _orders = new();
    private readonly RentTestItems _items = new();
    private readonly RentTestClock _clock = new();
    private readonly IRentInvoicedPeriods _invoiced = Substitute.For<IRentInvoicedPeriods>();
    private readonly ICurrentUser _user = RentTestUsers.SignedIn();
    private readonly Guid _dossierId = Guid.NewGuid();
    private readonly Guid _orderId = Guid.NewGuid();
    private readonly Guid _customerId = Guid.NewGuid();
    private readonly RentTaskReference _task;
    private readonly WarehouseItem _rentItem;
    private readonly RentAccount _account;

    public RentOfferTests()
    {
        _task = RentTestData.TaskRef(_orderId, _customerId, _dossierId);
        _orders.Tasks[_task.TaskId] = _task;
        _orders.OrdersOfDossier[_dossierId] = [_orderId];
        _rentItem = _items.Add(RentLineRules.RentGroupType);
        _account = _database.Account(_customerId);
        _invoiced.IsAvailable.Returns(false);
    }

    [Fact]
    public async Task Perioden_einer_offenen_Position_im_Halbmonatsraster()
    {
        var line = RentTestData.Line(_database, _account, _task, _rentItem, 2m, new DateOnly(2026, 11, 3));

        var result = await PeriodHandler().Handle(new ListOpenRentPeriods(_dossierId, null, new DateOnly(2026, 11, 30)), CancellationToken.None);

        result.Value.Should().Equal(new RentPeriodDto(
            _orderId,
            _task.TaskId,
            line.Id.Value,
            _rentItem.Id,
            2m,
            1.0m,
            new DateOnly(2026, 11, 3),
            new DateOnly(2026, 11, 30),
            false,
            false));
    }

    [Fact]
    public async Task Perioden_tragen_den_Festpreis_der_Position_und_die_tatsaechliche_Menge_C091()
    {
        var line = RentTestData.Line(_database, _account, _task, _rentItem, 40m, new DateOnly(2026, 11, 3));
        line.SetFixedPricePerPeriod(300m);
        var other = RentTestData.Line(_database, _account, _task, _items.Add(RentLineRules.RentGroupType), 2m, new DateOnly(2026, 11, 3));

        var result = await PeriodHandler().Handle(new ListOpenRentPeriods(_dossierId, null, new DateOnly(2026, 11, 30)), CancellationToken.None);

        var fixedPeriod = result.Value.Single(period => period.RentAccountLineId == line.Id.Value);
        fixedPeriod.FixedPricePerPeriod.Should().Be(300m);
        fixedPeriod.Quantity.Should().Be(40m);
        result.Value.Single(period => period.RentAccountLineId == other.Id.Value).FixedPricePerPeriod.Should().BeNull();
    }

    [Fact]
    public async Task Fakturiert_bis_ist_das_Spaeteste_aus_Position_und_Rechnung()
    {
        var line = RentTestData.Line(_database, _account, _task, _rentItem, 2m, new DateOnly(2026, 11, 3));
        _invoiced.IsAvailable.Returns(true);
        _invoiced.GetAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([new RentLineBilling(line.Id.Value, new DateOnly(2026, 11, 15), Guid.NewGuid(), false)]);

        var result = await PeriodHandler().Handle(new ListOpenRentPeriods(_dossierId, null, new DateOnly(2026, 11, 30)), CancellationToken.None);

        result.Value.Should().ContainSingle().Which.Should().Match<RentPeriodDto>(period =>
            period.DateFrom == new DateOnly(2026, 11, 16) && period.DateTo == new DateOnly(2026, 11, 30) && period.Period == 0.5m);
    }

    [Fact]
    public async Task Ganz_zurueckgegeben_ergibt_die_Abschlussperiode()
    {
        var line = RentTestData.Line(_database, _account, _task, _rentItem, 2m, new DateOnly(2026, 11, 3));
        line.Return(RentJournalEntryId.New(), 2m, new DateOnly(2026, 11, 20), "Rücknahme", RentEntrySource.Manual, null, _clock.UtcNow);

        var result = await PeriodHandler().Handle(new ListOpenRentPeriods(_dossierId, null, new DateOnly(2026, 12, 31)), CancellationToken.None);

        var last = result.Value.Last();
        last.IsFinalInvoice.Should().BeTrue();
        last.HasReturns.Should().BeTrue();
        last.DateTo.Should().Be(new DateOnly(2026, 11, 30));
    }

    [Fact]
    public async Task Perioden_nur_der_Auftraege_des_Dossiers_ohne_geschlossene_Positionen()
    {
        RentTestData.Line(_database, _account, _task, _rentItem, 2m, new DateOnly(2026, 11, 3)).AutoReturn(new DateOnly(2026, 11, 4), _clock.UtcNow);
        var foreign = RentTestData.TaskRef(Guid.NewGuid(), _customerId);
        RentTestData.Line(_database, _account, foreign, _rentItem, 1m, new DateOnly(2026, 11, 3));

        var all = await PeriodHandler().Handle(new ListOpenRentPeriods(_dossierId, null, new DateOnly(2026, 11, 30)), CancellationToken.None);
        var filtered = await PeriodHandler().Handle(new ListOpenRentPeriods(_dossierId, [foreign.OrderId], new DateOnly(2026, 11, 30)), CancellationToken.None);

        all.Value.Should().BeEmpty();
        filtered.Value.Should().BeEmpty();
    }

    [Fact]
    public async Task Periodenquelle_verlangt_Anmeldung_den_Auftrag_und_hoechstens_200_Auftraege()
    {
        var anonymous = await PeriodHandler(RentTestUsers.Anonymous()).Handle(new ListOpenRentPeriods(_dossierId, null, new DateOnly(2026, 11, 30)), CancellationToken.None);
        var tooMany = await PeriodHandler().Handle(
            new ListOpenRentPeriods(_dossierId, Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToList(), new DateOnly(2026, 11, 30)),
            CancellationToken.None);
        _orders.IsAvailable = false;
        var noOrders = await PeriodHandler().Handle(new ListOpenRentPeriods(_dossierId, null, new DateOnly(2026, 11, 30)), CancellationToken.None);

        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        tooMany.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>();
        noOrders.Errors.OfType<BusinessRuleError>().Single().Metadata[BusinessRuleError.RuleMetadataKey]
            .Should().Be("integration.rent_order_directory.unavailable");
    }

    [Fact]
    public void Lagermiete_rechnet_in_Monaten_und_Ruecknahmen_mit_negativem_Vorzeichen()
    {
        var source = new RentPeriodSourceRow(
            Guid.NewGuid(),
            _orderId,
            _task.TaskId,
            _rentItem.Id,
            1,
            1,
            true,
            new DateTimeOffset(2026, 10, 31, 23, 30, 0, TimeSpan.Zero),
            new DateOnly(2026, 10, 31),
            null,
            [new RentJournalMovementRow(new DateOnly(2026, 11, 2), RentMoveType.Delivery, 3m), new RentJournalMovementRow(new DateOnly(2026, 11, 9), RentMoveType.Return, 1m)]);

        var input = RentPeriodSources.ToInput(source, new DateOnly(2026, 11, 15), new DateOnly(2026, 12, 31), RentalValues.SwissTime);

        input.Grid.Should().Be(RentGridKind.Month);
        input.EnteredOn.Should().Be(new DateOnly(2026, 11, 1));
        input.BilledThrough.Should().Be(new DateOnly(2026, 11, 15));
        input.Movements.Select(movement => movement.SignedQuantity).Should().Equal(3m, -1m);
        input.Movements.Select(movement => movement.IsReturn).Should().Equal(false, true);
    }

    [Fact]
    public async Task Offene_Mietartikel_des_Dossiers_ohne_Lagermiete()
    {
        RentTestData.Line(_database, _account, _task, _rentItem, 2m, new DateOnly(2026, 11, 3));
        RentTestData.Line(_database, _account, _task, _items.Add(RentLineRules.RentGroupType, isWarehouseRent: true), 1m, new DateOnly(2026, 11, 3));
        var handler = new GetDossierRentFactsHandler(new RentTestReadStore(_database), _orders, _user);

        var facts = await handler.Handle(new GetDossierRentFacts(_dossierId), CancellationToken.None);
        var empty = await handler.Handle(new GetDossierRentFacts(Guid.NewGuid()), CancellationToken.None);
        _orders.IsAvailable = false;
        var unavailable = await handler.Handle(new GetDossierRentFacts(_dossierId), CancellationToken.None);

        facts.Value.Should().Be(new DossierRentFactsDto(true, 1));
        empty.Value.Should().Be(new DossierRentFactsDto(false, 0));
        unavailable.IsFailed.Should().BeTrue();
    }

    [Fact]
    public async Task Offene_Gueter_des_Auftrags_sperren_den_Debitor()
    {
        var line = RentTestData.Line(_database, _account, _task, _rentItem, 2m, new DateOnly(2026, 11, 3));
        var handler = new GetOrderRentGoodsHandler(new RentTestReadStore(_database), _user);

        (await handler.Handle(new GetOrderRentGoods(_orderId), CancellationToken.None)).Value.Should().BeTrue();
        (await handler.Handle(new GetOrderRentGoods(Guid.Empty), CancellationToken.None)).Value.Should().BeFalse();
        line.AutoReturn(new DateOnly(2026, 11, 4), _clock.UtcNow);
        (await handler.Handle(new GetOrderRentGoods(_orderId), CancellationToken.None)).Value.Should().BeFalse();
        (await new GetOrderRentGoodsHandler(new RentTestReadStore(_database), RentTestUsers.Anonymous())
            .Handle(new GetOrderRentGoods(_orderId), CancellationToken.None)).IsFailed.Should().BeTrue();
    }

    [Fact]
    public async Task Menge_beim_Kunden_je_Artikel_in_der_Reihenfolge_der_Anfrage()
    {
        RentTestData.Line(_database, _account, _task, _rentItem, 2m, new DateOnly(2026, 11, 3));
        RentTestData.Line(_database, _account, RentTestData.TaskRef(_orderId, _customerId, taskNumber: 2), _rentItem, 3m, new DateOnly(2026, 11, 4));
        var other = Guid.NewGuid();
        var handler = new GetRentItemQuantitiesAtCustomerHandler(new RentTestReadStore(_database), _user);

        var result = await handler.Handle(new GetRentItemQuantitiesAtCustomer([other, _rentItem.Id, other]), CancellationToken.None);
        var tooMany = await handler.Handle(new GetRentItemQuantitiesAtCustomer(Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToList()), CancellationToken.None);

        result.Value.Should().Equal(new RentItemQuantityDto(other, 0m), new RentItemQuantityDto(_rentItem.Id, 5m));
        tooMany.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>();
    }

    [Fact]
    public async Task Nachmeldung_schliesst_eine_ganz_zurueckgegebene_Position_erst_wenn_bis_die_Rueckgabe_erreicht()
    {
        var line = RentTestData.Line(_database, _account, _task, _rentItem, 2m, new DateOnly(2026, 11, 3));
        line.Return(RentJournalEntryId.New(), 2m, new DateOnly(2026, 11, 20), "Rücknahme", RentEntrySource.Manual, null, _clock.UtcNow);
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        await ConfirmAsync(first, Period(line, new DateOnly(2026, 11, 15)));
        line.IsClosed.Should().BeFalse();
        line.LastInvoicedThrough.Should().Be(new DateOnly(2026, 11, 15));

        await ConfirmAsync(second, Period(line, new DateOnly(2026, 11, 30)));
        line.IsClosed.Should().BeTrue();
        line.ClosedReason.Should().Be(RentCloseReason.FinalInvoice);
        line.ClosedByInvoiceId.Should().Be(second);
        line.LastInvoiceId.Should().Be(second);
    }

    [Fact]
    public async Task Nachmeldung_mit_Abschlussrechnung_schliesst_und_uebergeht_unbekannte_Positionen()
    {
        var line = RentTestData.Line(_database, _account, _task, _rentItem, 2m, new DateOnly(2026, 11, 3));
        var invoiceId = Guid.NewGuid();

        var result = await ConfirmAsync(
            invoiceId,
            Period(line, new DateOnly(2026, 11, 15)),
            Period(line, new DateOnly(2026, 11, 30)) with { IsFinalInvoice = true },
            new RentInvoicedPeriodInput(Guid.NewGuid(), 1m, 0.5m, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 15), false));

        result.IsSuccess.Should().BeTrue();
        line.IsClosed.Should().BeTrue();
        line.LastInvoicedThrough.Should().Be(new DateOnly(2026, 11, 30));
    }

    [Fact]
    public async Task Nachmeldung_verlangt_Anmeldung_und_Rechnung()
    {
        var handler = new ConfirmRentInvoicedHandler(new RentTestLines(_database), RentTestUsers.Anonymous(), _clock, NullLogger<ConfirmRentInvoicedHandler>.Instance);

        (await handler.Handle(new ConfirmRentInvoiced(Guid.NewGuid(), []), CancellationToken.None)).Errors.Single().Should().BeOfType<UnauthorizedError>();
        (await ConfirmAsync(Guid.Empty)).Errors.Single().Should().BeOfType<ValidationError>();
    }

    private static RentInvoicedPeriodInput Period(RentAccountLine line, DateOnly dateTo) =>
        new(line.Id.Value, line.Quantity, 0.5m, dateTo.AddDays(-14), dateTo, false);

    private Task<FluentResults.Result> ConfirmAsync(Guid invoiceId, params RentInvoicedPeriodInput[] periods) =>
        new ConfirmRentInvoicedHandler(new RentTestLines(_database), _user, _clock, NullLogger<ConfirmRentInvoicedHandler>.Instance)
            .Handle(new ConfirmRentInvoiced(invoiceId, periods), CancellationToken.None);

    private ListOpenRentPeriodsHandler PeriodHandler(ICurrentUser? user = null) =>
        new(new RentTestReadStore(_database), _orders, _invoiced, user ?? _user, _clock);
}
