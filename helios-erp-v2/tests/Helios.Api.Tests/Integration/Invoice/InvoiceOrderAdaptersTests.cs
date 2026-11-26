using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Application.Integration.Invoicing;
using Helios.Modules.Order.Application.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;

namespace Helios.Api.Tests.Integration.Invoice;

/// <summary>
/// Adapter Rechnung → Auftrag und Rückmeldung, Ports P-R1 und P-R9
/// (<c>Integration/Invoice/Orders/</c>): übersetzen und bündeln, ohne Fachregel.
/// </summary>
public sealed class InvoiceOrderAdaptersTests : IDisposable
{
    private static readonly Guid Dossier = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7001");
    private static readonly Guid Order = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7002");
    private static readonly Guid TaskA = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7003");
    private static readonly Guid Invoice = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7004");
    private static readonly Guid Packer = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7005");
    private static readonly Guid Driver = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7006");
    private static readonly Guid PackerItem = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7007");

    // Zeit ohne Lager (Entwurf Rechnung 8.6): Verkauf ab 15, Miete ab 16 (zur Unterscheidung im Test).
    private readonly InvoiceAdapterTestServices _services = new(
        ("Helios:Invoice:SalesBillableFromStatus", "15"),
        ("Helios:Invoice:RentBillableFromStatus", "16"));

    private IInvoiceOrderGateway Gateway => _services.Get<IInvoiceOrderGateway>();

    private IInvoiceFeedbackSource Feedback => _services.Get<IInvoiceFeedbackSource>();

    public void Dispose() => _services.Dispose();

    private static BillablePositionDto Position(Guid taskId) => new()
    {
        PositionId = Guid.NewGuid(),
        OrderId = Order,
        OrderNumber = 300_001,
        TaskId = taskId,
        TaskNumber = 1,
        TaskDateFrom = new DateOnly(2026, 12, 1),
        Sequence = 1,
        ItemId = PackerItem,
        ItemNumber = "D-100",
        ItemName = "Mitarbeiter",
        UnitNumber = 3,
        Kind = PriceLineKind.Service,
        GroupTypeNumber = 2,
        IsWarehouseRent = false,
        IsDiscountAllowed = true,
        IsFlatPrice = false,
        Quantity = 2m,
        DeliveredQuantity = 0m,
        Factor = 4m,
        UnitPrice = 95m,
        UnitPriceForeign = 0m,
        DiscountPercent = 5m,
        Status = 30,
    };

    [Fact]
    public void Die_Adapter_melden_verfuegbar()
    {
        Gateway.IsAvailable.Should().BeTrue();
        Gateway.GetType().Name.Should().Be("InvoiceOrderGatewayAdapter");
        Feedback.IsAvailable.Should().BeTrue();
        Feedback.GetType().Name.Should().Be("InvoiceFeedbackSourceAdapter");
    }

