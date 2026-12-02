using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Rental;
using Helios.Modules.Project.Application.DossierIntegration;
using Helios.Modules.Project.Application.DossierOrders;
using Helios.Modules.Project.Application.Dossiers;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Models;
using MediatR;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Warehouse.Rental;

/// <summary>
/// Adapter Mietkonto → Dossier und → Rechnung (<c>RentDossierDirectoryAdapter.cs</c>, <c>RentInvoicedPeriodsAdapter.cs</c>;
/// ME 6.3, VM-4).
/// </summary>
public sealed class RentDossierAndInvoicedPeriodsAdapterTests : IDisposable
{
    private static readonly Guid Department = Guid.Parse("7f320000-0000-4000-8000-0000000000b1");
    private static readonly Guid Order = Guid.Parse("7f320000-0000-4000-8000-0000000000a1");
    private static readonly Guid First = Guid.Parse("7f320000-0000-4000-8000-0000000000d1");
    private static readonly Guid Second = Guid.Parse("7f320000-0000-4000-8000-0000000000d2");
    private static readonly Guid Clerk = Guid.Parse("7f320000-0000-4000-8000-0000000000e1");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly RentalAdapterTestServices _services;

    public RentDossierAndInvoicedPeriodsAdapterTests()
    {
        _services = RentalAdapterTestServices.Create(_sender);
    }

    private IRentDossierDirectory Dossiers => _services.Get<IRentDossierDirectory>();

    private IRentInvoicedPeriods Invoiced => _services.Get<IRentInvoicedPeriods>();

    public void Dispose() => _services.Dispose();

    private static DossierOptionDto Option(Guid id, long number) =>
        new(id, number, "Dossier " + number, "Kunde", Department, null, DossierState.Open, null, true, false, null);

    private static DossierSummaryDto Summary(Guid id, long number, bool isLocked = false) =>
        new(id, number, "Dossier " + number, string.Empty, string.Empty, Department, null, Guid.NewGuid(), new BusinessResponsibles(Clerk, null, null),
            null, null, true, true, null, isLocked, false);

    [Fact]
    public void Die_Adapter_melden_verfuegbar()
    {
        Dossiers.IsAvailable.Should().BeTrue();
        Dossiers.GetType().Name.Should().Be("RentDossierDirectoryAdapter");
        Invoiced.IsAvailable.Should().BeTrue();
        Invoiced.GetType().Name.Should().Be("RentInvoicedPeriodsAdapter");
    }

    [Fact]
    public async Task Checklisten_der_Auftraege_und_Verknuepfung_mit_unveraenderten_Fehlern()
    {
        var checklist = Guid.NewGuid();
        _sender.Send(Arg.Any<GetOrderChecklistFlags>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<OrderChecklistFlagsDto>>([new OrderChecklistFlagsDto(Order, First, checklist, true, false)])));
        var locked = new BusinessRuleError("project.dossier.locked", "gesperrt");
        _sender.Send(new EnsureDossierOrderLink(Second, Order, checklist), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<Guid>(locked)));
        _sender.Send(new EnsureDossierOrderLink(First, Order, checklist), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(Guid.NewGuid())));

        (await Dossiers.GetOrderChecklistsAsync([Order, Order, Guid.Empty], CancellationToken.None))
            .Should().Equal(new RentOrderChecklist(Order, First, checklist));
        (await Dossiers.EnsureOrderLinkAsync(First, Order, checklist, CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await Dossiers.EnsureOrderLinkAsync(Second, Order, checklist, CancellationToken.None)).Errors.Should().ContainSingle().Which.Should().BeSameAs(locked);
    }

    [Fact]
    public async Task Suche_nur_offener_Dossiers_mit_Kurzangaben_in_der_Reihenfolge_der_Seite()
    {
        _sender.Send(Arg.Any<SearchDossierOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(PagedResult<DossierOptionDto>.Create([Option(Second, 2), Option(First, 1)], 2, 25, 27))));
        _sender.Send(Arg.Any<GetDossierSummaries>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<DossierSummaryDto>>([Summary(First, 1), Summary(Second, 2, isLocked: true)])));

        var page = await Dossiers.SearchOpenAsync("umzug", Department, 2, 25, CancellationToken.None);

        page.TotalCount.Should().Be(27);
        page.Items.Select(dossier => dossier.Id).Should().Equal(Second, First);
        page.Items[0].Should().BeEquivalentTo(new { Id = Second, Number = 2L, ResponsibleUserId = (Guid?)Clerk, IsLocked = true, IsOpen = true });
        _sender.ReceivedCalls().First().GetArguments()[0].Should().Be(new SearchDossierOptions("umzug", Department, true, 2, 25));

        await Dossiers.SearchOpenAsync(null, Guid.Empty, 1, 25, CancellationToken.None);
        _sender.ReceivedCalls().Select(call => call.GetArguments()[0]).OfType<SearchDossierOptions>().Last().DepartmentId.Should().BeNull();
    }

    [Fact]
    public async Task Fakturiert_bis_je_Position_in_Teilen_zu_200_Fehler_brechen_ab()
    {
        var line = Guid.NewGuid();
        var invoice = Guid.NewGuid();
        _sender.Send(Arg.Any<ListRentLineBillings>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<RentLineBillingDto>>([new RentLineBillingDto(line, new DateOnly(2026, 10, 31), invoice, true)])));

        var result = await Invoiced.GetAsync([.. Enumerable.Range(0, 400).Select(_ => Guid.NewGuid())], CancellationToken.None);

        result.Should().HaveCount(2).And.AllBeEquivalentTo(new RentLineBilling(line, new DateOnly(2026, 10, 31), invoice, true));
        _sender.ReceivedCalls().Should().HaveCount(2);

        _sender.Send(Arg.Any<ListRentLineBillings>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<RentLineBillingDto>>(new UnauthorizedError())));
        var act = () => Invoiced.GetAsync([line], CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*ListRentLineBillings*");
    }
}
