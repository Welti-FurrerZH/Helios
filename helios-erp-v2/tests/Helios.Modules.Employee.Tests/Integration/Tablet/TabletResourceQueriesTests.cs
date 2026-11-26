using FluentAssertions;
using Helios.Modules.Employee.Application.Integration.Tablet;
using Helios.Modules.Employee.Domain.Agencies;
using Helios.Modules.Employee.Domain.AgencyEmployees;
using Helios.Modules.Employee.Domain.AgencyVehicles;
using Helios.Modules.Employee.Domain.Employees;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Modules.Employee.Domain.Vehicles;
using Helios.Modules.Employee.Tests.Agencies;
using Helios.Modules.Employee.Tests.AgencyEmployees;
using Helios.Modules.Employee.Tests.AgencyVehicles;
using Helios.Modules.Employee.Tests.Employees;
using Helios.Modules.Employee.Tests.Functions;
using Helios.Modules.Employee.Tests.Vehicles;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Employee.Tests.Integration.Tablet;

/// <summary>
/// Zulieferungen an die Schnittstelle zum Tablet (Entwurf XOR 2.5, 6.2): Mitarbeiter- und Fahrzeugliste
/// wie <c>usp_EMPL_GetEmployeeAndTempresourceList</c> und <c>usp_VEHI_GetVehicleAndTempresourceList</c>,
/// Ressourcen zu Nummern und alten Schlüsseln. Alle Namen sind erfunden.
/// </summary>
public sealed class TabletResourceQueriesTests
{
    private static readonly Guid Zurich = Guid.Parse("e1000000-0000-4000-8000-0000000000b1");

    private readonly InMemoryStaffMemberRepository _members = new();
    private readonly InMemoryAgencyEmployeeRepository _agencyEmployees = new();
    private readonly InMemoryAgencyRepository _agencies = new();
    private readonly InMemoryVehicleRepository _vehicles = new();
    private readonly InMemoryAgencyVehicleRepository _agencyVehicles = new();
    private readonly InMemoryResourceFunctionRepository _functions = new();

    private static StaffTestUser Service() => new(TabletResourceAccess.RunPermission);

    private async Task<StaffMember> SeedMemberAsync(int number, string lastName, bool isActive = true)
    {
        var member = StaffMember.Create(StaffMemberId.New(), new StaffMemberData
        {
            PersonnelNumber = number,
            LastName = lastName,
            FirstName = "Anna",
            DepartmentId = Zurich,
            EmployeeType = 2,
            IsActive = isActive,
        });
        await _members.AddAsync(member);
        return member;
    }

    private async Task<AgencyEmployee> SeedAgencyEmployeeAsync(int number, string name, string? agencyName, Guid? agencyId = null, bool isInternal = false)
    {
        var employee = AgencyEmployee.Create(
            AgencyEmployeeId.New(),
            number,
            new AgencyEmployeeDetails(agencyId, agencyName, name, null, null, null, null, null, null, null, null, null, true, isInternal, Zurich));
        await _agencyEmployees.AddAsync(employee);
        return employee;
    }

    private async Task<ResourceFunction> SeedVehicleTypeAsync(string name)
    {
        var function = ResourceFunction.Create(ResourceFunctionId.New(), name, null, ResourceFunctionKinds.VehicleType, null, 1, isActive: true);
        await _functions.AddAsync(function);
        return function;
    }

    private ListTabletEmployeesHandler EmployeesHandler(StaffTestUser? user = null) => new(_members, _agencyEmployees, _agencies, user ?? Service());

    private ListTabletVehiclesHandler VehiclesHandler(StaffTestUser? user = null) => new(_vehicles, _agencyVehicles, _functions, user ?? Service());

    private FindTabletResourcesHandler FindHandler() => new(_members, _agencyEmployees, _vehicles, _agencyVehicles, Service());

