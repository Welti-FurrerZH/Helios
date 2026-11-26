using FluentAssertions;
using FluentResults;
using Helios.Api.Integration;
using Helios.Api.Integration.Tablet;
using Helios.Modules.Address.Application.Addresses;
using Helios.Modules.Customer.Application.Customers;
using Helios.Modules.Employee.Application.Integration.Tablet;
using Helios.Modules.Item.Application.Integration.Tablet;
using Helios.Modules.Order.Application.Feedback.Integration;
using Helios.Modules.Order.Application.Integration.Tablet;
using Helios.Modules.Project.Application.DossierIntegration;
using Helios.Modules.SystemAdmin.Application.Departments;
using Helios.Modules.SystemAdmin.Application.Types;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Common.Ports;
using Helios.Shared.Application.Errors;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using PortLookup = Helios.Modules.Tablet.Application.Common.Ports.TabletResourceLookup;

namespace Helios.Api.Tests.Integration.Tablet;

/// <summary>
/// Adapter der Ports des Moduls Tablet (Entwurf XOR 6.1, Paket X2) nach dem Muster
/// <c>UserNameLookupAdapterTests</c>: Attrappe für <see cref="ISender"/>, Adapter über den Port aus dem
/// Container. Alle Namen und Nummern sind erfunden.
/// </summary>
public sealed class TabletAdapterTests : IDisposable
{
    private static readonly Guid Task1 = Guid.Parse("7a000000-0000-4000-8000-000000000001");
    private static readonly Guid Order1 = Guid.Parse("7a000000-0000-4000-8000-000000000002");
    private static readonly Guid Dossier1 = Guid.Parse("7a000000-0000-4000-8000-000000000003");
    private static readonly Guid Customer1 = Guid.Parse("7a000000-0000-4000-8000-000000000004");
    private static readonly Guid Address1 = Guid.Parse("7a000000-0000-4000-8000-000000000005");
    private static readonly Guid User1 = Guid.Parse("7a000000-0000-4000-8000-000000000006");
    private static readonly Guid Department1 = Guid.Parse("7a000000-0000-4000-8000-000000000007");
    private static readonly Guid Item1 = Guid.Parse("7a000000-0000-4000-8000-000000000008");
    private static readonly Guid Service1 = Guid.Parse("7a000000-0000-4000-8000-000000000009");
    private static readonly Guid Function1 = Guid.Parse("7a000000-0000-4000-8000-00000000000a");
    private static readonly Guid Employee1 = Guid.Parse("7a000000-0000-4000-8000-00000000000b");
    private static readonly Guid Assignment1 = Guid.Parse("7a000000-0000-4000-8000-00000000000c");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public TabletAdapterTests()
    {
        var services = IntegrationTestServices.WithSender(_sender);
        var configuration = IntegrationTestServices.Configuration();
        services.AddHeliosIntegration(configuration);
        services.AddHeliosTabletIntegration(configuration);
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

    private void Returns<TResponse>(IRequest<Result<TResponse>> request, TResponse value) =>
        _sender.Send(Arg.Is<IRequest<Result<TResponse>>>(sent => sent.GetType() == request.GetType()), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(value)));

