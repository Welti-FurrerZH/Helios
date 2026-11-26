using FluentAssertions;
using Helios.Modules.Disposition.Application.Common;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using NSubstitute;

namespace Helios.Modules.Disposition.Tests.Common;

/// <summary>Benutzer mit genau den angegebenen Berechtigungen; angemeldet, ausser bei <see cref="Anonymous"/>.</summary>
internal sealed class DispositionTestUser : ICurrentUser
{
    private readonly HashSet<string> _permissions;

    public DispositionTestUser(params string[] permissions)
    {
        _permissions = new HashSet<string>(permissions, StringComparer.Ordinal);
    }

    public UserId? Id => null;

    public string? UserName => IsAuthenticated ? "dora" : null;

    public TenantId? TenantId => null;

    public bool IsAuthenticated { get; private init; } = true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);

    public static DispositionTestUser Anonymous() => new() { IsAuthenticated = false };
}

/// <summary>Rechte, Einstellungen, Fähigkeiten und Ersatz-Umsetzungen der Ports (Entwurf Disposition 8.2).</summary>
public sealed class DispositionCommonTests
{
    private static readonly Guid Zurich = Guid.Parse("d1000000-0000-4000-8000-0000000000b4");
    private static readonly Guid Partner = Guid.Parse("d1000000-0000-4000-8000-0000000000b5");
    private static readonly Guid Other = Guid.Parse("d1000000-0000-4000-8000-0000000000b6");
    private static readonly Guid Deleted = Guid.Parse("d1000000-0000-4000-8000-0000000000b7");
    private static readonly Guid New = Guid.Parse("d1000000-0000-4000-8000-0000000000b8");
    private static readonly DateOnly Day = new(2026, 11, 30);

    private static string RuleOf(FluentResults.IError error) => (string)error.Metadata[BusinessRuleError.RuleMetadataKey];

    [Fact]
    public void Die_Rechte_tragen_die_Praefixe_des_Menuekatalogs()
    {
        DispositionPermissions.BoardView.Should().Be("disposition.board.view");
        DispositionPermissions.BoardEdit.Should().Be("disposition.board.edit");
        DispositionPermissions.PlanningView.Should().Be("disposition.planning.view");
        DispositionPermissions.AgencyOrdersView.Should().Be("disposition.agencyorders.view");
        DispositionPermissions.AgencyOrdersEdit.Should().Be("disposition.agencyorders.edit");
        DispositionPermissions.Administrator.Should().Be("system.administrator");
    }

