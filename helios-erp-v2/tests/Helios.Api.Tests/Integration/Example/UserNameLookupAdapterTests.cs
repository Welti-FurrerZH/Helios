using FluentAssertions;
using FluentResults;
using Helios.Api.Integration;
using Helios.Api.Integration.Example;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Shared.Application.Errors;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Example;

/// <summary>
/// Muster für die Tests eines Adapters: Attrappe für <see cref="ISender"/>, Adapter über seinen
/// Port aus dem Container (Geschäftskern-Vertrag 1.3).
/// </summary>
public sealed class UserNameLookupAdapterTests : IDisposable
{
    private static readonly Guid Anna = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d5e01");
    private static readonly Guid Beat = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d5e02");
    private static readonly Guid Carla = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d5e03");
    private static readonly Guid Unknown = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d5eff");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public UserNameLookupAdapterTests()
    {
        var services = IntegrationTestServices.WithSender(_sender);
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());
        _provider = IntegrationTestServices.Build(services);
        _scope = _provider.CreateScope();
    }

    private IUserNameLookup Lookup => _scope.ServiceProvider.GetRequiredService<IUserNameLookup>();

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private static UserOptionDto User(Guid id, string displayName, string initials, bool isLocked = false) =>
        new(id, displayName, displayName.ToLowerInvariant(), initials, isLocked, DepartmentId: null, LegacyId: null);

    private void UsersAre(params UserOptionDto[] users) =>
        _sender.Send(Arg.Any<ListUserOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<UserOptionDto>>(users)));

    private void QueryFails(IError error) =>
        _sender.Send(Arg.Any<ListUserOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<UserOptionDto>>(error)));

    [Fact]
    public void Der_Adapter_meldet_verfuegbar()
    {
        Lookup.IsAvailable.Should().BeTrue();
    }

    [Fact]
    public async Task FindMany_fragt_einmal_fuer_alle_Ids_und_liefert_nur_die_verlangten()
    {
        UsersAre(User(Anna, "Anna Muster", "AM"), User(Beat, "Beat Beispiel", "BB", isLocked: true), User(Carla, "Carla Test", "CT"));

        var result = await Lookup.FindManyAsync([Beat, Anna, Unknown, Anna], CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Equal(
            new UserNameEntry(Anna, "Anna Muster", "AM", IsLocked: false),
            new UserNameEntry(Beat, "Beat Beispiel", "BB", IsLocked: true));
        _sender.ReceivedCalls().Should().ContainSingle()
            .Which.GetArguments()[0].Should().Be(new ListUserOptions(IncludeInactive: true));
    }

    [Fact]
    public async Task FindMany_ohne_Ids_fragt_nicht_nach()
    {
        var result = await Lookup.FindManyAsync([], CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
        _sender.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task FindMany_reicht_den_Fehler_der_Abfrage_unveraendert_durch()
    {
        var error = new UnauthorizedError();
        QueryFails(error);

        var result = await Lookup.FindManyAsync([Anna], CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }

    [Fact]
    public async Task Get_liefert_auch_einen_gesperrten_Benutzer()
    {
        UsersAre(User(Anna, "Anna Muster", "AM"), User(Beat, "Beat Beispiel", "BB", isLocked: true));

        var result = await Lookup.GetAsync(Beat, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new UserNameEntry(Beat, "Beat Beispiel", "BB", IsLocked: true));
    }

    [Fact]
    public async Task Get_meldet_einen_unbekannten_Benutzer_als_nicht_gefunden()
    {
        UsersAre(User(Anna, "Anna Muster", "AM"));

        var result = await Lookup.GetAsync(Unknown, CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Get_reicht_den_Fehler_der_Abfrage_unveraendert_durch()
    {
        var error = new UnauthorizedError();
        QueryFails(error);

        var result = await Lookup.GetAsync(Anna, CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }

    [Fact]
    public async Task Die_Ersatz_Umsetzung_laesst_Listen_ohne_Namen_und_lehnt_den_Einzelabruf_ab()
    {
        var unavailable = new UnavailableUserNameLookup();

        unavailable.IsAvailable.Should().BeFalse();
        var many = await unavailable.FindManyAsync([Anna], CancellationToken.None);
        many.IsSuccess.Should().BeTrue();
        many.Value.Should().BeEmpty();

        var single = await unavailable.GetAsync(Anna, CancellationToken.None);
        var error = single.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Which;
        error.Code.Should().Be(ErrorCodes.BusinessRule.ResourceUnavailable);
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("integration.user_name_lookup.unavailable");
        _sender.ReceivedCalls().Should().BeEmpty();
    }
}
