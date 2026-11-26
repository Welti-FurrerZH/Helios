using FluentAssertions;
using FluentResults;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferHandover;
using Helios.Shared.Application.Errors;
using MediatR;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Project;

/// <summary>
/// Adapter Dossier → Offerte, Ports P-6 und P-7 (<c>Integration/Project/Business/DossierQuotationReaderAdapter.cs</c>,
/// <c>DossierQuotationWriterAdapter.cs</c>).
/// </summary>
public sealed class DossierQuotationAdapterTests : IDisposable
{
    private static readonly Guid Offer = Guid.Parse("8a300000-0000-4000-8000-0000000000f1");
    private static readonly Guid Department = Guid.Parse("8a300000-0000-4000-8000-0000000000b1");
    private static readonly Guid Branch = Guid.Parse("8a300000-0000-4000-8000-0000000000b2");
    private static readonly Guid Customer = Guid.Parse("8a300000-0000-4000-8000-0000000000c1");
    private static readonly Guid Address = Guid.Parse("8a300000-0000-4000-8000-0000000000a1");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ProjectBusinessAdapterTestServices _services;

    public DossierQuotationAdapterTests()
    {
        _services = ProjectBusinessAdapterTestServices.Create(_sender);
    }

    private IDossierQuotationReader Reader => _services.Get<IDossierQuotationReader>();

    private IDossierQuotationWriter Writer => _services.Get<IDossierQuotationWriter>();

    public void Dispose() => _services.Dispose();

    private static OfferSummaryDto Summary(Guid id, Guid? customerId, bool isDeleted = false) =>
        new(id, "Q-2026-0042", 2, "Umzug Muster", new DateOnly(2026, 10, 3), 1, Department, Branch, customerId, Address, IsOrdered: false, isDeleted);

    private void SummariesAre(params OfferSummaryDto[] summaries) =>
        _sender.Send(Arg.Any<GetOfferSummaries>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<OfferSummaryDto>>(summaries)));

    [Fact]
    public void Die_Adapter_melden_verfuegbar()
    {
        Reader.IsAvailable.Should().BeTrue();
        Reader.GetType().Name.Should().Be("DossierQuotationReaderAdapter");
        Writer.IsAvailable.Should().BeTrue();
        Writer.GetType().Name.Should().Be("DossierQuotationWriterAdapter");
    }

    [Fact]
    public async Task Find_fragt_die_Kurzangabe_mit_einer_Id_und_uebersetzt_sie()
    {
        SummariesAre(Summary(Offer, Customer));

        var info = await Reader.FindAsync(Offer, CancellationToken.None);

        info.Should().Be(new DossierQuotationInfo(Offer, "Q-2026-0042", Department, Branch, Customer, IsDeleted: false));
        var query = _sender.ReceivedCalls().Should().ContainSingle().Which.GetArguments()[0].Should().BeOfType<GetOfferSummaries>().Which;
        query.Ids.Should().Equal(Offer);
    }

    [Fact]
    public async Task Find_liefert_auch_eine_geloeschte_Offerte_ohne_Kunden()
    {
        SummariesAre(Summary(Offer, customerId: null, isDeleted: true));

        var info = await Reader.FindAsync(Offer, CancellationToken.None);

        info.Should().Be(new DossierQuotationInfo(Offer, "Q-2026-0042", Department, Branch, CustomerId: null, IsDeleted: true));
    }

    [Fact]
    public async Task Find_meldet_eine_unbekannte_Offerte_als_null()
    {
        SummariesAre();

        (await Reader.FindAsync(Offer, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task Find_ohne_Id_fragt_nicht_nach()
    {
        (await Reader.FindAsync(Guid.Empty, CancellationToken.None)).Should().BeNull();
        _sender.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Find_bricht_bei_einem_unerwarteten_Fehler_ab()
    {
        _sender.Send(Arg.Any<GetOfferSummaries>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<OfferSummaryDto>>(new UnauthorizedError())));

        var act = () => Reader.FindAsync(Offer, CancellationToken.None);

        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain(ErrorCodes.Security.Unauthorized);
    }

    [Fact]
    public async Task AssignCustomer_schickt_AssignOfferCustomer_und_meldet_Erfolg()
    {
        _sender.Send(Arg.Any<AssignOfferCustomer>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok()));

        var result = await Writer.AssignCustomerAsync(Offer, Customer, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _sender.ReceivedCalls().Should().ContainSingle().Which.GetArguments()[0].Should().Be(new AssignOfferCustomer(Offer, Customer));
    }

    [Fact]
    public async Task AssignCustomer_reicht_den_Fehler_der_Offerte_unveraendert_durch()
    {
        var error = new UnauthorizedError();
        _sender.Send(Arg.Any<AssignOfferCustomer>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Fail(error)));

        var result = await Writer.AssignCustomerAsync(Offer, Customer, CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }

    [Fact]
    public async Task Die_Ersatz_Umsetzungen_kennen_keine_Offerte_und_melden_ohne_Wirkung_Erfolg()
    {
        var reader = new UnavailableDossierQuotationReader();
        var writer = new UnavailableDossierQuotationWriter();

        reader.IsAvailable.Should().BeFalse();
        (await reader.FindAsync(Offer, CancellationToken.None)).Should().BeNull();
        writer.IsAvailable.Should().BeFalse();
        (await writer.AssignCustomerAsync(Offer, Customer, CancellationToken.None)).IsSuccess.Should().BeTrue();
        _sender.ReceivedCalls().Should().BeEmpty();
    }
}
