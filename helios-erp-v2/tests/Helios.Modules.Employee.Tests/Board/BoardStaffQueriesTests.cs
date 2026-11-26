using FluentAssertions;
using Helios.Modules.Employee.Application.Board;
using Helios.Modules.Employee.Application.Employees;
using Helios.Modules.Employee.Domain.Employees;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Modules.Employee.Domain.Vehicles;
using Helios.Modules.Employee.Tests.Employees;
using Helios.Modules.Employee.Tests.Functions;
using Helios.Modules.Employee.Tests.Vehicles;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Employee.Tests.Board;

/// <summary>
/// Zulieferungen an die Tafel der Disposition (Entwurf Disposition 6.3): Mitarbeiter mit
/// Hauptfunktion, Absenzen und Fahrzeug-Ausfälle. Die Art der Absenz und die Mobilnummer erhält, wer
/// die Tafel sehen darf (Entscheid C-053).
/// </summary>
public sealed class BoardStaffQueriesTests
{
    private const int Holiday = 9;
    private const int Service = 1;

    private static readonly Guid Zurich = Guid.Parse("e1000000-0000-4000-8000-0000000000b1");
    private static readonly Guid Basel = Guid.Parse("e1000000-0000-4000-8000-0000000000b2");
    private static readonly DateOnly Monday = new(2026, 11, 30);

    private readonly InMemoryStaffMemberRepository _members = new();
    private readonly InMemoryStaffLeaveRepository _leaves = new();
    private readonly InMemoryResourceFunctionRepository _functions = new();
    private readonly InMemoryVehicleRepository _vehicles = new();
    private readonly InMemoryVehicleLeaveRepository _vehicleLeaves = new();

    private static StaffTestUser Dispatcher() => new(BoardAccess.BoardViewPermission);

    private async Task<ResourceFunction> SeedFunctionAsync(string name, int kind, int sortOrder)
    {
        var function = ResourceFunction.Create(ResourceFunctionId.New(), name, null, kind, null, sortOrder, isActive: true);
        await _functions.AddAsync(function);
        return function;
    }

    private async Task<StaffMember> SeedMemberAsync(
        string lastName, Guid? department, int? employeeType = 1, bool isActive = true, string? mobile = null,
        params (ResourceFunction Function, int Points)[] qualifications)
    {
        var member = StaffMember.Create(StaffMemberId.New(), new StaffMemberData
        {
            PersonnelNumber = 1000 + _members.All.Count,
            LastName = lastName,
            FirstName = "Anna",
            DepartmentId = department,
            EmployeeType = employeeType,
            IsActive = isActive,
            Mobile = mobile,
        });
        foreach (var (function, points) in qualifications)
        {
            member.AddQualification(function.Id, points);
        }

        await _members.AddAsync(member);
        return member;
    }

    private async Task SeedLeaveAsync(StaffMember member, DateOnly date, TimeOnly? from = null, TimeOnly? to = null, int? reason = null) =>
        await _leaves.AddAsync(StaffLeave.Create(StaffLeaveId.New(), member.Id, date, from, to, legacyId: null, leaveReason: reason));

    private async Task<Vehicle> SeedVehicleAsync(int number, Guid? department)
    {
        var vehicle = Vehicle.Create(VehicleId.New(), new VehicleData { VehicleNumber = number, Description = "Möbelwagen", DepartmentId = department });
        await _vehicles.AddAsync(vehicle);
        return vehicle;
    }

    private ListBoardStaffHandler StaffHandler(StaffTestUser? user = null) => new(_members, _functions, user ?? Dispatcher());

    private ListBoardStaffLeavesHandler LeavesHandler(StaffTestUser? user = null) => new(_members, _leaves, user ?? Dispatcher());

    private ListBoardVehicleLeavesHandler VehicleLeavesHandler(StaffTestUser? user = null) => new(_vehicles, _vehicleLeaves, user ?? Dispatcher());

    // ---- ListBoardStaff ----------------------------------------------------

