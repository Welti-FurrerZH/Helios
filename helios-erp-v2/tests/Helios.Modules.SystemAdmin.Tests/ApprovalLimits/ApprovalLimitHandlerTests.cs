using FluentAssertions;
using Helios.Modules.SystemAdmin.Application;
using Helios.Modules.SystemAdmin.Application.ApprovalLimits;
using Helios.Modules.SystemAdmin.Domain.ApprovalLimits;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.ApprovalLimits;

/// <summary>
/// Die Welt dieser Tests: die eigene Firma mit dem angemeldeten Administrator «a.admin», der
/// Verkäuferin «v.kauf» und dem Verkäufer «w.zwei», den Bereichen «Umzug» (1) und «Lager» (2);
/// dazu «f.fremd» in einer anderen Firma. «v.kauf» darf Offerten des Bereichs «Umzug» bis
/// 50 000 freigeben.
/// </summary>
public sealed class ApprovalLimitHandlerTests
{
    private const int Quotation = (int)ApprovalModule.Quotation;

    private readonly TenantId _company = TenantId.New();
    private readonly TenantId _otherCompany = TenantId.New();
    private readonly InMemoryApprovalLimitRepository _repository;
    private readonly ApprovalLimitUserRow _self;
    private readonly ApprovalLimitUserRow _seller;
    private readonly ApprovalLimitUserRow _second;
    private readonly ApprovalLimitUserRow _foreign;
    private readonly ApprovalLimitDepartmentRow _moving;
    private readonly ApprovalLimitDepartmentRow _storage;
    private readonly ApprovalLimit _sellerMoving;

    public ApprovalLimitHandlerTests()
    {
        _repository = new InMemoryApprovalLimitRepository(_company);
        _self = AddUser("a.admin", "Anna", "Admin");
        _seller = AddUser("v.kauf", "Vera", "Kauf");
        _second = AddUser("w.zwei");
        _foreign = AddUser("f.fremd", isMember: false);
        _moving = AddDepartment(1, "Umzug");
        _storage = AddDepartment(2, "Lager");
        _sellerMoving = Seed(_seller, _moving, 50000m, "Verkauf Umzug");
    }

    // ---- Hilfen ----------------------------------------------------------

    private ApprovalLimitUserRow AddUser(
        string userName,
        string firstName = "",
        string lastName = "",
        bool isMember = true,
        bool isDeleted = false,
        bool isLocked = false)
    {
        var user = new ApprovalLimitUserRow(UserId.New(), userName, firstName, lastName, isLocked, isDeleted, isMember);
        _repository.Users.Add(user);
        return user;
    }

    private ApprovalLimitDepartmentRow AddDepartment(int number, string name, bool isDeleted = false)
    {
        var department = new ApprovalLimitDepartmentRow(DepartmentId.New(), number, name, isDeleted);
        _repository.Departments.Add(department);
        return department;
    }

    private ApprovalLimit Seed(
        ApprovalLimitUserRow user,
        ApprovalLimitDepartmentRow? department,
        decimal amount,
        string? description = null,
        TenantId? company = null)
    {
        var limit = ApprovalLimit.Create(ApprovalLimitId.New(), ApprovalModule.Quotation, user.Id, department?.Id, amount, description);
        limit.SetTenant(company ?? _company);
        _repository.Limits.Add(limit);
        return limit;
    }

    /// <summary>Der angemeldete Benutzer «a.admin» in der eigenen Firma mit den genannten Berechtigungen.</summary>
    private ApprovalLimitTestUser Caller(params string[] permissions) => new(_company, _self.Id, permissions);

    /// <summary>Administrator mit allen Rechten der Maske.</summary>
    private ApprovalLimitTestUser Administrator() =>
        Caller(
            ApprovalLimitPermissions.View,
            ApprovalLimitPermissions.Edit,
            ApprovalLimitPermissions.Delete,
            SystemAdminPermissions.Administrator);

    /// <summary>Alle Rechte der Maske, aber kein Administrator.</summary>
    private ApprovalLimitTestUser Editor() =>
        Caller(ApprovalLimitPermissions.View, ApprovalLimitPermissions.Edit, ApprovalLimitPermissions.Delete);

    private ApprovalLimitTestUser Viewer() => Caller(ApprovalLimitPermissions.View);

    /// <summary>Ein angemeldeter Benutzer ohne jedes Recht der Maske.</summary>
    private ApprovalLimitTestUser SignedIn(ApprovalLimitUserRow user) => new(_company, user.Id);

    private ListApprovalLimitsHandler ListHandler(ICurrentUser user) => new(_repository, user);

    private GetApprovalLimitEntryHandler EntryHandler(ICurrentUser user) => new(_repository, user);

    private ListApprovalLimitUsersHandler UsersHandler(ICurrentUser user) => new(_repository, user);

