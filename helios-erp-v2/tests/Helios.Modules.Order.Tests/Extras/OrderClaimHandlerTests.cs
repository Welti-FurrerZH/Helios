using FluentAssertions;
using Helios.Modules.Order.Application.Claims;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Tests.Orders;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Order.Tests.Extras;

/// <summary>Reiter «Schadenfall» (Paket 7): Liste mit Journal, Neu, Ändern nach R-40, Löschen, Rechte.</summary>
public sealed class OrderClaimHandlerTests : OrderHandlerTestBase
{
    private static readonly DateOnly Received = new(2026, 11, 2);

    private static OrderClaimData Data(int status = 0, DateOnly? statusDate = null, decimal payment = 0m) => new()
    {
        InsuranceReferenceNo = "VS-2026-17",
        ClaimTypeNumber = 2,
        OriginatorNumber = 1,
        InsuranceTypeNumber = 3,
        FranchiseTypeNumber = 1,
        CoverageTypeNumber = 2,
        ClaimDate = Received,
        InsuranceSum = 20_000m,
        ClaimAmount = 1_250.50m,
        Compensation = 1_000m,
        ClaimPayment = payment,
        StatusDate = statusDate,
        StatusNumber = status,
        Description = "Kratzer am Schrank",
    };

    [Fact]
    public async Task Neu_mit_Statusdatum_schreibt_den_ersten_Journaleintrag()
    {
        var order = await SeedOrderAsync();

        var result = await new AddOrderClaimHandler(Orders, Claims, Guard(OrderTestUser.Editor()), OrderTestUser.Editor())
            .Handle(new AddOrderClaim(order.Id.Value, Data(status: 1, statusDate: Received)), default);

        result.IsSuccess.Should().BeTrue();
        var claim = Claims.All.Single();
        claim.Journal.Should().ContainSingle().Which.StatusNumber.Should().Be(1);
        claim.ClaimAmount.Should().Be(1_250.50m);
    }

    [Fact]
    public async Task Aendern_von_Status_oder_Auszahlung_fuehrt_das_Journal_nach_R40()
    {
        var order = await SeedOrderAsync();
        var claim = OrderClaim.Create(OrderClaimId.New(), order.Id, Data(status: 1, statusDate: Received));
        await Claims.AddAsync(claim);
        var handler = new UpdateOrderClaimHandler(Orders, Claims, Guard(OrderTestUser.Editor()), OrderTestUser.Editor());

        var paid = await handler.Handle(new UpdateOrderClaim(order.Id.Value, claim.Id.Value, claim.Version, Data(status: 2, statusDate: new DateOnly(2026, 11, 20), payment: 900m)), default);
        var unchanged = await handler.Handle(new UpdateOrderClaim(order.Id.Value, claim.Id.Value, claim.Version, Data(status: 2, statusDate: new DateOnly(2026, 11, 20), payment: 900m) with { Description = "nur Text" }), default);

        paid.IsSuccess.Should().BeTrue();
        unchanged.IsSuccess.Should().BeTrue();
        claim.OrderedJournal.Select(entry => (entry.StatusNumber, entry.ClaimPayment)).Should().Equal((1, 0m), (2, 900m));
        claim.Description.Should().Be("nur Text");
    }

    [Fact]
    public async Task Die_Liste_zeigt_laufende_Nummern_und_das_Journal()
    {
        var order = await SeedOrderAsync();
        await Claims.AddAsync(OrderClaim.Create(OrderClaimId.New(), order.Id, Data(status: 1, statusDate: Received)));
        await Claims.AddAsync(OrderClaim.Create(OrderClaimId.New(), order.Id, Data() with { InsuranceReferenceNo = "VS-2" }));
        var reader = OrderTestUser.Reader();

        var list = await new ListOrderClaimsHandler(Orders, Claims, Guard(reader), reader).Handle(new ListOrderClaims(order.Id.Value), default);

        list.IsSuccess.Should().BeTrue();
        list.Value.IsEditable.Should().BeFalse();
        list.Value.Claims.Select(claim => (claim.Number, claim.InsuranceReferenceNo)).Should().Equal((1, "VS-2026-17"), (2, "VS-2"));
        list.Value.Claims[0].Journal.Should().ContainSingle().Which.StatusDate.Should().Be(Received);
    }

    [Fact]
    public async Task Loeschen_verlangt_die_gelesene_Versionsmarke()
    {
        var order = await SeedOrderAsync();
        var claim = OrderClaim.Create(OrderClaimId.New(), order.Id, Data());
        await Claims.AddAsync(claim);
        var handler = new DeleteOrderClaimHandler(Orders, Claims, Guard(OrderTestUser.Editor()), OrderTestUser.Editor());

        var stale = await handler.Handle(new DeleteOrderClaim(order.Id.Value, claim.Id.Value, claim.Version + 1), default);
        var deleted = await handler.Handle(new DeleteOrderClaim(order.Id.Value, claim.Id.Value, claim.Version), default);

        stale.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        deleted.IsSuccess.Should().BeTrue();
        claim.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task Gesperrter_Kunde_sperrt_den_Schadenfall()
    {
        var customer = Customers.Add(isBlocked: true);
        var order = await SeedOrderAsync(customerId: customer.Id);

        var result = await new AddOrderClaimHandler(Orders, Claims, Guard(OrderTestUser.Editor()), OrderTestUser.Editor())
            .Handle(new AddOrderClaim(order.Id.Value), default);

        RuleOf(result).Should().Be("order.order.customer_blocked");
        Claims.All.Should().BeEmpty();
    }

    [Fact]
    public void Der_Validator_lehnt_negative_Betraege_ab()
    {
        var result = new UpdateOrderClaimValidator().Validate(new UpdateOrderClaim(
            Guid.NewGuid(),
            Guid.NewGuid(),
            0,
            Data() with { ClaimAmount = -5m, Compensation = 1.005m }));

        result.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo("Data.ClaimAmount", "Data.Compensation");
    }
}
