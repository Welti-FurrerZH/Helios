using FluentAssertions;
using FluentResults;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Shared.Application.Errors;
using MediatR;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Project;

/// <summary>Adapter Dossier → Systemverwaltung, Benutzer (<c>Integration/Project/Core/DossierUserReaderAdapter.cs</c>).</summary>
public sealed class DossierUserReaderAdapterTests : IDisposable
{
    private static readonly Guid Anna = Guid.Parse("5e2b3c4d-0000-4000-8000-000000000001");
    private static readonly Guid Beat = Guid.Parse("5e2b3c4d-0000-4000-8000-000000000002");
    private static readonly Guid Department = Guid.Parse("5e2b3c4d-0000-4000-8000-0000000000d1");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ProjectCoreAdapterTestServices<IDossierUserReader> _services;

    public DossierUserReaderAdapterTests()
    {
        _services = ProjectCoreAdapterTestServices<IDossierUserReader>.Create(_sender, "DossierUserReaderAdapter");
    }

    private IDossierUserReader Reader => _services.Port;

    public void Dispose() => _services.Dispose();

    private static UserOptionDto Option(Guid id, string name, Guid? department) =>
        new(id, name, name.ToLowerInvariant(), "AM", IsLocked: false, department, LegacyId: 12);

    [Fact]
    public void Der_Adapter_meldet_verfuegbar()
    {
        Reader.IsAvailable.Should().BeTrue();
        Reader.GetType().Name.Should().Be("DossierUserReaderAdapter");
    }

    [Fact]
    public async Task Find_uebersetzt_Bereich_und_alle_Kennzeichen()
    {
        var option = Option(Anna, "Anna Muster", Department) with
        {
            IsFieldStaff = true,
            IsMiddleman = true,
            CanLockCustomers = true,
            CanTransferOrders = true,
            IsDeleted = true,
            IsCompanyMember = false,
        };
        _sender.Send(new GetUserOption(Anna), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok(option)));

        var user = await Reader.FindAsync(Anna, CancellationToken.None);

        user.Should().NotBeNull();
        user!.Should().Be(new DossierUserInfo(Anna, "Anna Muster", Department, true, true, true, true, IsLocked: false)
        {
            IsDeleted = true,
            IsCompanyMember = false,
        });
        user.IsSelectable.Should().BeFalse();
    }

    [Fact]
    public async Task Find_meldet_einen_unbekannten_Benutzer_als_null()
    {
        _sender.Send(Arg.Any<GetUserOption>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<UserOptionDto>(new NotFoundError("Benutzer", Anna))));

        (await Reader.FindAsync(Anna, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task Find_bricht_bei_einem_unerwarteten_Fehler_ab()
    {
        _sender.Send(Arg.Any<GetUserOption>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<UserOptionDto>(new UnauthorizedError())));

        var act = () => Reader.FindAsync(Anna, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task FindMany_fragt_einmal_fuer_alle_Ids()
    {
        _sender.Send(Arg.Any<ListUserOptionsByIds>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<UserOptionDto>>([Option(Beat, "Beat Beispiel", null), Option(Anna, "Anna Muster", Department)])));

        var users = await Reader.FindManyAsync([Anna, Beat, Anna], CancellationToken.None);

        users.Select(user => user.Id).Should().Equal(Beat, Anna);
        var call = _sender.ReceivedCalls().Should().ContainSingle().Subject;
        ((ListUserOptionsByIds)call.GetArguments()[0]!).Ids.Should().Equal(Anna, Beat);
    }

    [Fact]
    public async Task FindMany_teilt_mehr_als_200_Ids_auf_und_fragt_ohne_Ids_nicht()
    {
        _sender.Send(Arg.Any<ListUserOptionsByIds>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<UserOptionDto>>([])));

        (await Reader.FindManyAsync([Guid.Empty], CancellationToken.None)).Should().BeEmpty();
        _sender.ReceivedCalls().Should().BeEmpty();

        await Reader.FindManyAsync(Enumerable.Range(1, 201).Select(_ => Guid.NewGuid()).ToList(), CancellationToken.None);

        _sender.ReceivedCalls().Select(call => ((ListUserOptionsByIds)call.GetArguments()[0]!).Ids.Count).Should().Equal(200, 1);
    }

    [Fact]
    public async Task FindMany_bricht_bei_einem_Fehler_der_Abfrage_ab()
    {
        _sender.Send(Arg.Any<ListUserOptionsByIds>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<UserOptionDto>>(new UnauthorizedError())));

        var act = () => Reader.FindManyAsync([Anna], CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }
}