    private CreateApprovalLimitHandler CreateHandler(ICurrentUser user) => new(_repository, user);

    private UpdateApprovalLimitHandler UpdateHandler(ICurrentUser user) => new(_repository, user);

    private DeleteApprovalLimitHandler DeleteHandler(ICurrentUser user) => new(_repository, user);

    private GetApprovalLimitHandler LookupHandler(ICurrentUser user) => new(_repository, user);

    private static CreateApprovalLimit CreateCommand(
        ApprovalLimitUserRow user,
        ApprovalLimitDepartmentRow? department,
        decimal amount = 1000m,
        string? description = null,
        int module = Quotation) =>
        new(module, user.Id.Value, department?.Id.Value, amount, description);

    private static GetApprovalLimit Lookup(ApprovalLimitUserRow user, ApprovalLimitDepartmentRow? department) =>
        new(user.Id, ApprovalModule.Quotation, department?.Id);

    private static void ShouldBeMissingPermission(FluentResults.IResultBase result, string permission) =>
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be(permission);

    private static void ShouldBeForbidden(FluentResults.IResultBase result, string message) =>
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Message.Should().Be(message);

    private static void ShouldBeInvalid(FluentResults.IResultBase result, string property, string? message = null)
    {
        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>().Which;
        error.PropertyName.Should().Be(property);
        if (message is not null)
        {
            error.Message.Should().Be(message);
        }
    }

    // ---- Abfragen der Maske: Berechtigung ---------------------------------

    [Fact]
    public async Task Abfragen_der_Maske_brauchen_Leserecht()
    {
        var withoutView = Caller(ApprovalLimitPermissions.Edit, ApprovalLimitPermissions.Delete, SystemAdminPermissions.Administrator);

        var list = await ListHandler(withoutView).Handle(new ListApprovalLimits(), default);
        var entry = await EntryHandler(withoutView).Handle(new GetApprovalLimitEntry(_sellerMoving.Id.Value), default);
        var users = await UsersHandler(withoutView).Handle(new ListApprovalLimitUsers(), default);
        var modules = await new ListApprovalModulesHandler(withoutView).Handle(new ListApprovalModules(), default);

        ShouldBeMissingPermission(list, ApprovalLimitPermissions.View);
        ShouldBeMissingPermission(entry, ApprovalLimitPermissions.View);
        ShouldBeMissingPermission(users, ApprovalLimitPermissions.View);
        ShouldBeMissingPermission(modules, ApprovalLimitPermissions.View);
    }

    [Fact]
    public async Task Ohne_Firma_der_Anfrage_wird_alles_abgelehnt()
    {
        var withoutCompany = new ApprovalLimitTestUser(
            null,
            _self.Id,
            ApprovalLimitPermissions.View,
            ApprovalLimitPermissions.Edit,
            ApprovalLimitPermissions.Delete,
            SystemAdminPermissions.Administrator);

        var list = await ListHandler(withoutCompany).Handle(new ListApprovalLimits(), default);
        var create = await CreateHandler(withoutCompany).Handle(CreateCommand(_second, _moving), default);
        var update = await UpdateHandler(withoutCompany)
            .Handle(new UpdateApprovalLimit(_sellerMoving.Id.Value, _sellerMoving.Version, 1m, null), default);
        var delete = await DeleteHandler(withoutCompany)
            .Handle(new DeleteApprovalLimit(_sellerMoving.Id.Value, _sellerMoving.Version), default);
        var lookup = await LookupHandler(withoutCompany).Handle(Lookup(_self, _moving), default);

        list.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        create.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        update.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        delete.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        lookup.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.Limits.Should().ContainSingle("nur die Grenze der Testwelt");
        _sellerMoving.Amount.Should().Be(50000m);
        _sellerMoving.IsDeleted.Should().BeFalse();
    }

    // ---- Liste und Einzelabruf --------------------------------------------

