using FluentAssertions;
using FluentResults;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.SystemAdmin.Application.Departments;
using Helios.Shared.Application.Errors;
using MediatR;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Project;

/// <summary>Adapter Dossier → Systemverwaltung, Sparten (<c>Integration/Project/Core/DossierBranchReaderAdapter.cs</c>).</summary>
public sealed class DossierBranchReaderAdapterTests : IDisposable
{
    private static readonly Guid Umzug = Guid.Parse("7d0a1b2c-0000-4000-8000-000000000001");
    private static readonly Guid Lager = Guid.Parse("7d0a1b2c-0000-4000-8000-000000000002");
    private static readonly Guid Privat = Guid.Parse("7d0a1b2c-0000-4000-8000-0000000000a1");
    private static readonly Guid Firma = Guid.Parse("7d0a1b2c-0000-4000-8000-0000000000a2");
    private static readonly Guid Alt = Guid.Parse("7d0a1b2c-0000-4000-8000-0000000000a3");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ProjectCoreAdapterTestServices<IDossierBranchReader> _services;

    public DossierBranchReaderAdapterTests()
    {
        _services = ProjectCoreAdapterTestServices<IDossierBranchReader>.Create(_sender, "DossierBranchReaderAdapter");
    }

    private IDossierBranchReader Reader => _services.Port;

    public void Dispose() => _services.Dispose();

    private static DepartmentOption Department(Guid id, bool isDeleted, params DepartmentBranchOption[] branches) =>
        new(id, null, 1, "UM", "Umzug", false, isDeleted, branches, []);

    private void DepartmentsAre(params DepartmentOption[] departments) =>
        _sender.Send(Arg.Any<ListDepartmentOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<DepartmentOption>>(departments)));

    [Fact]
    public void Der_Adapter_meldet_verfuegbar()
    {
        Reader.IsAvailable.Should().BeTrue();
        Reader.GetType().Name.Should().Be("DossierBranchReaderAdapter");
    }

    [Fact]
    public async Task Find_liefert_die_Nummer_der_Sparte_und_fragt_mit_geloeschten_Eintraegen()
    {
        DepartmentsAre(
            Department(Umzug, false, new DepartmentBranchOption(Privat, null, 4, "Privat", false), new DepartmentBranchOption(Firma, null, 12, "Firma", false)),
            Department(Lager, false));

        var branch = await Reader.FindAsync(Umzug, Firma, CancellationToken.None);

        branch.Should().Be(new DossierBranchInfo(Umzug, Firma, 12, IsDeleted: false));
        _sender.ReceivedCalls().Should().ContainSingle()
            .Which.GetArguments()[0].Should().Be(new ListDepartmentOptions(IncludeDeleted: true));
    }

    [Fact]
    public async Task Find_meldet_eine_geloeschte_Sparte_oder_einen_geloeschten_Bereich()
    {
        DepartmentsAre(
            Department(Umzug, false, new DepartmentBranchOption(Alt, null, 9, "Alt", true)),
            Department(Lager, true, new DepartmentBranchOption(Privat, null, 4, "Privat", false)));

        (await Reader.FindAsync(Umzug, Alt, CancellationToken.None))!.IsDeleted.Should().BeTrue();
        (await Reader.FindAsync(Lager, Privat, CancellationToken.None))!.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task Find_kennt_keine_Sparte_eines_anderen_Bereichs()
    {
        DepartmentsAre(
            Department(Umzug, false, new DepartmentBranchOption(Privat, null, 4, "Privat", false)),
            Department(Lager, false));

        (await Reader.FindAsync(Lager, Privat, CancellationToken.None)).Should().BeNull();
        (await Reader.FindAsync(Guid.NewGuid(), Privat, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task Find_ohne_Ids_fragt_nicht_nach()
    {
        (await Reader.FindAsync(Guid.Empty, Privat, CancellationToken.None)).Should().BeNull();
        _sender.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Find_bricht_bei_einem_Fehler_der_Abfrage_ab()
    {
        _sender.Send(Arg.Any<ListDepartmentOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<DepartmentOption>>(new UnauthorizedError())));

        var act = () => Reader.FindAsync(Umzug, Privat, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }
}
