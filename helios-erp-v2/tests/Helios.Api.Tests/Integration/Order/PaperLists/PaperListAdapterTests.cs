using FluentAssertions;
using FluentResults;
using Helios.Api.Integration;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Order.PaperLists;

/// <summary>
/// Adapter der beiden Ports des Pakets «Materialschein-Listen und Druckaufträge» (Entwurf
/// Materialschein 6.2): Attrappe für <see cref="ISender"/>, Adapter über ihren Port aus dem Container
/// (Muster <c>UserNameLookupAdapterTests</c>).
/// </summary>
/// <remarks>
/// Bis die Zeilen des Pakets in <c>AddHeliosIntegration</c> eingetragen sind (Zusammenführung der
/// Welle), trägt der Test die Adapter nach dem Aufruf selbst ein; danach ist das ohne Wirkung.
/// </remarks>
public sealed class PaperListAdapterTests : IDisposable
{
    private static readonly Guid UserId = Guid.Parse("7d7d0000-0000-4000-8000-0000000000a1");
    private static readonly Guid DepartmentId = Guid.Parse("7d7d0000-0000-4000-8000-0000000000d1");

    private static readonly (Type Port, string Adapter)[] Adapters =
    [
        (typeof(IEmptySlipItemCatalog), "EmptySlipItemCatalogAdapter"),
        (typeof(IPaperListUsers), "PaperListUsersAdapter"),
    ];

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public PaperListAdapterTests()
    {
        var services = IntegrationTestServices.WithSender(_sender);
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());
        foreach (var (port, adapter) in Adapters)
        {
            services.Replace(ServiceDescriptor.Scoped(port, AdapterType(adapter)));
        }

        _provider = IntegrationTestServices.Build(services);
        _scope = _provider.CreateScope();
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private static Type AdapterType(string name) =>
        typeof(IntegrationRegistration).Assembly.GetType("Helios.Api.Integration.Order.PaperLists." + name, throwOnError: true)!;

    private T Port<T>()
        where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();

    private static ItemOptionDto Item(string number, string name, int groupType, bool isWarehouseRent = false) =>
        new(Guid.NewGuid(), number, name, null, groupType, isWarehouseRent, null, 1, null, null, null, null, null, null,
            true, false, false, false, false, true, false, true);

    private static UserOptionDto User(Guid? departmentId) =>
        new(UserId, "Anna Muster", "anna", "AM", false, departmentId, 17);

    [Fact]
    public void Beide_Adapter_melden_verfuegbar_und_sind_intern()
    {
        Port<IEmptySlipItemCatalog>().IsAvailable.Should().BeTrue();
        Port<IPaperListUsers>().IsAvailable.Should().BeTrue();
        foreach (var (port, adapter) in Adapters)
        {
            var type = AdapterType(adapter);
            type.IsNotPublic.Should().BeTrue();
            type.IsSealed.Should().BeTrue();
            port.IsAssignableFrom(type).Should().BeTrue();
        }
    }

    [Fact]
    public void AddHeliosIntegration_traegt_fuer_die_Ports_hoechstens_die_Adapter_ein()
    {
        // Vor der Zusammenführung steht noch keine Zeile; danach genau diese Adapter.
        var services = IntegrationTestServices.WithSender(Substitute.For<ISender>());
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());