    [Fact]
    public async Task Die_Liste_zeigt_die_Grenzen_der_eigenen_Firma_nach_Anmeldename_und_Bereich()
    {
        Seed(_seller, _storage, 20000m);
        Seed(_seller, null, 5000m);
        Seed(_second, _moving, 1000m);
        Seed(_foreign, _moving, 99m, company: _otherCompany);
        Seed(_second, _storage, 77m).MarkDeleted(InMemoryApprovalLimitRepository.RemovedAt, "test");

        var result = await ListHandler(Viewer()).Handle(new ListApprovalLimits(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(limit => (limit.UserName, limit.DepartmentNumber, limit.Amount)).Should().Equal(
            ("v.kauf", null, 5000m),
            ("v.kauf", 1, 50000m),
            ("v.kauf", 2, 20000m),
            ("w.zwei", 1, 1000m));
    }

    [Fact]
    public async Task Ein_Eintrag_traegt_Benutzer_Bereich_Betrag_und_Versionsmarke()
    {
        var result = await EntryHandler(Viewer()).Handle(new GetApprovalLimitEntry(_sellerMoving.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        var dto = result.Value;
        dto.Id.Should().Be(_sellerMoving.Id.Value);
        dto.Module.Should().Be(78);
        dto.UserId.Should().Be(_seller.Id.Value);
        dto.UserName.Should().Be("v.kauf");
        dto.UserDisplayName.Should().Be("Vera Kauf");
        dto.UserIsMember.Should().BeTrue();
        dto.DepartmentId.Should().Be(_moving.Id.Value);
        dto.DepartmentNumber.Should().Be(1);
        dto.DepartmentName.Should().Be("Umzug");
        dto.DepartmentIsDeleted.Should().BeFalse();
        dto.Amount.Should().Be(50000m);
        dto.Description.Should().Be("Verkauf Umzug");
        dto.IsOwn.Should().BeFalse();
        dto.Version.Should().Be(_sellerMoving.Version);
    }

    [Fact]
    public async Task Die_eigene_Grenze_ist_in_der_Liste_gekennzeichnet()
    {
        var own = Seed(_self, _moving, 10m);

        var result = await ListHandler(Viewer()).Handle(new ListApprovalLimits(), default);

        result.Value.Single(limit => limit.Id == own.Id.Value).IsOwn.Should().BeTrue();
        result.Value.Single(limit => limit.Id == _sellerMoving.Id.Value).IsOwn.Should().BeFalse();
    }

    [Fact]
    public async Task Ein_Benutzer_ohne_Namen_wird_mit_dem_Anmeldenamen_gezeigt_und_ohne_Bereich_bleibt_der_Bereich_leer()
    {
        var limit = Seed(_second, null, 10m);

        var result = await EntryHandler(Viewer()).Handle(new GetApprovalLimitEntry(limit.Id.Value), default);

        result.Value.UserDisplayName.Should().Be("w.zwei");
        result.Value.DepartmentId.Should().BeNull();
        result.Value.DepartmentNumber.Should().BeNull();
        result.Value.DepartmentName.Should().BeNull();
    }

    [Fact]
    public async Task Grenzen_anderer_Firmen_und_geloeschte_werden_nicht_gefunden()
    {
        var foreign = Seed(_foreign, _moving, 99m, company: _otherCompany);
        var deleted = Seed(_second, _moving, 77m);
        deleted.MarkDeleted(InMemoryApprovalLimitRepository.RemovedAt, "test");

        var foreignResult = await EntryHandler(Viewer()).Handle(new GetApprovalLimitEntry(foreign.Id.Value), default);
        var deletedResult = await EntryHandler(Viewer()).Handle(new GetApprovalLimitEntry(deleted.Id.Value), default);

        foreignResult.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        deletedResult.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Die_Auswahl_der_Benutzer_zeigt_nur_zugeordnete_nicht_geloeschte_und_kennzeichnet_den_Aufrufer()
    {
        AddUser("g.geloescht", isDeleted: true);
        AddUser("s.gesperrt", isLocked: true);

        var result = await UsersHandler(Viewer()).Handle(new ListApprovalLimitUsers(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(user => user.UserName).Should().Equal("a.admin", "s.gesperrt", "v.kauf", "w.zwei");
        result.Value.Single(user => user.UserName == "a.admin").IsOwn.Should().BeTrue();
        result.Value.Single(user => user.UserName == "s.gesperrt").IsLocked.Should().BeTrue();
        result.Value.Single(user => user.UserName == "v.kauf").DisplayName.Should().Be("Vera Kauf");
    }

    [Fact]
    public async Task Die_Module_sind_eine_feste_Liste_mit_den_Nummern_des_Altsystems()
    {
        var result = await new ListApprovalModulesHandler(Viewer()).Handle(new ListApprovalModules(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Equal(new ApprovalModuleDto(78, "Offerte"));
    }

    // ---- Anlegen ----------------------------------------------------------

    [Fact]
    public async Task Create_legt_eine_Grenze_in_der_eigenen_Firma_an()
    {
        var result = await CreateHandler(Administrator()).Handle(CreateCommand(_second, _storage, 2500.50m, " Lager "), default);

        result.IsSuccess.Should().BeTrue();
        var limit = _repository.Limits.Single(entry => entry.Id.Value == result.Value);
        limit.Module.Should().Be(ApprovalModule.Quotation);
        limit.UserId.Should().Be(_second.Id);
        limit.DepartmentId.Should().Be(_storage.Id);
        limit.Amount.Should().Be(2500.50m);
        limit.Description.Should().Be("Lager");
        limit.TenantId.Should().Be(_company.Value);
        limit.LegacyId.Should().BeNull();
    }

    [Fact]
    public async Task Create_ohne_Bereich_legt_eine_Grenze_fuer_Belege_ohne_Bereich_an()
    {
        var result = await CreateHandler(Administrator()).Handle(CreateCommand(_second, null), default);

        result.IsSuccess.Should().BeTrue();
        _repository.Limits.Single(entry => entry.Id.Value == result.Value).DepartmentId.Should().BeNull();
    }

    [Fact]
    public async Task Create_braucht_das_Aenderungsrecht()
    {
        var withoutEdit = Caller(ApprovalLimitPermissions.View, ApprovalLimitPermissions.Delete, SystemAdminPermissions.Administrator);

        var result = await CreateHandler(withoutEdit).Handle(CreateCommand(_second, _moving), default);

        ShouldBeMissingPermission(result, ApprovalLimitPermissions.Edit);
        _repository.Limits.Should().ContainSingle();
    }

    [Fact]
    public async Task Schreiben_braucht_zusaetzlich_das_Kennzeichen_Administrator()
    {
        var create = await CreateHandler(Editor()).Handle(CreateCommand(_second, _moving), default);
        var update = await UpdateHandler(Editor())
            .Handle(new UpdateApprovalLimit(_sellerMoving.Id.Value, _sellerMoving.Version, 1m, null), default);
        var delete = await DeleteHandler(Editor())
            .Handle(new DeleteApprovalLimit(_sellerMoving.Id.Value, _sellerMoving.Version), default);

        foreach (var result in new FluentResults.IResultBase[] { create, update, delete })
        {
            ShouldBeMissingPermission(result, SystemAdminPermissions.Administrator);
            ShouldBeForbidden(result, ApprovalLimitRules.AdministratorRequiredMessage);
        }

        _repository.Limits.Should().ContainSingle();
        _sellerMoving.Amount.Should().Be(50000m);
        _sellerMoving.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Das_Kennzeichen_Administrator_ersetzt_das_Recht_der_Maske_nicht()
    {
        var onlyAdministrator = Caller(SystemAdminPermissions.Administrator);

        var create = await CreateHandler(onlyAdministrator).Handle(CreateCommand(_second, _moving), default);
        var delete = await DeleteHandler(onlyAdministrator)
            .Handle(new DeleteApprovalLimit(_sellerMoving.Id.Value, _sellerMoving.Version), default);

        ShouldBeMissingPermission(create, ApprovalLimitPermissions.Edit);
        ShouldBeMissingPermission(delete, ApprovalLimitPermissions.Delete);
    }

    [Fact]
    public async Task Niemand_legt_seine_eigene_Grenze_an()
    {
        var result = await CreateHandler(Administrator()).Handle(CreateCommand(_self, _moving, 1_000_000m), default);

        ShouldBeForbidden(result, ApprovalLimitRules.OwnLimitMessage);
        _repository.Limits.Should().ContainSingle();
    }

    [Fact]
    public async Task Create_lehnt_ein_unbekanntes_Modul_ab()
    {
        var result = await CreateHandler(Administrator()).Handle(CreateCommand(_second, _moving, module: 57), default);

        ShouldBeInvalid(result, nameof(CreateApprovalLimit.Module), ApprovalLimitRules.ModuleUnknownMessage);
    }

    [Fact]
    public async Task Create_lehnt_Benutzer_ab_die_der_Firma_nicht_zugeordnet_geloescht_oder_unbekannt_sind()
    {
        var deleted = AddUser("g.geloescht", isDeleted: true);
        var unknown = new ApprovalLimitUserRow(UserId.New(), "u.unbekannt", string.Empty, string.Empty, false, false, true);

        var foreign = await CreateHandler(Administrator()).Handle(CreateCommand(_foreign, _moving), default);
        var gone = await CreateHandler(Administrator()).Handle(CreateCommand(deleted, _moving), default);
        var missing = await CreateHandler(Administrator()).Handle(CreateCommand(unknown, _moving), default);
        var empty = await CreateHandler(Administrator())
            .Handle(new CreateApprovalLimit(Quotation, Guid.Empty, _moving.Id.Value, 1m, null), default);

        ShouldBeInvalid(foreign, nameof(CreateApprovalLimit.UserId), ApprovalLimitRules.UserNotAvailableMessage);
        ShouldBeInvalid(gone, nameof(CreateApprovalLimit.UserId));
        ShouldBeInvalid(missing, nameof(CreateApprovalLimit.UserId));
        ShouldBeInvalid(empty, nameof(CreateApprovalLimit.UserId));
        _repository.Limits.Should().ContainSingle();
    }

    [Fact]
    public async Task Create_erlaubt_einen_gesperrten_Benutzer()
    {
        var locked = AddUser("s.gesperrt", isLocked: true);

        var result = await CreateHandler(Administrator()).Handle(CreateCommand(locked, _moving), default);

        result.IsSuccess.Should().BeTrue("ein gesperrter Benutzer darf vorbereitet werden; anmelden kann er sich ohnehin nicht");
    }

    [Fact]
    public async Task Create_lehnt_einen_unbekannten_geloeschten_oder_leeren_Bereich_ab()
    {
        var deleted = AddDepartment(3, "Alt", isDeleted: true);
        var unknown = new ApprovalLimitDepartmentRow(DepartmentId.New(), 9, "Fremd", false);

        var gone = await CreateHandler(Administrator()).Handle(CreateCommand(_second, deleted), default);
        var missing = await CreateHandler(Administrator()).Handle(CreateCommand(_second, unknown), default);
        var empty = await CreateHandler(Administrator())
            .Handle(new CreateApprovalLimit(Quotation, _second.Id.Value, Guid.Empty, 1m, null), default);

        ShouldBeInvalid(gone, nameof(CreateApprovalLimit.DepartmentId), ApprovalLimitRules.DepartmentNotFoundMessage);
        ShouldBeInvalid(missing, nameof(CreateApprovalLimit.DepartmentId));
        ShouldBeInvalid(empty, nameof(CreateApprovalLimit.DepartmentId));
        _repository.Limits.Should().ContainSingle();
    }

    [Theory]
    [InlineData("-1", ApprovalLimit.AmountNegativeMessage)]
    [InlineData("1.005", ApprovalLimit.AmountDecimalsMessage)]
    [InlineData("10000000000000000", ApprovalLimit.AmountTooLargeMessage)]
    public async Task Create_lehnt_unzulaessige_Betraege_ab(string amount, string message)
    {
        var value = decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture);

        var result = await CreateHandler(Administrator()).Handle(CreateCommand(_second, _moving, value), default);

        ShouldBeInvalid(result, nameof(CreateApprovalLimit.Amount), message);
        _repository.Limits.Should().ContainSingle();
    }

    [Fact]
    public async Task Create_meldet_eine_zu_lange_Beschreibung_als_Regelverletzung()
    {
        var command = CreateCommand(_second, _moving, description: new string('x', ApprovalLimit.DescriptionMaxLength + 1));

        var result = await CreateHandler(Administrator()).Handle(command, default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>();
        _repository.Limits.Should().ContainSingle();
    }

    [Fact]
    public async Task Je_Modul_Benutzer_und_Bereich_gibt_es_nur_eine_Grenze()
    {
        Seed(_second, null, 10m);

        var sameDepartment = await CreateHandler(Administrator()).Handle(CreateCommand(_seller, _moving), default);
        var sameWithoutDepartment = await CreateHandler(Administrator()).Handle(CreateCommand(_second, null), default);

        sameDepartment.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
        sameWithoutDepartment.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Message.Should().Be(ApprovalLimitRules.AlreadyExistsMessage);
        _repository.Limits.Should().HaveCount(2);
    }

    [Fact]
    public async Task Ein_anderer_Bereich_ein_anderer_Benutzer_und_ohne_Bereich_sind_eigene_Grenzen()
    {
        var otherDepartment = await CreateHandler(Administrator()).Handle(CreateCommand(_seller, _storage), default);
        var withoutDepartment = await CreateHandler(Administrator()).Handle(CreateCommand(_seller, null), default);
        var otherUser = await CreateHandler(Administrator()).Handle(CreateCommand(_second, _moving), default);

        otherDepartment.IsSuccess.Should().BeTrue();
        withoutDepartment.IsSuccess.Should().BeTrue();
        otherUser.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Nach_dem_Loeschen_laesst_sich_dieselbe_Grenze_wieder_anlegen_und_eine_fremde_Firma_stoert_nicht()
    {
        _sellerMoving.MarkDeleted(InMemoryApprovalLimitRepository.RemovedAt, "test");
        Seed(_second, _storage, 5m, company: _otherCompany);

        var again = await CreateHandler(Administrator()).Handle(CreateCommand(_seller, _moving), default);
        var besideForeign = await CreateHandler(Administrator()).Handle(CreateCommand(_second, _storage), default);

        again.IsSuccess.Should().BeTrue();
        besideForeign.IsSuccess.Should().BeTrue();
    }

    // ---- Ändern -----------------------------------------------------------

    [Fact]
    public async Task Update_aendert_Betrag_und_Beschreibung()
    {
        var command = new UpdateApprovalLimit(_sellerMoving.Id.Value, _sellerMoving.Version, 75000m, "erhöht");

        var result = await UpdateHandler(Administrator()).Handle(command, default);

        result.IsSuccess.Should().BeTrue();
        _sellerMoving.Amount.Should().Be(75000m);
        _sellerMoving.Description.Should().Be("erhöht");
        _sellerMoving.UserId.Should().Be(_seller.Id);
        _sellerMoving.DepartmentId.Should().Be(_moving.Id);
        _repository.Updated.Should().ContainSingle().Which.Should().BeSameAs(_sellerMoving);
    }

    [Fact]
    public async Task Update_braucht_das_Aenderungsrecht()
    {
        var withoutEdit = Caller(ApprovalLimitPermissions.View, ApprovalLimitPermissions.Delete, SystemAdminPermissions.Administrator);

        var result = await UpdateHandler(withoutEdit)
            .Handle(new UpdateApprovalLimit(_sellerMoving.Id.Value, _sellerMoving.Version, 1m, null), default);

        ShouldBeMissingPermission(result, ApprovalLimitPermissions.Edit);
        _sellerMoving.Amount.Should().Be(50000m);
    }

    [Fact]
    public async Task Niemand_aendert_seine_eigene_Grenze()
    {
        var own = Seed(_self, _moving, 10m);

        var result = await UpdateHandler(Administrator())
            .Handle(new UpdateApprovalLimit(own.Id.Value, own.Version, 1_000_000m, null), default);

        ShouldBeForbidden(result, ApprovalLimitRules.OwnLimitMessage);
        own.Amount.Should().Be(10m);
        _repository.Updated.Should().BeEmpty();
    }

    [Fact]
    public async Task Update_meldet_einen_Konflikt_bei_veralteter_Versionsmarke()
    {
        var result = await UpdateHandler(Administrator())
            .Handle(new UpdateApprovalLimit(_sellerMoving.Id.Value, _sellerMoving.Version + 1, 1m, null), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        _sellerMoving.Amount.Should().Be(50000m);
        _repository.Updated.Should().BeEmpty();
    }

    [Fact]
    public async Task Update_lehnt_unzulaessige_Betraege_ab_und_laesst_die_Grenze_unveraendert()
    {
        var negative = await UpdateHandler(Administrator())
            .Handle(new UpdateApprovalLimit(_sellerMoving.Id.Value, _sellerMoving.Version, -0.01m, "neu"), default);
        var decimals = await UpdateHandler(Administrator())
            .Handle(new UpdateApprovalLimit(_sellerMoving.Id.Value, _sellerMoving.Version, 1.001m, "neu"), default);

        ShouldBeInvalid(negative, nameof(UpdateApprovalLimit.Amount), ApprovalLimit.AmountNegativeMessage);
        ShouldBeInvalid(decimals, nameof(UpdateApprovalLimit.Amount), ApprovalLimit.AmountDecimalsMessage);
        _sellerMoving.Amount.Should().Be(50000m);
        _sellerMoving.Description.Should().Be("Verkauf Umzug");
        _repository.Updated.Should().BeEmpty();
    }

    [Fact]
    public async Task Update_einer_unbekannten_fremden_oder_geloeschten_Grenze_meldet_nicht_gefunden()
    {
        var foreign = Seed(_foreign, _moving, 99m, company: _otherCompany);
        var deleted = Seed(_second, _moving, 77m);
        deleted.MarkDeleted(InMemoryApprovalLimitRepository.RemovedAt, "test");

        var unknownResult = await UpdateHandler(Administrator()).Handle(new UpdateApprovalLimit(Guid.NewGuid(), 0, 1m, null), default);
        var foreignResult = await UpdateHandler(Administrator()).Handle(new UpdateApprovalLimit(foreign.Id.Value, foreign.Version, 1m, null), default);
        var deletedResult = await UpdateHandler(Administrator()).Handle(new UpdateApprovalLimit(deleted.Id.Value, deleted.Version, 1m, null), default);

        unknownResult.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        foreignResult.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        deletedResult.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        foreign.Amount.Should().Be(99m);
    }

    [Fact]
    public async Task Die_Grenze_eines_geloeschten_Benutzers_laesst_sich_noch_aendern_und_loeschen()
    {
        var gone = AddUser("g.geloescht", isDeleted: true, isMember: false);
        var first = Seed(gone, _moving, 10m);
        var second = Seed(gone, _storage, 10m);

        var update = await UpdateHandler(Administrator()).Handle(new UpdateApprovalLimit(first.Id.Value, first.Version, 0m, null), default);
        var delete = await DeleteHandler(Administrator()).Handle(new DeleteApprovalLimit(second.Id.Value, second.Version), default);

        update.IsSuccess.Should().BeTrue();
        delete.IsSuccess.Should().BeTrue();
        first.Amount.Should().Be(0m);
        second.IsDeleted.Should().BeTrue();
    }

    // ---- Löschen ----------------------------------------------------------

    [Fact]
    public async Task Delete_loescht_logisch()
    {
        var result = await DeleteHandler(Administrator())
            .Handle(new DeleteApprovalLimit(_sellerMoving.Id.Value, _sellerMoving.Version), default);

        result.IsSuccess.Should().BeTrue();
        _sellerMoving.IsDeleted.Should().BeTrue();
        _repository.Removed.Should().ContainSingle().Which.Should().BeSameAs(_sellerMoving);
        _repository.Limits.Should().ContainSingle("die Zeile bleibt als Historie erhalten");
    }

    [Fact]
    public async Task Delete_braucht_das_Loeschrecht()
    {
        var withoutDelete = Caller(ApprovalLimitPermissions.View, ApprovalLimitPermissions.Edit, SystemAdminPermissions.Administrator);

        var result = await DeleteHandler(withoutDelete)
            .Handle(new DeleteApprovalLimit(_sellerMoving.Id.Value, _sellerMoving.Version), default);

        ShouldBeMissingPermission(result, ApprovalLimitPermissions.Delete);
        _sellerMoving.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Niemand_loescht_seine_eigene_Grenze()
    {
        var own = Seed(_self, _moving, 10m);

        var result = await DeleteHandler(Administrator()).Handle(new DeleteApprovalLimit(own.Id.Value, own.Version), default);

        ShouldBeForbidden(result, ApprovalLimitRules.OwnLimitMessage);
        own.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Delete_meldet_einen_Konflikt_bei_veralteter_Versionsmarke_und_nicht_gefunden_bei_unbekannter_Id()
    {
        var stale = await DeleteHandler(Administrator())
            .Handle(new DeleteApprovalLimit(_sellerMoving.Id.Value, _sellerMoving.Version + 1), default);
        var unknown = await DeleteHandler(Administrator()).Handle(new DeleteApprovalLimit(Guid.NewGuid(), 0), default);

        stale.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _sellerMoving.IsDeleted.Should().BeFalse();
    }

    // ---- Wirksame Grenze (Abfrage für andere Module) ------------------------

    [Fact]
    public async Task Die_Grenze_gilt_fuer_genau_Modul_Benutzer_und_Bereich()
    {
        var result = await LookupHandler(SignedIn(_seller)).Handle(Lookup(_seller, _moving), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Amount.Should().Be(50000m);
        result.Value.HasLimit.Should().BeTrue();
    }

    [Fact]
    public async Task Ohne_Zeile_gibt_es_keine_Grenze_und_nichts_darf_freigegeben_werden()
    {
        var result = await LookupHandler(SignedIn(_second)).Handle(Lookup(_second, _moving), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Amount.Should().BeNull();
        result.Value.HasLimit.Should().BeFalse();
        result.Value.Allows(0m).Should().BeFalse("ohne Grenze ist auch ein Betrag von 0 nicht freigegeben");
    }

    [Fact]
    public async Task Die_Grenze_eines_anderen_Bereichs_gilt_nicht()
    {
        var result = await LookupHandler(SignedIn(_seller)).Handle(Lookup(_seller, _storage), default);

        result.Value.Amount.Should().BeNull();
    }

    [Fact]
    public async Task Eine_Grenze_ohne_Bereich_gilt_nur_fuer_Belege_ohne_Bereich()
    {
        Seed(_second, null, 3000m);

        var withoutDepartment = await LookupHandler(SignedIn(_second)).Handle(Lookup(_second, null), default);
        var withDepartment = await LookupHandler(SignedIn(_second)).Handle(Lookup(_second, _moving), default);

        withoutDepartment.Value.Amount.Should().Be(3000m);
        withDepartment.Value.Amount.Should().BeNull("«ohne Bereich» heisst nicht «alle Bereiche»");
    }

    [Fact]
    public async Task Ein_Beleg_ohne_Bereich_findet_keine_Grenze_eines_Bereichs()
    {
        var result = await LookupHandler(SignedIn(_seller)).Handle(Lookup(_seller, null), default);

        result.Value.Amount.Should().BeNull();
    }

    [Fact]
    public async Task Geloeschte_Grenzen_und_Grenzen_anderer_Firmen_oder_Benutzer_gelten_nicht()
    {
        Seed(_second, _moving, 77m).MarkDeleted(InMemoryApprovalLimitRepository.RemovedAt, "test");
        Seed(_second, _moving, 99m, company: _otherCompany);

        var result = await LookupHandler(SignedIn(_second)).Handle(Lookup(_second, _moving), default);

        result.Value.Amount.Should().BeNull();
    }

    [Fact]
    public async Task Ein_unbekanntes_Modul_oder_ein_leerer_Bereich_hat_keine_Grenze()
    {
        var unknownModule = await LookupHandler(SignedIn(_seller))
            .Handle(new GetApprovalLimit(_seller.Id, (ApprovalModule)57, _moving.Id), default);
        var emptyDepartment = await LookupHandler(SignedIn(_seller))
            .Handle(new GetApprovalLimit(_seller.Id, ApprovalModule.Quotation, DepartmentId.Empty), default);

        unknownModule.IsSuccess.Should().BeTrue();
        unknownModule.Value.Amount.Should().BeNull();
        emptyDepartment.IsSuccess.Should().BeTrue();
        emptyDepartment.Value.Amount.Should().BeNull();
    }

    [Theory]
    [InlineData("49999.99", true)]
    [InlineData("50000", true)]
    [InlineData("50000.01", false)]
    public async Task Freigegeben_wird_bis_und_mit_dem_Betrag_der_Grenze(string documentAmount, bool expected)
    {
        var value = decimal.Parse(documentAmount, System.Globalization.CultureInfo.InvariantCulture);

        var result = await LookupHandler(SignedIn(_seller)).Handle(Lookup(_seller, _moving), default);

        result.Value.Allows(value).Should().Be(expected);
    }

    [Fact]
    public async Task Eine_Grenze_von_0_ist_eine_Grenze()
    {
        Seed(_second, _moving, 0m);

        var result = await LookupHandler(SignedIn(_second)).Handle(Lookup(_second, _moving), default);

        result.Value.HasLimit.Should().BeTrue();
        result.Value.Allows(0m).Should().BeTrue();
        result.Value.Allows(0.01m).Should().BeFalse();
    }

    [Fact]
    public async Task Die_eigene_Grenze_liest_jeder_angemeldete_Benutzer_die_fremde_nur_mit_Leserecht()
    {
        var own = await LookupHandler(SignedIn(_seller)).Handle(Lookup(_seller, _moving), default);
        var foreignWithoutView = await LookupHandler(SignedIn(_second)).Handle(Lookup(_seller, _moving), default);
        var foreignWithView = await LookupHandler(Viewer()).Handle(Lookup(_seller, _moving), default);

        own.IsSuccess.Should().BeTrue();
        ShouldBeMissingPermission(foreignWithoutView, ApprovalLimitPermissions.View);
        foreignWithView.IsSuccess.Should().BeTrue();
        foreignWithView.Value.Amount.Should().Be(50000m);
    }

    [Fact]
    public async Task Ohne_Anmeldung_oder_ohne_Benutzer_wird_die_Abfrage_abgelehnt()
    {
        var anonymous = new ApprovalLimitTestUser(_company, null, ApprovalLimitPermissions.View);

        var notSignedIn = await LookupHandler(anonymous).Handle(Lookup(_seller, _moving), default);
        var withoutUser = await LookupHandler(Viewer())
            .Handle(new GetApprovalLimit(UserId.Empty, ApprovalModule.Quotation, _moving.Id), default);

        notSignedIn.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        withoutUser.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    // ---- Validatoren ------------------------------------------------------

    [Fact]
    public void Der_Validator_des_Anlegens_meldet_Modul_Benutzer_Bereich_Betrag_und_Beschreibung()
    {
        var validator = new CreateApprovalLimitValidator();
        var invalid = new CreateApprovalLimit(57, Guid.Empty, Guid.Empty, -1m, new string('x', ApprovalLimit.DescriptionMaxLength + 1));
        var valid = new CreateApprovalLimit(Quotation, _second.Id.Value, null, 0m, null);

        var failures = validator.Validate(invalid).Errors;

        failures.Select(failure => failure.PropertyName).Should().BeEquivalentTo(
            nameof(CreateApprovalLimit.Module),
            nameof(CreateApprovalLimit.UserId),
            nameof(CreateApprovalLimit.DepartmentId),
            nameof(CreateApprovalLimit.Amount),
            nameof(CreateApprovalLimit.Description));
        failures.Single(failure => failure.PropertyName == nameof(CreateApprovalLimit.Amount)).ErrorMessage
            .Should().Be(ApprovalLimit.AmountNegativeMessage);
        validator.Validate(valid).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Der_Validator_des_Aenderns_meldet_Id_Betrag_und_Beschreibung()
    {
        var validator = new UpdateApprovalLimitValidator();
        var invalid = new UpdateApprovalLimit(Guid.Empty, 0, 1.234m, new string('x', ApprovalLimit.DescriptionMaxLength + 1));

        var failures = validator.Validate(invalid).Errors;

        failures.Select(failure => failure.PropertyName).Should().BeEquivalentTo(
            nameof(UpdateApprovalLimit.Id),
            nameof(UpdateApprovalLimit.Amount),
            nameof(UpdateApprovalLimit.Description));
        validator.Validate(new UpdateApprovalLimit(Guid.NewGuid(), 0, 10.25m, "ok")).IsValid.Should().BeTrue();
    }
}
