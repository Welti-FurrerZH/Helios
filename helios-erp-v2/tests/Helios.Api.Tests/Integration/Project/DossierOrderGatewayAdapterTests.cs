using FluentAssertions;
using FluentResults;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Application.DossierIntegration;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using MediatR;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Project;

/// <summary>Adapter Dossier → Auftrag, Port P-3 (<c>Integration/Project/Business/DossierOrderGatewayAdapter.cs</c>).</summary>
public sealed class DossierOrderGatewayAdapterTests : IDisposable
{
    private static readonly Guid Dossier = Guid.Parse("5d0e0000-0000-4000-8000-0000000000d1");
    private static readonly Guid TargetDossier = Guid.Parse("5d0e0000-0000-4000-8000-0000000000d2");
    private static readonly Guid Quotation = Guid.Parse("5d0e0000-0000-4000-8000-0000000000f1");
    private static readonly Guid Department = Guid.Parse("5d0e0000-0000-4000-8000-0000000000b1");
    private static readonly Guid Branch = Guid.Parse("5d0e0000-0000-4000-8000-0000000000b2");
    private static readonly Guid Customer = Guid.Parse("5d0e0000-0000-4000-8000-0000000000c1");
    private static readonly Guid Main = Guid.Parse("5d0e0000-0000-4000-8000-000000000001");
    private static readonly Guid Sub1 = Guid.Parse("5d0e0000-0000-4000-8000-000000000011");
    private static readonly Guid Sub2 = Guid.Parse("5d0e0000-0000-4000-8000-000000000012");
    private static readonly Guid Other = Guid.Parse("5d0e0000-0000-4000-8000-000000000002");
    private static readonly Guid Third = Guid.Parse("5d0e0000-0000-4000-8000-000000000003");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ProjectBusinessAdapterTestServices _services;

    public DossierOrderGatewayAdapterTests()
    {
        _services = ProjectBusinessAdapterTestServices.Create(_sender);
    }

    private IDossierOrderGateway Gateway => _services.Get<IDossierOrderGateway>();

    public void Dispose() => _services.Dispose();

    private static OrderSummaryDto Order(Guid id, int number, string title, Guid? parentId = null, Guid? quotationId = null, uint version = 7, bool isDeleted = false) =>
        new(id, number, title, 15, new DateOnly(2026, 11, 20), Department, Branch, Customer, Dossier, quotationId, parentId, 2, version, isDeleted);

