using FluentAssertions;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Application.Dossiers;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Project.Tests.Dossiers;

/// <summary>Zuständigkeit, «Aktiv», Lesen und Suche (R-07 bis R-09, Entwurf 8.3 Paket 1).</summary>
public sealed class DossierHandlerTests
{
    private readonly InMemoryDossierRepository _repository = new();
    private readonly FakeDossierUserReader _users = DossierSample.Users();
    private readonly FakeDossierRelatedSearch _related = new();
    private readonly DossierClock _clock = new();

    private async Task<Dossier> SeedAsync(int serial = 1, Guid? department = null, Guid? customer = null, string name1 = "Umzug")
    {
        var dossier = DossierSample.Open(serial, department, customer, name1);
        await _repository.AddAsync(dossier);
        return dossier;
    }

    private SearchDossiersHandler Search(ICurrentUser user, IDossierRelatedSearch? related = null, IDossierUserReader? users = null) =>
        new(_repository, users ?? _users, related ?? _related, user, _clock);

    // ---- Zuständigkeit ändern (R-08) -----------------------------------------

    [Fact]
    public async Task Zustaendigkeit_aendert_nur_der_Administrator()
    {
        var dossier = await SeedAsync();
        var command = new ChangeDossierResponsibility(dossier.Id.Value, dossier.Version, DossierSample.Beat, DossierSample.Beat, DossierSample.Beat);

        var denied = await new ChangeDossierResponsibilityHandler(_repository, _users, DossierCurrentUser.Editor()).Handle(command, default);
        var allowed = await new ChangeDossierResponsibilityHandler(_repository, _users, DossierCurrentUser.Administrator()).Handle(command, default);

        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be(DossierPermissions.Administrator);
        allowed.IsSuccess.Should().BeTrue();
        dossier.ResponsibleUserId.Should().Be(DossierSample.Beat);
        dossier.ConsultantUserId.Should().Be(DossierSample.Beat);
        dossier.SalesUserId.Should().Be(DossierSample.Beat);
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Zustaendigkeit_braucht_auch_das_Aenderungsrecht_der_Maske()
    {
        var dossier = await SeedAsync();
        var adminWithoutEdit = new DossierCurrentUser(DossierSample.Admin, DossierPermissions.View, DossierPermissions.Administrator);

        var result = await new ChangeDossierResponsibilityHandler(_repository, _users, adminWithoutEdit)
            .Handle(new ChangeDossierResponsibility(dossier.Id.Value, dossier.Version, DossierSample.Anna, DossierSample.Vera, DossierSample.Beat), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be(DossierPermissions.Edit);
    }

    [Fact]
    public async Task Zustaendigkeit_prueft_R_03_nur_fuer_neu_gewaehlte_Benutzer()
    {
        var dossier = await SeedAsync();
        // Der bisherige Verkäufer Beat ist inzwischen gesperrt; er darf stehen bleiben.
        _users.Users[DossierSample.Beat] = _users.Users[DossierSample.Beat] with { IsLocked = true };
        var handler = new ChangeDossierResponsibilityHandler(_repository, _users, DossierCurrentUser.Administrator());

        var unchangedSales = await handler.Handle(
            new ChangeDossierResponsibility(dossier.Id.Value, dossier.Version, DossierSample.Anna, DossierSample.Vera, DossierSample.Beat), default);
        var newLockedSales = await handler.Handle(
            new ChangeDossierResponsibility(dossier.Id.Value, dossier.Version, DossierSample.Anna, DossierSample.Vera, DossierSample.Locked), default);
        var middlemanAsSales = await handler.Handle(
            new ChangeDossierResponsibility(dossier.Id.Value, dossier.Version, DossierSample.Anna, DossierSample.Vera, DossierSample.Vera), default);

        unchangedSales.IsSuccess.Should().BeTrue();
        newLockedSales.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(DossierResponsibilityRules.UserNotSelectableRule);
        middlemanAsSales.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(DossierResponsibilityRules.RoleNotAllowedRule);
        dossier.SalesUserId.Should().Be(DossierSample.Beat);
    }

    [Fact]
    public async Task Zustaendigkeit_mit_veralteter_Versionsmarke_ist_ein_Konflikt()
    {
        var dossier = await SeedAsync();

        var result = await new ChangeDossierResponsibilityHandler(_repository, _users, DossierCurrentUser.Administrator())
            .Handle(new ChangeDossierResponsibility(dossier.Id.Value, dossier.Version + 1, DossierSample.Anna, DossierSample.Vera, DossierSample.Beat), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
    }

    [Fact]
    public async Task Zustaendigkeit_eines_unbekannten_Dossiers_ist_nicht_gefunden()
    {
        var result = await new ChangeDossierResponsibilityHandler(_repository, _users, DossierCurrentUser.Administrator())
            .Handle(new ChangeDossierResponsibility(Guid.NewGuid(), 0, DossierSample.Anna, DossierSample.Vera, DossierSample.Beat), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public void Zustaendigkeit_verlangt_alle_drei_Benutzer()
    {
        var result = new ChangeDossierResponsibilityValidator()
            .Validate(new ChangeDossierResponsibility(Guid.NewGuid(), 0, Guid.Empty, DossierSample.Vera, Guid.Empty));

        result.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo(
            new[] { nameof(ChangeDossierResponsibility.ResponsibleUserId), nameof(ChangeDossierResponsibility.SalesUserId) });
    }

    // ---- Aktiv (R-09) ----------------------------------------------------------

    [Fact]
    public async Task Aktiv_schaltet_nur_der_Administrator()
    {
        var dossier = await SeedAsync();

        var denied = await new SetDossierActiveHandler(_repository, DossierCurrentUser.Editor())
            .Handle(new SetDossierActive(dossier.Id.Value, dossier.Version, false), default);
        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        dossier.IsActive.Should().BeTrue();

        var allowed = await new SetDossierActiveHandler(_repository, DossierCurrentUser.Administrator())
            .Handle(new SetDossierActive(dossier.Id.Value, dossier.Version, false), default);
        allowed.IsSuccess.Should().BeTrue();
        dossier.IsActive.Should().BeFalse();
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Aktiv_ohne_Aenderung_speichert_nichts()
    {
        var dossier = await SeedAsync();

        var result = await new SetDossierActiveHandler(_repository, DossierCurrentUser.Administrator())
            .Handle(new SetDossierActive(dossier.Id.Value, dossier.Version, true), default);

        result.IsSuccess.Should().BeTrue();
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Aktiv_mit_veralteter_Versionsmarke_ist_ein_Konflikt()
    {
        var dossier = await SeedAsync();

        var result = await new SetDossierActiveHandler(_repository, DossierCurrentUser.Administrator())
            .Handle(new SetDossierActive(dossier.Id.Value, dossier.Version + 1, false), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
    }

    // ---- Lesen -------------------------------------------------------------------

    [Fact]
    public async Task GetDossier_liefert_auch_ein_inaktives_Dossier_mit_Zustand_und_Sperre()
    {
        var dossier = await SeedAsync(serial: 3);
        dossier.SetActive(false);

        var result = await new GetDossierHandler(_repository, DossierCurrentUser.Reader(), _clock).Handle(new GetDossier(dossier.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Number.Should().Be(2_261_104_003);
        result.Value.NumberFormatted.Should().Be("226.11.04.003");
        result.Value.State.Should().Be(DossierState.Inactive);
        result.Value.IsLocked.Should().BeTrue();
        result.Value.IsActive.Should().BeFalse();
        result.Value.CustomerName.Should().Be("Muster AG");
        result.Value.QuotationNumber.Should().BeEmpty();
        result.Value.Name2.Should().BeEmpty();
    }

    [Fact]
    public async Task GetDossier_verlangt_das_Leserecht()
    {
        var dossier = await SeedAsync();

        var result = await new GetDossierHandler(_repository, DossierCurrentUser.WithoutPermissions(), _clock)
            .Handle(new GetDossier(dossier.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task GetDossier_kennt_ein_geloeschtes_Dossier_nicht_GetDossierOption_schon()
    {
        var dossier = await SeedAsync();
        _repository.Remove(dossier);

        var get = await new GetDossierHandler(_repository, DossierCurrentUser.Reader(), _clock).Handle(new GetDossier(dossier.Id.Value), default);
        var option = await new GetDossierOptionHandler(_repository, DossierCurrentUser.WithoutPermissions(), _clock)
            .Handle(new GetDossierOption(dossier.Id.Value), default);

        get.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        option.IsSuccess.Should().BeTrue();
        option.Value.IsDeleted.Should().BeTrue();
        option.Value.Number.Should().Be(2_261_104_001);
    }

    [Fact]
    public async Task GetDossierOption_verlangt_eine_Anmeldung()
    {
        var dossier = await SeedAsync();

        var result = await new GetDossierOptionHandler(_repository, DossierCurrentUser.Anonymous(), _clock)
            .Handle(new GetDossierOption(dossier.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    // ---- Suche -----------------------------------------------------------------

    [Fact]
    public async Task Suche_sortiert_nach_Nummer_absteigend_und_blaettert_auf_dem_Server()
    {
        for (var serial = 1; serial <= 5; serial++)
        {
            await SeedAsync(serial);
        }

        var result = await Search(DossierCurrentUser.Reader()).Handle(new SearchDossiers { Page = 2, PageSize = 2 }, default);

        result.IsSuccess.Should().BeTrue();
        result.Value.TotalCount.Should().Be(5);
        result.Value.Page.Should().Be(2);
        result.Value.Items.Select(item => item.Number).Should().Equal(2_261_104_003, 2_261_104_002);
        _repository.LastPaging.Should().Be((2, 2));
    }

    [Fact]
    public async Task Nicht_Administratoren_suchen_nur_im_eigenen_Bereich()
    {
        await SeedAsync(1, DossierSample.Department);
        await SeedAsync(2, DossierSample.OtherDepartment);

        var own = await Search(DossierCurrentUser.Reader())
            .Handle(new SearchDossiers { DepartmentId = DossierSample.OtherDepartment }, default);
        var admin = await Search(DossierCurrentUser.Administrator()).Handle(new SearchDossiers(), default);

        own.Value.Items.Should().ContainSingle().Which.DepartmentId.Should().Be(DossierSample.Department);
        _users.ManyCalls.Should().Be(1);
        admin.Value.TotalCount.Should().Be(2);
    }

    [Fact]
    public async Task Ohne_eigenen_Bereich_sucht_nur_der_Administrator()
    {
        _users.Users[DossierSample.Anna] = DossierSample.User(DossierSample.Anna, "Anna Muster", department: null);

        var result = await Search(DossierCurrentUser.Reader()).Handle(new SearchDossiers(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Suche_mit_Haken_Aktiv_findet_nur_aktive_ohne_Haken_nur_inaktive()
    {
        var active = await SeedAsync(1);
        var inactive = await SeedAsync(2);
        inactive.SetActive(false);

        var withHook = await Search(DossierCurrentUser.Reader()).Handle(new SearchDossiers(), default);
        var withoutHook = await Search(DossierCurrentUser.Reader()).Handle(new SearchDossiers { IsActive = false }, default);

        withHook.Value.Items.Should().ContainSingle().Which.Id.Should().Be(active.Id.Value);
        withoutHook.Value.Items.Should().ContainSingle().Which.Id.Should().Be(inactive.Id.Value);
    }

    [Fact]
    public async Task Nur_offene_Dossiers_heisst_Abschlussdatum_leer_oder_nicht_vor_heute()
    {
        var open = await SeedAsync(1);
        var scheduled = await SeedAsync(2);
        scheduled.SetClosingDate(DossierClock.Today);
        var closed = await SeedAsync(3);
        closed.SetClosingDate(DossierClock.Today.AddDays(-1));

        var onlyOpen = await Search(DossierCurrentUser.Reader()).Handle(new SearchDossiers(), default);
        var all = await Search(DossierCurrentUser.Reader()).Handle(new SearchDossiers { OnlyOpen = false }, default);

        onlyOpen.Value.Items.Select(item => item.Id).Should().BeEquivalentTo(new[] { open.Id.Value, scheduled.Id.Value });
        _repository.LastCriteria!.OpenOn.Should().BeNull();
        all.Value.Items.Should().HaveCount(3);
        all.Value.Items.Single(item => item.Id == closed.Id.Value).State.Should().Be(DossierState.Closed);
        all.Value.Items.Single(item => item.Id == scheduled.Id.Value).State.Should().Be(DossierState.ClosingScheduled);
    }

    [Fact]
    public async Task Suche_nach_Bezeichnung_Kunden_und_Nummernbereich()
    {
        await SeedAsync(1, customer: DossierSample.Customer, name1: "Umzug Zürich");
        var wanted = await SeedAsync(2, customer: DossierSample.OtherCustomer, name1: "Lagerung Bern");
        await SeedAsync(3, customer: DossierSample.OtherCustomer, name1: "Umzug Basel");

        var byName = await Search(DossierCurrentUser.Reader()).Handle(new SearchDossiers { Name = "lager" }, default);
        var byCustomer = await Search(DossierCurrentUser.Reader())
            .Handle(new SearchDossiers { CustomerIds = [DossierSample.OtherCustomer], NumberFrom = 2_261_104_001, NumberTo = 2_261_104_002 }, default);

        byName.Value.Items.Should().ContainSingle().Which.Id.Should().Be(wanted.Id.Value);
        byCustomer.Value.Items.Should().ContainSingle().Which.Id.Should().Be(wanted.Id.Value);
    }

    [Fact]
    public void Nummer_bis_darf_nicht_kleiner_sein_als_Nummer_von()
    {
        var result = new SearchDossiersValidator().Validate(new SearchDossiers { NumberFrom = 10, NumberTo = 5 });

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Angaben_zu_Auftrag_und_Rechnung_ohne_Adapter_sind_ein_Eingabefehler()
    {
        var related = new DossierRelatedCriteria(1000, null, null, null, null, null, null, null, null, null, null, null, null, null);

        var result = await Search(DossierCurrentUser.Reader(), new UnavailableDossierRelatedSearch())
            .Handle(new SearchDossiers { Related = related }, default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>()
            .Which.PropertyName.Should().Be(nameof(SearchDossiers.Related));
    }

    [Fact]
    public async Task Leere_Angaben_zu_Auftrag_und_Rechnung_schraenken_nicht_ein()
    {
        await SeedAsync();
        var empty = new DossierRelatedCriteria(null, null, null, null, " ", null, null, null, null, null, null, null, null, null);

        var result = await Search(DossierCurrentUser.Reader(), new UnavailableDossierRelatedSearch())
            .Handle(new SearchDossiers { Related = empty }, default);

        result.IsSuccess.Should().BeTrue();
        result.Value.TotalCount.Should().Be(1);
    }

    [Fact]
    public async Task Angaben_zu_Auftrag_und_Rechnung_schraenken_auf_die_gemeldeten_Dossiers_ein()
    {
        await SeedAsync(1);
        var hit = await SeedAsync(2);
        _related.Found.Add(hit.Id.Value);
        var related = new DossierRelatedCriteria(null, null, null, null, "Klavier", null, null, null, null, null, null, null, null, null);

        var result = await Search(DossierCurrentUser.Reader()).Handle(new SearchDossiers { Related = related }, default);

        result.Value.Items.Should().ContainSingle().Which.Id.Should().Be(hit.Id.Value);
        _related.LastCriteria.Should().Be(related);
    }

    [Fact]
    public async Task Ohne_Treffer_bei_Auftrag_und_Rechnung_ist_die_Liste_leer()
    {
        await SeedAsync();
        var related = new DossierRelatedCriteria(null, null, null, null, "Klavier", null, null, null, null, null, null, null, null, null);

        var result = await Search(DossierCurrentUser.Reader()).Handle(new SearchDossiers { Related = related }, default);

        result.Value.Items.Should().BeEmpty();
        result.Value.TotalCount.Should().Be(0);
        _repository.LastCriteria.Should().BeNull();
    }

    [Fact]
    public async Task Zu_viele_Treffer_bei_Auftrag_und_Rechnung_verlangen_mehr_Angaben()
    {
        _related.Found.AddRange(Enumerable.Range(0, DossierSupport.RelatedSearchLimit + 5).Select(_ => Guid.NewGuid()));
        var related = new DossierRelatedCriteria(null, null, null, null, "a", null, null, null, null, null, null, null, null, null);

        var result = await Search(DossierCurrentUser.Reader()).Handle(new SearchDossiers { Related = related }, default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>();
    }

    [Fact]
    public async Task Suche_verlangt_das_Leserecht_und_begrenzt_die_Seitengroesse()
    {
        var denied = await Search(DossierCurrentUser.WithoutPermissions()).Handle(new SearchDossiers(), default);
        var large = await Search(DossierCurrentUser.Administrator()).Handle(new SearchDossiers { Page = 0, PageSize = 5000 }, default);

        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        large.Value.Page.Should().Be(1);
        large.Value.PageSize.Should().Be(DossierSupport.MaxPageSize);
    }

    // ---- Auswahl für andere Masken ---------------------------------------------

    [Fact]
    public async Task Auswahl_verlangt_nur_eine_Anmeldung_und_sucht_frei()
    {
        await SeedAsync(1, name1: "Umzug Zürich");
        var wanted = await SeedAsync(12, name1: "Lagerung Bern");

        var handler = new SearchDossierOptionsHandler(_repository, DossierCurrentUser.WithoutPermissions(), _clock);
        var byNumber = await handler.Handle(new SearchDossierOptions("226.11.04.012", null, true, 1, 25), default);
        var byWord = await handler.Handle(new SearchDossierOptions("bern", DossierSample.Department, true, 1, 25), default);
        var anonymous = await new SearchDossierOptionsHandler(_repository, DossierCurrentUser.Anonymous(), _clock)
            .Handle(new SearchDossierOptions(null, null, true, 1, 25), default);

        byNumber.Value.Items.Should().ContainSingle().Which.Id.Should().Be(wanted.Id.Value);
        byWord.Value.Items.Should().ContainSingle().Which.Name1.Should().Be("Lagerung Bern");
        _repository.LastCriteria!.DepartmentId.Should().Be(DossierSample.Department);
        _repository.LastCriteria.OpenOn.Should().Be(DossierClock.Today);
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Auswahl_grenzt_nach_der_Kunden_Id_ein_und_liefert_sie_mit()
    {
        // Schnellerfassung des WMS (WR-M31): gleichnamige Kunden («Muster AG») dürfen sich nicht mischen.
        var own = await SeedAsync(1, customer: DossierSample.Customer, name1: "Lagerung Bern");
        await SeedAsync(2, customer: DossierSample.OtherCustomer, name1: "Lagerung Basel");
        var handler = new SearchDossierOptionsHandler(_repository, DossierCurrentUser.WithoutPermissions(), _clock);

        var byCustomer = await handler.Handle(new SearchDossierOptions("lagerung", null, true, 1, 25, DossierSample.Customer), default);
        var customerCriteria = _repository.LastCriteria!;
        var withoutCustomer = await handler.Handle(new SearchDossierOptions("lagerung", null, true, 1, 25), default);

        byCustomer.Value.Items.Should().ContainSingle().Which.Should().Match<DossierOptionDto>(option =>
            option.Id == own.Id.Value && option.CustomerId == DossierSample.Customer && option.CustomerName == own.CustomerName);
        customerCriteria.CustomerIds.Should().Equal(DossierSample.Customer);
        withoutCustomer.Value.Items.Should().HaveCount(2, "ohne Kunden-Id bleibt die Auswahl wie bisher");
        withoutCustomer.Value.Items.Select(option => option.CustomerId).Should().BeEquivalentTo([DossierSample.Customer, DossierSample.OtherCustomer]);
        _repository.LastCriteria!.CustomerIds.Should().BeNull();
    }

    [Fact]
    public async Task Auswahl_des_Kunden_ohne_Suchtext_grenzt_die_Sparte_vor_der_Seite_ein()
    {
        // Schnellerfassung des WMS (WR-M31, Original `WCTX/OrderAdd:84-96`): mit der Wahl des Lagerkunden alle offenen
        // Dossiers seines Kunden, ohne Suchtext. Die Sparte grenzt auf dem Server ein (wie `usp_PROJ_GetProjectList.sql:251-255`),
        // damit Dossiers anderer Sparten keine Plätze der Seite belegen; ein Dossier ohne Sparte bleibt wählbar.
        var inBranch = await SeedAsync(1, customer: DossierSample.Customer, name1: "Lagerung Bern");
        var otherBranch = DossierSample.Header(customer: DossierSample.Customer, name1: "Lagerung Basel") with { BranchId = DossierSample.OtherBranch };
        await _repository.AddAsync(Dossier.Open(DossierId.New(), DossierNumber.Compose(DossierSample.Prefix, 2), otherBranch, DossierClock.Today));
        var withoutBranch = Dossier.Import(DossierId.New(), WithoutBranch(2_261_104_003, DossierSample.Customer));
        await _repository.AddAsync(withoutBranch);
        await SeedAsync(4, customer: DossierSample.OtherCustomer, name1: "Lagerung Thun");
        var handler = new SearchDossierOptionsHandler(_repository, DossierCurrentUser.WithoutPermissions(), _clock);

        var all = await handler.Handle(new SearchDossierOptions(null, null, true, 1, 50, DossierSample.Customer), default);
        var byBranch = await handler.Handle(new SearchDossierOptions(null, null, true, 1, 1, DossierSample.Customer, DossierSample.Branch), default);
        var branchCriteria = _repository.LastCriteria!;
        var bareBranch = await handler.Handle(new SearchDossierOptions(null, null, true, 1, 50, BranchId: DossierSample.Branch), default);

        all.Value.Items.Should().HaveCount(3, "ohne Suchtext alle offenen Dossiers des Kunden, keines des fremden");
        byBranch.Value.TotalCount.Should().Be(2, "Sparte des Lagerkunden und ohne Sparte; die andere Sparte zählt nicht mit");
        byBranch.Value.Items.Should().ContainSingle().Which.Id.Should().Be(withoutBranch.Id.Value, "nach Nummer absteigend");
        branchCriteria.BranchId.Should().Be(DossierSample.Branch);
        branchCriteria.IncludeWithoutBranch.Should().BeTrue();
        bareBranch.Value.Items.Select(option => option.Id).Should().Contain([inBranch.Id.Value, withoutBranch.Id.Value]);
        _repository.LastCriteria!.CustomerIds.Should().BeNull();
        all.Value.Items.Should().NotContain(option => option.Name1 == "Lagerung Thun");
    }

    private static DossierImportData WithoutBranch(long number, Guid customer) => new(
        Number: number,
        IsNumberAmbiguous: false,
        DepartmentId: DossierSample.Department,
        BranchId: null,
        CustomerId: customer,
        CustomerName: "Muster AG",
        CustomerNumber: 1042,
        Name1: "Lagerung ohne Sparte",
        Name2: null,
        Name3: null,
        CreatedOn: new DateOnly(2015, 3, 1),
        OrderDate: null,
        ClosingDate: null,
        ResponsibleUserId: null,
        ConsultantUserId: null,
        SalesUserId: null,
        QuotationId: null,
        QuotationNumber: null,
        QuotationLegacyId: null,
        ChecklistId: null,
        IsActive: true,
        IsTransferred: true,
        IsWarehouseDossier: true,
        LegacyId: 816);

    // ---- Ersatz-Umsetzungen der Ports (Vertrag M-5) ----------------------------

    [Fact]
    public async Task Die_Ersatz_Umsetzungen_melden_nicht_verfuegbar_und_liefern_harmlose_Vorgaben()
    {
        var customers = new UnavailableDossierCustomerReader();
        var branches = new UnavailableDossierBranchReader();
        var users = new UnavailableDossierUserReader();
        var quotations = new UnavailableDossierQuotationReader();
        var writer = new UnavailableDossierQuotationWriter();
        var related = new UnavailableDossierRelatedSearch();

        new[] { customers.IsAvailable, branches.IsAvailable, users.IsAvailable, quotations.IsAvailable, writer.IsAvailable, related.IsAvailable }
            .Should().OnlyContain(available => !available);
        (await customers.FindAsync(DossierSample.Customer, default)).Should().BeNull();
        (await customers.FindManyAsync([DossierSample.Customer], default)).Should().BeEmpty();
        (await branches.FindAsync(DossierSample.Department, DossierSample.Branch, default)).Should().BeNull();
        (await users.FindAsync(DossierSample.Anna, default)).Should().BeNull();
        (await users.FindManyAsync([DossierSample.Anna], default)).Should().BeEmpty();
        (await quotations.FindAsync(DossierSample.Quotation, default)).Should().BeNull();
        (await writer.AssignCustomerAsync(DossierSample.Quotation, DossierSample.Customer, default)).IsSuccess.Should().BeTrue();
        (await related.FindDossierIdsAsync(
            new DossierRelatedCriteria(1, null, null, null, null, null, null, null, null, null, null, null, null, null), 10, default))
            .Should().BeEmpty();
    }

    [Fact]
    public void Ein_Benutzer_steht_nur_zur_Auswahl_wenn_er_zugeordnet_nicht_gesperrt_und_nicht_geloescht_ist()
    {
        var user = DossierSample.User(DossierSample.Anna, "Anna Muster", DossierSample.Department);

        user.IsSelectable.Should().BeTrue();
        (user with { IsLocked = true }).IsSelectable.Should().BeFalse();
        (user with { IsDeleted = true }).IsSelectable.Should().BeFalse();
        (user with { IsCompanyMember = false }).IsSelectable.Should().BeFalse();
    }
}
