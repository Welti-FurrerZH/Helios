using FluentAssertions;
using FluentResults;
using Helios.Api.Integration;
using Helios.Modules.Address.Application.Addresses;
using Helios.Modules.Project.Application.DossierIntegration;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferHandover;
using Helios.Modules.Quotation.Domain.OfferHandover;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Quotation.OfferHandover;

/// <summary>
/// Adapter der Offerte zum Dossier und zu den Adressen (<c>Integration/Quotation/OfferHandover/</c>,
/// Paket V3-O): Port P-8 <see cref="IOfferDossierDirectory"/> und <see cref="IOfferAddresseeNames"/>.
/// Attrappe für <see cref="ISender"/>, Adapter über ihren Port aus dem Container (Muster
/// <c>UserNameLookupAdapterTests</c>).
/// </summary>
/// <remarks>
/// Bis die Zeilen der Registrierung bei der Zusammenführung in <c>AddHeliosIntegration</c> stehen,
/// trägt der Test die Adapter selbst ein (<c>TryAdd</c>); danach tut das nichts mehr, und der Test
/// prüft auch die Registrierung (wie <c>ProjectCoreAdapterTestServices</c>).
/// </remarks>
public sealed class OfferHandoverAdapterTests : IDisposable
{
    private const string AdapterNamespace = "Helios.Api.Integration.Quotation.OfferHandover.";