    private void MoveReturns(Guid orderId, params Guid[] subOrders) =>
        _sender.Send(new MoveOrderToDossier(orderId, TargetDossier), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<Guid>>(subOrders)));

    private IEnumerable<object?> SentRequests() => _sender.ReceivedCalls().Select(call => call.GetArguments()[0]);

    [Fact]
    public void Der_Adapter_meldet_verfuegbar()
    {
        Gateway.IsAvailable.Should().BeTrue();
        Gateway.GetType().Name.Should().Be("DossierOrderGatewayAdapter");
    }

    [Fact]
    public async Task List_fragt_den_Auftrag_und_uebersetzt_die_Kurzangaben()
    {
        _sender.Send(new ListOrdersOfDossier(Dossier), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<OrderSummaryDto>>(
            [
                Order(Main, 300_001, "Umzug Muster", quotationId: Quotation, version: 12),
                Order(Sub1, 300_002, "Nachlieferung", parentId: Main, isDeleted: true),
            ])));

        var result = await Gateway.ListAsync(Dossier, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Equal(
            new DossierOrderSummary(Main, 300_001, "Umzug Muster", 15, Customer, ParentOrderId: null, Quotation, Version: 12, IsDeleted: false),
            new DossierOrderSummary(Sub1, 300_002, "Nachlieferung", 15, Customer, Main, QuotationId: null, Version: 7, IsDeleted: true));
        SentRequests().Should().ContainSingle().Which.Should().Be(new ListOrdersOfDossier(Dossier));
    }

    [Fact]
    public async Task List_reicht_den_Fehler_des_Auftrags_unveraendert_durch()
    {
        var error = new UnauthorizedError();
        _sender.Send(Arg.Any<ListOrdersOfDossier>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<OrderSummaryDto>>(error)));

        var result = await Gateway.ListAsync(Dossier, CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }

    [Fact]
    public async Task Create_schickt_CreateOrder_mit_Dossier_und_Offerte_aber_ohne_Kunde_und_Bereich()
    {
        var created = Guid.NewGuid();
        _sender.Send(Arg.Any<CreateOrder>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok(created)));

        var result = await Gateway.CreateAsync(Dossier, Quotation, CancellationToken.None);

        result.Value.Should().Be(created);
        SentRequests().Should().ContainSingle().Which.Should().Be(new CreateOrder(Dossier, Quotation, CustomerId: null, DepartmentId: null, BranchId: null));
    }

    [Fact]
    public async Task Create_ohne_Offerte_legt_einen_leeren_Auftrag_im_Dossier_an()
    {
        _sender.Send(Arg.Any<CreateOrder>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok(Main)));

        await Gateway.CreateAsync(Dossier, quotationId: null, CancellationToken.None);

        SentRequests().Should().ContainSingle().Which.Should().Be(new CreateOrder(DossierId: Dossier));
    }

    [Fact]
    public async Task Create_reicht_die_Ablehnung_des_Auftrags_unveraendert_durch()
    {
        var error = IntegrationErrors.Unavailable("quotation_handover");
        _sender.Send(Arg.Any<CreateOrder>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Fail<Guid>(error)));

        var result = await Gateway.CreateAsync(Dossier, Quotation, CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }

    [Fact]
    public async Task Copy_schickt_CopyOrder_mit_Bereich_und_Sparte_des_Dossiers()
    {
        var copy = Guid.NewGuid();
        _sender.Send(new CopyOrder(Main, Department, Branch, true), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok(copy)));

        var result = await Gateway.CopyAsync(Main, Department, Branch, asSubOrder: true, CancellationToken.None);

        result.Value.Should().Be(copy);
        SentRequests().Should().ContainSingle().Which.Should().Be(new CopyOrder(Main, Department, Branch, AsSubOrder: true));
    }

    [Fact]
    public async Task Copy_reicht_die_Ablehnung_des_Auftrags_unveraendert_durch()
    {
        var error = new BusinessRuleError("Kopieren in einen anderen Bereich ist noch nicht möglich.");
        _sender.Send(Arg.Any<CopyOrder>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Fail<Guid>(error)));

        var result = await Gateway.CopyAsync(Main, Department, branchId: null, asSubOrder: false, CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }

    [Fact]
    public async Task Delete_schickt_DeleteOrder_mit_der_Versionsmarke_aus_der_Liste()
    {
        _sender.Send(Arg.Any<DeleteOrder>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok()));

        var result = await Gateway.DeleteAsync(Main, 42, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        SentRequests().Should().ContainSingle().Which.Should().Be(new DeleteOrder(Main, 42));
    }

    [Fact]
    public async Task Delete_reicht_einen_Versionskonflikt_unveraendert_durch()
    {
        var error = new ConflictError("Der Auftrag wurde inzwischen geändert.");
        _sender.Send(Arg.Any<DeleteOrder>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Fail(error)));

        var result = await Gateway.DeleteAsync(Main, 41, CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }

    [Fact]
    public async Task Move_ruft_den_Auftrag_je_gewaehltem_Auftrag_und_nimmt_dessen_Id_zu_den_Unterauftraegen()
    {
        MoveReturns(Main, Sub1, Sub2);
        MoveReturns(Other);

        var result = await Gateway.MoveAsync([Main, Other], TargetDossier, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Equal(Main, Sub1, Sub2, Other);
        SentRequests().Should().Equal(new MoveOrderToDossier(Main, TargetDossier), new MoveOrderToDossier(Other, TargetDossier));
    }

    [Fact]
    public async Task Move_meldet_jede_Id_einmal_auch_wenn_ein_Unterauftrag_selbst_gewaehlt_ist()
    {
        MoveReturns(Main, Sub1);
        MoveReturns(Sub1);

        var result = await Gateway.MoveAsync([Main, Sub1, Main], TargetDossier, CancellationToken.None);

        result.Value.Should().Equal(Main, Sub1);
        SentRequests().Should().Equal(new MoveOrderToDossier(Main, TargetDossier), new MoveOrderToDossier(Sub1, TargetDossier));
    }

    [Fact]
    public async Task Move_bricht_beim_ersten_Fehler_ab_und_reicht_ihn_unveraendert_durch()
    {
        var error = new BusinessRuleError("Das Zieldossier ist gesperrt.");
        MoveReturns(Main, Sub1);
        _sender.Send(new MoveOrderToDossier(Other, TargetDossier), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<Guid>>(error)));

        var result = await Gateway.MoveAsync([Main, Other, Third], TargetDossier, CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
        SentRequests().Should().Equal(new MoveOrderToDossier(Main, TargetDossier), new MoveOrderToDossier(Other, TargetDossier));
    }

    [Fact]
    public async Task Move_ohne_Auftraege_fragt_nicht_nach()
    {
        var result = await Gateway.MoveAsync([], TargetDossier, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
        _sender.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Mit_den_Adaptern_meldet_GetDossierCapabilities_Offerte_Auftraege_und_Suche_als_verfuegbar()
    {
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.IsAuthenticated.Returns(true);
        var handler = new GetDossierCapabilitiesHandler(
            _services.Get<IDossierQuotationReader>(),
            Gateway,
            _services.Get<IDossierRelatedSearch>(),
            currentUser);

        var result = await handler.Handle(new GetDossierCapabilities(), CancellationToken.None);

        result.Value.Should().Be(new DossierCapabilitiesDto(
            Quotations: true,
            Orders: true,
            RelatedSearch: true,
            Invoices: false,
            RentAccount: false,
            Documents: false));
    }

    [Fact]
    public async Task Die_Ersatz_Umsetzung_liefert_eine_leere_Liste_und_lehnt_alles_andere_ab()
    {
        var unavailable = new UnavailableDossierOrderGateway();

        unavailable.IsAvailable.Should().BeFalse();
        (await unavailable.ListAsync(Dossier, CancellationToken.None)).Value.Should().BeEmpty();

        IResultBase[] failures =
        [
            await unavailable.CreateAsync(Dossier, Quotation, CancellationToken.None),
            await unavailable.CopyAsync(Main, Department, Branch, false, CancellationToken.None),
            await unavailable.DeleteAsync(Main, 1, CancellationToken.None),
            await unavailable.MoveAsync([Main], TargetDossier, CancellationToken.None),
        ];
        foreach (var failure in failures)
        {
            var error = failure.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Which;
            error.Code.Should().Be(ErrorCodes.BusinessRule.ResourceUnavailable);
            error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("integration.dossier_order_gateway.unavailable");
        }

        _sender.ReceivedCalls().Should().BeEmpty();
    }
}