    [Fact]
    public async Task Die_Hauptfunktion_ist_die_Funktion_der_Art_1_mit_den_meisten_Punkten()
    {
        var driver = await SeedFunctionAsync("Chauffeur", ResourceFunctionKinds.Function, 1);
        var packer = await SeedFunctionAsync("Packer", ResourceFunctionKinds.Function, 2);
        var piano = await SeedFunctionAsync("Klavier", ResourceFunctionKinds.Skill, 1);
        var member = await SeedMemberAsync("Muster", Zurich, mobile: "079 000 00 01", qualifications: [(driver, 4), (packer, 7), (piano, 10)]);

        var result = await StaffHandler().Handle(new ListBoardStaff([Zurich]), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Equal(new BoardStaffDto(
            member.Id.Value, "Muster Anna", member.PersonnelNumber, Zurich, 1, packer.Id.Value, 7, 21, "079 000 00 01", true));
    }

    [Fact]
    public async Task Bei_gleichen_Punkten_gilt_die_fruehere_Funktion_und_ohne_Funktion_der_Art_1_bleibt_die_Hauptfunktion_leer()
    {
        var driver = await SeedFunctionAsync("Chauffeur", ResourceFunctionKinds.Function, 1);
        var packer = await SeedFunctionAsync("Packer", ResourceFunctionKinds.Function, 2);
        var piano = await SeedFunctionAsync("Klavier", ResourceFunctionKinds.Skill, 1);
        await SeedMemberAsync("Ammann", Zurich, qualifications: [(packer, 5), (driver, 5)]);
        await SeedMemberAsync("Berger", Zurich, qualifications: [(piano, 8)]);
        await SeedMemberAsync("Christen", Zurich);

        var result = await StaffHandler().Handle(new ListBoardStaff([Zurich]), CancellationToken.None);

        result.Value.Select(member => (member.DisplayName, member.MainFunctionId, member.MainFunctionPoints, member.PointsTotal)).Should().Equal(
            ("Ammann Anna", driver.Id.Value, 5, 10),
            ("Berger Anna", null, 0, 8),
            ("Christen Anna", null, 0, 0));
    }

    [Fact]
    public async Task Geliefert_werden_die_Mitarbeiter_der_genannten_Bereiche_auch_nicht_aktive_ohne_Bereich_alle()
    {
        await SeedMemberAsync("Zeller", Zurich, isActive: false);
        await SeedMemberAsync("Basler", Basel, employeeType: 3);
        await SeedMemberAsync("Ohne", null);

        var zurich = await StaffHandler().Handle(new ListBoardStaff([Zurich]), CancellationToken.None);
        var both = await StaffHandler().Handle(new ListBoardStaff([Basel, Zurich, Zurich]), CancellationToken.None);
        var all = await StaffHandler().Handle(new ListBoardStaff([]), CancellationToken.None);

        zurich.Value.Should().ContainSingle().Which.Should().Match<BoardStaffDto>(member => member.DisplayName == "Zeller Anna" && !member.IsActive);
        both.Value.Select(member => (member.DisplayName, member.EmployeeType)).Should().Equal(("Basler Anna", 3), ("Zeller Anna", 1));
        all.Value.Select(member => member.DisplayName).Should().Equal("Basler Anna", "Ohne Anna", "Zeller Anna");
    }

    [Fact]
    public async Task Die_Mobilnummer_erhaelt_nur_wer_die_Tafel_sehen_darf_oder_Administrator_ist()
    {
        await SeedMemberAsync("Muster", Zurich, mobile: "079 000 00 01");

        var dispatcher = await StaffHandler(Dispatcher()).Handle(new ListBoardStaff([]), CancellationToken.None);
        var administrator = await StaffHandler(StaffTestUser.SignedInAdministrator()).Handle(new ListBoardStaff([]), CancellationToken.None);
        var reader = await StaffHandler(StaffTestUser.Reader()).Handle(new ListBoardStaff([]), CancellationToken.None);
        var signedIn = await StaffHandler(StaffTestUser.SignedInOnly()).Handle(new ListBoardStaff([]), CancellationToken.None);

        dispatcher.Value.Single().Mobile.Should().Be("079 000 00 01");
        administrator.Value.Single().Mobile.Should().Be("079 000 00 01");
        reader.Value.Single().Mobile.Should().BeEmpty();
        signedIn.Value.Single().Mobile.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_Anmeldung_wird_keine_der_Abfragen_beantwortet()
    {
        var staff = await StaffHandler(StaffTestUser.Anonymous()).Handle(new ListBoardStaff([]), CancellationToken.None);
        var leaves = await LeavesHandler(StaffTestUser.Anonymous()).Handle(new ListBoardStaffLeaves(Monday, Monday, []), CancellationToken.None);
        var vehicleLeaves = await VehicleLeavesHandler(StaffTestUser.Anonymous()).Handle(new ListBoardVehicleLeaves(Monday, Monday, []), CancellationToken.None);

        staff.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        leaves.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        vehicleLeaves.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    // ---- ListBoardStaffLeaves ---------------------------------------------

    [Fact]
    public async Task Disponenten_sehen_die_Art_der_Absenz_wie_im_Original()
    {
        var member = await SeedMemberAsync("Muster", Zurich);
        await SeedLeaveAsync(member, Monday, reason: Holiday);
        await SeedLeaveAsync(member, Monday.AddDays(1), new TimeOnly(8, 0), new TimeOnly(12, 0));

        var result = await LeavesHandler(Dispatcher()).Handle(new ListBoardStaffLeaves(Monday, Monday.AddDays(6), []), CancellationToken.None);

        result.Value.Should().Equal(
            new BoardStaffLeaveDto(member.Id.Value, Monday, null, null, Holiday),
            new BoardStaffLeaveDto(member.Id.Value, Monday.AddDays(1), new TimeOnly(8, 0), new TimeOnly(12, 0), null));
    }

    [Fact]
    public async Task Ohne_Tafelrecht_bleibt_die_Art_der_Absenz_leer_auch_mit_Leserecht_der_Maske_Mitarbeiter()
    {
        var member = await SeedMemberAsync("Muster", Zurich);
        await SeedLeaveAsync(member, Monday, reason: Holiday);
        var query = new ListBoardStaffLeaves(Monday, Monday, []);

        var signedIn = await LeavesHandler(StaffTestUser.SignedInOnly()).Handle(query, CancellationToken.None);
        var reader = await LeavesHandler(StaffTestUser.Reader()).Handle(query, CancellationToken.None);
        var administrator = await LeavesHandler(StaffTestUser.SignedInAdministrator()).Handle(query, CancellationToken.None);

        signedIn.Value.Should().Equal(new BoardStaffLeaveDto(member.Id.Value, Monday, null, null, null));
        reader.Value.Single().LeaveReason.Should().BeNull();
        administrator.Value.Single().LeaveReason.Should().Be(Holiday);
    }

    [Fact]
    public async Task Absenzen_kommen_nur_aus_dem_Zeitraum_und_den_genannten_Bereichen_nach_Tag_und_Beginn()
    {
        var zurich = await SeedMemberAsync("Muster", Zurich);
        var basel = await SeedMemberAsync("Basler", Basel);
        await SeedLeaveAsync(zurich, Monday.AddDays(1), new TimeOnly(13, 0), new TimeOnly(17, 0));
        await SeedLeaveAsync(zurich, Monday.AddDays(1));
        await SeedLeaveAsync(zurich, Monday.AddDays(-1));
        await SeedLeaveAsync(zurich, Monday.AddDays(3));
        await SeedLeaveAsync(basel, Monday);

        var onlyZurich = await LeavesHandler().Handle(new ListBoardStaffLeaves(Monday, Monday.AddDays(2), [Zurich]), CancellationToken.None);
        var all = await LeavesHandler().Handle(new ListBoardStaffLeaves(Monday, Monday.AddDays(2), []), CancellationToken.None);
        var reversed = await LeavesHandler().Handle(new ListBoardStaffLeaves(Monday, Monday.AddDays(-1), []), CancellationToken.None);

        onlyZurich.Value.Select(leave => (leave.StaffMemberId, leave.Date, leave.TimeFrom)).Should().Equal(
            (zurich.Id.Value, Monday.AddDays(1), null),
            (zurich.Id.Value, Monday.AddDays(1), new TimeOnly(13, 0)));
        all.Value.Should().HaveCount(3);
        all.Value[0].StaffMemberId.Should().Be(basel.Id.Value);
        reversed.Value.Should().BeEmpty();
    }

    [Fact]
    public async Task Ein_zu_langer_Zeitraum_wird_auf_400_Tage_gekuerzt()
    {
        var member = await SeedMemberAsync("Muster", Zurich);
        await SeedLeaveAsync(member, Monday.AddDays(BoardAccess.LeaveQueryMaxDays - 1));
        await SeedLeaveAsync(member, Monday.AddDays(BoardAccess.LeaveQueryMaxDays));

        var result = await LeavesHandler().Handle(new ListBoardStaffLeaves(Monday, Monday.AddDays(2000), []), CancellationToken.None);

        result.Value.Should().ContainSingle().Which.Date.Should().Be(Monday.AddDays(BoardAccess.LeaveQueryMaxDays - 1));
    }

    // ---- ListBoardVehicleLeaves -------------------------------------------

    [Fact]
    public async Task Fahrzeug_Ausfaelle_tragen_ihren_Grund_fuer_jeden_angemeldeten_Benutzer()
    {
        var truck = await SeedVehicleAsync(12, Zurich);
        var van = await SeedVehicleAsync(7, Basel);
        await _vehicleLeaves.AddAsync(VehicleLeave.Create(VehicleLeaveId.New(), truck.Id, Service, Monday, null, null));
        await _vehicleLeaves.AddAsync(VehicleLeave.Create(VehicleLeaveId.New(), van.Id, 3, Monday, new TimeOnly(7, 0), new TimeOnly(9, 0)));
        await _vehicleLeaves.AddAsync(VehicleLeave.Create(VehicleLeaveId.New(), truck.Id, Service, Monday.AddDays(9), null, null));

        var all = await VehicleLeavesHandler(StaffTestUser.SignedInOnly()).Handle(new ListBoardVehicleLeaves(Monday, Monday.AddDays(6), []), CancellationToken.None);
        var basel = await VehicleLeavesHandler().Handle(new ListBoardVehicleLeaves(Monday, Monday.AddDays(6), [Basel]), CancellationToken.None);

        all.Value.Should().Equal(
            new BoardVehicleLeaveDto(truck.Id.Value, Monday, null, null, Service),
            new BoardVehicleLeaveDto(van.Id.Value, Monday, new TimeOnly(7, 0), new TimeOnly(9, 0), 3));
        basel.Value.Should().Equal(new BoardVehicleLeaveDto(van.Id.Value, Monday, new TimeOnly(7, 0), new TimeOnly(9, 0), 3));
    }
}