    [Fact]
    public async Task Mitarbeiterliste_zuerst_Mitarbeiter_dann_Agentur_mit_Agenturname_als_Vorname_auch_nicht_aktive()
    {
        var agency = Agency.Create(AgencyId.New(), new AgencyDetails("Muster Personal AG", null, null, null, null, null, null, null, null, null, null, true, Zurich));
        await _agencies.AddAsync(agency);
        await SeedMemberAsync(1002, "Zeller", isActive: false);
        await SeedMemberAsync(1001, "Amrein");
        await SeedAgencyEmployeeAsync(5001, "Berger", "Alte Agentur");
        await SeedAgencyEmployeeAsync(5002, "Arnold", null, agency.Id.Value, isInternal: true);

        var result = await EmployeesHandler().Handle(new ListTabletEmployees(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(row => row.LastName).Should().Equal("Amrein", "Zeller", "Arnold", "Berger");
        result.Value[1].IsActive.Should().BeFalse("die Liste ist immer ganz (XR-42)");
        result.Value[0].Should().Match<TabletEmployeeDto>(row =>
            row.Kind == TabletResourceAccess.Employee && row.Number == 1001 && row.EmployeeType == 2 && row.DepartmentId == Zurich);
        result.Value[2].FirstName.Should().Be("Muster Personal AG");
        result.Value[2].Contract.Should().Be(TabletResourceAccess.ContractAgencyInternal);
        result.Value[3].FirstName.Should().Be("Alte Agentur", "der freie Agenturname des Originals geht vor");
        result.Value[3].Contract.Should().Be(TabletResourceAccess.ContractAgency);
    }

    [Fact]
    public async Task Fahrzeugliste_mit_Fahrzeugtyp_Vertragsart_und_altem_Schluessel()
    {
        var type = await SeedVehicleTypeAsync("Möbelwagen 18t");
        await _vehicles.AddAsync(Vehicle.Create(VehicleId.New(), new VehicleData
        {
            VehicleNumber = 12,
            Description = "Volvo",
            LicensePlate = "ZH 1",
            FunctionId = type.Id.Value,
            DepartmentId = Zurich,
        }, legacyId: 345));
        await _vehicles.AddAsync(Vehicle.Create(VehicleId.New(), new VehicleData { VehicleNumber = TabletResourceAccess.PartnerVehicleNumber, Description = "Partner" }));
        await _agencyVehicles.AddAsync(AgencyVehicle.Create(
            AgencyVehicleId.New(),
            7001,
            new AgencyVehicleDetails("Lieferwagen", null, "Muster Transport", type.Id.Value, null, true, false, Zurich),
            legacyId: 678));

        var result = await VehiclesHandler().Handle(new ListTabletVehicles(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().HaveCount(3);
        result.Value[0].Should().Match<TabletVehicleDto>(row =>
            row.Kind == TabletResourceAccess.Vehicle && row.LegacyId == 345 && row.Number == 12 && row.LicensePlate == "ZH 1"
            && row.FunctionName == "Möbelwagen 18t" && row.Contract == TabletResourceAccess.ContractInternal);
        result.Value[1].Contract.Should().Be(TabletResourceAccess.ContractPartner);
        result.Value[2].Should().Match<TabletVehicleDto>(row =>
            row.Kind == TabletResourceAccess.AgencyVehicle && row.LegacyId == 678 && row.LicensePlate == string.Empty
            && row.Contract == TabletResourceAccess.ContractAgency);
    }

    [Fact]
    public async Task Ressourcen_zu_Nummern_und_alten_Schluesseln_Nummer_0_trifft_nie()
    {
        var member = await SeedMemberAsync(1001, "Amrein");
        await SeedMemberAsync(0, "Ohne Nummer");
        var temp = await SeedAgencyEmployeeAsync(5001, "Berger", "Agentur");
        var vehicle = Vehicle.Create(VehicleId.New(), new VehicleData { VehicleNumber = 12, Description = "Volvo" }, legacyId: 345);
        await _vehicles.AddAsync(vehicle);

        var result = await FindHandler().Handle(
            new FindTabletResources(new TabletResourceLookup([1001, 0, 9999], [5001], [345], [1])),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEquivalentTo(new[]
        {
            new TabletResourceMatchDto(TabletResourceAccess.Employee, 1001, member.Id.Value, true),
            new TabletResourceMatchDto(TabletResourceAccess.AgencyEmployee, 5001, temp.Id.Value, true),
            new TabletResourceMatchDto(TabletResourceAccess.Vehicle, 345, vehicle.Id.Value, true),
        });
    }

    [Fact]
    public async Task Funktionen_nach_Reihenfolge_auch_nicht_aktive()
    {
        await _functions.AddAsync(ResourceFunction.Create(ResourceFunctionId.New(), "Teamleiter", null, ResourceFunctionKinds.Function, null, 2, isActive: false));
        await _functions.AddAsync(ResourceFunction.Create(ResourceFunctionId.New(), "Möbelpacker", null, ResourceFunctionKinds.Function, null, 1, isActive: true));

        var result = await new ListTabletFunctionsHandler(_functions, Service()).Handle(new ListTabletFunctions(), CancellationToken.None);

        result.Value.Select(function => function.Name).Should().Equal("Möbelpacker", "Teamleiter");
        result.Value[1].IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Ohne_Recht_der_Schnittstelle_sind_Personalnummern_und_Namen_verboten()
    {
        await SeedMemberAsync(1001, "Amrein");

        var result = await EmployeesHandler(StaffTestUser.Editor()).Handle(new ListTabletEmployees(), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Mehr_als_200_Schluessel_je_Liste_lehnt_die_Pruefung_ab()
    {
        var validator = new FindTabletResourcesValidator();

        var result = await validator.ValidateAsync(new FindTabletResources(new TabletResourceLookup(Enumerable.Range(1, 201).ToList(), [], [], [])));

        result.IsValid.Should().BeFalse();
    }
}
