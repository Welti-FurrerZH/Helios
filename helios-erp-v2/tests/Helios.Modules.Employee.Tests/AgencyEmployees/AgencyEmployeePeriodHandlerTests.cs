using FluentAssertions;
using Helios.Modules.Employee.Application.AgencyEmployees;
using Helios.Modules.Employee.Domain.AgencyEmployees;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Employee.Tests.AgencyEmployees;

/// <summary>
/// Zeiträume des Agenturmitarbeiters: einzeln und sofort gespeichert, mit eigener Versionsmarke,
/// nach dem Muster des Agenturfahrzeugs (Entscheid C-036).
/// </summary>
public sealed class AgencyEmployeePeriodHandlerTests
{
    private readonly InMemoryAgencyEmployeeRepository _employees = new();
    private readonly InMemoryAgencyEmployeePeriodRepository _periods = new();

    private static DateOnly Day(int day) => AgencyEmployeeSamples.Day(day);

    private async Task<AgencyEmployee> SeedEmployeeAsync(string name = "Muster Max", int number = 8_000_001)
    {
        var employee = AgencyEmployee.Create(AgencyEmployeeId.New(), number, AgencyEmployeeSamples.Details(name));
        await _employees.AddAsync(employee);
        return employee;
    }

    private async Task<AgencyEmployeePeriod> SeedPeriodAsync(AgencyEmployee employee, int from, int to, int? legacyId = null)
    {
        var period = AgencyEmployeePeriod.Create(AgencyEmployeePeriodId.New(), employee.Id, Day(from), Day(to), legacyId);
        await _periods.AddAsync(period);
        return period;
    }

    private CreateAgencyEmployeePeriodHandler CreateHandler(AgencyEmployeeTestUser? user = null) =>
        new(_employees, _periods, user ?? AgencyEmployeeTestUser.Editor());

    private UpdateAgencyEmployeePeriodHandler UpdateHandler(AgencyEmployeeTestUser? user = null) =>
        new(_periods, user ?? AgencyEmployeeTestUser.Editor());

    private DeleteAgencyEmployeePeriodHandler DeleteHandler(AgencyEmployeeTestUser? user = null) =>
        new(_periods, user ?? AgencyEmployeeTestUser.Editor());

    // ---- Erfassen ----------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var employee = await SeedEmployeeAsync();

