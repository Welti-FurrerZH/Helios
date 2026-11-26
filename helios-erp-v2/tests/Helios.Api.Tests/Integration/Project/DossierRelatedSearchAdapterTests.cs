using FluentAssertions;
using FluentResults;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;
using MediatR;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Project;

/// <summary>Adapter Dossier → Auftrag, Port P-4 (<c>Integration/Project/Business/DossierRelatedSearchAdapter.cs</c>).</summary>
public sealed class DossierRelatedSearchAdapterTests : IDisposable
{
    private static readonly Guid First = Guid.Parse("6e1f0000-0000-4000-8000-000000000001");
    private static readonly Guid Second = Guid.Parse("6e1f0000-0000-4000-8000-000000000002");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ProjectBusinessAdapterTestServices _services;

    public DossierRelatedSearchAdapterTests()
    {
        _services = ProjectBusinessAdapterTestServices.Create(_sender);
    }

    private IDossierRelatedSearch Search => _services.Get<IDossierRelatedSearch>();

    public void Dispose() => _services.Dispose();

    private static DossierRelatedCriteria Criteria(long? invoiceFrom = null, long? invoiceTo = null) =>
        new(
            OrderNumberFrom: 300_001,
            OrderNumberTo: 300_099,
            InvoiceNumberFrom: invoiceFrom,
            InvoiceNumberTo: invoiceTo,
            OrderTitle: "Umzug",
            TaskDateFrom: new DateOnly(2026, 11, 1),
            TaskDateTo: new DateOnly(2026, 11, 30),
            CustomerReference: "PO-17",
            VolumeM3: 42.5m,
            CarrierType: 3,
            EtsCity: "Basel",
            EtaCity: "New York",
            LoadingCity: "Zürich",
            UnloadingCity: "Bern");

    [Fact]
    public void Der_Adapter_meldet_verfuegbar()
    {
        Search.IsAvailable.Should().BeTrue();
        Search.GetType().Name.Should().Be("DossierRelatedSearchAdapter");
    }

    [Fact]
    public async Task Find_uebersetzt_die_Kriterien_und_liefert_die_Ids_des_Auftrags()
    {
        _sender.Send(Arg.Any<FindDossierIdsByOrderCriteria>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<Guid>>([First, Second])));

        var ids = await Search.FindDossierIdsAsync(Criteria(), 1_000, CancellationToken.None);

        ids.Should().Equal(First, Second);
        _sender.ReceivedCalls().Should().ContainSingle().Which.GetArguments()[0].Should().Be(new FindDossierIdsByOrderCriteria(
            new OrderDossierCriteria(300_001, 300_099, "Umzug", new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), "PO-17", 42.5m, 3, "Basel", "New York", "Zürich", "Bern"),
            1_000));
    }

    [Theory]
    [InlineData(1001L, null)]
    [InlineData(null, 2002L)]
    public async Task Find_lehnt_Kriterien_der_Rechnung_als_Eingabefehler_ab(long? invoiceFrom, long? invoiceTo)
    {
        var act = () => Search.FindDossierIdsAsync(Criteria(invoiceFrom, invoiceTo), 1_000, CancellationToken.None);

        (await act.Should().ThrowAsync<InvalidValueObjectException>()).Which.ValueObjectName.Should().Be("Re.-Nr.");
        _sender.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Find_bricht_bei_einem_Fehler_des_Auftrags_ab()
    {
        _sender.Send(Arg.Any<FindDossierIdsByOrderCriteria>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<Guid>>(new UnauthorizedError())));

        var act = () => Search.FindDossierIdsAsync(Criteria(), 1_000, CancellationToken.None);

        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain(ErrorCodes.Security.Unauthorized);
    }

    [Fact]
    public async Task Die_Ersatz_Umsetzung_findet_nichts()
    {
        var unavailable = new UnavailableDossierRelatedSearch();

        unavailable.IsAvailable.Should().BeFalse();
        (await unavailable.FindDossierIdsAsync(Criteria(), 1_000, CancellationToken.None)).Should().BeEmpty();
        _sender.ReceivedCalls().Should().BeEmpty();
    }
}
