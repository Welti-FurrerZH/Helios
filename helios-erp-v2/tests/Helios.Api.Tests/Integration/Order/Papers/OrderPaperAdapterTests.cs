using FluentAssertions;
using FluentResults;
using Helios.Api.Integration;
using Helios.Modules.Address.Application.Addresses;
using Helios.Modules.Address.Application.Countries;
using Helios.Modules.Document.Application.PrintLayouts;
using Helios.Modules.Employee.Application.Employees;
using Helios.Modules.Employee.Application.Functions;
using Helios.Modules.Employee.Application.Vehicles;
using Helios.Modules.Order.Application.Papers;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.SystemAdmin.Application.Types;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Order.Papers;

/// <summary>
/// Adapter der Ports des Pakets «Zusatzreiter und Papiere» des Auftrags (A7): Attrappe für
/// <see cref="ISender"/>, Adapter über ihren Port aus dem Container (Muster <c>UserNameLookupAdapterTests</c>).
/// </summary>
/// <remarks>
/// Bis die Zeilen des Pakets in <c>AddHeliosIntegration</c> eingetragen sind (Zusammenführung der
/// Welle), trägt der Test die Adapter nach dem Aufruf selbst ein; danach ist das ohne Wirkung.
/// </remarks>
public sealed class OrderPaperAdapterTests : IDisposable
{
    private static readonly Guid DepartmentId = Guid.Parse("7c7c0000-0000-4000-8000-0000000000d1");
    private static readonly Guid CountryId = Guid.Parse("7c7c0000-0000-4000-8000-0000000000c1");
    private static readonly Guid EmployeeId = Guid.Parse("7c7c0000-0000-4000-8000-0000000000e1");
    private static readonly Guid VehicleId = Guid.Parse("7c7c0000-0000-4000-8000-0000000000e2");
    private static readonly Guid FunctionId = Guid.Parse("7c7c0000-0000-4000-8000-0000000000f1");

    private static readonly (Type Port, string Adapter)[] Adapters =
    [
        (typeof(IOrderPrintLayoutSource), "OrderPrintLayoutSourceAdapter"),
        (typeof(IOrderPaperDirectory), "OrderPaperDirectoryAdapter"),
    ];

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public OrderPaperAdapterTests()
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
        typeof(IntegrationRegistration).Assembly.GetType("Helios.Api.Integration.Order.Papers." + name, throwOnError: true)!;

    private T Port<T>()
        where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();

    private static AddressOptionDto Address(Guid id) =>
        new(id, null, 1, null, "", "Muster", "Hans", "Muster Hans", "", "", "Seestrasse 5", "", "8001", "Zürich", CountryId, "de",
            "044 111 22 33", "", "", false, true, false,
            [new AddressContactOptionDto(Guid.NewGuid(), null, 1, null, "", "Muster", "Erika", "Muster Erika", "044 111 22 34", "079 1", "e@x.ch", "", "", true, true, false)]);

    [Fact]
    public void Beide_Adapter_melden_verfuegbar()
    {
        Port<IOrderPrintLayoutSource>().IsAvailable.Should().BeTrue();
        Port<IOrderPaperDirectory>().IsAvailable.Should().BeTrue();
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

    [Fact]
    public async Task Drucklayout_des_Bereichs_ohne_Druckvorlage()
    {
        var letterhead = new PrintLetterhead { SenderLine = "Muster AG" };
        _sender.Send(new GetEffectivePrintLayout(null, DepartmentId), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(new EffectivePrintLayoutDto(Guid.NewGuid(), "Standard", PrintLayoutSources.Department, PrintPageSetup.A4Portrait, letterhead))));

        var layout = await Port<IOrderPrintLayoutSource>().GetAsync(DepartmentId, CancellationToken.None);

        layout.Value.Should().Be(new OrderPrintLayout("Standard", PrintPageSetup.A4Portrait, letterhead));
    }

    [Fact]
    public async Task Ein_Fehler_des_Drucklayouts_geht_unveraendert_zurueck()
    {
        var error = new UnauthorizedError();
        _sender.Send(Arg.Any<GetEffectivePrintLayout>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<EffectivePrintLayoutDto>(error)));

        var layout = await Port<IOrderPrintLayoutSource>().GetAsync(DepartmentId, CancellationToken.None);