    private void UnitsAre(params (int Number, string Name)[] units) =>
        _sender.Send(Arg.Is<ListTypeValues>(query => query.GroupKey == 1072), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<TypeValueItem>>(
                units.Select(unit => new TypeValueItem(Guid.NewGuid(), unit.Number, unit.Name, string.Empty, false)).ToList())));

    private void DepartmentsAre(params (Guid Id, int Number)[] departments) =>
        _sender.Send(Arg.Any<ListDepartmentOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<DepartmentOption>>(departments
                .Select(department => new DepartmentOption(department.Id, null, department.Number, "B" + department.Number, "Bereich", true, false, [], []))
                .ToList())));

    [Fact]
    public void Alle_Ports_sind_mit_Adaptern_verbunden_die_Einstellungen_mit_den_Vorgaben()
    {
        Port<ITabletOrderSource>().IsAvailable.Should().BeTrue();
        Port<ITabletOrderWriter>().IsAvailable.Should().BeTrue();
        Port<ITabletResourceSource>().IsAvailable.Should().BeTrue();
        Port<ITabletItemSource>().IsAvailable.Should().BeTrue();
        var options = _provider.GetRequiredService<TabletOptions>();
        options.Enabled.Should().BeFalse();
        options.DryRun.Should().BeTrue();
    }

    [Fact]
    public async Task Artikelliste_mit_Text_der_Einheit_und_Gruppe()
    {
        Returns(new ListTabletItems(), (IReadOnlyList<TabletItemDto>)[new TabletItemDto(Item1, 345, "100", "Karton", 3, 1, false, true, "K", "Verkauf")]);
        UnitsAre((3, "Stk"));

        var result = await Port<ITabletItemSource>().ListItemsAsync(CancellationToken.None);

        result.Value.Should().ContainSingle().Which.Should().Be(new TabletItemSource(Item1, 345, "100", "Karton", "Stk", 1, "Verkauf", true));
    }

    [Fact]
    public async Task Artikelsuche_teilt_mehr_als_200_Schluessel_auf()
    {
        _sender.Send(Arg.Any<FindTabletItems>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<TabletItemDto>>([])));

        var result = await Port<ITabletItemSource>().FindAsync(Enumerable.Range(1, 250).ToList(), ["A-1"], CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _sender.Received(2).Send(Arg.Is<FindTabletItems>(query => query.LegacyIds.Count > 0), Arg.Any<CancellationToken>());
        await _sender.Received(1).Send(Arg.Is<FindTabletItems>(query => query.Numbers.Count == 1), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Mitarbeiterliste_mit_Bereichsnummer_und_Text_der_Art()
    {
        Returns(new ListTabletEmployees(), (IReadOnlyList<TabletEmployeeDto>)
        [
            new TabletEmployeeDto(Employee1, TabletResourceAccess.Employee, 1001, "Anna", "Muster", Department1, 2, string.Empty, true),
            new TabletEmployeeDto(Guid.NewGuid(), TabletResourceAccess.AgencyEmployee, 5001, "Muster Personal", "Berger", null, null, TabletResourceAccess.ContractAgencyInternal, false),
        ]);
        DepartmentsAre((Department1, 303));
        _sender.Send(Arg.Is<ListTypeValues>(query => query.GroupKey == 1012), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<TypeValueItem>>([new TypeValueItem(Guid.NewGuid(), 2, "Taglöhner", "T", false)])));

        var result = await Port<ITabletResourceSource>().ListEmployeesAsync(CancellationToken.None);

        result.Value[0].Should().Be(new TabletEmployeeSource(Employee1, 1, 1001, "Anna", "Muster", 303, "Taglöhner", false, true));
        result.Value[1].IsInternalAgency.Should().BeTrue();
        result.Value[1].EmployeeTypeText.Should().BeEmpty();
        result.Value[1].DepartmentNumber.Should().BeNull();
    }

    [Fact]
    public async Task Ressourcensuche_teilt_auf_und_liefert_die_Treffer()
    {
        _sender.Send(Arg.Any<FindTabletResources>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<TabletResourceMatchDto>>([new TabletResourceMatchDto(1, 1001, Employee1, true)])));

        var result = await Port<ITabletResourceSource>().FindAsync(new PortLookup(Enumerable.Range(1, 201).ToList(), [], [7], []), CancellationToken.None);

        result.Value.Matches.Should().HaveCount(2, "zwei Aufrufe mit je einem Treffer");
        await _sender.Received(2).Send(Arg.Any<FindTabletResources>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Uebertragungsstatus_in_Paketen_zu_200_die_Zahl_wird_summiert()
    {
        _sender.Send(Arg.Any<SetTaskTransferStatus>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(Result.Ok(call.Arg<SetTaskTransferStatus>().Changes.Count)));
        var changes = Enumerable.Range(0, 250).Select(_ => new TabletStatusChange(Guid.NewGuid(), [1], 5)).ToList();

        var result = await Port<ITabletOrderWriter>().SetTransferStatusAsync(changes, CancellationToken.None);

        result.Value.Should().Be(250);
        await _sender.Received(2).Send(Arg.Any<SetTaskTransferStatus>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Buchung_reicht_Pause_und_Mengen_durch_und_Fehler_unveraendert_zurueck()
    {
        ApplyTabletReturn? sent = null;
        _sender.Send(Arg.Do<ApplyTabletReturn>(command => sent = command), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(new TabletReturnResultDto(Guid.Empty, 1, 1, 0, ["order.tablet.manual_row_kept"]))));
        var booking = new TabletBooking(
            Task1,
            [new TabletBookingResource(Assignment1, 1, Employee1, null, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 1), new TimeOnly(7, 30), new TimeOnly(16, 0), 8m, null, 0.5m)],
            [new TabletBookingMaterial(Item1, 4m, null)],
            RaiseStatus: false);

        var result = await Port<ITabletOrderWriter>().ApplyReturnAsync(booking, CancellationToken.None);

        result.Value.ChangedRows.Should().Be(2);
        result.Value.Warnings.Should().Equal("order.tablet.manual_row_kept");
        sent!.Input.Resources.Single().BreakHours.Should().Be(0.5m);
        sent.Input.Materials.Single().Should().Be(new TabletMaterialRow(Item1, 4m));
        sent.Input.RaiseStatus.Should().BeFalse();

        _sender.Send(Arg.Any<ApplyTabletReturn>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<TabletReturnResultDto>(new ForbiddenError())));
        var failed = await Port<ITabletOrderWriter>().ApplyReturnAsync(booking, CancellationToken.None);
        failed.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Etappe_der_Hindatei_mit_Namen_Nummern_und_Bedarf()
    {
        Returns(new GetTabletTaskExports([]), (IReadOnlyList<TabletTaskExportDto>)[Export()]);
        Returns(new GetDossierSummaries([]), (IReadOnlyList<DossierSummaryDto>)[]);
        _sender.Send(Arg.Any<ListCustomerOptionsByIds>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<CustomerOptionDto>>([])));
        _sender.Send(Arg.Any<ListAddressOptionsByIds>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<AddressOptionDto>>([])));
        _sender.Send(Arg.Any<ListUserContactsByIds>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<UserContactDto>>(
                [new UserContactDto(User1, "Muster Beat", "Beat", "Muster", string.Empty, "044 000 00 00", string.Empty, string.Empty, false)])));
        Returns(new ListTabletItemsByIds([]), (IReadOnlyList<TabletItemDto>)
        [
            new TabletItemDto(Item1, 345, "100", "Karton", 3, 1, false, true),
            new TabletItemDto(Service1, 77, "900", "Möbelpacker", 5, 2, false, true, EmployeeFunctionId: Function1),
        ]);
        Returns(new ListTabletFunctions(), (IReadOnlyList<TabletFunctionDto>)[new TabletFunctionDto(Function1, "Möbelpacker", 1, 1, true)]);
        Returns(new ListTabletEmployees(), (IReadOnlyList<TabletEmployeeDto>)
            [new TabletEmployeeDto(Employee1, TabletResourceAccess.Employee, 1001, "Anna", "Muster", Department1, 2, string.Empty, true)]);
        DepartmentsAre((Department1, 303));
        UnitsAre((3, "Stk"));

        var result = await Port<ITabletOrderSource>().GetTasksAsync([Task1], CancellationToken.None);

        result.IsSuccess.Should().BeTrue(result.Errors.FirstOrDefault()?.Message);
        var source = result.Value.Should().ContainSingle().Subject;
        source.IsDossierActive.Should().BeFalse("ein Dossier, das die Abfrage nicht kennt, gilt nicht als aktiv");
        source.DepartmentNumber.Should().Be(303);
        source.CaseWorker.Should().Be(new TabletPersonSource("Beat Muster", "044 000 00 00"));
        source.StaffDemand.Should().Be("3 Möbelpacker");
        source.VehicleDemand.Should().BeEmpty();
        source.Positions.Should().ContainSingle("nur Verkauf und Miete gehen in die Hindatei")
            .Which.Should().Be(new TabletTaskPositionSource(Guid.Empty, Item1, 345, "100", "Karton", "Stk", 1, false, 2m));
        var assignment = source.Assignments.Should().ContainSingle().Subject;
        assignment.ResourceNumber.Should().Be(1001);
        assignment.ResourceName.Should().Be("Muster, Anna");
        assignment.FunctionName.Should().Be("Möbelpacker");
    }

    [Fact]
    public async Task Fehler_einer_Zulieferung_kommt_unveraendert_zurueck()
    {
        _sender.Send(Arg.Any<ListTabletMarkedTasks>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<Guid>>(new ForbiddenError())));

        var result = await Port<ITabletOrderSource>().ListMarkedTaskIdsAsync(CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    private static TabletTaskExportDto Export() => new()
    {
        TaskId = Task1,
        OrderId = Order1,
        OrderNumber = 30_000_017,
        TaskNumber = 1,
        OrderStatus = 25,
        TaskStatus = 25,
        TransferStatus = 1,
        ShowInScheduling = true,
        IsOpportunitySlip = false,
        IsOption = false,
        TaskName = "Umzug",
        DateFrom = new DateOnly(2026, 12, 1),
        BreakHours = 0.5m,
        DateTimeText = string.Empty,
        Description = string.Empty,
        Freight = string.Empty,
        Volume = "40 m3",
        DispoRemarks = string.Empty,
        HeavyItems = string.Empty,
        AuxiliaryMaterial = string.Empty,
        Assembly = string.Empty,
        Packing = string.Empty,
        Instructions = string.Empty,
        SchedulingDepartmentId = Department1,
        OrderTitle = "Umzug Muster",
        OrderLanguage = "de",
        DepartmentId = Department1,
        DossierId = Dossier1,
        CustomerId = Customer1,
        CustomerAddressId = Address1,
        ResponsibleUserId = User1,
        CustomerReference = "R-1",
        Contact = "Frau Muster",
        ContactPhone = "079 000 00 00",
        ContactMobile = string.Empty,
        ContactEmail = "kontakt@example.test",
        OrderVolume = string.Empty,
        Addresses = [],
        Assignments =
        [
            new TabletAssignmentDto(Assignment1, 4711, 1, Employee1, Function1, true, true, false, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 1),
                new TimeOnly(7, 0), new TimeOnly(17, 0), null, null),
        ],
        Positions =
        [
            new TabletPositionDto(Guid.Empty, null, 1, Item1, "100", "Karton", 3, 1, false, 2m, 0m, 0m),
            new TabletPositionDto(Guid.NewGuid(), null, 2, Service1, "900", "Möbelpacker", 5, 2, false, 2.5m, 8m, 0m),
        ],
    };
}
