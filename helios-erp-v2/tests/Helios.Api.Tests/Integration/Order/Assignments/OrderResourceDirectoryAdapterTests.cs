using FluentAssertions;
using FluentResults;
using Helios.Api.Integration;
using Helios.Modules.Employee.Application.AgencyEmployees;
using Helios.Modules.Employee.Application.AgencyVehicles;
using Helios.Modules.Employee.Application.Employees;
using Helios.Modules.Employee.Application.Vehicles;
using Helios.Modules.Order.Application.Assignments;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Order.Assignments;

/// <summary>
/// Adapter des Ports <see cref="IOrderResourceDirectory"/> (Auftrag → Mitarbeiter, Paket A6): Attrappe
/// für <see cref="ISender"/>, Adapter über seinen Port aus dem Container (Muster
/// <c>UserNameLookupAdapterTests</c>).
/// </summary>
/// <remarks>
/// Bis die Zeile in <c>AddHeliosIntegration</c> steht (Zusammenführung), trägt der Test den Adapter
/// nach dem Aufruf selbst ein; danach ist das ohne Wirkung.
/// </remarks>
public sealed class OrderResourceDirectoryAdapterTests : IDisposable
{
    private static readonly Guid Anna = Guid.Parse("7c6e0000-0000-4000-8000-0000000000a1");
    private static readonly Guid Truck = Guid.Parse("7c6e0000-0000-4000-8000-0000000000b1");
    private static readonly Guid TruckType = Guid.Parse("7c6e0000-0000-4000-8000-0000000000b2");
    private static readonly Guid Helper = Guid.Parse("7c6e0000-0000-4000-8000-0000000000c1");
    private static readonly Guid Van = Guid.Parse("7c6e0000-0000-4000-8000-0000000000d1");
    private static readonly Guid Department = Guid.Parse("7c6e0000-0000-4000-8000-0000000000e1");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public OrderResourceDirectoryAdapterTests()
    {
        var services = IntegrationTestServices.WithSender(_sender);
        services.TryAddScoped<IOrderResourceDirectory, UnavailableOrderResourceDirectory>();
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());
        var adapter = typeof(IntegrationRegistration).Assembly.GetType("Helios.Api.Integration.Order.Assignments.OrderResourceDirectoryAdapter", throwOnError: true)!;
        if (services.Single(descriptor => descriptor.ServiceType == typeof(IOrderResourceDirectory)).ImplementationType == typeof(UnavailableOrderResourceDirectory))
        {
            services.Replace(ServiceDescriptor.Scoped(typeof(IOrderResourceDirectory), adapter));
        }

        _provider = IntegrationTestServices.Build(services);
        _scope = _provider.CreateScope();
    }

    private IOrderResourceDirectory Directory => _scope.ServiceProvider.GetRequiredService<IOrderResourceDirectory>();

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    [Fact]
    public void Adapter_meldet_verfuegbar()
    {
        Directory.IsAvailable.Should().BeTrue();
        Directory.GetType().Name.Should().Be("OrderResourceDirectoryAdapter");
    }

    [Fact]
    public async Task Mitarbeiter_auch_inaktive_ohne_Faehigkeit()
    {
        _sender.Send(Arg.Is<ListStaffMemberOptions>(query => query.IncludeInactive), Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<StaffMemberOptionDto>>([
                new StaffMemberOptionDto(Anna, "Muster Anna", "Muster", "Anna", 17, Department, 1, [], [], [Guid.NewGuid()], IsActive: false),
            ]));

        var found = await Directory.FindAsync(OrderResourceKinds.Employee, Anna, CancellationToken.None);
        var missing = await Directory.FindAsync(OrderResourceKinds.Employee, Guid.NewGuid(), CancellationToken.None);

        found.Value.Should().Be(new OrderResourceReference(OrderResourceKinds.Employee, Anna, false, Department, null));
        missing.IsSuccess.Should().BeTrue();
        missing.Value.Should().BeNull();
    }

    [Fact]
    public async Task Fahrzeug_mit_Fahrzeugtyp()
    {
        _sender.Send(Arg.Is<ListVehicleOptions>(query => query.IncludeInactive), Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<VehicleOptionDto>>([
                new VehicleOptionDto(Truck, 4, "LKW 18 t", "4 LKW 18 t", "ZH 1234", TruckType, Department, null, null, [], 40m, IsActive: true),
            ]));

        var found = await Directory.FindAsync(OrderResourceKinds.Vehicle, Truck, CancellationToken.None);

        found.Value.Should().Be(new OrderResourceReference(OrderResourceKinds.Vehicle, Truck, true, Department, TruckType));
    }

    [Fact]
    public async Task Agentur_Ressourcen_beider_Arten()
    {
        _sender.Send(Arg.Is<ListAgencyEmployeeOptions>(query => query.IncludeInactive), Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<AgencyEmployeeOptionDto>>([
                new AgencyEmployeeOptionDto(Helper, 3, "Helfer", null, "Agentur", TruckType, null, false, true, Department, null),
            ]));
        _sender.Send(Arg.Is<ListAgencyVehicleOptions>(query => query.IncludeInactive), Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<AgencyVehicleOptionDto>>([
                new AgencyVehicleOptionDto(Van, 9, "Lieferwagen", "9 Lieferwagen", null, "Agentur", TruckType, null, false, true, null, null),
            ]));

        var employee = await Directory.FindAsync(OrderResourceKinds.AgencyEmployee, Helper, CancellationToken.None);
        var vehicle = await Directory.FindAsync(OrderResourceKinds.AgencyVehicle, Van, CancellationToken.None);

        employee.Value.Should().Be(new OrderResourceReference(OrderResourceKinds.AgencyEmployee, Helper, true, Department, TruckType));
        vehicle.Value.Should().Be(new OrderResourceReference(OrderResourceKinds.AgencyVehicle, Van, true, null, TruckType));
    }

    [Fact]
    public async Task Fehler_der_Abfrage_wird_durchgereicht()
    {
        _sender.Send(Arg.Any<ListStaffMemberOptions>(), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<IReadOnlyList<StaffMemberOptionDto>>(new UnauthorizedError()));

        var result = await Directory.FindAsync(OrderResourceKinds.Employee, Anna, CancellationToken.None);

        result.HasError<UnauthorizedError>().Should().BeTrue();
    }

    [Fact]
    public async Task Unbekannte_Art_ist_unbekannt()
    {
        var result = await Directory.FindAsync(9, Anna, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeNull();
        await _sender.DidNotReceiveWithAnyArgs().Send(default(ListStaffMemberOptions)!, default);
    }
}
