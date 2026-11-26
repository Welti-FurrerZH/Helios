using FluentAssertions;
using Helios.Modules.Employee.Application.AgencyVehicles;
using Helios.Modules.Employee.Domain.AgencyVehicles;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Employee.Tests.AgencyVehicles;

public sealed class AgencyVehiclePeriodHandlerTests
{
    private readonly InMemoryAgencyVehicleRepository _vehicles = new();
    private readonly InMemoryAgencyVehiclePeriodRepository _periods = new();

    private static DateOnly Day(int day) => AgencyVehicleSamples.Day(day);

    private async Task<AgencyVehicle> SeedVehicleAsync(string name = "Lieferwagen", int number = 8_000_001)
    {
        var vehicle = AgencyVehicle.Create(AgencyVehicleId.New(), number, AgencyVehicleSamples.Details(name));
        await _vehicles.AddAsync(vehicle);
        return vehicle;
    }

    private async Task<AgencyVehiclePeriod> SeedPeriodAsync(AgencyVehicle vehicle, int from, int to)
    {
        var period = AgencyVehiclePeriod.Create(AgencyVehiclePeriodId.New(), vehicle.Id, Day(from), Day(to));
        await _periods.AddAsync(period);
        return period;
    }

    private CreateAgencyVehiclePeriodHandler CreateHandler(AgencyVehicleTestUser? user = null) =>
        new(_vehicles, _periods, user ?? AgencyVehicleTestUser.Editor());

    private UpdateAgencyVehiclePeriodHandler UpdateHandler(AgencyVehicleTestUser? user = null) =>
        new(_periods, user ?? AgencyVehicleTestUser.Editor());

    private DeleteAgencyVehiclePeriodHandler DeleteHandler(AgencyVehicleTestUser? user = null) =>
        new(_periods, user ?? AgencyVehicleTestUser.Editor());

    // ---- Erfassen ----------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var vehicle = await SeedVehicleAsync();