        foreach (var (port, adapter) in Adapters)
        {
            services.Where(descriptor => descriptor.ServiceType == port)
                .Should().OnlyContain(descriptor => descriptor.ImplementationType == AdapterType(adapter));
        }
    }

    // ---- IEmptySlipItemCatalog -------------------------------------------------------------------

    [Fact]
    public async Task Katalog_liefert_die_Artikel_in_der_Reihenfolge_der_Abfrage_mit_ihrer_Art()
    {
        var items = new[]
        {
            Item("V-100", "Kartonschachtel", 1),
            Item("M-200", "Kleiderbox", 3),
            Item("L-300", "Lagerbox", 3, isWarehouseRent: true),
            Item("D-400", "Möbelpacker", 2),
        };
        _sender.Send(new ListEmptyMaterialSlipItems("fr"), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<ItemOptionDto>>(items)));

        var result = await Port<IEmptySlipItemCatalog>().ListAsync("fr", CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Equal(
            new EmptySlipItem(items[0].Id, "V-100", "Kartonschachtel", PriceLineKind.Sales),
            new EmptySlipItem(items[1].Id, "M-200", "Kleiderbox", PriceLineKind.Rent),
            new EmptySlipItem(items[2].Id, "L-300", "Lagerbox", PriceLineKind.WarehouseRent),
            new EmptySlipItem(items[3].Id, "D-400", "Möbelpacker", PriceLineKind.Service));
        await _sender.Received(1).Send(Arg.Any<ListEmptyMaterialSlipItems>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Katalog_ohne_Sprache_fragt_ohne_Sprache()
    {
        _sender.Send(new ListEmptyMaterialSlipItems(null), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<ItemOptionDto>>([])));

        var result = await Port<IEmptySlipItemCatalog>().ListAsync(" ", CancellationToken.None);

        result.Value.Should().BeEmpty();
        await _sender.Received(1).Send(new ListEmptyMaterialSlipItems(null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ein_Fehler_des_Katalogs_geht_unveraendert_zurueck()
    {
        var error = new UnauthorizedError();
        _sender.Send(Arg.Any<ListEmptyMaterialSlipItems>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<ItemOptionDto>>(error)));

        var result = await Port<IEmptySlipItemCatalog>().ListAsync("de", CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }

    // ---- IPaperListUsers -------------------------------------------------------------------------

    [Fact]
    public async Task Bereich_des_Benutzers_kommt_aus_der_Systemverwaltung()
    {
        _sender.Send(new GetUserOption(UserId), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(User(DepartmentId))));

        var departmentId = await Port<IPaperListUsers>().GetDepartmentIdAsync(UserId, CancellationToken.None);

        departmentId.Should().Be(DepartmentId);
    }

    [Fact]
    public async Task Benutzer_ohne_Bereich_und_unbekannte_Benutzer_haben_keinen_Bereich()
    {
        var unknown = Guid.NewGuid();
        var empty = Guid.NewGuid();
        _sender.Send(new GetUserOption(UserId), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(User(null))));
        _sender.Send(new GetUserOption(empty), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(User(Guid.Empty))));
        _sender.Send(new GetUserOption(unknown), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<UserOptionDto>(new NotFoundError("Benutzer", unknown))));

        (await Port<IPaperListUsers>().GetDepartmentIdAsync(UserId, CancellationToken.None)).Should().BeNull();
        (await Port<IPaperListUsers>().GetDepartmentIdAsync(empty, CancellationToken.None)).Should().BeNull();
        (await Port<IPaperListUsers>().GetDepartmentIdAsync(unknown, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task Ohne_Benutzer_fragt_der_Adapter_nicht()
    {
        (await Port<IPaperListUsers>().GetDepartmentIdAsync(Guid.Empty, CancellationToken.None)).Should().BeNull();

        await _sender.DidNotReceive().Send(Arg.Any<GetUserOption>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Ein unerwarteter Fehler gilt nicht still als «ohne Bereich»: Sonst fiele der feste Bereich der
    /// Maske «Auftragsscheine drucken» weg (L-12).
    /// </summary>
    [Fact]
    public async Task Ein_unerwarteter_Fehler_bricht_ab()
    {
        _sender.Send(Arg.Any<GetUserOption>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<UserOptionDto>(new UnauthorizedError())));

        var call = () => Port<IPaperListUsers>().GetDepartmentIdAsync(UserId, CancellationToken.None);

        (await call.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*GetUserOption*");
    }
}
