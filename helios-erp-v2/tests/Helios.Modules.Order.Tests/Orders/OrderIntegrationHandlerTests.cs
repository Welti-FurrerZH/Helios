using FluentAssertions;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helios.Modules.Order.Tests.Orders;

/// <summary>Angebote an Dossier, Offerte und Finanzen (Vertrag 2.4, V-14) und die Sperren (IOrderAccessGuard).</summary>
public sealed class OrderIntegrationHandlerTests : OrderHandlerTestBase
{
    private ReconcileQuotationLinksHandler ReconcileHandler(OrderTestUser user, IQuotationHandoverSource? quotations = null) =>
        new(Orders, quotations ?? Quotations, user, Clock, NullLogger<ReconcileQuotationLinksHandler>.Instance);

    [Fact]
    public async Task Die_Auftraege_eines_Dossiers_samt_Unterauftraegen_mit_Anzahl_Etappen()
    {
        var dossier = Guid.NewGuid();
        var main = await SeedOrderAsync(dossierId: dossier, number: 300_002);
        var sub = await SeedOrderAsync(dossierId: dossier, number: 300_001, parentId: main.Id);
        await SeedOrderAsync(dossierId: Guid.NewGuid(), number: 300_003);
        await SeedTaskAsync(main);
        await SeedTaskAsync(main, number: 2);
        var deleted = await SeedOrderAsync(dossierId: dossier, number: 300_004);
        Orders.Remove(deleted);

        var result = await new ListOrdersOfDossierHandler(Orders, Tasks, OrderTestUser.SignedInOnly()).Handle(new ListOrdersOfDossier(dossier), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(summary => summary.Number).Should().Equal(300_001, 300_002);
        result.Value[0].ParentOrderId.Should().Be(main.Id.Value);
        result.Value[0].TaskCount.Should().Be(0);
        result.Value[1].TaskCount.Should().Be(2);
        result.Value[1].Should().BeEquivalentTo(new
        {
            Id = main.Id.Value,
            main.Title,
            Status = 15,
            main.OrderDate,
            DepartmentId = Zurich,
            main.CustomerId,
            DossierId = (Guid?)dossier,
            IsDeleted = false,
        });
        sub.Id.Value.Should().Be(result.Value[0].Id);
    }

    [Fact]
    public async Task Die_Auftraege_einer_Offerte()
    {
        var quotation = Guid.NewGuid();
        var order = await SeedOrderAsync(quotationId: quotation);
        await SeedOrderAsync(number: 300_002);

        var result = await new ListOrdersOfQuotationHandler(Orders, Tasks, OrderTestUser.SignedInOnly()).Handle(new ListOrdersOfQuotation(quotation), default);
        var anonymous = await new ListOrdersOfQuotationHandler(Orders, Tasks, OrderTestUser.Anonymous()).Handle(new ListOrdersOfQuotation(quotation), default);

        result.Value.Should().ContainSingle().Which.QuotationId.Should().Be(quotation);
        result.Value.Single().Id.Should().Be(order.Id.Value);
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Die_Suche_des_Dossiers_verlangt_Limit_plus_1_und_uebergibt_die_Kriterien_getrimmt()
    {
        Orders.DossierIdsToFind = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        var criteria = new OrderDossierCriteria(300_000, 300_999, "  Umzug ", null, null, null, 12.5m, 2, null, " Basel ", "Zürich", null);

        var result = await new FindDossierIdsByOrderCriteriaHandler(Orders, OrderTestUser.SignedInOnly())
            .Handle(new FindDossierIdsByOrderCriteria(criteria, 2), default);

        result.Value.Should().HaveCount(3, "Limit + 1 zeigt dem Dossier, dass es mehr gibt");
        Orders.LastDossierLimit.Should().Be(3);
        Orders.LastDossierSearch.Should().BeEquivalentTo(new OrderDossierSearch
        {
            OrderNumberFrom = 300_000,
            OrderNumberTo = 300_999,
            OrderTitle = "Umzug",
            VolumeM3 = 12.5m,
            CarrierType = 2,
            EtaCity = "Basel",
            LoadingCity = "Zürich",
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10_001)]
    public void Der_Validator_begrenzt_das_Limit(int limit)
    {
        var criteria = new OrderDossierCriteria(null, null, null, null, null, null, null, null, null, null, null, null);

        var result = new FindDossierIdsByOrderCriteriaValidator().Validate(new FindDossierIdsByOrderCriteria(criteria, limit));

        result.Errors.Should().ContainSingle().Which.PropertyName.Should().Be(nameof(FindDossierIdsByOrderCriteria.Limit));
    }

    [Fact]
    public async Task Die_Angaben_fuer_das_Abschlussdatum_des_Dossiers()
    {
        Orders.Facts = new OrderDossierFacts(2, new DateOnly(2027, 1, 15));

        var result = await new GetDossierOrderFactsHandler(Orders, OrderTestUser.SignedInOnly()).Handle(new GetDossierOrderFacts(Guid.NewGuid()), default);

        result.Value.Should().Be(new DossierOrderFactsDto(2, new DateOnly(2027, 1, 15)));
    }

    [Fact]
    public async Task Ob_ein_Auftrag_die_Waehrung_verwendet()
    {
        await SeedOrderAsync(currencyId: TestCurrencyRates.Eur, exchangeRate: 0.95m);
        var handler = new IsCurrencyUsedHandler(Orders, OrderTestUser.SignedInOnly());

        (await handler.Handle(new IsCurrencyUsed(TestCurrencyRates.Eur), default)).Value.Should().BeTrue();
        (await handler.Handle(new IsCurrencyUsed(Guid.NewGuid()), default)).Value.Should().BeFalse();
        (await handler.Handle(new IsCurrencyUsed(Guid.Empty), default)).Value.Should().BeFalse();
    }

    [Fact]
    public async Task Der_Abgleich_meldet_lebende_Auftraege_und_kuerzlich_geloeschte_und_zaehlt()
    {
        var live = await SeedOrderAsync(quotationId: Guid.NewGuid());
        var deleted = await SeedOrderAsync(number: 300_002, quotationId: Guid.NewGuid());
        Orders.Remove(deleted);
        await SeedOrderAsync(number: 300_003);

        var result = await ReconcileHandler(new OrderTestUser(OrderAdministratorPermission.Key)).Handle(new ReconcileQuotationLinks(), default);

        result.Value.Should().Be(new ReconcileQuotationLinksResult(Marked: 1, Released: 1, Failed: 0));
        Quotations.Marked.Should().Equal((live.QuotationId!.Value, live.Id.Value));
        Quotations.Released.Should().Equal((deleted.QuotationId!.Value, deleted.Id.Value));
    }

    [Fact]
    public async Task Der_Abgleich_zaehlt_gescheiterte_Meldungen_und_verlangt_den_Administrator()
    {
        await SeedOrderAsync(quotationId: Guid.NewGuid());
        Quotations.FailMessages = true;

        var failed = await ReconcileHandler(new OrderTestUser(OrderAdministratorPermission.Key)).Handle(new ReconcileQuotationLinks(), default);
        var forbidden = await ReconcileHandler(OrderTestUser.Editor()).Handle(new ReconcileQuotationLinks(), default);
        var unavailable = await ReconcileHandler(new OrderTestUser(OrderAdministratorPermission.Key), new UnavailableQuotationHandoverSource())
            .Handle(new ReconcileQuotationLinks(), default);

        failed.Value.Should().Be(new ReconcileQuotationLinksResult(0, 0, 1));
        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        unavailable.Value.Should().Be(new ReconcileQuotationLinksResult(0, 0, 0));
    }

    // -----------------------------------------------------------------------
    // IOrderAccessGuard (R-33, R-34; Vertrag 2.9)
    // -----------------------------------------------------------------------

    [Fact]
    public async Task Der_Waechter_verlangt_das_Aenderungsrecht()
    {
        var order = await SeedOrderAsync();

        var result = await Guard(OrderTestUser.Reader()).EnsureEditableAsync(order, default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Theory]
    [InlineData(false, true, false, "order.order.dossier_locked")]
    [InlineData(true, false, false, "order.order.dossier_locked")]
    [InlineData(true, true, true, "order.order.dossier_deleted")]
    [InlineData(true, true, false, null)]
    public async Task Der_Waechter_sperrt_nach_dem_Zustand_des_Dossiers(bool isActive, bool isOpen, bool isDeleted, string? rule)
    {
        var dossier = Dossiers.Add(null, Zurich, isActive: isActive, isOpen: isOpen, isDeleted: isDeleted);
        var order = await SeedOrderAsync(dossierId: dossier.Id);

        var result = await Guard(OrderTestUser.Editor()).EnsureEditableAsync(order, default);

        RuleOf(result).Should().Be(rule);
        result.IsSuccess.Should().Be(rule is null);
    }

    [Fact]
    public async Task Ohne_angeschlossenes_Dossier_und_ohne_Kunden_ruhen_R33_und_R34()
    {
        var customer = Customers.Add(isBlocked: true);
        var dossier = Dossiers.Add(customer.Id, Zurich, isActive: false);
        var order = await SeedOrderAsync(customer.Id, dossier.Id);
        Dossiers.IsAvailable = false;
        Customers.IsAvailable = false;

        var result = await Guard(OrderTestUser.Editor()).EnsureEditableAsync(order, default);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Ein_unbekanntes_Dossier_und_ein_unbekannter_Kunde_sperren_nicht()
    {
        var order = await SeedOrderAsync(Guid.NewGuid(), Guid.NewGuid());

        var result = await Guard(OrderTestUser.Editor()).EnsureEditableAsync(order, default);

        result.IsSuccess.Should().BeTrue();
    }
}