        var result = await CreateHandler(AgencyEmployeeTestUser.Reader())
            .Handle(new CreateAgencyEmployeePeriod(employee.Id.Value, Day(1), Day(5)), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _periods.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_erfasst_den_Zeitraum_und_gibt_seine_Id_zurueck()
    {
        var employee = await SeedEmployeeAsync();

        var result = await CreateHandler().Handle(new CreateAgencyEmployeePeriod(employee.Id.Value, Day(1), Day(5)), default);

        result.IsSuccess.Should().BeTrue();
        var created = _periods.All.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.AgencyEmployeeId.Should().Be(employee.Id);
        created.DateFrom.Should().Be(Day(1));
        created.DateTo.Should().Be(Day(5));
        created.LegacyId.Should().BeNull();
        _employees.Updates.Should().Be(0, "der Zeitraum ist eine eigene Zeile; der Mitarbeiter wird nicht geschrieben");
    }

    [Fact]
    public async Task Create_meldet_unbekannten_Mitarbeiter()
    {
        var result = await CreateHandler().Handle(new CreateAgencyEmployeePeriod(Guid.NewGuid(), Day(1), Day(5)), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Create_lehnt_Ueberschneidung_mit_einem_Zeitraum_desselben_Mitarbeiters_ab()
    {
        var employee = await SeedEmployeeAsync();
        await SeedPeriodAsync(employee, 1, 5);

        var result = await CreateHandler().Handle(new CreateAgencyEmployeePeriod(employee.Id.Value, Day(5), Day(9)), default);

        AgencyEmployeeSamples.RuleOf(result.Errors.Should().ContainSingle().Subject)
            .Should().Be("employee.agency_employee_period.overlap");
        _periods.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Create_erlaubt_anschliessenden_Zeitraum_und_denselben_Zeitraum_eines_anderen_Mitarbeiters()
    {
        var employee = await SeedEmployeeAsync();
        var other = await SeedEmployeeAsync("Anders Anna", 8_000_002);
        await SeedPeriodAsync(employee, 1, 5);

        var next = await CreateHandler().Handle(new CreateAgencyEmployeePeriod(employee.Id.Value, Day(6), Day(9)), default);
        var same = await CreateHandler().Handle(new CreateAgencyEmployeePeriod(other.Id.Value, Day(1), Day(5)), default);

        next.IsSuccess.Should().BeTrue();
        same.IsSuccess.Should().BeTrue();
        _periods.All.Should().HaveCount(3);
    }

    [Fact]
    public async Task Create_meldet_Ende_vor_Beginn_als_Geschaeftsregel()
    {
        // Der Validator fängt das vor dem Handler ab; der Handler bleibt trotzdem sicher.
        var employee = await SeedEmployeeAsync();

        var result = await CreateHandler().Handle(new CreateAgencyEmployeePeriod(employee.Id.Value, Day(9), Day(8)), default);

        AgencyEmployeeSamples.RuleOf(result.Errors.Should().ContainSingle().Subject)
            .Should().Be("employee.agency_employee_period.date_order");
        _periods.All.Should().BeEmpty();
    }

    [Fact]
    public void Validator_verlangt_beide_Tage_in_der_richtigen_Reihenfolge()
    {
        var create = new CreateAgencyEmployeePeriodValidator();
        var update = new UpdateAgencyEmployeePeriodValidator();

        create.Validate(new CreateAgencyEmployeePeriod(Guid.NewGuid(), Day(5), Day(4))).IsValid.Should().BeFalse();
        create.Validate(new CreateAgencyEmployeePeriod(Guid.NewGuid(), default, Day(4))).IsValid.Should().BeFalse();
        create.Validate(new CreateAgencyEmployeePeriod(Guid.Empty, Day(4), Day(4))).IsValid.Should().BeFalse();
        create.Validate(new CreateAgencyEmployeePeriod(Guid.NewGuid(), Day(4), Day(4))).IsValid.Should().BeTrue();
        update.Validate(new UpdateAgencyEmployeePeriod(Guid.NewGuid(), Guid.NewGuid(), 0, Day(5), Day(4))).IsValid.Should().BeFalse();
        update.Validate(new UpdateAgencyEmployeePeriod(Guid.NewGuid(), Guid.Empty, 0, Day(4), Day(5))).IsValid.Should().BeFalse();
        new DeleteAgencyEmployeePeriodValidator().Validate(new DeleteAgencyEmployeePeriod(Guid.NewGuid(), Guid.Empty, 0)).IsValid
            .Should().BeFalse();
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_aendert_den_Zeitraum()
    {
        var employee = await SeedEmployeeAsync();
        var period = await SeedPeriodAsync(employee, 1, 5);

        var result = await UpdateHandler().Handle(
            new UpdateAgencyEmployeePeriod(employee.Id.Value, period.Id.Value, period.Version, Day(2), Day(8)), default);

        result.IsSuccess.Should().BeTrue();
        period.DateFrom.Should().Be(Day(2));
        period.DateTo.Should().Be(Day(8));
        _periods.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_ueberschneidet_sich_nicht_mit_sich_selbst_aber_mit_anderen()
    {
        var employee = await SeedEmployeeAsync();
        var period = await SeedPeriodAsync(employee, 1, 5);
        await SeedPeriodAsync(employee, 10, 15);

        var longer = await UpdateHandler().Handle(
            new UpdateAgencyEmployeePeriod(employee.Id.Value, period.Id.Value, period.Version, Day(1), Day(9)), default);
        var tooLong = await UpdateHandler().Handle(
            new UpdateAgencyEmployeePeriod(employee.Id.Value, period.Id.Value, period.Version, Day(1), Day(10)), default);

        longer.IsSuccess.Should().BeTrue();
        AgencyEmployeeSamples.RuleOf(tooLong.Errors.Should().ContainSingle().Subject)
            .Should().Be("employee.agency_employee_period.overlap");
        period.DateTo.Should().Be(Day(9));
    }

    [Fact]
    public async Task Update_und_Delete_gehen_auch_bei_einer_Ueberschneidung_aus_der_Uebernahme()
    {
        // Die Übernahme bringt Zeiträume mit, die sich überschneiden (das Altsystem liess sie zu).
        var employee = await SeedEmployeeAsync();
        var first = await SeedPeriodAsync(employee, 1, 10, legacyId: 501);
        var second = await SeedPeriodAsync(employee, 5, 15, legacyId: 502);
        await SeedPeriodAsync(employee, 20, 25, legacyId: 503);

        var changed = await UpdateHandler().Handle(
            new UpdateAgencyEmployeePeriod(employee.Id.Value, first.Id.Value, first.Version, Day(2), Day(12)), default);
        var newOverlap = await UpdateHandler().Handle(
            new UpdateAgencyEmployeePeriod(employee.Id.Value, first.Id.Value, first.Version, Day(2), Day(20)), default);
        var added = await CreateHandler().Handle(new CreateAgencyEmployeePeriod(employee.Id.Value, Day(14), Day(16)), default);
        var deleted = await DeleteHandler().Handle(
            new DeleteAgencyEmployeePeriod(employee.Id.Value, second.Id.Value, second.Version), default);

        changed.IsSuccess.Should().BeTrue("die Überschneidung mit 5–15 bestand schon");
        first.DateFrom.Should().Be(Day(2));
        first.DateTo.Should().Be(Day(12));
        AgencyEmployeeSamples.RuleOf(newOverlap.Errors.Should().ContainSingle().Subject)
            .Should().Be("employee.agency_employee_period.overlap");
        AgencyEmployeeSamples.RuleOf(added.Errors.Should().ContainSingle().Subject)
            .Should().Be("employee.agency_employee_period.overlap", "ein neuer Zeitraum darf sich mit keinem überschneiden");
        deleted.IsSuccess.Should().BeTrue();
        _periods.Removed.Should().ContainSingle().Which.Should().BeSameAs(second);
    }

    [Fact]
    public async Task Update_eines_Zeitraums_eines_anderen_Mitarbeiters_gilt_als_nicht_vorhanden()
    {
        var employee = await SeedEmployeeAsync();
        var other = await SeedEmployeeAsync("Anders Anna", 8_000_002);
        var period = await SeedPeriodAsync(employee, 1, 5);

        var result = await UpdateHandler().Handle(
            new UpdateAgencyEmployeePeriod(other.Id.Value, period.Id.Value, period.Version, Day(2), Day(8)), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        period.DateFrom.Should().Be(Day(1));
    }

    [Fact]
    public async Task Update_mit_veralteter_Versionsmarke_ist_ein_Konflikt()
    {
        var employee = await SeedEmployeeAsync();
        var period = await SeedPeriodAsync(employee, 1, 5);

        var result = await UpdateHandler().Handle(
            new UpdateAgencyEmployeePeriod(employee.Id.Value, period.Id.Value, period.Version + 1, Day(2), Day(8)), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        _periods.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var employee = await SeedEmployeeAsync();
        var period = await SeedPeriodAsync(employee, 1, 5);

        var result = await UpdateHandler(AgencyEmployeeTestUser.Reader()).Handle(
            new UpdateAgencyEmployeePeriod(employee.Id.Value, period.Id.Value, period.Version, Day(2), Day(8)), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_entfernt_den_Zeitraum_mit_dem_Aenderungsrecht_des_Mitarbeiters()
    {
        var employee = await SeedEmployeeAsync();
        var period = await SeedPeriodAsync(employee, 1, 5);

        var result = await DeleteHandler(new AgencyEmployeeTestUser(AgencyEmployeePermissions.Edit))
            .Handle(new DeleteAgencyEmployeePeriod(employee.Id.Value, period.Id.Value, period.Version), default);

        result.IsSuccess.Should().BeTrue();
        _periods.Removed.Should().ContainSingle().Which.Should().BeSameAs(period);
    }

    [Fact]
    public async Task Delete_prueft_Recht_Mitarbeiter_und_Versionsmarke()
    {
        var employee = await SeedEmployeeAsync();
        var period = await SeedPeriodAsync(employee, 1, 5);

        var forbidden = await DeleteHandler(AgencyEmployeeTestUser.Reader())
            .Handle(new DeleteAgencyEmployeePeriod(employee.Id.Value, period.Id.Value, period.Version), default);
        var otherEmployee = await DeleteHandler()
            .Handle(new DeleteAgencyEmployeePeriod(Guid.NewGuid(), period.Id.Value, period.Version), default);
        var outdated = await DeleteHandler()
            .Handle(new DeleteAgencyEmployeePeriod(employee.Id.Value, period.Id.Value, period.Version + 1), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        otherEmployee.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        outdated.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        _periods.Removed.Should().BeEmpty();
    }

    // ---- Abfragen --------------------------------------------------------

    [Fact]
    public async Task Liste_eines_Mitarbeiters_verlangt_Leserecht_und_zeigt_den_juengsten_Beginn_zuerst()
    {
        var employee = await SeedEmployeeAsync();
        var other = await SeedEmployeeAsync("Anders Anna", 8_000_002);
        await SeedPeriodAsync(employee, 1, 5);
        await SeedPeriodAsync(employee, 20, 25);
        await SeedPeriodAsync(other, 10, 12);

        var reader = new ListAgencyEmployeePeriodsHandler(_employees, _periods, AgencyEmployeeTestUser.Reader());
        var stranger = new ListAgencyEmployeePeriodsHandler(_employees, _periods, AgencyEmployeeTestUser.SignedInOnly());

        var result = await reader.Handle(new ListAgencyEmployeePeriods(employee.Id.Value), default);

        result.Value.Select(period => period.DateFrom).Should().Equal(Day(20), Day(1));
        result.Value.Should().OnlyContain(period => period.AgencyEmployeeId == employee.Id.Value);
        (await stranger.Handle(new ListAgencyEmployeePeriods(employee.Id.Value), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        (await reader.Handle(new ListAgencyEmployeePeriods(Guid.NewGuid()), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Zeitraeume_im_Bereich_verlangen_nur_eine_Anmeldung_und_lassen_geloeschte_Mitarbeiter_aus()
    {
        var employee = await SeedEmployeeAsync();
        var deleted = await SeedEmployeeAsync("Weg Willi", 8_000_002);
        await SeedPeriodAsync(employee, 1, 5);
        await SeedPeriodAsync(employee, 20, 25);
        await SeedPeriodAsync(deleted, 3, 4);
        _employees.Remove(deleted);

        var handler = new ListAgencyEmployeePeriodsInRangeHandler(_employees, _periods, AgencyEmployeeTestUser.SignedInOnly());
        var anonymous = new ListAgencyEmployeePeriodsInRangeHandler(_employees, _periods, AgencyEmployeeTestUser.Anonymous());

        var result = await handler.Handle(new ListAgencyEmployeePeriodsInRange(Day(5), Day(19)), default);
        var reversed = await handler.Handle(new ListAgencyEmployeePeriodsInRange(Day(19), Day(5)), default);

        result.Value.Should().ContainSingle().Which.DateFrom.Should().Be(Day(1));
        reversed.Value.Should().BeEmpty();
        (await anonymous.Handle(new ListAgencyEmployeePeriodsInRange(Day(5), Day(19)), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }
}
