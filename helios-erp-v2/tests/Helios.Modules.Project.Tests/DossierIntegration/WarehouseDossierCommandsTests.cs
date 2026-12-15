using FluentAssertions;
using FluentResults;
using Helios.Modules.Project.Application.DossierIntegration;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Tests.Checklists;
using Helios.Modules.Project.Tests.Dossiers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Project.Tests.DossierIntegration;

/// <summary>Angebote des Dossiers an das WMS (WMS-Kern 6.4, WR-55, WR-56; Paket WA).</summary>
public sealed class WarehouseDossierCommandsTests
{
    private static readonly DateOnly Today = DossierClock.Today;

    private readonly InMemoryDossierRepository _repository = new();
    private readonly FakeDossierNumberAllocator _numbers = new();
    private readonly FakeDossierCustomerReader _customers = DossierSample.Customers();
    private readonly FakeDossierBranchReader _branches = DossierSample.Branches();
    private readonly FakeDossierUserReader _users = DossierSample.Users();

    private EnsureWarehouseMonthDossierHandler Handler(ICurrentUser? user = null) =>
        new(_repository, _numbers, _customers, _branches, _users, user ?? DossierCurrentUser.WithoutPermissions(), new DossierClock());

    private static EnsureWarehouseMonthDossier Command(int year = 2026, int month = 11, Guid? customer = null, string name1 = "Lager Monatsdossier November 2026") =>
        new(customer ?? DossierSample.Customer, DossierSample.Department, DossierSample.Branch, year, month, name1, DossierSample.Anna, DossierSample.Vera, DossierSample.Beat);

    private async Task<Dossier> SeedAsync(int serial, DateOnly orderDate, bool warehouse = true, Guid? customer = null, DateOnly? closingDate = null)
    {
        var dossier = Dossier.Open(
            DossierId.New(),
            DossierNumber.Compose(DossierSample.Prefix, serial),
            DossierSample.Header(customer: customer) with { OrderDate = orderDate },
            Today);
        if (warehouse)
        {
            dossier.MarkAsWarehouseDossier();
        }

        if (closingDate is not null)
        {
            dossier.SetClosingDate(closingDate);
        }

        await _repository.AddAsync(dossier);
        return dossier;
    }

    private static object? RuleOf(IResultBase result) =>
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Which.Metadata[BusinessRuleError.RuleMetadataKey];

