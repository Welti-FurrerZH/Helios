using FluentAssertions;
using FluentResults;
using Helios.Api.Integration;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.SystemAdmin.Application.Departments;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Shared.Application.Errors;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Quotation.Offers;

/// <summary>
/// Adapter der Ports des Kerns der Offerte (Paket O1): Attrappe für <see cref="ISender"/>, Adapter
/// über ihren Port aus dem Container (Muster <c>UserNameLookupAdapterTests</c>). Setzt die Zeilen
/// des Pakets in <c>AddHeliosIntegration</c> voraus.
/// </summary>
public sealed class OfferCoreAdapterTests : IDisposable
{
    private static readonly Guid Zurich = Guid.Parse("5a1e0000-0000-4000-8000-000000000001");
    private static readonly Guid Basel = Guid.Parse("5a1e0000-0000-4000-8000-000000000002");
    private static readonly Guid Removals = Guid.Parse("5a1e0000-0000-4000-8000-0000000000b1");
    private static readonly Guid OldBranch = Guid.Parse("5a1e0000-0000-4000-8000-0000000000b2");
    private static readonly Guid PriceList = Guid.Parse("5a1e0000-0000-4000-8000-0000000000f1");
    private static readonly Guid Anna = Guid.Parse("5a1e0000-0000-4000-8000-00000000a001");
    private static readonly Guid Beat = Guid.Parse("5a1e0000-0000-4000-8000-00000000a002");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public OfferCoreAdapterTests()
    {
        var services = IntegrationTestServices.WithSender(_sender);
        services.AddHeliosIntegration(IntegrationTestServices.Configuration(
            ("Helios:Quotation:DefaultConsultantUserLegacyId", "41"),
            ("Helios:Quotation:DefaultSalesUserLegacyId", null)));
        _provider = IntegrationTestServices.Build(services);
        _scope = _provider.CreateScope();
    }

    private T Port<T>()
        where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private static DepartmentOption Department(Guid id, string abbreviation, bool isDeleted = false) =>
        new(
            id,
            LegacyId: null,
            Number: 3,
            abbreviation,
            Name: "Umzüge " + abbreviation,
            IsSchedulingDepartment: false,
            isDeleted,
            Branches:
            [
                new DepartmentBranchOption(Removals, null, 1, "Privatumzug", IsDeleted: false),
                new DepartmentBranchOption(OldBranch, null, 2, "Alt", IsDeleted: true),
            ],
            Locations: [])
        {
            PriceListId = PriceList,
        };

    private static UserOptionDto User(Guid id, Guid? departmentId, int? legacyId) =>
        new(id, "Anna Muster", "anna", "AM", IsLocked: false, departmentId, legacyId);

    // ---- Bereiche -----------------------------------------------------------------------------

    [Fact]
    public void Die_Adapter_melden_verfuegbar()
    {
        Port<IOfferDepartmentDirectory>().IsAvailable.Should().BeTrue();
        Port<IOfferUserContext>().IsAvailable.Should().BeTrue();
    }

    [Fact]
    public async Task Bereich_wird_mit_Abkuerzung_Sparten_und_Preisliste_geliefert_auch_geloeschte()
    {
        _sender.Send(Arg.Any<ListDepartmentOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<DepartmentOption>>([Department(Basel, "BS"), Department(Zurich, "ZH", isDeleted: true)])));

        var result = await Port<IOfferDepartmentDirectory>().GetAsync(Zurich, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Abbreviation.Should().Be("ZH");
        result.Value.IsDeleted.Should().BeTrue();
        result.Value.PriceListId.Should().Be(PriceList);
        result.Value.Branches.Should().Equal(
            new OfferDepartmentBranch(Removals, "Privatumzug", IsDeleted: false),
            new OfferDepartmentBranch(OldBranch, "Alt", IsDeleted: true));
        _sender.ReceivedCalls().Should().ContainSingle()
            .Which.GetArguments()[0].Should().Be(new ListDepartmentOptions(IncludeDeleted: true));
    }

    [Fact]
    public async Task Unbekannter_Bereich_meldet_nicht_gefunden()
    {
        _sender.Send(Arg.Any<ListDepartmentOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<DepartmentOption>>([Department(Basel, "BS")])));

        var result = await Port<IOfferDepartmentDirectory>().GetAsync(Zurich, CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Fehler_der_Systemverwaltung_werden_unveraendert_durchgereicht()
    {
        var error = new UnauthorizedError();
        _sender.Send(Arg.Any<ListDepartmentOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<DepartmentOption>>(error)));

        var result = await Port<IOfferDepartmentDirectory>().GetAsync(Zurich, CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }

    // ---- Benutzer -----------------------------------------------------------------------------

    [Fact]
    public async Task Bereich_des_Benutzers_kommt_aus_seiner_Auswahlzeile()
    {
        _sender.Send(Arg.Any<GetUserOption>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(User(Anna, Zurich, 7))));

        var department = await Port<IOfferUserContext>().GetDepartmentIdAsync(Anna, CancellationToken.None);

        department.Should().Be(Zurich);
        _sender.ReceivedCalls().Should().ContainSingle().Which.GetArguments()[0].Should().Be(new GetUserOption(Anna));
    }

    [Fact]
    public async Task Unbekannter_Benutzer_hat_keinen_Bereich()
    {
        _sender.Send(Arg.Any<GetUserOption>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<UserOptionDto>(new NotFoundError("Benutzer", Anna))));

        var department = await Port<IOfferUserContext>().GetDepartmentIdAsync(Anna, CancellationToken.None);

        department.Should().BeNull();
    }

    [Fact]
    public async Task Alte_Benutzernummer_wird_einem_Benutzer_zugeordnet()
    {
        _sender.Send(Arg.Any<ListUserOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<UserOptionDto>>([User(Anna, null, 7), User(Beat, null, 41)])));

        var users = Port<IOfferUserContext>();

        (await users.FindUserIdByLegacyIdAsync(41, CancellationToken.None)).Should().Be(Beat);
        (await users.FindUserIdByLegacyIdAsync(99, CancellationToken.None)).Should().BeNull();
    }

    // ---- Vorgaben aus der Konfiguration -------------------------------------------------------

    [Fact]
    public void Vorgaben_fuer_neue_Offerten_kommen_aus_der_Konfiguration()
    {
        Port<OfferCreationDefaults>().Should().Be(new OfferCreationDefaults(ConsultantUserLegacyId: 41, SalesUserLegacyId: null));
    }
}
