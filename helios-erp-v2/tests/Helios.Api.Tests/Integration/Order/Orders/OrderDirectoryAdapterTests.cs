using FluentAssertions;
using FluentResults;
using Helios.Api.Integration;
using Helios.Modules.Customer.Application.Customers;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.SystemAdmin.Application.Departments;
using Helios.Shared.Application.Errors;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Order.Orders;

/// <summary>
/// Adapter des Auftrags zu Bereich und Kunde (<c>Integration/Order/Orders/</c>, Paket A3): Attrappe
/// für <see cref="ISender"/>, Adapter über ihren Port aus dem Container (Muster
/// <c>UserNameLookupAdapterTests</c>).
/// </summary>
/// <remarks>
/// Bis die Zeilen der Registrierung bei der Zusammenführung in <c>AddHeliosIntegration</c> stehen,
/// trägt der Test die Adapter selbst ein (<c>TryAdd</c>); danach tut das nichts mehr, und der Test
/// prüft auch die Registrierung.
/// </remarks>
public sealed class OrderDirectoryAdapterTests : IDisposable
{
    private const string AdapterNamespace = "Helios.Api.Integration.Order.Orders.";

    private static readonly Guid Zurich = Guid.Parse("7a3e0000-0000-4000-8000-000000000001");
    private static readonly Guid Basel = Guid.Parse("7a3e0000-0000-4000-8000-000000000002");
    private static readonly Guid Muster = Guid.Parse("7a3e0000-0000-4000-8000-0000000000c1");
    private static readonly Guid Address = Guid.Parse("7a3e0000-0000-4000-8000-0000000000a1");
    private static readonly Guid Euro = Guid.Parse("7a3e0000-0000-4000-8000-0000000000e1");
    private static readonly Guid PriceList = Guid.Parse("7a3e0000-0000-4000-8000-0000000000f1");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public OrderDirectoryAdapterTests()
    {
        var services = IntegrationTestServices.WithSender(_sender);
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());
        AddAdapter<IDepartmentDirectory>(services, "DepartmentDirectoryAdapter");
        AddAdapter<ICustomerDirectory>(services, "CustomerDirectoryAdapter");
        _provider = IntegrationTestServices.Build(services);
        _scope = _provider.CreateScope();
    }

    private IDepartmentDirectory Departments => _scope.ServiceProvider.GetRequiredService<IDepartmentDirectory>();

    private ICustomerDirectory Customers => _scope.ServiceProvider.GetRequiredService<ICustomerDirectory>();

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private static void AddAdapter<TPort>(IServiceCollection services, string adapterName)
    {
        var adapterType = typeof(IntegrationRegistration).Assembly.GetType(AdapterNamespace + adapterName, throwOnError: true)!;
        services.TryAdd(ServiceDescriptor.Scoped(typeof(TPort), adapterType));
    }

    private static DepartmentOption Department(Guid id, int number, string abbreviation, bool isScheduling = false, bool isDeleted = false) =>
        new(id, null, number, abbreviation, "Bereich " + abbreviation, isScheduling, isDeleted, [], []);

    private static CustomerOptionDto Customer(bool isActive = true, bool isBlocked = false, bool isDeleted = false) =>
        new(Muster, null, 1042, "Muster AG", Address, 0, null, null, null, null, 0, 0, Euro, null, null, null, 0, null, 30, 0m, 0, 0, string.Empty,
            isActive, isBlocked, isDeleted)
        {
            PriceListId = PriceList,
        };

    [Fact]
    public void Beide_Adapter_melden_verfuegbar()
    {
        Departments.IsAvailable.Should().BeTrue();
        Departments.GetType().Name.Should().Be("DepartmentDirectoryAdapter");
        Customers.IsAvailable.Should().BeTrue();
        Customers.GetType().Name.Should().Be("CustomerDirectoryAdapter");
    }

    [Fact]
    public async Task Der_Bereich_kommt_mit_Nummer_aus_der_Auswahl_samt_geloeschten()
    {
        _sender.Send(Arg.Any<ListDepartmentOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<DepartmentOption>>(
                [Department(Basel, 4, "BS"), Department(Zurich, 3, "ZH", isScheduling: true, isDeleted: true)])));

        var department = await Departments.GetAsync(Zurich, CancellationToken.None);

        department.Should().Be(new DepartmentReference(Zurich, 3, "ZH", IsSchedulingDepartment: true));
        _sender.ReceivedCalls().Should().ContainSingle()
            .Which.GetArguments()[0].Should().Be(new ListDepartmentOptions(IncludeDeleted: true));
    }

    [Fact]
    public async Task Ein_unbekannter_Bereich_ist_null_und_eine_leere_Id_fragt_nicht_nach()
    {
        _sender.Send(Arg.Any<ListDepartmentOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<DepartmentOption>>([Department(Basel, 4, "BS")])));

        (await Departments.GetAsync(Zurich, CancellationToken.None)).Should().BeNull();
        (await Departments.GetAsync(Guid.Empty, CancellationToken.None)).Should().BeNull();
        _sender.ReceivedCalls().Should().ContainSingle();
    }

    [Fact]
    public async Task Ein_Fehler_der_Bereichsabfrage_bricht_ab()
    {
        _sender.Send(Arg.Any<ListDepartmentOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<DepartmentOption>>(new UnauthorizedError())));

        var act = () => Departments.GetAsync(Zurich, CancellationToken.None);

        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain(nameof(ListDepartmentOptions));
    }

    [Fact]
    public async Task Der_Kunde_traegt_Vorgaben_und_Sperre()
    {
        _sender.Send(new GetCustomerOption(Muster), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(Customer(isBlocked: true))));

        var customer = await Customers.GetAsync(Muster, CancellationToken.None);

        customer.Should().Be(new CustomerReference(Muster, 1042, "Muster AG", Address, Euro, PriceList, 30, IsBlocked: true, IsActive: true));
    }

    [Fact]
    public async Task Ein_geloeschter_Kunde_gilt_als_nicht_aktiv()
    {
        _sender.Send(new GetCustomerOption(Muster), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(Customer(isDeleted: true))));

        var customer = await Customers.GetAsync(Muster, CancellationToken.None);

        customer!.IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Ein_unbekannter_Kunde_ist_null_ein_anderer_Fehler_bricht_ab()
    {
        _sender.Send(new GetCustomerOption(Muster), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<CustomerOptionDto>(new NotFoundError("Kunde", Muster))));
        _sender.Send(new GetCustomerOption(Basel), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<CustomerOptionDto>(new UnauthorizedError())));

        (await Customers.GetAsync(Muster, CancellationToken.None)).Should().BeNull();
        var act = () => Customers.GetAsync(Basel, CancellationToken.None);
        await act.Should().ThrowAsync<InvalidOperationException>();
    }
}
