using FluentAssertions;
using Helios.Modules.Employee.Application.Employees;
using Helios.Modules.Employee.Domain.Employees;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Employee.Tests.Employees;

public sealed class StaffLeaveHandlerTests
{
    private static readonly DateOnly Monday = new(2026, 11, 16);

    private readonly InMemoryStaffMemberRepository _members = new();
    private readonly InMemoryStaffLeaveRepository _leaves = new();

    private async Task<StaffMember> SeedMemberAsync(int number = 1204)
    {
        var member = StaffMember.Create(StaffMemberId.New(), new StaffMemberData { PersonnelNumber = number, LastName = "Muster" });
        await _members.AddAsync(member);
        return member;
    }

    private async Task<StaffLeave> SeedLeaveAsync(
        StaffMember member, DateOnly date, TimeOnly? from = null, TimeOnly? to = null, int? leaveReason = null)
    {
        var leave = StaffLeave.Create(StaffLeaveId.New(), member.Id, date, from, to, legacyId: null, leaveReason: leaveReason);
        await _leaves.AddAsync(leave);
        return leave;
    }

    private CreateStaffLeavesHandler CreateHandler(StaffTestUser? user = null) =>
        new(_members, _leaves, user ?? StaffTestUser.Editor());

    private UpdateStaffLeaveHandler UpdateHandler(StaffTestUser? user = null) =>
        new(_leaves, user ?? StaffTestUser.Editor());

    private DeleteStaffLeaveHandler DeleteHandler(StaffTestUser? user = null) =>
        new(_leaves, user ?? StaffTestUser.Editor());

    private static string RuleOf(FluentResults.IResultBase result) =>
        (string)result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Subject.Metadata[BusinessRuleError.RuleMetadataKey];

    // ---- Erfassen --------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var member = await SeedMemberAsync();