        var result = await CreateHandler(AgencyVehicleTestUser.Reader())
            .Handle(new CreateAgencyVehiclePeriod(vehicle.Id.Value, Day(1), Day(5)), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _periods.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_erfasst_den_Zeitraum_und_gibt_seine_Id_zurueck()
    {
        var vehicle = await SeedVehicleAsync();

        var result = await CreateHandler().Handle(new CreateAgencyVehiclePeriod(vehicle.Id.Value, Day(1), Day(5)), default);

        result.IsSuccess.Should().BeTrue();
        var created = _periods.All.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.AgencyVehicleId.Should().Be(vehicle.Id);
        created.DateFrom.Should().Be(Day(1));
        created.DateTo.Should().Be(Day(5));
        created.LegacyId.Should().BeNull();
    }

    [Fact]
    public async Task Create_meldet_unbekanntes_Fahrzeug()
    {
        var result = await CreateHandler().Handle(new CreateAgencyVehiclePeriod(Guid.NewGuid(), Day(1), Day(5)), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Create_lehnt_Ueberschneidung_mit_einem_Zeitraum_desselben_Fahrzeugs_ab()
    {
        var vehicle = await SeedVehicleAsync();
        await SeedPeriodAsync(vehicle, 1, 5);

        var result = await CreateHandler().Handle(new CreateAgencyVehiclePeriod(vehicle.Id.Value, Day(5), Day(9)), default);

        AgencyVehicleSamples.RuleOf(result.Errors.Should().ContainSingle().Subject)
            .Should().Be("employee.agency_vehicle_period.overlap");
        _periods.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Create_erlaubt_anschliessenden_Zeitraum_und_denselben_Zeitraum_eines_anderen_Fahrzeugs()
    {
        var vehicle = await SeedVehicleAsync();
        var other = await SeedVehicleAsync("Sattelzug", 8_000_002);
        await SeedPeriodAsync(vehicle, 1, 5);

        var next = await CreateHandler().Handle(new CreateAgencyVehiclePeriod(vehicle.Id.Value, Day(6), Day(9)), default);
        var same = await CreateHandler().Handle(new CreateAgencyVehiclePeriod(other.Id.Value, Day(1), Day(5)), default);

        next.IsSuccess.Should().BeTrue();
        same.IsSuccess.Should().BeTrue();
        _periods.All.Should().HaveCount(3);
    }

    [Fact]
    public void Validator_verlangt_beide_Tage_in_der_richtigen_Reihenfolge()
    {
        var validator = new CreateAgencyVehiclePeriodValidator();

        validator.Validate(new CreateAgencyVehiclePeriod(Guid.NewGuid(), Day(5), Day(4))).IsValid.Should().BeFalse();
        validator.Validate(new CreateAgencyVehiclePeriod(Guid.NewGuid(), default, Day(4))).IsValid.Should().BeFalse();
        validator.Validate(new CreateAgencyVehiclePeriod(Guid.Empty, Day(4), Day(4))).IsValid.Should().BeFalse();
        validator.Validate(new CreateAgencyVehiclePeriod(Guid.NewGuid(), Day(4), Day(4))).IsValid.Should().BeTrue();
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_aendert_den_Zeitraum()
    {
        var vehicle = await SeedVehicleAsync();
        var period = await SeedPeriodAsync(vehicle, 1, 5);

        var result = await UpdateHandler().Handle(
            new UpdateAgencyVehiclePeriod(vehicle.Id.Value, period.Id.Value, period.Version, Day(2), Day(8)), default);

        result.IsSuccess.Should().BeTrue();
        period.DateFrom.Should().Be(Day(2));
        period.DateTo.Should().Be(Day(8));
        _periods.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_ueberschneidet_sich_nicht_mit_sich_selbst_aber_mit_anderen()
    {
        var vehicle = await SeedVehicleAsync();
        var period = await SeedPeriodAsync(vehicle, 1, 5);
        await SeedPeriodAsync(vehicle, 10, 15);

        var longer = await UpdateHandler().Handle(
            new UpdateAgencyVehiclePeriod(vehicle.Id.Value, period.Id.Value, period.Version, Day(1), Day(9)), default);
        var tooLong = await UpdateHandler().Handle(
            new UpdateAgencyVehiclePeriod(vehicle.Id.Value, period.Id.Value, period.Version, Day(1), Day(10)), default);

        longer.IsSuccess.Should().BeTrue();
        AgencyVehicleSamples.RuleOf(tooLong.Errors.Should().ContainSingle().Subject)
            .Should().Be("employee.agency_vehicle_period.overlap");
        period.DateTo.Should().Be(Day(9));
    }

    [Fact]
    public async Task Update_und_Delete_gehen_auch_bei_einer_Ueberschneidung_aus_der_Uebernahme()
    {
        // Die Übernahme bringt Zeiträume mit, die sich überschneiden (das Altsystem liess sie zu).
        var vehicle = await SeedVehicleAsync();
        var first = await SeedPeriodAsync(vehicle, 1, 10);
        var second = await SeedPeriodAsync(vehicle, 5, 15);
        await SeedPeriodAsync(vehicle, 20, 25);

        var changed = await UpdateHandler().Handle(
            new UpdateAgencyVehiclePeriod(vehicle.Id.Value, first.Id.Value, first.Version, Day(2), Day(12)), default);
        var newOverlap = await UpdateHandler().Handle(
            new UpdateAgencyVehiclePeriod(vehicle.Id.Value, first.Id.Value, first.Version, Day(2), Day(20)), default);
        var deleted = await DeleteHandler().Handle(
            new DeleteAgencyVehiclePeriod(vehicle.Id.Value, second.Id.Value, second.Version), default);

        changed.IsSuccess.Should().BeTrue("die Überschneidung mit 5–15 bestand schon");
        AgencyVehicleSamples.RuleOf(newOverlap.Errors.Should().ContainSingle().Subject)
            .Should().Be("employee.agency_vehicle_period.overlap");
        first.DateTo.Should().Be(Day(12));
        deleted.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Update_eines_Zeitraums_eines_anderen_Fahrzeugs_gilt_als_nicht_vorhanden()
    {
        var vehicle = await SeedVehicleAsync();
        var other = await SeedVehicleAsync("Sattelzug", 8_000_002);
        var period = await SeedPeriodAsync(vehicle, 1, 5);

        var result = await UpdateHandler().Handle(
            new UpdateAgencyVehiclePeriod(other.Id.Value, period.Id.Value, period.Version, Day(2), Day(8)), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        period.DateFrom.Should().Be(Day(1));
    }

    [Fact]
    public async Task Update_mit_veralteter_Versionsmarke_ist_ein_Konflikt()
    {
        var vehicle = await SeedVehicleAsync();
        var period = await SeedPeriodAsync(vehicle, 1, 5);

        var result = await UpdateHandler().Handle(
            new UpdateAgencyVehiclePeriod(vehicle.Id.Value, period.Id.Value, period.Version + 1, Day(2), Day(8)), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        _periods.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var vehicle = await SeedVehicleAsync();
        var period = await SeedPeriodAsync(vehicle, 1, 5);

        var result = await UpdateHandler(AgencyVehicleTestUser.Reader()).Handle(
            new UpdateAgencyVehiclePeriod(vehicle.Id.Value, period.Id.Value, period.Version, Day(2), Day(8)), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_entfernt_den_Zeitraum_mit_dem_Aenderungsrecht_des_Fahrzeugs()
    {
        var vehicle = await SeedVehicleAsync();
        var period = await SeedPeriodAsync(vehicle, 1, 5);

        var result = await DeleteHandler(new AgencyVehicleTestUser(AgencyVehiclePermissions.Edit))
            .Handle(new DeleteAgencyVehiclePeriod(vehicle.Id.Value, period.Id.Value, period.Version), default);

        result.IsSuccess.Should().BeTrue();
        _periods.Removed.Should().ContainSingle().Which.Should().BeSameAs(period);
    }

    [Fact]
    public async Task Delete_prueft_Recht_Fahrzeug_und_Versionsmarke()
    {
        var vehicle = await SeedVehicleAsync();
        var period = await SeedPeriodAsync(vehicle, 1, 5);

        var forbidden = await DeleteHandler(AgencyVehicleTestUser.Reader())
            .Handle(new DeleteAgencyVehiclePeriod(vehicle.Id.Value, period.Id.Value, period.Version), default);
        var otherVehicle = await DeleteHandler()
            .Handle(new DeleteAgencyVehiclePeriod(Guid.NewGuid(), period.Id.Value, period.Version), default);
        var outdated = await DeleteHandler()
            .Handle(new DeleteAgencyVehiclePeriod(vehicle.Id.Value, period.Id.Value, period.Version + 1), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        otherVehicle.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        outdated.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        _periods.Removed.Should().BeEmpty();
    }

    // ---- Abfragen --------------------------------------------------------

    [Fact]
    public async Task Liste_eines_Fahrzeugs_verlangt_Leserecht_und_zeigt_den_juengsten_Beginn_zuerst()
    {
        var vehicle = await SeedVehicleAsync();
        var other = await SeedVehicleAsync("Sattelzug", 8_000_002);
        await SeedPeriodAsync(vehicle, 1, 5);
        await SeedPeriodAsync(vehicle, 20, 25);
        await SeedPeriodAsync(other, 10, 12);

        var reader = new ListAgencyVehiclePeriodsHandler(_vehicles, _periods, AgencyVehicleTestUser.Reader());
        var stranger = new ListAgencyVehiclePeriodsHandler(_vehicles, _periods, AgencyVehicleTestUser.SignedInOnly());

        var result = await reader.Handle(new ListAgencyVehiclePeriods(vehicle.Id.Value), default);

        result.Value.Select(period => period.DateFrom).Should().Equal(Day(20), Day(1));
        result.Value.Should().OnlyContain(period => period.AgencyVehicleId == vehicle.Id.Value);
        (await stranger.Handle(new ListAgencyVehiclePeriods(vehicle.Id.Value), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        (await reader.Handle(new ListAgencyVehiclePeriods(Guid.NewGuid()), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Zeitraeume_im_Bereich_verlangen_nur_eine_Anmeldung_und_lassen_geloeschte_Fahrzeuge_aus()
    {
        var vehicle = await SeedVehicleAsync();
        var deleted = await SeedVehicleAsync("Gelöscht", 8_000_002);
        await SeedPeriodAsync(vehicle, 1, 5);
        await SeedPeriodAsync(vehicle, 20, 25);
        await SeedPeriodAsync(deleted, 3, 4);
        _vehicles.Remove(deleted);

        var handler = new ListAgencyVehiclePeriodsInRangeHandler(_vehicles, _periods, AgencyVehicleTestUser.SignedInOnly());
        var anonymous = new ListAgencyVehiclePeriodsInRangeHandler(_vehicles, _periods, AgencyVehicleTestUser.Anonymous());

        var result = await handler.Handle(new ListAgencyVehiclePeriodsInRange(Day(5), Day(19)), default);
        var reversed = await handler.Handle(new ListAgencyVehiclePeriodsInRange(Day(19), Day(5)), default);

        result.Value.Should().ContainSingle().Which.DateFrom.Should().Be(Day(1));
        reversed.Value.Should().BeEmpty();
        (await anonymous.Handle(new ListAgencyVehiclePeriodsInRange(Day(5), Day(19)), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }
}
