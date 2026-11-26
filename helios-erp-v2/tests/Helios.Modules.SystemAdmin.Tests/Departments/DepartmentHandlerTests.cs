using FluentAssertions;
using Helios.Modules.SystemAdmin.Application.Departments;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Tests.Application;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.SystemAdmin.Tests.Departments;

public sealed class DepartmentHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    private readonly TenantId _company = TenantId.New();
    private readonly FixedClock _clock = new(Now);
    private readonly InMemoryDepartmentRepository _repository;

    public DepartmentHandlerTests()
    {
        _repository = new InMemoryDepartmentRepository(_company, _clock);
    }

    private StubCurrentUser UserWith(params string[] permissions) => new(_company, permissions);

    private StubCurrentUser Editor() => UserWith(DepartmentPermissions.View, DepartmentPermissions.Edit, DepartmentPermissions.Delete);

    private StubCurrentUser ViewAndEdit() => UserWith(DepartmentPermissions.View, DepartmentPermissions.Edit);

    private StubCurrentUser ViewOnly() => UserWith(DepartmentPermissions.View);

    /// <summary>Angemeldet, aber ohne ein Recht auf die Maske «Bereich».</summary>
    private StubCurrentUser SignedInOnly() => UserWith();

    private static DepartmentInput Input(
        int number = 3,
        string? abbreviation = "ZH",
        string? name = "Umzug Zürich",
        string? email = null,
        IReadOnlyList<DepartmentTextsInput>? texts = null,
        IReadOnlyList<DepartmentBranchInput>? branches = null,
        IReadOnlyList<DepartmentLocationInput>? locations = null) =>
        new(
            number,
            abbreviation,
            name,
            IsSchedulingDepartment: false,
            email,
            PriceListLegacyId: null,
            DocumentPath: null,
            TemplatePath: null,
            SavePath: @"\\server\ablage",
            FirstPageTray: null,
            OtherPagesTray: null,
            HighValueQuotationText: null,
            texts,
            branches,
            locations);

    /// <summary>Bereich 3 «Umzug Zürich» mit den Sparten 1 «Inland» und 2 «Ausland» und dem Standort 1 «Depot Nord».</summary>
    private (Department Department, DepartmentBranch Inland, DepartmentBranch Abroad, DepartmentLocation Depot) SeedZurich()
    {
        var department = _repository.Seed(3, "ZH", "Umzug Zürich", legacyId: 30);
        var inland = department.AddBranch(DepartmentBranchId.New(), 1, "Inland", null, legacyId: 301);
        var abroad = department.AddBranch(DepartmentBranchId.New(), 2, "Ausland", null, legacyId: 302);
        var depot = department.AddLocation(DepartmentLocationId.New(), 1, "DN", "Depot Nord", null, legacyId: 311);
        return (department, inland, abroad, depot);
    }

    // ---- Abfragen der Maske ----------------------------------------------

    [Fact]
    public async Task List_sortiert_nach_Nummer_und_Name_und_laesst_Geloeschtes_und_fremde_Firmen_weg()
    {
        var (zurich, _, abroad, _) = SeedZurich();
        zurich.RemoveBranch(abroad.Id, Now, "test");
        _repository.Seed(1, "BE", "Umzug Bern");
        _repository.Seed(3, "AG", "Lager Aarau");
        _repository.Seed(2, "XX", "Gelöscht").MarkDeleted(Now, "test");
        _repository.Seed(0, "FR", "Fremd", inCompany: TenantId.New());
        var handler = new ListDepartmentsHandler(_repository, ViewOnly());

        var result = await handler.Handle(new ListDepartments(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(department => department.Name).Should().Equal("Umzug Bern", "Lager Aarau", "Umzug Zürich");
        var listed = result.Value[2];
        listed.Id.Should().Be(zurich.Id.Value);
        listed.LegacyId.Should().Be(30);
        listed.SavePath.Should().BeEmpty();
        listed.Branches.Select(branch => branch.Name).Should().Equal("Inland");
        listed.Locations.Select(location => location.Abbreviation).Should().Equal("DN");
        listed.Texts.Select(texts => texts.Language).Should().Equal("de", "fr", "it", "en");
    }

    [Fact]
    public async Task List_verlangt_das_Leserecht()
    {
        var handler = new ListDepartmentsHandler(_repository, SignedInOnly());

        var result = await handler.Handle(new ListDepartments(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    // ---- Abfragen für andere Masken ---------------------------------------

    [Fact]
    public async Task Get_braucht_nur_eine_Anmeldung_und_liefert_Texte_Sparten_und_Standorte()
    {
        var (zurich, inland, _, depot) = SeedZurich();
        zurich.Change(
            new DepartmentSettings(3, "ZH", "Umzug Zürich", SavePath: @"\\server\zh"),
            new Dictionary<LanguageCode, DepartmentTexts>
            {
                [LanguageCode.De] = DepartmentTexts.Empty with { City = "Zürich" },
                [LanguageCode.Fr] = DepartmentTexts.Empty with { City = "Zurich" },
            });
        var handler = new GetDepartmentHandler(_repository, SignedInOnly());

        var found = await handler.Handle(new GetDepartment(zurich.Id.Value), default);
        var missing = await handler.Handle(new GetDepartment(Guid.NewGuid()), default);

        found.IsSuccess.Should().BeTrue();
        found.Value.SavePath.Should().Be(@"\\server\zh");
        found.Value.Version.Should().Be(zurich.Version);
        found.Value.Texts.Single(texts => texts.Language == "de").City.Should().Be("Zürich");
        found.Value.Texts.Single(texts => texts.Language == "fr").City.Should().Be("Zurich");
        found.Value.Texts.Single(texts => texts.Language == "it").City.Should().BeEmpty("die Maske zeigt je Sprache nur den eigenen Text");
        found.Value.Branches.Should().HaveCount(2);
        found.Value.Branches[0].Id.Should().Be(inland.Id.Value);
        found.Value.Branches[0].LegacyId.Should().Be(301);
        found.Value.Locations.Should().ContainSingle().Which.Id.Should().Be(depot.Id.Value);
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Get_findet_Bereiche_anderer_Firmen_und_geloeschte_Bereiche_nicht()
    {
        var foreign = _repository.Seed(1, "FR", "Fremd", inCompany: TenantId.New());
        var deleted = _repository.Seed(2, "XX", "Gelöscht");
        deleted.MarkDeleted(Now, "test");
        var handler = new GetDepartmentHandler(_repository, Editor());

        var foreignResult = await handler.Handle(new GetDepartment(foreign.Id.Value), default);
        var deletedResult = await handler.Handle(new GetDepartment(deleted.Id.Value), default);

        foreignResult.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        deletedResult.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Options_brauchen_nur_eine_Anmeldung_und_liefern_Id_alte_Id_Nummer_Abkuerzung_und_Name()
    {
        var (zurich, _, abroad, _) = SeedZurich();
        zurich.RemoveBranch(abroad.Id, Now, "test");
        _repository.Seed(1, "BE", "Umzug Bern");
        _repository.Seed(2, "XX", "Gelöscht").MarkDeleted(Now, "test");
        var handler = new ListDepartmentOptionsHandler(_repository, SignedInOnly());

        var result = await handler.Handle(new ListDepartmentOptions(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(option => option.Name).Should().Equal("Umzug Bern", "Umzug Zürich");
        var option = result.Value[1];
        option.Id.Should().Be(zurich.Id.Value);
        option.LegacyId.Should().Be(30);
        option.Number.Should().Be(3);
        option.Abbreviation.Should().Be("ZH");
        option.IsDeleted.Should().BeFalse();
        option.Branches.Select(branch => branch.Name).Should().Equal("Inland");
        option.Locations.Select(location => location.Name).Should().Equal("Depot Nord");
    }

    [Fact]
    public async Task Options_liefern_auf_Wunsch_auch_Geloeschtes_und_nur_Dispositionsbereiche()
    {
        var (zurich, _, abroad, _) = SeedZurich();
        zurich.RemoveBranch(abroad.Id, Now, "test");
        zurich.Change(new DepartmentSettings(3, "ZH", "Umzug Zürich", IsSchedulingDepartment: true), null);
        _repository.Seed(1, "BE", "Umzug Bern");
        _repository.Seed(2, "XX", "Gelöscht").MarkDeleted(Now, "test");
        var handler = new ListDepartmentOptionsHandler(_repository, SignedInOnly());

        var withDeleted = await handler.Handle(new ListDepartmentOptions(IncludeDeleted: true), default);
        var schedulingOnly = await handler.Handle(new ListDepartmentOptions(SchedulingOnly: true), default);

        withDeleted.Value.Select(option => option.Name).Should().Equal("Umzug Bern", "Gelöscht", "Umzug Zürich");
        withDeleted.Value[1].IsDeleted.Should().BeTrue();
        withDeleted.Value[2].Branches.Should().HaveCount(2);
        withDeleted.Value[2].Branches.Single(branch => branch.Name == "Ausland").IsDeleted.Should().BeTrue();
        schedulingOnly.Value.Select(option => option.Name).Should().Equal("Umzug Zürich");
    }

    // ---- Anlegen -----------------------------------------------------------

    [Fact]
    public async Task Create_legt_Bereich_mit_Texten_Sparten_und_Standorten_in_der_Firma_an()
    {
        var handler = new CreateDepartmentHandler(_repository, ViewAndEdit(), _clock);
        var input = Input(
            texts: [new DepartmentTextsInput("de", "Kopf", "AGB", "Fuss", "Name", "Zürich", null), new DepartmentTextsInput("FR", null, null, null, null, "Zurich", null)],
            branches: [new DepartmentBranchInput(null, 1, "Inland", "Notiz")],
            locations: [new DepartmentLocationInput(null, 1, "DN", "Depot Nord", null)]);

        var result = await handler.Handle(new CreateDepartment(input), default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.Rows.Should().ContainSingle().Which;
        created.Id.Value.Should().Be(result.Value);
        created.TenantId.Should().Be(_company.Value);
        created.Number.Should().Be(3);
        created.Abbreviation.Should().Be("ZH");
        created.SavePath.Should().Be(@"\\server\ablage");
        created.LegacyId.Should().BeNull();
        created.DocumentHeader.Should().Be("Kopf");
        created.OwnTextsIn(LanguageCode.Fr).City.Should().Be("Zurich");
        created.ActiveBranches.Should().ContainSingle().Which.Notes.Should().Be("Notiz");
        created.ActiveLocations.Should().ContainSingle().Which.Abbreviation.Should().Be("DN");
    }

    [Fact]
    public async Task Create_verlangt_das_Aenderungsrecht()
    {
        var handler = new CreateDepartmentHandler(_repository, ViewOnly(), _clock);

        var result = await handler.Handle(new CreateDepartment(Input()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.Rows.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_lehnt_eine_Sparte_mit_Id_ab_weil_ein_neuer_Bereich_keine_Zeilen_hat()
    {
        var handler = new CreateDepartmentHandler(_repository, Editor(), _clock);
        var input = Input(branches: [new DepartmentBranchInput(Guid.NewGuid(), 1, "Inland", null)]);

        var result = await handler.Handle(new CreateDepartment(input), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _repository.Rows.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_erlaubt_zwei_Bereiche_mit_derselben_Nummer_und_Abkuerzung()
    {
        _repository.Seed(3, "ZH", "Umzug Zürich");
        var handler = new CreateDepartmentHandler(_repository, Editor(), _clock);

        var result = await handler.Handle(new CreateDepartment(Input(name: "Lager Zürich")), default);

        result.IsSuccess.Should().BeTrue("Bereiche mit gleicher Nummer teilen sich wie im Altsystem einen Nummernkreis");
        _repository.Rows.Should().HaveCount(2);
    }

    // ---- Ändern ------------------------------------------------------------

    [Fact]
    public async Task Update_aendert_Bereich_Sparten_und_Standorte_in_einem_Zug()
    {
        var (zurich, inland, abroad, depot) = SeedZurich();
        var handler = new UpdateDepartmentHandler(_repository, Editor(), _clock);
        var input = Input(
            number: 4,
            abbreviation: "ZRH",
            name: "Umzug Zürich Nord",
            branches:
            [
                new DepartmentBranchInput(inland.Id.Value, 11, "Inland neu", "geändert"),
                new DepartmentBranchInput(null, 5, "Lagerung", null),
            ],
            locations: []);

        var result = await handler.Handle(new UpdateDepartment(zurich.Id.Value, zurich.Version, input), default);

        result.IsSuccess.Should().BeTrue();
        _repository.Updates.Should().Be(1);
        zurich.Number.Should().Be(4);
        zurich.Abbreviation.Should().Be("ZRH");
        zurich.Name.Should().Be("Umzug Zürich Nord");
        inland.Number.Should().Be(11);
        inland.Name.Should().Be("Inland neu");
        inland.LegacyId.Should().Be(301, "die alte Id bleibt an der Sparte");
        abroad.IsDeleted.Should().BeTrue("eine nicht mehr genannte Sparte wird gelöscht");
        abroad.DeletedAt.Should().Be(Now);
        abroad.DeletedBy.Should().Be("a.admin");
        zurich.ActiveBranches.Select(branch => branch.Name).Should().BeEquivalentTo("Inland neu", "Lagerung");
        depot.IsDeleted.Should().BeTrue("eine leere Liste löscht alle Standorte");
        zurich.Branches.Should().HaveCount(3, "gelöschte Sparten bleiben als Historie erhalten");
    }

    [Fact]
    public async Task Update_laesst_Sparten_und_Standorte_unberuehrt_wenn_die_Listen_fehlen()
    {
        var (zurich, _, _, _) = SeedZurich();
        var handler = new UpdateDepartmentHandler(_repository, ViewAndEdit(), _clock);

        var result = await handler.Handle(new UpdateDepartment(zurich.Id.Value, zurich.Version, Input(name: "Neu")), default);

        result.IsSuccess.Should().BeTrue();
        zurich.Name.Should().Be("Neu");
        zurich.ActiveBranches.Should().HaveCount(2);
        zurich.ActiveLocations.Should().ContainSingle();
    }

    [Fact]
    public async Task Update_erhoeht_die_Revision_auch_wenn_sich_nur_eine_Sparte_aendert()
    {
        var (zurich, inland, abroad, depot) = SeedZurich();
        var before = zurich.Revision;
        var handler = new UpdateDepartmentHandler(_repository, ViewAndEdit(), _clock);
        var input = Input(
            branches: [new DepartmentBranchInput(inland.Id.Value, 1, "Inland CH", null), new DepartmentBranchInput(abroad.Id.Value, 2, "Ausland", null)],
            locations: [new DepartmentLocationInput(depot.Id.Value, 1, "DN", "Depot Nord", null)]);

        var result = await handler.Handle(new UpdateDepartment(zurich.Id.Value, zurich.Version, input), default);

        result.IsSuccess.Should().BeTrue();
        zurich.Revision.Should().BeGreaterThan(before, "die Zeile des Bereichs muss sich ändern, damit seine Versionsmarke wechselt");
    }

    [Fact]
    public async Task Update_braucht_zum_Weglassen_einer_Sparte_das_Loeschrecht()
    {
        var (zurich, inland, abroad, _) = SeedZurich();
        var handler = new UpdateDepartmentHandler(_repository, ViewAndEdit(), _clock);
        var input = Input(name: "Neu", branches: [new DepartmentBranchInput(inland.Id.Value, 1, "Inland", null)]);

        var result = await handler.Handle(new UpdateDepartment(zurich.Id.Value, zurich.Version, input), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        abroad.IsDeleted.Should().BeFalse();
        zurich.Name.Should().Be("Umzug Zürich", "eine abgelehnte Eingabe ändert nichts");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_lehnt_eine_unbekannte_oder_geloeschte_Sparte_ab()
    {
        var (zurich, inland, abroad, _) = SeedZurich();
        zurich.RemoveBranch(abroad.Id, Now, "test");
        var handler = new UpdateDepartmentHandler(_repository, Editor(), _clock);
        var input = Input(
            name: "Neu",
            branches: [new DepartmentBranchInput(inland.Id.Value, 1, "Inland", null), new DepartmentBranchInput(abroad.Id.Value, 2, "Ausland", null)]);

        var result = await handler.Handle(new UpdateDepartment(zurich.Id.Value, zurich.Version, input), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        zurich.Name.Should().Be("Umzug Zürich");
    }

    [Fact]
    public async Task Update_meldet_einen_Konflikt_bei_veralteter_Versionsmarke()
    {
        var (zurich, _, _, _) = SeedZurich();
        var handler = new UpdateDepartmentHandler(_repository, Editor(), _clock);

        var result = await handler.Handle(new UpdateDepartment(zurich.Id.Value, zurich.Version + 1, Input(name: "Neu")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        zurich.Name.Should().Be("Umzug Zürich");
    }

    [Fact]
    public async Task Update_verlangt_das_Aenderungsrecht_und_findet_fremde_Bereiche_nicht()
    {
        var (zurich, _, _, _) = SeedZurich();
        var foreign = _repository.Seed(1, "FR", "Fremd", inCompany: TenantId.New());

        var forbidden = await new UpdateDepartmentHandler(_repository, ViewOnly(), _clock)
            .Handle(new UpdateDepartment(zurich.Id.Value, zurich.Version, Input()), default);
        var notFound = await new UpdateDepartmentHandler(_repository, Editor(), _clock)
            .Handle(new UpdateDepartment(foreign.Id.Value, foreign.Version, Input()), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        notFound.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        foreign.Name.Should().Be("Fremd");
    }

    // ---- Löschen -----------------------------------------------------------

    [Fact]
    public async Task Delete_markiert_Bereich_Sparten_und_Standorte_als_geloescht()
    {
        var (zurich, inland, _, depot) = SeedZurich();
        var handler = new DeleteDepartmentHandler(_repository, UserWith(DepartmentPermissions.View, DepartmentPermissions.Delete), _clock);

        var result = await handler.Handle(new DeleteDepartment(zurich.Id.Value, zurich.Version), default);

        result.IsSuccess.Should().BeTrue();
        zurich.IsDeleted.Should().BeTrue();
        zurich.DeletedAt.Should().Be(Now);
        zurich.DeletedBy.Should().Be(InMemoryDepartmentRepository.Actor);
        inland.IsDeleted.Should().BeTrue();
        depot.IsDeleted.Should().BeTrue();
        _repository.Rows.Should().ContainSingle("die Zeile bleibt als Historie erhalten");
    }

    [Fact]
    public async Task Delete_verlangt_das_Loeschrecht_und_die_aktuelle_Versionsmarke()
    {
        var (zurich, _, _, _) = SeedZurich();

        var forbidden = await new DeleteDepartmentHandler(_repository, ViewAndEdit(), _clock)
            .Handle(new DeleteDepartment(zurich.Id.Value, zurich.Version), default);
        var conflict = await new DeleteDepartmentHandler(_repository, Editor(), _clock)
            .Handle(new DeleteDepartment(zurich.Id.Value, zurich.Version + 1), default);
        var notFound = await new DeleteDepartmentHandler(_repository, Editor(), _clock)
            .Handle(new DeleteDepartment(Guid.NewGuid(), 0), default);

        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        conflict.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        notFound.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        zurich.IsDeleted.Should().BeFalse();
    }

    // ---- Prüfung der Eingaben ----------------------------------------------

    [Fact]
    public void Der_Validator_nimmt_eine_vollstaendige_Eingabe_an()
    {
        var input = Input(
            email: "zh@example.ch",
            texts: [new DepartmentTextsInput("de", "Kopf", null, null, null, null, null)],
            branches: [new DepartmentBranchInput(null, 1, "Inland", null)],
            locations: [new DepartmentLocationInput(null, 1, "DN", "Depot Nord", null)]);

        var result = new CreateDepartmentValidator().Validate(new CreateDepartment(input));

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Der_Validator_verlangt_Namen_und_eine_Nummer_ab_0()
    {
        var result = new CreateDepartmentValidator().Validate(new CreateDepartment(Input(number: -1, name: "  ")));

        result.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo("Data.Number", "Data.Name");
        result.Errors.Select(error => error.ErrorMessage)
            .Should().BeEquivalentTo(DepartmentRules.NumberNotNegativeMessage, DepartmentRules.NameRequiredMessage);
    }

    [Theory]
    [InlineData("ohne-at")]
    [InlineData("@example.ch")]
    [InlineData("zh@")]
    [InlineData("z h@example.ch")]
    public void Der_Validator_lehnt_eine_ungueltige_E_Mail_Adresse_ab(string email)
    {
        var result = new UpdateDepartmentValidator().Validate(new UpdateDepartment(Guid.NewGuid(), 0, Input(email: email)));

        result.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be(DepartmentRules.EmailInvalidMessage);
    }

    [Fact]
    public void Der_Validator_prueft_Sprachen_Sparten_und_Standorte()
    {
        var id = Guid.NewGuid();
        var input = Input(
            texts: [new DepartmentTextsInput("de", null, null, null, null, null, null), new DepartmentTextsInput("DE", null, null, null, null, null, null), new DepartmentTextsInput("es", null, null, null, null, null, null)],
            branches: [new DepartmentBranchInput(id, 1, "Inland", null), new DepartmentBranchInput(id, -2, "", null)],
            locations: [new DepartmentLocationInput(null, 1, new string('x', DepartmentLocation.AbbreviationMaxLength + 1), "Depot", null)]);

        var result = new CreateDepartmentValidator().Validate(new CreateDepartment(input));

        result.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo(
            "Data.Texts",
            "Data.Texts[2].Language",
            "Data.Branches",
            "Data.Branches[1].Number",
            "Data.Branches[1].Name",
            "Data.Locations[0].Abbreviation");
    }

    [Fact]
    public void Der_Validator_verlangt_den_Inhalt_der_Maske()
    {
        var result = new UpdateDepartmentValidator().Validate(new UpdateDepartment(Guid.Empty, 0, null!));

        result.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo("Id", "Data");
    }
}