        var result = await CreateHandler(StaffTestUser.Reader()).Handle(
            new CreateStaffLeaves(member.Id.Value, Monday, null, null, null), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _leaves.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_meldet_einen_unbekannten_Mitarbeiter()
    {
        var result = await CreateHandler().Handle(new CreateStaffLeaves(Guid.NewGuid(), Monday, null, null, null), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Create_erfasst_einen_ganzen_Tag()
    {
        var member = await SeedMemberAsync();

        var result = await CreateHandler().Handle(new CreateStaffLeaves(member.Id.Value, Monday, null, null, null), default);

        result.IsSuccess.Should().BeTrue();
        var leave = _leaves.All.Should().ContainSingle().Subject;
        result.Value.Should().Equal(leave.Id.Value);
        leave.StaffMemberId.Should().Be(member.Id);
        leave.Date.Should().Be(Monday);
        leave.IsWholeDay.Should().BeTrue();
    }

    [Fact]
    public async Task Create_erfasst_fuer_einen_Zeitraum_je_Tag_eine_Zeile()
    {
        var member = await SeedMemberAsync();

        var result = await CreateHandler().Handle(
            new CreateStaffLeaves(member.Id.Value, Monday, Monday.AddDays(4), new TimeOnly(8, 0), new TimeOnly(12, 0)), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().HaveCount(5);
        _leaves.All.Select(leave => leave.Date).Should().Equal(Enumerable.Range(0, 5).Select(Monday.AddDays));
        _leaves.All.Should().OnlyContain(leave => leave.TimeFrom == new TimeOnly(8, 0) && leave.TimeTo == new TimeOnly(12, 0));
    }

    [Fact]
    public async Task Create_lehnt_einen_zu_langen_oder_verkehrten_Zeitraum_ab()
    {
        var member = await SeedMemberAsync();

        var tooLong = await CreateHandler().Handle(
            new CreateStaffLeaves(member.Id.Value, Monday, Monday.AddDays(92), null, null), default);
        var reversed = await CreateHandler().Handle(
            new CreateStaffLeaves(member.Id.Value, Monday, Monday.AddDays(-1), null, null), default);
        var longest = await CreateHandler().Handle(
            new CreateStaffLeaves(member.Id.Value, Monday, Monday.AddDays(91), null, null), default);

        RuleOf(tooLong).Should().Be("employee.staff_leave.range_too_long");
        RuleOf(reversed).Should().Be("employee.staff_leave.range_invalid");
        longest.IsSuccess.Should().BeTrue();
        _leaves.All.Should().HaveCount(92);
    }

    [Fact]
    public async Task Create_mit_ungueltigen_Zeiten_legt_keine_Zeile_an()
    {
        var member = await SeedMemberAsync();

        var result = await CreateHandler().Handle(
            new CreateStaffLeaves(member.Id.Value, Monday, Monday.AddDays(2), new TimeOnly(12, 0), new TimeOnly(8, 0)), default);

        RuleOf(result).Should().Be("employee.staff_leave.time_order");
        _leaves.All.Should().BeEmpty();
    }

    [Fact]
    public void Validatoren_pruefen_Mitarbeiter_Tag_und_Zeitraum()
    {
        var create = new CreateStaffLeavesValidator();

        create.Validate(new CreateStaffLeaves(Guid.Empty, Monday, null, null, null)).IsValid.Should().BeFalse();
        create.Validate(new CreateStaffLeaves(Guid.NewGuid(), default, null, null, null)).IsValid.Should().BeFalse();
        create.Validate(new CreateStaffLeaves(Guid.NewGuid(), Monday, Monday.AddDays(-1), null, null)).IsValid.Should().BeFalse();
        create.Validate(new CreateStaffLeaves(Guid.NewGuid(), Monday, Monday, null, null)).IsValid.Should().BeTrue();

        new UpdateStaffLeaveValidator().Validate(new UpdateStaffLeave(Guid.NewGuid(), Guid.Empty, 1, Monday, null, null)).IsValid.Should().BeFalse();
        new UpdateStaffLeaveValidator().Validate(new UpdateStaffLeave(Guid.NewGuid(), Guid.NewGuid(), 1, default, null, null)).IsValid.Should().BeFalse();
        new DeleteStaffLeaveValidator().Validate(new DeleteStaffLeave(Guid.NewGuid(), Guid.Empty, 1)).IsValid.Should().BeFalse();
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_aendert_Tag_und_Zeiten()
    {
        var member = await SeedMemberAsync();
        var leave = await SeedLeaveAsync(member, Monday);

        var result = await UpdateHandler().Handle(
            new UpdateStaffLeave(member.Id.Value, leave.Id.Value, leave.Version, Monday.AddDays(1), new TimeOnly(13, 0), new TimeOnly(17, 0)), default);

        result.IsSuccess.Should().BeTrue();
        leave.Date.Should().Be(Monday.AddDays(1));
        leave.TimeFrom.Should().Be(new TimeOnly(13, 0));
        _leaves.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_lehnt_fehlendes_Recht_fremden_Mitarbeiter_und_veraltete_Versionsmarke_ab()
    {
        var member = await SeedMemberAsync();
        var other = await SeedMemberAsync(1300);
        var leave = await SeedLeaveAsync(member, Monday);

        var denied = await UpdateHandler(StaffTestUser.Reader()).Handle(
            new UpdateStaffLeave(member.Id.Value, leave.Id.Value, leave.Version, Monday.AddDays(1), null, null), default);
        var foreign = await UpdateHandler().Handle(
            new UpdateStaffLeave(other.Id.Value, leave.Id.Value, leave.Version, Monday.AddDays(1), null, null), default);
        var unknown = await UpdateHandler().Handle(
            new UpdateStaffLeave(member.Id.Value, Guid.NewGuid(), 0, Monday.AddDays(1), null, null), default);
        var outdated = await UpdateHandler().Handle(
            new UpdateStaffLeave(member.Id.Value, leave.Id.Value, leave.Version + 1, Monday.AddDays(1), null, null), default);

        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        foreign.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>("eine Absenz eines anderen Mitarbeiters gilt als nicht vorhanden");
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        outdated.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        leave.Date.Should().Be(Monday);
    }

    [Fact]
    public async Task Update_meldet_ungueltige_Zeiten_als_Geschaeftsregel()
    {
        var member = await SeedMemberAsync();
        var leave = await SeedLeaveAsync(member, Monday);

        var result = await UpdateHandler().Handle(
            new UpdateStaffLeave(member.Id.Value, leave.Id.Value, leave.Version, Monday, new TimeOnly(8, 0), null), default);

        RuleOf(result).Should().Be("employee.staff_leave.time_incomplete");
        leave.IsWholeDay.Should().BeTrue();
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_entfernt_die_Absenz()
    {
        var member = await SeedMemberAsync();
        var leave = await SeedLeaveAsync(member, Monday);

        var result = await DeleteHandler().Handle(new DeleteStaffLeave(member.Id.Value, leave.Id.Value, leave.Version), default);

        result.IsSuccess.Should().BeTrue();
        _leaves.Removed.Should().ContainSingle().Which.Should().BeSameAs(leave);
    }

    [Fact]
    public async Task Delete_lehnt_fehlendes_Recht_fremden_Mitarbeiter_und_veraltete_Versionsmarke_ab()
    {
        var member = await SeedMemberAsync();
        var other = await SeedMemberAsync(1300);
        var leave = await SeedLeaveAsync(member, Monday);

        var denied = await DeleteHandler(StaffTestUser.Reader()).Handle(
            new DeleteStaffLeave(member.Id.Value, leave.Id.Value, leave.Version), default);
        var foreign = await DeleteHandler().Handle(new DeleteStaffLeave(other.Id.Value, leave.Id.Value, leave.Version), default);
        var outdated = await DeleteHandler().Handle(new DeleteStaffLeave(member.Id.Value, leave.Id.Value, leave.Version + 1), default);

        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        foreign.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        outdated.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        _leaves.Removed.Should().BeEmpty();
    }

    // ---- Abfragen --------------------------------------------------------

    [Fact]
    public async Task Absenzen_eines_Mitarbeiters_im_Zeitraum_nach_Tag_und_Beginn()
    {
        var member = await SeedMemberAsync();
        var other = await SeedMemberAsync(1300);
        await SeedLeaveAsync(member, Monday.AddDays(1), new TimeOnly(13, 0), new TimeOnly(17, 0));
        await SeedLeaveAsync(member, Monday.AddDays(1));
        await SeedLeaveAsync(member, Monday);
        await SeedLeaveAsync(member, Monday.AddDays(30));
        await SeedLeaveAsync(other, Monday);
        var handler = new ListStaffLeavesHandler(_members, _leaves, StaffTestUser.Reader());

        var result = await handler.Handle(new ListStaffLeaves(member.Id.Value, Monday, Monday.AddDays(6)), default);
        var reversed = await handler.Handle(new ListStaffLeaves(member.Id.Value, Monday, Monday.AddDays(-1)), default);

        result.Value.Should().HaveCount(3);
        result.Value.Select(leave => leave.Date).Should().Equal(Monday, Monday.AddDays(1), Monday.AddDays(1));
        result.Value[1].TimeFrom.Should().BeNull("ganztägige Absenzen stehen am Tag zuerst");
        result.Value.Should().OnlyContain(leave => leave.StaffMemberId == member.Id.Value);
        reversed.Value.Should().BeEmpty();
    }

    [Fact]
    public async Task Absenzen_eines_Mitarbeiters_verlangen_das_Leserecht_und_den_Mitarbeiter()
    {
        var member = await SeedMemberAsync();

        var denied = await new ListStaffLeavesHandler(_members, _leaves, StaffTestUser.SignedInOnly())
            .Handle(new ListStaffLeaves(member.Id.Value, Monday, Monday), default);
        var unknown = await new ListStaffLeavesHandler(_members, _leaves, StaffTestUser.Reader())
            .Handle(new ListStaffLeaves(Guid.NewGuid(), Monday, Monday), default);

        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Absenzen_aller_Mitarbeiter_verlangen_nur_eine_Anmeldung()
    {
        var member = await SeedMemberAsync();
        var other = await SeedMemberAsync(1300);
        await SeedLeaveAsync(member, Monday);
        await SeedLeaveAsync(other, Monday.AddDays(2));
        await SeedLeaveAsync(other, Monday.AddDays(500));

        var anonymous = await new ListStaffLeavesInRangeHandler(_leaves, StaffTestUser.Anonymous())
            .Handle(new ListStaffLeavesInRange(Monday, Monday.AddDays(6)), default);
        var handler = new ListStaffLeavesInRangeHandler(_leaves, StaffTestUser.SignedInOnly());
        var week = await handler.Handle(new ListStaffLeavesInRange(Monday, Monday.AddDays(6)), default);
        var capped = await handler.Handle(new ListStaffLeavesInRange(Monday, Monday.AddDays(1000)), default);
        var reversed = await handler.Handle(new ListStaffLeavesInRange(Monday, Monday.AddDays(-1)), default);

        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        week.Value.Select(leave => leave.StaffMemberId).Should().Equal(member.Id.Value, other.Id.Value);
        capped.Value.Should().HaveCount(2, "der Zeitraum wird auf 400 Tage gekürzt");
        reversed.Value.Should().BeEmpty();
    }

    // ---- Grund der Absenz: nur für Administratoren (C-032) ----------------

    private const int Illness = 3;
    private const int Holiday = 1;

    [Fact]
    public async Task Create_uebernimmt_den_Grund_nur_von_einem_Administrator()
    {
        var member = await SeedMemberAsync();

        var byEditor = await CreateHandler().Handle(
            new CreateStaffLeaves(member.Id.Value, Monday, null, null, null, Illness), default);
        var byAdministrator = await CreateHandler(StaffTestUser.Administrator()).Handle(
            new CreateStaffLeaves(member.Id.Value, Monday.AddDays(1), Monday.AddDays(2), null, null, Illness), default);

        byEditor.IsSuccess.Should().BeTrue("die Absenz selbst darf der Benutzer erfassen");
        byAdministrator.IsSuccess.Should().BeTrue();
        _leaves.All.Single(leave => leave.Date == Monday).LeaveReason.Should().BeNull();
        _leaves.All.Where(leave => leave.Date > Monday).Should().HaveCount(2).And.OnlyContain(leave => leave.LeaveReason == Illness);
    }

    [Fact]
    public async Task Create_meldet_einen_ungueltigen_Grund_eines_Administrators()
    {
        var member = await SeedMemberAsync();

        var result = await CreateHandler(StaffTestUser.Administrator()).Handle(
            new CreateStaffLeaves(member.Id.Value, Monday, null, null, null, -1), default);

        RuleOf(result).Should().Be("employee.staff_leave.reason_invalid");
        _leaves.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Update_durch_Nicht_Administrator_laesst_den_Grund_unveraendert()
    {
        var member = await SeedMemberAsync();
        var leave = await SeedLeaveAsync(member, Monday, leaveReason: Illness);

        var changed = await UpdateHandler().Handle(
            new UpdateStaffLeave(member.Id.Value, leave.Id.Value, leave.Version, Monday.AddDays(1), null, null, Holiday), default);
        var cleared = await UpdateHandler().Handle(
            new UpdateStaffLeave(member.Id.Value, leave.Id.Value, leave.Version, Monday.AddDays(2), null, null, 0), default);

        changed.IsSuccess.Should().BeTrue("Tag und Zeiten darf der Benutzer ändern");
        cleared.IsSuccess.Should().BeTrue();
        leave.Date.Should().Be(Monday.AddDays(2));
        leave.LeaveReason.Should().Be(Illness);
    }

    [Fact]
    public async Task Update_durch_Administrator_setzt_behaelt_und_entfernt_den_Grund()
    {
        var member = await SeedMemberAsync();
        var leave = await SeedLeaveAsync(member, Monday, leaveReason: Illness);
        var handler = UpdateHandler(StaffTestUser.Administrator());

        var without = await handler.Handle(
            new UpdateStaffLeave(member.Id.Value, leave.Id.Value, leave.Version, Monday.AddDays(1), null, null), default);
        var afterWithout = leave.LeaveReason;
        var changed = await handler.Handle(
            new UpdateStaffLeave(member.Id.Value, leave.Id.Value, leave.Version, Monday.AddDays(1), null, null, Holiday), default);
        var afterChanged = leave.LeaveReason;
        var invalid = await handler.Handle(
            new UpdateStaffLeave(member.Id.Value, leave.Id.Value, leave.Version, Monday.AddDays(5), null, null, -1), default);
        var cleared = await handler.Handle(
            new UpdateStaffLeave(member.Id.Value, leave.Id.Value, leave.Version, Monday.AddDays(1), null, null, 0), default);

        without.IsSuccess.Should().BeTrue();
        afterWithout.Should().Be(Illness, "ohne Angabe bleibt der Grund unverändert");
        changed.IsSuccess.Should().BeTrue();
        afterChanged.Should().Be(Holiday);
        RuleOf(invalid).Should().Be("employee.staff_leave.reason_invalid");
        leave.Date.Should().Be(Monday.AddDays(1), "bei einem Fehler bleibt die Absenz unverändert");
        cleared.IsSuccess.Should().BeTrue();
        leave.LeaveReason.Should().BeNull("0 entfernt den Grund");
    }

    [Fact]
    public async Task Absenzen_eines_Mitarbeiters_liefern_den_Grund_nur_an_Administratoren()
    {
        var member = await SeedMemberAsync();
        await SeedLeaveAsync(member, Monday, leaveReason: Illness);

        var forReader = await new ListStaffLeavesHandler(_members, _leaves, StaffTestUser.Reader())
            .Handle(new ListStaffLeaves(member.Id.Value, Monday, Monday), default);
        var forEditor = await new ListStaffLeavesHandler(_members, _leaves, StaffTestUser.Editor())
            .Handle(new ListStaffLeaves(member.Id.Value, Monday, Monday), default);
        var forAdministrator = await new ListStaffLeavesHandler(_members, _leaves, StaffTestUser.ReadingAdministrator())
            .Handle(new ListStaffLeaves(member.Id.Value, Monday, Monday), default);

        forReader.Value.Should().ContainSingle().Which.LeaveReason.Should().BeNull();
        forEditor.Value.Should().ContainSingle().Which.LeaveReason.Should().BeNull();
        forAdministrator.Value.Should().ContainSingle().Which.LeaveReason.Should().Be(Illness);
    }

    [Fact]
    public async Task Absenzen_aller_Mitarbeiter_liefern_den_Grund_nur_an_Administratoren()
    {
        var member = await SeedMemberAsync();
        await SeedLeaveAsync(member, Monday, leaveReason: Illness);

        var forUser = await new ListStaffLeavesInRangeHandler(_leaves, StaffTestUser.SignedInOnly())
            .Handle(new ListStaffLeavesInRange(Monday, Monday), default);
        var forEditor = await new ListStaffLeavesInRangeHandler(_leaves, StaffTestUser.Editor())
            .Handle(new ListStaffLeavesInRange(Monday, Monday), default);
        var forAdministrator = await new ListStaffLeavesInRangeHandler(_leaves, StaffTestUser.SignedInAdministrator())
            .Handle(new ListStaffLeavesInRange(Monday, Monday), default);

        forUser.Value.Should().ContainSingle().Which.LeaveReason.Should().BeNull("die Planung erfährt nur, dass der Mitarbeiter fehlt");
        forEditor.Value.Should().ContainSingle().Which.LeaveReason.Should().BeNull();
        forAdministrator.Value.Should().ContainSingle().Which.LeaveReason.Should().Be(Illness);
        forUser.Value[0].Date.Should().Be(Monday);
    }
}
