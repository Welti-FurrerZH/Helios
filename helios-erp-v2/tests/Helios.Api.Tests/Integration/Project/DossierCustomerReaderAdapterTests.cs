using FluentAssertions;
using FluentResults;
using Helios.Modules.Customer.Application.Customers;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Shared.Application.Errors;
using MediatR;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Project;

/// <summary>Adapter Dossier → Kunden (<c>Integration/Project/Core/DossierCustomerReaderAdapter.cs</c>).</summary>
public sealed class DossierCustomerReaderAdapterTests : IDisposable
{
    private static readonly Guid Muster = Guid.Parse("3c1d0e2f-0000-4000-8000-000000000001");
    private static readonly Guid Beispiel = Guid.Parse("3c1d0e2f-0000-4000-8000-000000000002");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ProjectCoreAdapterTestServices<IDossierCustomerReader> _services;

    public DossierCustomerReaderAdapterTests()
    {
        _services = ProjectCoreAdapterTestServices<IDossierCustomerReader>.Create(_sender, "DossierCustomerReaderAdapter");
    }

    private IDossierCustomerReader Reader => _services.Port;

    public void Dispose() => _services.Dispose();

    private static CustomerOptionDto Customer(Guid id, int number, string name, bool isActive = true, bool isBlocked = false, bool isDeleted = false) =>
        new(id, null, number, name, null, 0, null, null, null, null, 0, 0, null, null, null, null, 0, null, 0, 0m, 0, 0, string.Empty,
            isActive, isBlocked, isDeleted);

    [Fact]
    public void Der_Adapter_meldet_verfuegbar()
    {
        Reader.IsAvailable.Should().BeTrue();
        Reader.GetType().Name.Should().Be("DossierCustomerReaderAdapter");
    }

    [Fact]
    public async Task Find_uebersetzt_die_Auswahlzeile_auch_eines_gesperrten_Kunden()
    {
        _sender.Send(new GetCustomerOption(Muster), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(Customer(Muster, 1042, "Muster AG", isBlocked: true))));

        var customer = await Reader.FindAsync(Muster, CancellationToken.None);

        customer.Should().Be(new DossierCustomerInfo(Muster, 1042, "Muster AG", IsActive: true, IsBlocked: true, IsDeleted: false));
    }

    [Fact]
    public async Task Find_meldet_einen_unbekannten_Kunden_als_null()
    {
        _sender.Send(Arg.Any<GetCustomerOption>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<CustomerOptionDto>(new NotFoundError("Kunde", Muster))));

        (await Reader.FindAsync(Muster, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task Find_bricht_bei_einem_unerwarteten_Fehler_ab()
    {
        _sender.Send(Arg.Any<GetCustomerOption>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<CustomerOptionDto>(new UnauthorizedError())));

        var act = () => Reader.FindAsync(Muster, CancellationToken.None);

        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain(ErrorCodes.Security.Unauthorized);
    }

    [Fact]
    public async Task FindMany_fragt_einmal_fuer_alle_Ids()
    {
        _sender.Send(Arg.Any<ListCustomerOptionsByIds>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<CustomerOptionDto>>([Customer(Beispiel, 7, "Beispiel GmbH", isDeleted: true), Customer(Muster, 1042, "Muster AG")])));

        var customers = await Reader.FindManyAsync([Muster, Beispiel, Muster, Guid.Empty], CancellationToken.None);

        customers.Select(customer => customer.Id).Should().Equal(Beispiel, Muster);
        customers[0].IsDeleted.Should().BeTrue();
        var call = _sender.ReceivedCalls().Should().ContainSingle().Subject;
        ((ListCustomerOptionsByIds)call.GetArguments()[0]!).Ids.Should().Equal(Muster, Beispiel);
    }

    [Fact]
    public async Task FindMany_teilt_mehr_als_200_Ids_auf()
    {
        var ids = Enumerable.Range(1, 450).Select(_ => Guid.NewGuid()).ToList();
        _sender.Send(Arg.Any<ListCustomerOptionsByIds>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<CustomerOptionDto>>([])));

        await Reader.FindManyAsync(ids, CancellationToken.None);

        _sender.ReceivedCalls().Select(call => ((ListCustomerOptionsByIds)call.GetArguments()[0]!).Ids.Count)
            .Should().Equal(200, 200, 50);
    }

    [Fact]
    public async Task FindMany_ohne_Ids_fragt_nicht_nach()
    {
        (await Reader.FindManyAsync([], CancellationToken.None)).Should().BeEmpty();
        _sender.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task FindMany_bricht_bei_einem_Fehler_der_Abfrage_ab()
    {
        _sender.Send(Arg.Any<ListCustomerOptionsByIds>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<CustomerOptionDto>>(new UnauthorizedError())));

        var act = () => Reader.FindManyAsync([Muster], CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }
}