    private static readonly Guid TheOffer = Guid.Parse("7e0a0000-0000-4000-8000-000000000001");
    private static readonly Guid DossierA = Guid.Parse("7e0a0000-0000-4000-8000-0000000000d1");
    private static readonly Guid DossierB = Guid.Parse("7e0a0000-0000-4000-8000-0000000000d2");
    private static readonly Guid DossierGone = Guid.Parse("7e0a0000-0000-4000-8000-0000000000d3");
    private static readonly Guid DepartmentId = Guid.Parse("7e0a0000-0000-4000-8000-0000000000e1");
    private static readonly Guid Muster = Guid.Parse("7e0a0000-0000-4000-8000-0000000000a1");
    private static readonly Guid Beispiel = Guid.Parse("7e0a0000-0000-4000-8000-0000000000a2");
    private static readonly Guid Unknown = Guid.Parse("7e0a0000-0000-4000-8000-0000000000ff");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public OfferHandoverAdapterTests()
    {
        var services = IntegrationTestServices.WithSender(_sender);
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());
        Register<IOfferDossierDirectory>(services, "OfferDossierDirectoryAdapter");
        Register<IOfferAddresseeNames>(services, "OfferAddresseeNamesAdapter");
        _provider = IntegrationTestServices.Build(services);
        _scope = _provider.CreateScope();
    }

    private IOfferDossierDirectory Dossiers => _scope.ServiceProvider.GetRequiredService<IOfferDossierDirectory>();

    private IOfferAddresseeNames Names => _scope.ServiceProvider.GetRequiredService<IOfferAddresseeNames>();

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private static void Register<TPort>(IServiceCollection services, string adapterName)
    {
        var adapterType = typeof(IntegrationRegistration).Assembly.GetType(AdapterNamespace + adapterName, throwOnError: true)!;
        services.TryAdd(ServiceDescriptor.Scoped(typeof(TPort), adapterType));
    }

    private static DossierSummaryDto Dossier(Guid id, long? number, bool isActive = true, bool isOpen = true, bool isDeleted = false) =>
        new(
            id,
            number,
            "Umzug Muster",
            string.Empty,
            string.Empty,
            DepartmentId,
            BranchId: null,
            CustomerId: null,
            new BusinessResponsibles(null, null, null),
            OrderDate: null,
            QuotationId: TheOffer,
            isActive,
            isOpen,
            ClosingDate: isOpen ? null : new DateOnly(2026, 10, 31),
            IsLocked: !isActive || !isOpen,
            isDeleted);

    private static AddressOptionDto Address(Guid id, string displayName, bool isDeleted = false) =>
        new(id, null, 1000, null, string.Empty, displayName, string.Empty, displayName, string.Empty, string.Empty, string.Empty, string.Empty,
            "8000", "Zürich", null, "de", string.Empty, string.Empty, string.Empty, IsBusiness: false, IsActive: !isDeleted, isDeleted, []);

    private void DossiersAre(params DossierSummaryDto[] dossiers) =>
        _sender.Send(Arg.Any<FindDossiersByQuotation>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<DossierSummaryDto>>(dossiers)));

    /// <summary>Jeder Aufruf von <see cref="ListAddressOptionsByIds"/> liefert die verlangten Adressen aus <paramref name="known"/>.</summary>
    private void AddressesAre(params AddressOptionDto[] known) =>
        _sender.Send(Arg.Any<ListAddressOptionsByIds>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var ids = call.Arg<ListAddressOptionsByIds>().Ids;
                IReadOnlyList<AddressOptionDto> found = known.Where(address => ids.Contains(address.Id)).ToList();
                return Task.FromResult(Result.Ok(found));
            });

    private List<ListAddressOptionsByIds> AddressQueries() =>
        _sender.ReceivedCalls()
            .Select(call => call.GetArguments()[0])
            .OfType<ListAddressOptionsByIds>()
            .ToList();

    [Fact]
    public void Die_Adapter_melden_verfuegbar()
    {
        Dossiers.IsAvailable.Should().BeTrue();
        Dossiers.GetType().Name.Should().Be("OfferDossierDirectoryAdapter");
        Names.IsAvailable.Should().BeTrue();
        Names.GetType().Name.Should().Be("OfferAddresseeNamesAdapter");
    }

    // ---- P-8: Dossiers der Offerte --------------------------------------------------------------

    [Fact]
    public async Task FindDossiers_fragt_das_Dossier_einmal_und_uebersetzt_Nummer_und_Sperre()
    {
        DossiersAre(Dossier(DossierA, 2261104003), Dossier(DossierB, null, isActive: false));

        var found = await Dossiers.FindDossiersAsync(TheOffer, CancellationToken.None);

        found.Should().Equal(
            new OfferDossierRef(DossierA, 2261104003, IsLocked: false),
            new OfferDossierRef(DossierB, Number: null, IsLocked: true));
        _sender.ReceivedCalls().Should().ContainSingle()
            .Which.GetArguments()[0].Should().Be(new FindDossiersByQuotation(TheOffer));
    }

    [Fact]
    public async Task FindDossiers_meldet_ein_abgeschlossenes_Dossier_als_gesperrt()
    {
        DossiersAre(Dossier(DossierA, 2261104003, isOpen: false));

        var found = await Dossiers.FindDossiersAsync(TheOffer, CancellationToken.None);

        found.Should().ContainSingle().Which.IsLocked.Should().BeTrue();
    }

    [Fact]
    public async Task FindDossiers_laesst_gelieferte_geloeschte_Dossiers_weg()
    {
        DossiersAre(Dossier(DossierGone, 2261104001, isDeleted: true), Dossier(DossierA, 2261104003));

        var found = await Dossiers.FindDossiersAsync(TheOffer, CancellationToken.None);

        found.Select(dossier => dossier.DossierId).Should().Equal(DossierA);
    }

    [Fact]
    public async Task FindDossiers_ohne_Dossier_liefert_eine_leere_Liste()
    {
        DossiersAre();

        (await Dossiers.FindDossiersAsync(TheOffer, CancellationToken.None)).Should().BeEmpty();
    }

    [Fact]
    public async Task FindDossiers_mit_leerer_Id_fragt_nicht_nach()
    {
        (await Dossiers.FindDossiersAsync(Guid.Empty, CancellationToken.None)).Should().BeEmpty();

        _sender.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task FindDossiers_bricht_bei_einem_Fehler_ab_statt_kein_Dossier_zu_melden()
    {
        _sender.Send(Arg.Any<FindDossiersByQuotation>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<DossierSummaryDto>>(new UnauthorizedError())));

        var act = () => Dossiers.FindDossiersAsync(TheOffer, CancellationToken.None);

        var thrown = await act.Should().ThrowAsync<InvalidOperationException>();
        thrown.Which.Message.Should().Contain(nameof(FindDossiersByQuotation)).And.Contain(ErrorCodes.Security.Unauthorized);
    }

    [Fact]
    public async Task Mit_Adapter_verweigert_die_Loeschsperre_eine_Offerte_im_Dossier()
    {
        DossiersAre(Dossier(DossierA, 2261104003));
        var links = Substitute.For<IOfferOrderLinkRepository>();
        links.AnyAsync(Arg.Any<OfferId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(false));
        var guard = new OfferHandoverDeletionGuard(links, Dossiers);

        var result = await guard.CanDeleteAsync(OfferId.From(TheOffer), CancellationToken.None);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Which;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(OfferHandoverDeletionGuard.InDossierRule);
        error.Message.Should().Contain("2261104003");
    }

    [Fact]
    public async Task Mit_Adapter_laesst_die_Loeschsperre_eine_Offerte_ohne_Dossier_durch()
    {
        DossiersAre();
        var links = Substitute.For<IOfferOrderLinkRepository>();
        links.AnyAsync(Arg.Any<OfferId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(false));
        var guard = new OfferHandoverDeletionGuard(links, Dossiers);

        var result = await guard.CanDeleteAsync(OfferId.From(TheOffer), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Mit_Adapter_meldet_die_Offerte_das_Dossier_als_angeschlossen()
    {
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(true);

        var result = await new GetOfferCapabilitiesHandler(Dossiers, user).Handle(new GetOfferCapabilities(), CancellationToken.None);

        result.Value.Should().Be(new OfferCapabilitiesDto(Dossiers: true));
        _sender.ReceivedCalls().Should().BeEmpty();
    }

    // ---- Namen der Empfänger ----------------------------------------------------------------

    [Fact]
    public async Task GetNames_fragt_einmal_fuer_alle_Ids_und_uebernimmt_den_Anzeigenamen()
    {
        AddressesAre(Address(Muster, "Muster Anna"), Address(Beispiel, "Beispiel AG", isDeleted: true));

        var names = await Names.GetNamesAsync([Beispiel, Muster, Unknown, Muster, Guid.Empty], CancellationToken.None);

        names.Should().BeEquivalentTo(new Dictionary<Guid, string> { [Muster] = "Muster Anna", [Beispiel] = "Beispiel AG" });
        AddressQueries().Should().ContainSingle().Which.Ids.Should().Equal(Beispiel, Muster, Unknown);
    }

    [Fact]
    public async Task GetNames_teilt_mehr_als_200_Ids_auf()
    {
        var ids = Enumerable.Range(1, 450).Select(number => new Guid(number, 0, 0, new byte[8])).ToList();
        AddressesAre(ids.Select(id => Address(id, $"Adresse {id:N}")).ToArray());

        var names = await Names.GetNamesAsync(ids, CancellationToken.None);

        names.Should().HaveCount(450);
        names[ids[449]].Should().Be($"Adresse {ids[449]:N}");
        var queries = AddressQueries();
        queries.Select(query => query.Ids.Count).Should().Equal(200, 200, 50);
        queries.SelectMany(query => query.Ids).Should().Equal(ids);
    }

    [Fact]
    public async Task GetNames_ohne_Ids_fragt_nicht_nach()
    {
        var names = await Names.GetNamesAsync([Guid.Empty], CancellationToken.None);

        names.Should().BeEmpty();
        _sender.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task GetNames_bricht_bei_einem_Fehler_ab()
    {
        _sender.Send(Arg.Any<ListAddressOptionsByIds>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<AddressOptionDto>>(new UnauthorizedError())));

        var act = () => Names.GetNamesAsync([Muster], CancellationToken.None);

        var thrown = await act.Should().ThrowAsync<InvalidOperationException>();
        thrown.Which.Message.Should().Contain(nameof(ListAddressOptionsByIds)).And.Contain(ErrorCodes.Security.Unauthorized);
    }

    // ---- Ersatz-Umsetzungen des Moduls ------------------------------------------------------

    [Fact]
    public async Task Die_Ersatz_Umsetzungen_kennen_weder_Dossiers_noch_Namen()
    {
        var directory = new UnavailableOfferDossierDirectory();
        var names = new UnavailableOfferAddresseeNames();

        directory.IsAvailable.Should().BeFalse();
        (await directory.FindDossiersAsync(TheOffer, CancellationToken.None)).Should().BeEmpty();
        names.IsAvailable.Should().BeFalse();
        (await names.GetNamesAsync([Muster], CancellationToken.None)).Should().BeEmpty();
        _sender.ReceivedCalls().Should().BeEmpty();
    }
}