        layout.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }

    [Fact]
    public async Task Adressen_kommen_je_200_Ids_in_einem_Aufruf_mit_Kontaktpersonen()
    {
        var ids = Enumerable.Range(0, 250).Select(_ => Guid.NewGuid()).ToList();
        _sender.Send(Arg.Any<ListAddressOptionsByIds>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(Result.Ok<IReadOnlyList<AddressOptionDto>>(call.Arg<ListAddressOptionsByIds>().Ids.Select(Address).ToList())));

        var addresses = await Port<IOrderPaperDirectory>().GetAddressesAsync(ids, CancellationToken.None);

        addresses.Value.Should().HaveCount(250);
        await _sender.Received(2).Send(Arg.Any<ListAddressOptionsByIds>(), Arg.Any<CancellationToken>());
        var first = addresses.Value[0];
        first.Street.Should().Be("Seestrasse 5");
        first.CountryId.Should().Be(CountryId);
        first.Contacts.Should().ContainSingle().Which.DisplayName.Should().Be("Muster Erika");
    }

    [Fact]
    public async Task Laender_in_der_Sprache_des_Papiers()
    {
        _sender.Send(new ListCountryOptions("fr", true), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<CountryOptionDto>>(
            [
                new CountryOptionDto(CountryId, null, "DE", "DEU", "D", 276, "+49", "Allemagne", false, []),
                new CountryOptionDto(Guid.NewGuid(), null, "FR", "FRA", "F", 250, "+33", "France", false, []),
            ])));

        var countries = await Port<IOrderPaperDirectory>().GetCountriesAsync([CountryId], "fr", CancellationToken.None);

        countries.Value.Should().Equal(new OrderPaperCountry(CountryId, "DE", "Allemagne"));
    }

    [Fact]
    public async Task Benutzer_mit_Telefon_und_E_Mail()
    {
        var userId = Guid.NewGuid();
        _sender.Send(Arg.Any<ListUserContactsByIds>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<UserContactDto>>(
                [new UserContactDto(userId, "Anna Beispiel", "Anna", "Beispiel", "Disponentin", "044 555", "", "anna@example.ch", false)])));

        var users = await Port<IOrderPaperDirectory>().GetUsersAsync([userId], CancellationToken.None);

        users.Value.Should().Equal(new OrderPaperPerson(userId, "Anna Beispiel", "044 555", "anna@example.ch"));
    }

    [Fact]
    public async Task Typen_auch_geloeschte_ein_gueltiger_Wert_geht_vor()
    {
        _sender.Send(new ListTypeValues(OrderTypeGroups.TaskInsurance, "de", TypeValueOrder.Number, true), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<TypeValueItem>>(
            [
                new TypeValueItem(Guid.NewGuid(), 2, "alt", "", IsDeleted: true),
                new TypeValueItem(Guid.NewGuid(), 2, "Vollversicherung", "", IsDeleted: false),
                new TypeValueItem(Guid.NewGuid(), 3, "Teilversicherung", "", IsDeleted: true),
            ])));

        var texts = await Port<IOrderPaperDirectory>().GetTypeTextsAsync(OrderTypeGroups.TaskInsurance, "de", CancellationToken.None);

        texts.Value.Should().BeEquivalentTo(new Dictionary<int, string> { [2] = "Vollversicherung", [3] = "Teilversicherung" });
    }

    [Fact]
    public async Task Ressourcen_je_Art_aus_den_Auswahllisten_auch_inaktive()
    {
        _sender.Send(new ListStaffMemberOptions(IncludeInactive: true), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<StaffMemberOptionDto>>(
            [
                new StaffMemberOptionDto(EmployeeId, "Träger Hans", "Träger", "Hans", 17, null, null, [], [], [], false),
                new StaffMemberOptionDto(Guid.NewGuid(), "Andere Person", "Andere", "Person", 18, null, null, [], [], [], true),
            ])));
        _sender.Send(new ListVehicleOptions(IncludeInactive: true), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<VehicleOptionDto>>(
                [new VehicleOptionDto(VehicleId, 5, "Möbelwagen", "ZH 12345 Möbelwagen", "ZH 12345", null, null, null, null, [], null, true)])));

        var resources = await Port<IOrderPaperDirectory>().GetResourcesAsync(
            [new OrderPaperResourceKey(OrderResourceKinds.Employee, EmployeeId), new OrderPaperResourceKey(OrderResourceKinds.Vehicle, VehicleId)],
            CancellationToken.None);

        resources.Value.Should().BeEquivalentTo(new[]
        {
            new OrderPaperResource(OrderResourceKinds.Employee, EmployeeId, "Träger Hans"),
            new OrderPaperResource(OrderResourceKinds.Vehicle, VehicleId, "ZH 12345 Möbelwagen"),
        });
        await _sender.DidNotReceive().Send(Arg.Any<ListResourceFunctionOptions>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Funktionen_auch_inaktive_und_ein_Fehler_geht_zurueck()
    {
        _sender.Send(new ListResourceFunctionOptions(IncludeInactive: true), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<ResourceFunctionOptionDto>>(
                [new ResourceFunctionOptionDto(FunctionId, "Chauffeur", 2, null, 1, false, false, null)])));

        var functions = await Port<IOrderPaperDirectory>().GetFunctionNamesAsync([FunctionId], CancellationToken.None);

        functions.Value.Should().BeEquivalentTo(new Dictionary<Guid, string> { [FunctionId] = "Chauffeur" });

        var error = new UnauthorizedError();
        _sender.Send(Arg.Any<ListResourceFunctionOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<ResourceFunctionOptionDto>>(error)));

        (await Port<IOrderPaperDirectory>().GetFunctionNamesAsync([FunctionId], CancellationToken.None)).Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }
}
