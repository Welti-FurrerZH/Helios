using FluentAssertions;
using Helios.Modules.Employee.Application.Vehicles;
using Helios.Modules.Employee.Domain.Vehicles;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Employee.Tests.Vehicles;

public sealed class VehicleLeaveHandlerTests
{
    private const int Service = 1;
    private const int Garage = 3;

    private static readonly DateOnly Monday = new(2026, 11, 16);

    private readonly InMemoryVehicleRepository _vehicles = new();
    private readonly InMemoryVehicleLeaveRepository _leaves = new();

    private async Task<Vehicle> SeedVehicleAsync(int number = 12)
    {
        var vehicle = Vehicle.Create(VehicleId.New(), new VehicleData { VehicleNumber = number, Description = "Möbelwagen" });
        await _vehicles.AddAsync(vehicle);
        return vehicle;
    }

    private async Task<VehicleLeave> SeedLeaveAsync(Vehicle vehicle, DateOnly date, int leaveType = Service, TimeOnly? from = null, TimeOnly? to = null)
    {
        var leave = VehicleLeave.Create(VehicleLeaveId.New(), vehicle.Id, leaveType, date, from, to);
        await _leaves.AddAsync(leave);
        return leave;
    }

    private CreateVehicleLeavesHandler CreateHandler(VehicleTestUser? user = null) =>
        new(_vehicles, _leaves, user ?? VehicleTestUser.Editor());

    private static string RuleOf(FluentResults.IResultBase result) =>
        (string)result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Subject.Metadata[BusinessRuleError.RuleMetadataKey];

    // ---- Erfassen --------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var vehicle = await SeedVehicleAsync();