    [Fact]
    public async Task Etappen_mit_den_Untergrenzen_aus_den_Einstellungen_der_Rechnung()
    {
        _services.Answer<ListBillableTasks, IReadOnlyList<BillableTaskDto>>(_ =>
            [new BillableTaskDto(TaskA, Order, 300_001, 2, new DateOnly(2026, 12, 1), [PriceLineKind.Service, PriceLineKind.Sales], true)]);

        var tasks = await Gateway.ListBillableTasksAsync(Dossier, Order, Invoice, CancellationToken.None);

        tasks.Value.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new BillableTask(TaskA, Order, 300_001, 2, new DateOnly(2026, 12, 1), [PriceLineKind.Service, PriceLineKind.Sales], true));
        _services.Sent<ListBillableTasks>().Should().ContainSingle()
            .Which.Should().Be(new ListBillableTasks(Dossier, Order, Invoice, new BillingThresholds(15, 16)));
    }

    [Fact]
    public async Task Positionen_in_Paketen_zu_200_Etappen_uebersetzt_Fehler_gehen_durch()
    {
        var taskIds = InvoiceAdapterTestServices.Ids(201);
        _services.Answer<ListBillablePositions, IReadOnlyList<BillablePositionDto>>(query => query.TaskIds.Select(Position).ToList());

        var positions = await Gateway.GetBillablePositionsAsync(taskIds, Invoice, CancellationToken.None);

        positions.Value.Should().HaveCount(201);
        positions.Value[0].Should().BeEquivalentTo(new
        {
            TaskId = taskIds[0],
            OrderId = Order,
            ItemId = PackerItem,
            ItemNumber = "D-100",
            Kind = PriceLineKind.Service,
            Quantity = 2m,
            Factor = 4m,
            UnitPrice = 95m,
            DiscountPercent = 5m,
            Status = 30,
        });
        var sent = _services.Sent<ListBillablePositions>();
        sent.Select(query => query.TaskIds.Count).Should().Equal(200, 1);
        sent.Should().OnlyContain(query => query.ForInvoiceId == Invoice && query.Thresholds == new BillingThresholds(15, 16));

        _services.Fails<ListBillablePositions, IReadOnlyList<BillablePositionDto>>(new UnauthorizedError());
        (await Gateway.GetBillablePositionsAsync([TaskA], null, CancellationToken.None)).HasError<UnauthorizedError>().Should().BeTrue();
    }

    [Fact]
    public async Task Kopfangaben_uebersetzt_ein_Fehler_bricht_ab()
    {
        _services.Answer<GetOrderInvoicingHeaders, IReadOnlyList<OrderInvoicingHeaderDto>>(_ =>
        [
            new OrderInvoicingHeaderDto
            {
                OrderId = Order, Number = 300_001, DossierId = Dossier, DepartmentId = Guid.NewGuid(), Title = "Umzug", CustomerReference = "Ref 7",
                Status = 30, PaymentTermNumber = 3, DeliveryTypeNumber = 2, ExchangeRate = 1m, DiscountPercent = 5m, Discount2Percent = 1m,
                Discount3Percent = 0m, Discount4Percent = 0m, IsFlatRate = true, FlatTotal = 1200m, FlatTotalForeign = 0m, IsDeleted = false,
            },
        ]);

        var headers = await Gateway.GetOrderHeadersAsync([Order, Order, Guid.Empty], CancellationToken.None);

        headers.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            OrderId = Order, Number = 300_001, DossierId = (Guid?)Dossier, CustomerReference = "Ref 7", PaymentTermNumber = 3, DeliveryTypeNumber = 2,
            DiscountPercent = 5m, Discount2Percent = 1m, IsFlatRate = true, FlatTotal = 1200m, IsDeleted = false,
        });
        _services.Sent<GetOrderInvoicingHeaders>().Should().ContainSingle().Which.OrderIds.Should().Equal(Order);

        _services.Fails<GetOrderInvoicingHeaders, IReadOnlyList<OrderInvoicingHeaderDto>>(new UnauthorizedError());
        var act = () => Gateway.GetOrderHeadersAsync([Order], CancellationToken.None);
        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain(nameof(GetOrderInvoicingHeaders));
    }

    [Fact]
    public async Task Speichern_eines_Entwurfs_ist_ein_Befehl_ueber_200_Ids_mehrere_ohne_Ids_keiner()
    {
        _services.Outcome<SyncInvoicePositions>(_ => Result.Ok());
        var reserve = InvoiceAdapterTestServices.Ids(250);
        var release = InvoiceAdapterTestServices.Ids(3);

        (await Gateway.SyncAsync(Invoice, [], [], 35, CancellationToken.None)).IsSuccess.Should().BeTrue();
        _services.SentCount.Should().Be(0);

        (await Gateway.SyncAsync(Invoice, reserve, release, 35, CancellationToken.None)).IsSuccess.Should().BeTrue();

        var sent = _services.Sent<SyncInvoicePositions>();
        sent.Should().HaveCount(2);
        sent.Should().OnlyContain(command => command.InvoiceId == Invoice && command.Status == 35);
        sent[0].ReservePositionIds.Should().Equal(reserve.Take(200));
        sent[0].ReleasePositionIds.Should().Equal(release);
        sent[1].ReservePositionIds.Should().Equal(reserve.Skip(200));
        sent[1].ReleasePositionIds.Should().BeEmpty();
    }

    [Fact]
    public async Task Die_Ablehnung_des_Auftrags_geht_unveraendert_an_die_Rechnung_und_beendet_den_Aufruf()
    {
        var taken = InvoicingRules.PositionTaken(1);
        _services.Outcome<SyncInvoicePositions>(_ => Result.Fail(taken));
        _services.Outcome<MarkInvoiced>(_ => Result.Fail(taken));

        var sync = await Gateway.SyncAsync(Invoice, InvoiceAdapterTestServices.Ids(250), [], 35, CancellationToken.None);
        var mark = await Gateway.MarkInvoicedAsync(InvoiceAdapterTestServices.Ids(250), Invoice, 45, CancellationToken.None);

        sync.Errors.Should().ContainSingle().Which.Should().BeSameAs(taken);
        mark.Errors.Should().ContainSingle().Which.Should().BeSameAs(taken);
        _services.Sent<SyncInvoicePositions>().Should().ContainSingle("nach dem ersten Fehler folgt kein weiteres Paket");
        _services.Sent<MarkInvoiced>().Should().ContainSingle();
    }

    [Fact]
    public async Task Abschliessen_Freigeben_und_Schliessen_rufen_die_Befehle_des_Auftrags()
    {
        _services.Outcome<MarkInvoiced>(_ => Result.Ok());
        _services.Outcome<ReleaseInvoicePositions>(_ => Result.Ok());
        _services.Outcome<MarkTasksAsInvoiced>(_ => Result.Ok());
        var positions = InvoiceAdapterTestServices.Ids(2);

        (await Gateway.MarkInvoicedAsync(positions, Invoice, 45, CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await Gateway.ReleaseAsync(Invoice, CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await Gateway.MarkClosedAsync([TaskA], Invoice, CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await Gateway.MarkInvoicedAsync([], Invoice, 45, CancellationToken.None)).IsSuccess.Should().BeTrue();

        var marked = _services.Sent<MarkInvoiced>().Should().ContainSingle().Subject;
        marked.PositionIds.Should().Equal(positions);
        (marked.InvoiceId, marked.Status).Should().Be((Invoice, 45));
        _services.Sent<ReleaseInvoicePositions>().Should().Equal(new ReleaseInvoicePositions(Invoice));
        var closed = _services.Sent<MarkTasksAsInvoiced>().Should().ContainSingle().Subject;
        closed.TaskIds.Should().Equal(TaskA);
        closed.InvoiceId.Should().Be(Invoice);
    }

    [Fact]
    public async Task Bezuege_auf_Entwuerfe_und_Suche_ueber_Kriterien_des_Auftrags()
    {
        var found = InvoiceAdapterTestServices.Ids(4);
        _services.Answer<ListDraftInvoiceReferences, IReadOnlyList<Guid>>(_ => [Invoice]);
        _services.Answer<FindDossierIdsByOrderCriteria, IReadOnlyList<Guid>>(_ => found);

        var drafts = await Gateway.ListDraftInvoiceReferencesAsync(CancellationToken.None);
        var dossiers = await Gateway.FindDossierIdsAsync(
            new InvoiceOrderCriteria("Ref 7", 12.5m, 3, "Basel", "Rotterdam", "Bern", "Genf"), 3, CancellationToken.None);

        drafts.Should().Equal(Invoice);
        dossiers.Should().Equal(found.Take(3), "der Auftrag liefert «Limit + 1», der Port verspricht höchstens «Limit»");
        _services.Sent<FindDossierIdsByOrderCriteria>().Should().ContainSingle().Which.Should().Be(new FindDossierIdsByOrderCriteria(
            new OrderDossierCriteria(null, null, null, null, null, "Ref 7", 12.5m, 3, "Basel", "Rotterdam", "Bern", "Genf"), 3));

        _services.Fails<ListDraftInvoiceReferences, IReadOnlyList<Guid>>(new UnauthorizedError());
        var act = () => Gateway.ListDraftInvoiceReferencesAsync(CancellationToken.None);
        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    // ---- Rückmeldung (P-R9) ------------------------------------------------------------------

    [Fact]
    public async Task Stunden_je_Funktion_werden_ueber_die_Id_der_Funktion_mit_dem_Artikel_verbunden()
    {
        _services.Answer<ListReportedHours, IReadOnlyList<ReportedHoursDto>>(_ =>
        [
            new ReportedHoursDto(TaskA, Packer, 1, 3, 24m, 0m),
            new ReportedHoursDto(TaskA, Driver, 1, 1, 7.5m, 0m),
            new ReportedHoursDto(TaskA, null, 2, 1, 6m, 40m),
        ]);
        _services.Answer<ListServiceItemsByFunctions, IReadOnlyList<FunctionServiceItemDto>>(_ => [new FunctionServiceItemDto(Packer, PackerItem, false)]);

        var lines = await Feedback.GetServiceLinesAsync([TaskA, TaskA], CancellationToken.None);

        lines.Should().Equal(new FeedbackLine(TaskA, PackerItem, 8m, 3m, FeedbackLineKind.Service));
        _services.Sent<ListReportedHours>().Should().ContainSingle().Which.Should().BeEquivalentTo(new { TaskIds = new[] { TaskA }, ForInvoiceId = (Guid?)null });
        _services.Sent<ListServiceItemsByFunctions>().Should().ContainSingle().Which.FunctionIds.Should().BeEquivalentTo([Packer, Driver]);
        _services.SentCount.Should().Be(2, "je Aufruf zwei Abfragen für alle Etappen, nie je Zeile");
    }

    [Fact]
    public async Task Ohne_Rueckmeldung_keine_Zeile_und_keine_Frage_an_die_Artikel_ein_Fehler_bricht_ab()
    {
        _services.Answer<ListReportedHours, IReadOnlyList<ReportedHoursDto>>(_ => []);

        (await Feedback.GetServiceLinesAsync(InvoiceAdapterTestServices.Ids(201), CancellationToken.None)).Should().BeEmpty();

        _services.Sent<ListReportedHours>().Select(query => query.TaskIds.Count).Should().Equal(200, 1);
        _services.Sent<ListServiceItemsByFunctions>().Should().BeEmpty();

        _services.Fails<ListReportedHours, IReadOnlyList<ReportedHoursDto>>(new UnauthorizedError());
        var act = () => Feedback.GetServiceLinesAsync([TaskA], CancellationToken.None);
        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain(ErrorCodes.Security.Unauthorized);
    }
}