    [Fact]
    public void Ohne_Berechtigung_meldet_die_Pruefung_verboten_mit_dem_Namen_des_Rechts()
    {
        var reader = new DispositionTestUser(DispositionPermissions.BoardView);

        DispositionPermissions.EnsurePermission(reader, DispositionPermissions.BoardView).IsSuccess.Should().BeTrue();
        var denied = DispositionPermissions.EnsurePermission(reader, DispositionPermissions.BoardEdit);
        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be(DispositionPermissions.BoardEdit);

        DispositionPermissions.EnsureSignedIn(reader).IsSuccess.Should().BeTrue();
        DispositionPermissions.EnsureSignedIn(DispositionTestUser.Anonymous()).Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public void Wer_nicht_Administrator_ist_arbeitet_nur_in_seinem_Bereich()
    {
        var dispatcher = new DispositionTestUser(DispositionPermissions.BoardView, DispositionPermissions.BoardEdit);
        var administrator = new DispositionTestUser(DispositionPermissions.BoardView, DispositionPermissions.Administrator);

        DispositionPermissions.EnsureDepartment(dispatcher, Zurich, Zurich).IsSuccess.Should().BeTrue();
        DispositionPermissions.EnsureDepartment(administrator, Zurich, Other).IsSuccess.Should().BeTrue();
        DispositionPermissions.EnsureDepartment(administrator, Zurich, null).IsSuccess.Should().BeTrue();

        foreach (var denied in new[] { DispositionPermissions.EnsureDepartment(dispatcher, Zurich, Other), DispositionPermissions.EnsureDepartment(dispatcher, Zurich, null) })
        {
            var error = denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Which;
            error.Metadata["rule"].Should().Be("disposition.board.department_not_allowed");
        }
    }

    [Fact]
    public void Die_Art_der_Absenz_sieht_wer_die_Tafel_sehen_darf_und_jeder_Administrator()
    {
        DispositionPermissions.CanSeeLeaveTypes(new DispositionTestUser(DispositionPermissions.BoardView)).Should().BeTrue();
        DispositionPermissions.CanSeeLeaveTypes(new DispositionTestUser(DispositionPermissions.Administrator)).Should().BeTrue();
        DispositionPermissions.CanSeeLeaveTypes(new DispositionTestUser(DispositionPermissions.PlanningView, DispositionPermissions.AgencyOrdersEdit)).Should().BeFalse();
        DispositionPermissions.CanSeeLeaveTypes(DispositionTestUser.Anonymous()).Should().BeFalse();
    }

    [Fact]
    public void Die_Einstellungen_tragen_die_Vorgaben_des_Entwurfs()
    {
        var options = new DispositionOptions();

        DispositionOptions.SectionName.Should().Be("Helios:Disposition");
        options.PartnerDepartments.Should().BeEmpty();
        options.ConflictPolicy.Should().Be(DispositionConflictPolicy.Warn);
        options.DefaultStartTime.Should().Be(new TimeOnly(7, 0));
        options.DefaultStopTime.Should().Be(new TimeOnly(18, 0));
        options.UntimedLimit.Should().Be(500);
        options.PartnerKeysOf(4).Should().BeEmpty();
    }

    [Fact]
    public void Partnerbereiche_gelten_in_beide_Richtungen_und_werden_ueber_den_alten_Schluessel_gefunden()
    {
        var options = new DispositionOptions
        {
            PartnerDepartments = [new DispositionDepartmentPair(4, 58), new DispositionDepartmentPair(58, 4), new DispositionDepartmentPair(4, 9), new DispositionDepartmentPair(7, 7)],
        };
        DispoDepartment[] departments =
        [
            new(Zurich, 3, "Zürich", true, LegacyId: 4),
            new(Partner, 3, "Partner", true, LegacyId: 58),
            new(Other, 58, "Lager", false, LegacyId: 12),
            new(Deleted, 4, "Partner alt", true, IsDeleted: true, LegacyId: 58),
            new(New, 4, "Neuer Bereich", true),
        ];

        options.PartnerKeysOf(4).Should().Equal(58, 9);
        options.PartnerKeysOf(58).Should().Equal(4);
        options.PartnerKeysOf(7).Should().BeEmpty();
        options.PartnerDepartmentIds(Zurich, departments).Should().Equal(Partner);
        options.PartnerDepartmentIds(Partner, departments).Should().Equal(Zurich);
        options.PartnerDepartmentIds(Other, departments).Should().BeEmpty();
        options.PartnerDepartmentIds(New, departments).Should().BeEmpty();
        options.PartnerDepartmentIds(Guid.NewGuid(), departments).Should().BeEmpty();
    }

    [Fact]
    public async Task Die_Faehigkeiten_spiegeln_die_angeschlossenen_Ports_und_das_Recht_des_Benutzers()
    {
        var orders = Substitute.For<IDispositionOrderGateway>();
        orders.IsAvailable.Returns(true);
        var resources = Substitute.For<IDispositionResourceDirectory>();
        resources.IsAvailable.Returns(true);
        var handler = new GetBoardCapabilitiesHandler(
            orders,
            resources,
            new UnavailableDispositionNames(),
            new UnavailableSmsDispatch(),
            new UnavailableMobilePaperTransfer(),
            new DispositionTestUser(DispositionPermissions.BoardView));

        var result = await handler.Handle(new GetBoardCapabilities(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new BoardCapabilitiesDto(
            Orders: true,
            Resources: true,
            Names: false,
            Proposal: false,
            Sms: false,
            MobileTransfer: false,
            LeaveTypesVisible: true));
    }

    [Fact]
    public async Task Die_Faehigkeiten_verlangen_eine_Anmeldung_und_zeigen_ohne_Tafelrecht_keine_Absenzart()
    {
        GetBoardCapabilitiesHandler Handler(ICurrentUser user) => new(
            new UnavailableDispositionOrderGateway(),
            new UnavailableDispositionResourceDirectory(),
            new UnavailableDispositionNames(),
            new UnavailableSmsDispatch(),
            new UnavailableMobilePaperTransfer(),
            user);

        var anonymous = await Handler(DispositionTestUser.Anonymous()).Handle(new GetBoardCapabilities(), CancellationToken.None);
        var planner = await Handler(new DispositionTestUser(DispositionPermissions.PlanningView)).Handle(new GetBoardCapabilities(), CancellationToken.None);

        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        planner.Value.Should().Be(new BoardCapabilitiesDto(false, false, false, false, false, false, false));
    }

    [Fact]
    public async Task Die_Ersatz_Umsetzung_des_Auftrags_liest_leer_und_lehnt_das_Schreiben_ab()
    {
        var gateway = new UnavailableDispositionOrderGateway();

        gateway.IsAvailable.Should().BeFalse();
        (await gateway.ListTasksAsync(Day, Day, Zurich, CancellationToken.None)).Value.Should().BeEmpty();
        (await gateway.ListUntimedTasksAsync(Day, null, 500, CancellationToken.None)).Value.Should().BeEmpty();
        (await gateway.GetTaskDetailsAsync([Guid.NewGuid()], CancellationToken.None)).Value.Should().BeEmpty();
        (await gateway.ListBusyAsync(Day, Day, CancellationToken.None)).Value.Should().BeEmpty();

        var applied = await gateway.ApplyAsync(Guid.NewGuid(), 3, new DispoScheduling { Mode = DispoSchedulingMode.Locked }, CancellationToken.None);
        var error = applied.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Which;
        error.Code.Should().Be(ErrorCodes.BusinessRule.ResourceUnavailable);
        RuleOf(error).Should().Be("integration.disposition_order_gateway.unavailable");
    }

    [Fact]
    public async Task Die_Ersatz_Umsetzung_der_Agentur_Zuteilungen_bindet_ohne_Wirkung_und_liefert_kein_Arbeitspapier()
    {
        var assignments = new UnavailableDispositionAgencyAssignments();

        assignments.IsAvailable.Should().BeFalse();
        (await assignments.ListAsync(Day, Day, Zurich, CancellationToken.None)).Value.Should().BeEmpty();
        (await assignments.LinkAsync([Guid.NewGuid()], Guid.NewGuid(), CancellationToken.None)).IsSuccess.Should().BeTrue();

        var paper = await assignments.BuildPaperAsync(Guid.NewGuid(), Guid.NewGuid(), DispoPaperKind.OrderSlip, CancellationToken.None);
        RuleOf(paper.Errors.Should().ContainSingle().Subject).Should().Be("integration.disposition_agency_assignments.unavailable");
    }

    [Fact]
    public async Task Die_Ersatz_Umsetzungen_der_Verzeichnisse_liefern_leere_Listen_und_null()
    {
        var resources = new UnavailableDispositionResourceDirectory();
        var names = new UnavailableDispositionNames();
        var items = new UnavailableDispositionItemFunctions();

        resources.IsAvailable.Should().BeFalse();
        (await resources.ListStaffAsync([Zurich], CancellationToken.None)).Should().BeEmpty();
        (await resources.ListVehiclesAsync([Zurich], CancellationToken.None)).Should().BeEmpty();
        (await resources.ListAgencyResourcesAsync(Zurich, Day, Day, CancellationToken.None)).Should().BeEmpty();
        (await resources.ListAbsencesAsync(Day, Day, CancellationToken.None)).Should().BeEmpty();
        (await resources.ListFunctionsAsync(CancellationToken.None)).Should().BeEmpty();
        (await resources.ListAgenciesAsync(null, CancellationToken.None)).Should().BeEmpty();
        (await resources.GetAgencyContactAsync(Guid.NewGuid(), CancellationToken.None)).Should().BeNull();

        names.IsAvailable.Should().BeFalse();
        (await names.GetCustomersAsync([Guid.NewGuid()], CancellationToken.None)).Should().BeEmpty();
        (await names.GetAddressesAsync([Guid.NewGuid()], CancellationToken.None)).Should().BeEmpty();
        (await names.GetDossiersAsync([Guid.NewGuid()], CancellationToken.None)).Should().BeEmpty();
        (await names.GetUserAsync(Guid.NewGuid(), CancellationToken.None)).Should().BeNull();
        (await names.GetDepartmentsAsync(CancellationToken.None)).Should().BeEmpty();

        items.IsAvailable.Should().BeFalse();
        (await items.GetAsync([Guid.NewGuid()], CancellationToken.None)).Should().BeEmpty();
    }

    [Fact]
    public async Task SMS_und_Tablet_sind_nicht_angeschlossen()
    {
        var sms = new UnavailableSmsDispatch();
        var transfer = new UnavailableMobilePaperTransfer();

        sms.IsAvailable.Should().BeFalse();
        transfer.IsAvailable.Should().BeFalse();
        RuleOf((await sms.SendAsync(Guid.NewGuid(), null, CancellationToken.None)).Errors.Should().ContainSingle().Subject)
            .Should().Be("integration.sms_dispatch.unavailable");
        RuleOf((await transfer.SendAsync(Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None)).Errors.Should().ContainSingle().Subject)
            .Should().Be("integration.mobile_paper_transfer.unavailable");
    }

    [Fact]
    public void Agentur_Ressource_und_Ausfall_kennen_ihre_Gueltigkeit()
    {
        var resource = new DispoAgencyResource(
            DispoResourceKinds.AgencyEmployee, Guid.NewGuid(), 17, "Muster Hans", null, "Agentur", null, false, true, Zurich,
            [new DispoPeriod(Day, Day.AddDays(2))]);

        resource.IsValidOn(Day.AddDays(2)).Should().BeTrue();
        resource.IsValidOn(Day.AddDays(3)).Should().BeFalse();
        new DispoAbsence(1, Guid.NewGuid(), Day, null, null, 3).IsWholeDay.Should().BeTrue();
        new DispoAbsence(1, Guid.NewGuid(), Day, new TimeOnly(8, 0), new TimeOnly(9, 0), null).IsWholeDay.Should().BeFalse();
        DispoResourceKinds.IsVehicle(4).Should().BeTrue();
        DispoResourceKinds.IsPerson(3).Should().BeTrue();
        DispoResourceKinds.IsAgency(2).Should().BeFalse();
    }
}