        var result = await CreateHandler(VehicleTestUser.Reader()).Handle(
            new CreateVehicleLeaves(vehicle.Id.Value, Service, Monday, null, null, null), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _leaves.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_meldet_ein_unbekanntes_Fahrzeug()
    {
        var result = await CreateHandler().Handle(
            new CreateVehicleLeaves(Guid.NewGuid(), Service, Monday, null, null, null), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Create_erfasst_einen_Tag()
    {
        var vehicle = await SeedVehicleAsync();

        var result = await CreateHandler().Handle(
            new CreateVehicleLeaves(vehicle.Id.Value, Garage, Monday, null, new TimeOnly(7, 0), new TimeOnly(12, 0)), default);

        result.IsSuccess.Should().BeTrue();
        var leave = _leaves.All.Should().ContainSingle().Subject;
        result.Value.Should().Equal(leave.Id.Value);
        leave.VehicleId.Should().Be(vehicle.Id);
        leave.LeaveType.Should().Be(Garage);
        leave.Date.Should().Be(Monday);
        leave.TimeFrom.Should().Be(new TimeOnly(7, 0));
        leave.TimeTo.Should().Be(new TimeOnly(12, 0));
    }

    [Fact]
    public async Task Create_erfasst_je_Tag_des_Zeitraums_eine_Zeile()
    {
        var vehicle = await SeedVehicleAsync();

        var result = await CreateHandler().Handle(
            new CreateVehicleLeaves(vehicle.Id.Value, Service, Monday, Monday.AddDays(2), null, null), default);

        result.Value.Should().HaveCount(3);
        _leaves.All.Select(leave => leave.Date).Should().Equal(Monday, Monday.AddDays(1), Monday.AddDays(2));
        _leaves.All.Should().OnlyContain(leave => leave.IsWholeDay && leave.LeaveType == Service);
    }

    [Fact]
    public async Task Create_lehnt_einen_zu_langen_Zeitraum_ab()
    {
        var vehicle = await SeedVehicleAsync();

        var result = await CreateHandler().Handle(
            new CreateVehicleLeaves(vehicle.Id.Value, Service, Monday, Monday.AddDays(92), null, null), default);

        RuleOf(result).Should().Be("employee.vehicle_leave.range_too_long");
        _leaves.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_speichert_nichts_wenn_die_Zeiten_nicht_stimmen()
    {
        var vehicle = await SeedVehicleAsync();

        var result = await CreateHandler().Handle(
            new CreateVehicleLeaves(vehicle.Id.Value, Service, Monday, Monday.AddDays(1), new TimeOnly(12, 0), new TimeOnly(8, 0)), default);

        RuleOf(result).Should().Be("employee.vehicle_leave.time_order");
        _leaves.All.Should().BeEmpty();
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_aendert_den_Ausfall()
    {
        var vehicle = await SeedVehicleAsync();
        var leave = await SeedLeaveAsync(vehicle, Monday);
        var handler = new UpdateVehicleLeaveHandler(_leaves, VehicleTestUser.Editor());

        var result = await handler.Handle(
            new UpdateVehicleLeave(vehicle.Id.Value, leave.Id.Value, leave.Version, Garage, Monday.AddDays(1), new TimeOnly(8, 0), new TimeOnly(9, 30)),
            default);

        result.IsSuccess.Should().BeTrue();
        leave.LeaveType.Should().Be(Garage);
        leave.Date.Should().Be(Monday.AddDays(1));
        leave.TimeTo.Should().Be(new TimeOnly(9, 30));
        _leaves.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_prueft_Recht_Vorhandensein_Fahrzeug_und_Versionsmarke()
    {
        var vehicle = await SeedVehicleAsync();
        var other = await SeedVehicleAsync(13);
        var leave = await SeedLeaveAsync(vehicle, Monday);
        var handler = new UpdateVehicleLeaveHandler(_leaves, VehicleTestUser.Editor());

        var forbidden = await new UpdateVehicleLeaveHandler(_leaves, VehicleTestUser.Reader()).Handle(
            new UpdateVehicleLeave(vehicle.Id.Value, leave.Id.Value, leave.Version, Garage, Monday, null, null), default);
        var unknown = await handler.Handle(
            new UpdateVehicleLeave(vehicle.Id.Value, Guid.NewGuid(), 0, Garage, Monday, null, null), default);
        var otherVehicle = await handler.Handle(
            new UpdateVehicleLeave(other.Id.Value, leave.Id.Value, leave.Version, Garage, Monday, null, null), default);
        var outdated = await handler.Handle(
            new UpdateVehicleLeave(vehicle.Id.Value, leave.Id.Value, leave.Version + 1, Garage, Monday, null, null), default);
        var incomplete = await handler.Handle(
            new UpdateVehicleLeave(vehicle.Id.Value, leave.Id.Value, leave.Version, Garage, Monday, new TimeOnly(8, 0), null), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        otherVehicle.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        outdated.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        RuleOf(incomplete).Should().Be("employee.vehicle_leave.time_incomplete");
        leave.LeaveType.Should().Be(Service);
        _leaves.Updates.Should().Be(0);
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_entfernt_den_Ausfall()
    {
        var vehicle = await SeedVehicleAsync();
        var leave = await SeedLeaveAsync(vehicle, Monday);
        var handler = new DeleteVehicleLeaveHandler(_leaves, VehicleTestUser.Editor());

        var result = await handler.Handle(new DeleteVehicleLeave(vehicle.Id.Value, leave.Id.Value, leave.Version), default);

        result.IsSuccess.Should().BeTrue();
        _leaves.Removed.Should().ContainSingle().Which.Should().BeSameAs(leave);
    }

    [Fact]
    public async Task Delete_prueft_Recht_Vorhandensein_Fahrzeug_und_Versionsmarke()
    {
        var vehicle = await SeedVehicleAsync();
        var other = await SeedVehicleAsync(13);
        var leave = await SeedLeaveAsync(vehicle, Monday);
        var handler = new DeleteVehicleLeaveHandler(_leaves, VehicleTestUser.Editor());

        var forbidden = await new DeleteVehicleLeaveHandler(_leaves, VehicleTestUser.Reader()).Handle(
            new DeleteVehicleLeave(vehicle.Id.Value, leave.Id.Value, leave.Version), default);
        var unknown = await handler.Handle(new DeleteVehicleLeave(vehicle.Id.Value, Guid.NewGuid(), 0), default);
        var otherVehicle = await handler.Handle(new DeleteVehicleLeave(other.Id.Value, leave.Id.Value, leave.Version), default);
        var outdated = await handler.Handle(new DeleteVehicleLeave(vehicle.Id.Value, leave.Id.Value, leave.Version + 1), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        otherVehicle.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        outdated.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        _leaves.Removed.Should().BeEmpty();
    }

    // ---- Abfragen --------------------------------------------------------

    [Fact]
    public async Task List_liefert_die_Ausfaelle_des_Fahrzeugs_im_Zeitraum_nach_Tag_und_Beginn()
    {
        var vehicle = await SeedVehicleAsync();
        var other = await SeedVehicleAsync(13);
        await SeedLeaveAsync(vehicle, Monday.AddDays(1), Garage, new TimeOnly(13, 0), new TimeOnly(17, 0));
        await SeedLeaveAsync(vehicle, Monday.AddDays(1), Service, new TimeOnly(7, 0), new TimeOnly(9, 0));
        await SeedLeaveAsync(vehicle, Monday);
        await SeedLeaveAsync(vehicle, Monday.AddDays(10));
        await SeedLeaveAsync(other, Monday);
        var handler = new ListVehicleLeavesHandler(_vehicles, _leaves, VehicleTestUser.Reader());

        var result = await handler.Handle(new ListVehicleLeaves(vehicle.Id.Value, Monday, Monday.AddDays(6)), default);

        result.Value.Should().HaveCount(3);
        result.Value.Select(leave => leave.Date).Should().Equal(Monday, Monday.AddDays(1), Monday.AddDays(1));
        result.Value.Select(leave => leave.LeaveType).Should().Equal(Service, Service, Garage);
        result.Value.Should().OnlyContain(leave => leave.VehicleId == vehicle.Id.Value);
    }

    [Fact]
    public async Task List_prueft_Recht_und_Fahrzeug_und_liefert_fuer_einen_leeren_Zeitraum_nichts()
    {
        var vehicle = await SeedVehicleAsync();
        await SeedLeaveAsync(vehicle, Monday);
        var handler = new ListVehicleLeavesHandler(_vehicles, _leaves, VehicleTestUser.Reader());

        var forbidden = await new ListVehicleLeavesHandler(_vehicles, _leaves, VehicleTestUser.SignedInOnly())
            .Handle(new ListVehicleLeaves(vehicle.Id.Value, Monday, Monday), default);
        var unknown = await handler.Handle(new ListVehicleLeaves(Guid.NewGuid(), Monday, Monday), default);
        var empty = await handler.Handle(new ListVehicleLeaves(vehicle.Id.Value, Monday, Monday.AddDays(-1)), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        empty.Value.Should().BeEmpty();
    }

    [Fact]
    public async Task InRange_liefert_die_Ausfaelle_aller_Fahrzeuge_und_verlangt_nur_eine_Anmeldung()
    {
        var vehicle = await SeedVehicleAsync();
        var other = await SeedVehicleAsync(13);
        await SeedLeaveAsync(vehicle, Monday);
        await SeedLeaveAsync(other, Monday.AddDays(1));
        await SeedLeaveAsync(other, Monday.AddDays(30));

        var signedIn = await new ListVehicleLeavesInRangeHandler(_leaves, VehicleTestUser.SignedInOnly())
            .Handle(new ListVehicleLeavesInRange(Monday, Monday.AddDays(6)), default);
        var anonymous = await new ListVehicleLeavesInRangeHandler(_leaves, VehicleTestUser.Anonymous())
            .Handle(new ListVehicleLeavesInRange(Monday, Monday.AddDays(6)), default);
        var reversed = await new ListVehicleLeavesInRangeHandler(_leaves, VehicleTestUser.SignedInOnly())
            .Handle(new ListVehicleLeavesInRange(Monday, Monday.AddDays(-1)), default);

        signedIn.Value.Select(leave => leave.VehicleId).Should().Equal(vehicle.Id.Value, other.Id.Value);
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        reversed.Value.Should().BeEmpty();
    }

    // ---- Validatoren -----------------------------------------------------

    [Fact]
    public void Validatoren_pruefen_die_Pflichtangaben()
    {
        var vehicle = Guid.NewGuid();

        var create = new CreateVehicleLeavesValidator();
        create.Validate(new CreateVehicleLeaves(vehicle, Service, Monday, null, null, null)).IsValid.Should().BeTrue();
        create.Validate(new CreateVehicleLeaves(vehicle, Service, Monday, Monday, null, null)).IsValid.Should().BeTrue();
        create.Validate(new CreateVehicleLeaves(Guid.Empty, Service, Monday, null, null, null)).IsValid.Should().BeFalse();
        create.Validate(new CreateVehicleLeaves(vehicle, 0, Monday, null, null, null)).IsValid.Should().BeFalse();
        create.Validate(new CreateVehicleLeaves(vehicle, Service, default, null, null, null)).IsValid.Should().BeFalse();
        create.Validate(new CreateVehicleLeaves(vehicle, Service, Monday, Monday.AddDays(-1), null, null)).IsValid.Should().BeFalse();

        var update = new UpdateVehicleLeaveValidator();
        update.Validate(new UpdateVehicleLeave(vehicle, Guid.NewGuid(), 1, Service, Monday, null, null)).IsValid.Should().BeTrue();
        update.Validate(new UpdateVehicleLeave(vehicle, Guid.Empty, 1, Service, Monday, null, null)).IsValid.Should().BeFalse();
        update.Validate(new UpdateVehicleLeave(vehicle, Guid.NewGuid(), 1, 0, Monday, null, null)).IsValid.Should().BeFalse();
        update.Validate(new UpdateVehicleLeave(vehicle, Guid.NewGuid(), 1, Service, default, null, null)).IsValid.Should().BeFalse();

        var delete = new DeleteVehicleLeaveValidator();
        delete.Validate(new DeleteVehicleLeave(vehicle, Guid.NewGuid(), 1)).IsValid.Should().BeTrue();
        delete.Validate(new DeleteVehicleLeave(vehicle, Guid.Empty, 1)).IsValid.Should().BeFalse();
    }
}
