using FluentAssertions;
using FluentResults;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Shared.Application.Errors;
using MediatR;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Project;

/// <summary>Adapter Dossier → Auftrag, Port P-5 (<c>Integration/Project/Business/DossierClosingFactsAdapter.cs</c>).</summary>
public sealed class DossierClosingFactsAdapterTests : IDisposable
{
    private static readonly Guid Dossier = Guid.Parse("7f200000-0000-4000-8000-0000000000d1");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ProjectBusinessAdapterTestServices _services;

    public DossierClosingFactsAdapterTests()
    {
        _services = ProjectBusinessAdapterTestServices.Create(_sender);
    }

    private IDossierClosingFacts Facts => _services.Get<IDossierClosingFacts>();

    public void Dispose() => _services.Dispose();

    private void FactsAre(int orderCount, DateOnly? latestTaskDate) =>
        _sender.Send(new GetDossierOrderFacts(Dossier), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(new DossierOrderFactsDto(orderCount, latestTaskDate))));

    [Fact]
    public void Der_Adapter_meldet_verfuegbar()
    {
        Facts.IsAvailable.Should().BeTrue();
        Facts.GetType().Name.Should().Be("DossierClosingFactsAdapter");
    }

    [Fact]
    public async Task Get_fuellt_die_Angaben_der_Auftraege_und_laesst_Rechnung_und_Mietkonto_unbekannt()
    {
        FactsAre(3, new DateOnly(2026, 12, 4));

        var facts = await Facts.GetAsync(Dossier, CancellationToken.None);

        facts.Should().Be(new DossierClosingFacts(
            LatestOrderTaskDate: new DateOnly(2026, 12, 4),
            LatestInvoiceDate: null,
            HasOpenRentItems: false,
            OrderCount: 3,
            OrdersKnown: true,
            InvoicesKnown: false,
            RentAccountKnown: false));
        facts.IsComplete.Should().BeFalse();
        _sender.ReceivedCalls().Should().ContainSingle().Which.GetArguments()[0].Should().Be(new GetDossierOrderFacts(Dossier));
    }

    [Fact]
    public async Task Get_meldet_ein_Dossier_ohne_Auftraege_als_bekannt_und_leer()
    {
        FactsAre(0, null);

        var facts = await Facts.GetAsync(Dossier, CancellationToken.None);

        facts.OrdersKnown.Should().BeTrue();
        facts.OrderCount.Should().Be(0);
        facts.LatestOrderTaskDate.Should().BeNull();
    }

    [Fact]
    public async Task Scheitert_die_Abfrage_bleiben_die_Auftraege_unbekannt()
    {
        _sender.Send(Arg.Any<GetDossierOrderFacts>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<DossierOrderFactsDto>(new UnauthorizedError())));

        var facts = await Facts.GetAsync(Dossier, CancellationToken.None);

        facts.Should().Be(DossierClosingFacts.Unknown);
    }

    [Fact]
    public async Task Die_Ersatz_Umsetzung_meldet_alles_unbekannt()
    {
        var unavailable = new UnavailableDossierClosingFacts();

        unavailable.IsAvailable.Should().BeFalse();
        (await unavailable.GetAsync(Dossier, CancellationToken.None)).Should().Be(DossierClosingFacts.Unknown);
        _sender.ReceivedCalls().Should().BeEmpty();
    }
}