    [Fact]
    public async Task Findet_das_Monatsdossier_des_Kunden_und_legt_keines_an()
    {
        var older = await SeedAsync(3, new DateOnly(2026, 11, 1));
        await SeedAsync(7, new DateOnly(2026, 11, 3));

        var result = await Handler().Handle(Command(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(older.Id.Value, "bei mehreren gilt das zuerst angelegte, damit alle Aufträge dasselbe treffen");
        _repository.All.Should().HaveCount(2);
        _numbers.Requested.Should().BeEmpty();
        _repository.LastCriteria!.CustomerIds.Should().Equal(DossierSample.Customer);
        _repository.LastCriteria.IsActive.Should().BeTrue();
        _repository.LastCriteria.OpenOn.Should().Be(Today);
        _repository.LastPaging.Take.Should().Be(WarehouseDossierRules.SearchLimit);
    }

    [Fact]
    public async Task F_WK_17_Gleicher_Monat_eines_anderen_Jahres_zaehlt_nicht()
    {
        // Das Original verglich nur den Monat (MONTH(dtOrderDate) = MONTH(@dt)).
        var lastYear = await SeedAsync(1, new DateOnly(2025, 11, 1));

        var result = await Handler().Handle(Command(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBe(lastYear.Id.Value);
        var created = _repository.All.Single(dossier => dossier.Id.Value == result.Value);
        created.OrderDate.Should().Be(new DateOnly(2026, 11, 1));
    }

    [Fact]
    public async Task F_WK_18_Ein_gewoehnliches_offenes_Dossier_des_Kunden_zaehlt_nicht()
    {
        // Das Portal nahm irgendein offenes Dossier des Kunden.
        var ordinary = await SeedAsync(1, new DateOnly(2026, 11, 2), warehouse: false);

        var result = await Handler().Handle(Command(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBe(ordinary.Id.Value);
        _repository.All.Single(dossier => dossier.Id.Value == result.Value).IsWarehouseDossier.Should().BeTrue();
    }

    [Fact]
    public async Task Abgeschlossene_und_fremde_Monatsdossiers_zaehlen_nicht()
    {
        await SeedAsync(1, new DateOnly(2026, 11, 1), closingDate: Today.AddDays(-1));
        await SeedAsync(2, new DateOnly(2026, 11, 1), customer: DossierSample.OtherCustomer);

        var result = await Handler().Handle(Command(), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().HaveCount(3);
    }

    [Fact]
    public async Task Legt_das_Monatsdossier_mit_dem_Ersten_des_Monats_an_und_kennzeichnet_es()
    {
        _numbers.Seed(DossierSample.Prefix, 4);

        var result = await Handler().Handle(Command(), default);

        result.IsSuccess.Should().BeTrue();
        var dossier = _repository.All.Should().ContainSingle().Subject;
        dossier.Id.Value.Should().Be(result.Value);
        dossier.IsWarehouseDossier.Should().BeTrue();
        dossier.IsActive.Should().BeTrue();
        dossier.Number.Should().Be(2_261_104_005);
        dossier.OrderDate.Should().Be(new DateOnly(2026, 11, 1));
        dossier.Name1.Should().Be("Lager Monatsdossier November 2026");
        dossier.CustomerId.Should().Be(DossierSample.Customer);
        dossier.CustomerName.Should().Be("Muster AG");
        dossier.DepartmentId.Should().Be(DossierSample.Department);
        dossier.BranchId.Should().Be(DossierSample.Branch);
        dossier.ResponsibleUserId.Should().Be(DossierSample.Anna);
        dossier.ConsultantUserId.Should().Be(DossierSample.Vera);
        dossier.SalesUserId.Should().Be(DossierSample.Beat);
    }

    [Fact]
    public async Task Ist_wiederholbar()
    {
        var first = await Handler().Handle(Command(), default);
        var second = await Handler().Handle(Command(), default);

        second.Value.Should().Be(first.Value);
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Prueft_Kunde_Sparte_und_Zustaendige_wie_Dossier_aktivieren()
    {
        _customers.Customers[DossierSample.Customer] = _customers.Customers[DossierSample.Customer] with { IsBlocked = true };
        RuleOf(await Handler().Handle(Command(), default)).Should().Be("project.dossier.customer_blocked");

        var otherBranch = Command() with { BranchId = DossierSample.OtherBranch };
        RuleOf(await Handler().Handle(otherBranch, default)).Should().Be("project.dossier.branch_not_in_department");

        var lockedSales = Command() with { SalesUserId = DossierSample.Locked };
        (await Handler().Handle(lockedSales, default)).IsFailed.Should().BeTrue();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Verlangt_eine_Anmeldung_und_angeschlossene_Ports()
    {
        (await Handler(DossierCurrentUser.Anonymous()).Handle(Command(), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();

        var handler = new EnsureWarehouseMonthDossierHandler(
            _repository,
            _numbers,
            new FakeDossierCustomerReader { IsAvailable = false },
            _branches,
            _users,
            DossierCurrentUser.WithoutPermissions(),
            new DossierClock());
        RuleOf(await handler.Handle(Command(), default)).Should().Be("integration.dossier_customer_reader.unavailable");
    }

    [Theory]
    [InlineData(2026, 0)]
    [InlineData(2026, 13)]
    [InlineData(1999, 5)]
    public void Pruefung_lehnt_ungueltigen_Monat_und_ungueltiges_Jahr_ab(int year, int month)
    {
        new EnsureWarehouseMonthDossierValidator().Validate(Command(year, month)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Pruefung_lehnt_eine_zu_lange_Bezeichnung_ab()
    {
        new EnsureWarehouseMonthDossierValidator().Validate(Command(name1: new string('x', Dossier.NameMaxLength + 1))).IsValid.Should().BeFalse();
        new EnsureWarehouseMonthDossierValidator().Validate(Command()).IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Vorgabe_Checkliste_ist_die_erste_Auftrags_Checkliste_der_Sparte()
    {
        var checklists = new InMemoryProjectChecklistRepository();
        await checklists.AddAsync(ProjectChecklist.Create(ProjectChecklistId.New(), new ProjectChecklistSettings("Projekt", DossierSample.Department, DossierSample.Branch, IsProject: true)));
        await checklists.AddAsync(ProjectChecklist.Create(ProjectChecklistId.New(), new ProjectChecklistSettings("Andere Sparte", DossierSample.OtherDepartment, DossierSample.OtherBranch)));
        var second = ProjectChecklist.Create(ProjectChecklistId.New(), new ProjectChecklistSettings("Zügeln", DossierSample.Department, DossierSample.Branch));
        var first = ProjectChecklist.Create(ProjectChecklistId.New(), new ProjectChecklistSettings("Lager", DossierSample.Department, DossierSample.Branch));
        await checklists.AddAsync(second);
        await checklists.AddAsync(first);
        var handler = new GetDefaultWarehouseOrderChecklistHandler(checklists, DossierCurrentUser.WithoutPermissions());

        (await handler.Handle(new GetDefaultWarehouseOrderChecklist(DossierSample.Branch), default)).Value.Should().Be(first.Id.Value);
        (await handler.Handle(new GetDefaultWarehouseOrderChecklist(Guid.NewGuid()), default)).Value.Should().BeNull();
    }

    [Fact]
    public void Monatsdossier_Kennzeichen_ist_wiederholbar()
    {
        var dossier = DossierSample.Open();
        dossier.IsWarehouseDossier.Should().BeFalse();

        dossier.MarkAsWarehouseDossier();
        dossier.MarkAsWarehouseDossier();

        dossier.IsWarehouseDossier.Should().BeTrue();
    }
}
