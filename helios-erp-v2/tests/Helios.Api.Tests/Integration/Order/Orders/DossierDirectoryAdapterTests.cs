using FluentAssertions;
using FluentResults;
using Helios.Api.Integration;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Project.Application.DossierIntegration;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Order.Orders;

/// <summary>
/// Adapter von Port P-2 (<c>DossierDirectoryAdapter</c>, Paket V3-A): Attrappe für
/// <see cref="ISender"/>, Adapter über seinen Port aus dem Container (Muster
/// <c>UserNameLookupAdapterTests</c>).
/// </summary>
/// <remarks>
/// Bis die Zeile der Registrierung bei der Zusammenführung in <c>AddHeliosIntegration</c> steht,
/// trägt der Test den Adapter selbst ein (<c>TryAdd</c>); danach tut das nichts mehr, und der Test
/// prüft auch die Registrierung.
/// </remarks>
public sealed class DossierDirectoryAdapterTests : IDisposable
{
    private static readonly Guid Open = Guid.Parse("5a7d0000-0000-4000-8000-000000000001");
    private static readonly Guid Closed = Guid.Parse("5a7d0000-0000-4000-8000-000000000002");
    private static readonly Guid Deleted = Guid.Parse("5a7d0000-0000-4000-8000-000000000003");
    private static readonly Guid Unknown = Guid.Parse("5a7d0000-0000-4000-8000-0000000000ff");
    private static readonly Guid Department = Guid.Parse("5a7d0000-0000-4000-8000-000000000010");
    private static readonly Guid Branch = Guid.Parse("5a7d0000-0000-4000-8000-000000000011");
    private static readonly Guid Customer = Guid.Parse("5a7d0000-0000-4000-8000-000000000012");
    private static readonly Guid Offer = Guid.Parse("5a7d0000-0000-4000-8000-000000000013");
    private static readonly BusinessResponsibles Team = new(
        Guid.Parse("5a7d0000-0000-4000-8000-0000000000a1"),
        Guid.Parse("5a7d0000-0000-4000-8000-0000000000a2"),
        Guid.Parse("5a7d0000-0000-4000-8000-0000000000a3"));

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public DossierDirectoryAdapterTests()
    {
        var services = IntegrationTestServices.WithSender(_sender);
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());
        var adapterType = typeof(IntegrationRegistration).Assembly.GetType("Helios.Api.Integration.Order.Orders.DossierDirectoryAdapter", throwOnError: true)!;
        services.TryAdd(ServiceDescriptor.Scoped(typeof(IDossierDirectory), adapterType));
        _provider = IntegrationTestServices.Build(services);
        _scope = _provider.CreateScope();
    }

    private IDossierDirectory Directory => _scope.ServiceProvider.GetRequiredService<IDossierDirectory>();

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private static DossierSummaryDto Summary(Guid id, long? number = 2261104003, bool isActive = true, bool isOpen = true, DateOnly? closingDate = null, bool isDeleted = false) =>
        new(id, number, "Umzug Muster", "Zürich", string.Empty, Department, Branch, Customer, Team, new DateOnly(2026, 12, 1), Offer,
            isActive, isOpen, closingDate, IsLocked: !isActive || !isOpen, isDeleted);

    /// <summary>Die Abfrage antwortet mit den Dossiers aus <paramref name="known"/>, die verlangt sind (wie das Dossier selbst).</summary>
    private void DossiersAre(params DossierSummaryDto[] known) =>
        _sender.Send(Arg.Any<GetDossierSummaries>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var ids = ((GetDossierSummaries)call.Args()[0]).Ids;
                return Task.FromResult(Result.Ok<IReadOnlyList<DossierSummaryDto>>(known.Where(summary => ids.Contains(summary.Id)).ToList()));
            });

    private void QueryFails(IError error) =>
        _sender.Send(Arg.Any<GetDossierSummaries>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<DossierSummaryDto>>(error)));

    private IReadOnlyList<IReadOnlyList<Guid>> AskedIds() =>
        _sender.ReceivedCalls()
            .Select(call => call.GetArguments()[0])
            .OfType<GetDossierSummaries>()
            .Select(query => query.Ids)
            .ToList();

    [Fact]
    public void Der_Adapter_ist_eingetragen_und_meldet_verfuegbar()
    {
        Directory.IsAvailable.Should().BeTrue();
        Directory.GetType().Name.Should().Be("DossierDirectoryAdapter");
    }

    // ---- Einzelabruf -----------------------------------------------------------------------------

    [Fact]
    public async Task Get_liefert_Vorgaben_und_Zustand_des_Dossiers()
    {
        DossiersAre(Summary(Open));

        var dossier = await Directory.GetAsync(Open, CancellationToken.None);

        dossier.Should().Be(new DossierReference(Open, 2261104003, Customer, Department, Branch, Team, new DateOnly(2026, 12, 1), Offer,
            IsActive: true, IsOpen: true, ClosingDate: null, IsDeleted: false));
        dossier!.IsLocked.Should().BeFalse();
        AskedIds().Should().ContainSingle().Which.Should().Equal(Open);
    }

    [Fact]
    public async Task Get_liefert_ein_abgeschlossenes_Dossier_als_gesperrt_wie_das_Dossier_selbst()
    {
        var summary = Summary(Closed, isOpen: false, closingDate: new DateOnly(2026, 10, 31));
        DossiersAre(summary);

        var dossier = await Directory.GetAsync(Closed, CancellationToken.None);

        dossier!.IsOpen.Should().BeFalse();
        dossier.ClosingDate.Should().Be(new DateOnly(2026, 10, 31));
        dossier.IsLocked.Should().Be(summary.IsLocked).And.BeTrue();
    }

    [Fact]
    public async Task Get_liefert_ein_Dossier_mit_Abschluss_in_der_Zukunft_als_offen()
    {
        DossiersAre(Summary(Open, closingDate: new DateOnly(2027, 3, 31)));

        var dossier = await Directory.GetAsync(Open, CancellationToken.None);

        dossier!.ClosingDate.Should().Be(new DateOnly(2027, 3, 31));
        dossier.IsLocked.Should().BeFalse();
    }

    [Fact]
    public async Task Get_liefert_auch_ein_inaktives_und_ein_geloeschtes_Dossier()
    {
        DossiersAre(Summary(Closed, isActive: false), Summary(Deleted, number: null, isDeleted: true));

        var inactive = await Directory.GetAsync(Closed, CancellationToken.None);
        var deleted = await Directory.GetAsync(Deleted, CancellationToken.None);

        inactive!.IsActive.Should().BeFalse();
        inactive.IsLocked.Should().BeTrue();
        deleted!.IsDeleted.Should().BeTrue();
        deleted.Number.Should().BeNull();
    }

    [Fact]
    public async Task Get_meldet_ein_unbekanntes_Dossier_als_null()
    {
        DossiersAre(Summary(Open));

        var dossier = await Directory.GetAsync(Unknown, CancellationToken.None);

        dossier.Should().BeNull();
    }

    [Fact]
    public async Task Get_ohne_Id_fragt_nicht_nach()
    {
        var dossier = await Directory.GetAsync(Guid.Empty, CancellationToken.None);

        dossier.Should().BeNull();
        _sender.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Get_bricht_bei_einem_unerwarteten_Fehler_ab_statt_kein_Dossier_zu_melden()
    {
        QueryFails(new UnauthorizedError());

        var act = () => Directory.GetAsync(Open, CancellationToken.None);

        (await act.Should().ThrowAsync<InvalidOperationException>())
            .Which.Message.Should().Contain(nameof(GetDossierSummaries)).And.Contain(ErrorCodes.Security.Unauthorized);
    }

    // ---- Listen ----------------------------------------------------------------------------------

    [Fact]
    public async Task GetMany_fragt_einmal_fuer_alle_Ids_ohne_leere_und_doppelte()
    {
        DossiersAre(Summary(Open), Summary(Closed, isOpen: false), Summary(Deleted, isDeleted: true));

        var dossiers = await Directory.GetManyAsync([Closed, Open, Guid.Empty, Unknown, Open], CancellationToken.None);

        dossiers.Select(dossier => dossier.Id).Should().Equal(Closed, Open);
        AskedIds().Should().ContainSingle().Which.Should().Equal(Closed, Open, Unknown);
    }

    [Fact]
    public async Task GetMany_liefert_nur_verlangte_Dossiers_und_jedes_einmal()
    {
        _sender.Send(Arg.Any<GetDossierSummaries>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<DossierSummaryDto>>([Summary(Open), Summary(Deleted), Summary(Open)])));

        var dossiers = await Directory.GetManyAsync([Open], CancellationToken.None);

        dossiers.Should().ContainSingle().Which.Id.Should().Be(Open);
    }

    [Fact]
    public async Task GetMany_teilt_mehr_als_200_Ids_auf()
    {
        var ids = Enumerable.Range(1, 450).Select(index => Guid.Parse($"5a7d0000-0000-4000-9000-{index:D12}")).ToList();
        DossiersAre(ids.Select(id => Summary(id)).ToArray());

        var dossiers = await Directory.GetManyAsync(ids, CancellationToken.None);

        dossiers.Select(dossier => dossier.Id).Should().Equal(ids);
        var asked = AskedIds();
        asked.Select(chunk => chunk.Count).Should().Equal(200, 200, 50);
        asked.SelectMany(chunk => chunk).Should().Equal(ids);
        asked.Should().OnlyContain(chunk => chunk.Count <= DossierIntegrationLimits.MaxIds);
    }

    [Fact]
    public async Task GetMany_ohne_Ids_fragt_nicht_nach()
    {
        var dossiers = await Directory.GetManyAsync([Guid.Empty], CancellationToken.None);

        dossiers.Should().BeEmpty();
        _sender.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task GetMany_bricht_bei_einem_unerwarteten_Fehler_ab()
    {
        QueryFails(new ValidationError("Ids", "zu viele"));

        var act = () => Directory.GetManyAsync([Open], CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    // ---- Ersatz-Umsetzung ------------------------------------------------------------------------

    [Fact]
    public async Task Die_Ersatz_Umsetzung_kennt_kein_Dossier()
    {
        var unavailable = new UnavailableDossierDirectory();

        unavailable.IsAvailable.Should().BeFalse();
        (await unavailable.GetAsync(Open, CancellationToken.None)).Should().BeNull();
        (await unavailable.GetManyAsync([Open], CancellationToken.None)).Should().BeEmpty();
        _sender.ReceivedCalls().Should().BeEmpty();
    }
}
