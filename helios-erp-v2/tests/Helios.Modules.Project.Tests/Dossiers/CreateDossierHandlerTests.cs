using FluentAssertions;
using FluentResults;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Application.Dossiers;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Helios.Modules.Project.Tests.Dossiers;

/// <summary>«Dossier aktivieren» (<see cref="CreateDossier"/>; R-01 bis R-06, Entwurf 8.4 Paket 1).</summary>
public sealed class CreateDossierHandlerTests
{
    private readonly InMemoryDossierRepository _repository = new();
    private readonly FakeDossierNumberAllocator _numbers = new();
    private readonly FakeDossierCustomerReader _customers = DossierSample.Customers();
    private readonly FakeDossierBranchReader _branches = DossierSample.Branches();
    private readonly FakeDossierUserReader _users = DossierSample.Users();
    private readonly FakeDossierQuotationReader _quotations = new();
    private FakeDossierQuotationWriter _quotationWriter = new();

    private CreateDossierHandler Handler(
        ICurrentUser? user = null,
        IDossierQuotationReader? quotations = null,
        IDossierUserReader? users = null,
        IDossierBranchReader? branches = null,
        IDossierCustomerReader? customers = null) =>
        new(
            _repository,
            _numbers,
            customers ?? _customers,
            branches ?? _branches,
            users ?? _users,
            quotations ?? _quotations,
            _quotationWriter,
            user ?? DossierCurrentUser.Editor(),
            new DossierClock(),
            NullLogger<CreateDossierHandler>.Instance);

    private static BusinessRuleError RuleError(IResultBase result) =>
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Which;

    private static object? RuleOf(IResultBase result) => RuleError(result).Metadata[BusinessRuleError.RuleMetadataKey];

    [Fact]
    public async Task Legt_das_Dossier_mit_der_naechsten_Nummer_des_Kreises_an()
    {
        _numbers.Seed(DossierSample.Prefix, 2);

        var result = await Handler().Handle(DossierSample.Command(), default);

        result.IsSuccess.Should().BeTrue();
        var dossier = _repository.All.Should().ContainSingle().Subject;
        dossier.Id.Value.Should().Be(result.Value);
        dossier.Number.Should().Be(2_261_104_003);
        dossier.DepartmentId.Should().Be(DossierSample.Department);
        dossier.BranchId.Should().Be(DossierSample.Branch);
        dossier.CustomerId.Should().Be(DossierSample.Customer);
        dossier.CustomerName.Should().Be("Muster AG");
        dossier.CustomerNumber.Should().Be(1042);
        dossier.Name1.Should().Be("Umzug Zürich–Bern");
        dossier.Name2.Should().Be("Büro");
        dossier.CreatedOn.Should().Be(DossierClock.Today);
        dossier.OrderDate.Should().Be(DossierSample.OrderDate);
        dossier.ResponsibleUserId.Should().Be(DossierSample.Anna);
        dossier.ConsultantUserId.Should().Be(DossierSample.Vera);
        dossier.SalesUserId.Should().Be(DossierSample.Beat);
        dossier.IsActive.Should().BeTrue();
        _numbers.Requested.Should().Equal(DossierSample.Prefix);
    }

    [Fact]
    public async Task Prueft_die_Benutzer_mit_einer_einzigen_Abfrage()
    {
        await Handler().Handle(DossierSample.Command(), default);

        _users.ManyCalls.Should().Be(1);
    }

    [Fact]
    public async Task Ohne_Aenderungsrecht_wird_abgelehnt_und_keine_Nummer_vergeben()
    {
        var result = await Handler(DossierCurrentUser.Reader()).Handle(DossierSample.Command(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
        _numbers.Requested.Should().BeEmpty();
    }

    [Fact]
    public async Task R_02_Ein_fremder_Bereich_nur_fuer_den_Administrator()
    {
        var command = DossierSample.Command(department: DossierSample.OtherDepartment, branch: DossierSample.OtherBranch);

        var denied = await Handler().Handle(command, default);
        var allowed = await Handler(DossierCurrentUser.Administrator()).Handle(command, default);

        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        allowed.IsSuccess.Should().BeTrue();
        _repository.All.Should().ContainSingle().Which.DepartmentId.Should().Be(DossierSample.OtherDepartment);
    }

    [Fact]
    public async Task R_02_Ohne_eigenen_Bereich_legt_nur_der_Administrator_an()
    {
        _users.Users[DossierSample.Anna] = DossierSample.User(DossierSample.Anna, "Anna Muster", department: null);

        var result = await Handler().Handle(DossierSample.Command(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Theory]
    [InlineData("responsible-middleman", DossierResponsibilityRules.RoleNotAllowedRule)]
    [InlineData("consultant-plain", DossierResponsibilityRules.RoleNotAllowedRule)]
    [InlineData("sales-middleman", DossierResponsibilityRules.RoleNotAllowedRule)]
    [InlineData("sales-locked", DossierResponsibilityRules.UserNotSelectableRule)]
    [InlineData("sales-unknown", DossierResponsibilityRules.UserUnknownRule)]
    public async Task R_03_Die_Zustaendigen_muessen_zur_Rolle_passen(string variant, string rule)
    {
        var command = variant switch
        {
            "responsible-middleman" => DossierSample.Command(responsible: DossierSample.Vera),
            "consultant-plain" => DossierSample.Command(consultant: DossierSample.Anna),
            "sales-middleman" => DossierSample.Command(sales: DossierSample.Vera),
            "sales-locked" => DossierSample.Command(sales: DossierSample.Locked),
            _ => DossierSample.Command(sales: Guid.NewGuid()),
        };

        var result = await Handler().Handle(command, default);

        RuleOf(result).Should().Be(rule);
        _repository.All.Should().BeEmpty();
        _numbers.Requested.Should().BeEmpty();
    }

    [Fact]
    public async Task Die_Sparte_muss_zum_Bereich_gehoeren()
    {
        var result = await Handler().Handle(DossierSample.Command(branch: DossierSample.OtherBranch), default);

        RuleOf(result).Should().Be("project.dossier.branch_not_in_department");
    }

    [Fact]
    public async Task Eine_geloeschte_Sparte_wird_abgelehnt()
    {
        _branches.Branches.Clear();
        _branches.Branches.Add(new DossierBranchInfo(DossierSample.Department, DossierSample.Branch, 4, IsDeleted: true));

        var result = await Handler().Handle(DossierSample.Command(), default);

        RuleOf(result).Should().Be("project.dossier.branch_deleted");
    }

    [Theory]
    [InlineData("blocked", "project.dossier.customer_blocked")]
    [InlineData("inactive", "project.dossier.customer_inactive")]
    [InlineData("deleted", "project.dossier.customer_unknown")]
    [InlineData("unknown", "project.dossier.customer_unknown")]
    public async Task R_04_Der_Kunde_ist_aktiv_nicht_gesperrt_und_nicht_geloescht(string variant, string rule)
    {
        var customer = _customers.Customers[DossierSample.Customer];
        switch (variant)
        {
            case "blocked":
                _customers.Customers[DossierSample.Customer] = customer with { IsBlocked = true };
                break;
            case "inactive":
                _customers.Customers[DossierSample.Customer] = customer with { IsActive = false };
                break;
            case "deleted":
                _customers.Customers[DossierSample.Customer] = customer with { IsDeleted = true };
                break;
            default:
                _customers.Customers.Remove(DossierSample.Customer);
                break;
        }

        var result = await Handler().Handle(DossierSample.Command(), default);

        RuleOf(result).Should().Be(rule);
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_Modul_Offerten_ist_eine_Offerte_ein_Eingabefehler()
    {
        var result = await Handler(quotations: new UnavailableDossierQuotationReader())
            .Handle(DossierSample.Command(quotation: DossierSample.Quotation), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>()
            .Which.PropertyName.Should().Be(nameof(CreateDossier.QuotationId));
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_Offerte_genuegt_die_Ersatz_Umsetzung_der_Offerte()
    {
        var result = await Handler(quotations: new UnavailableDossierQuotationReader()).Handle(DossierSample.Command(), default);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Mit_Offerte_wird_die_Nummer_kopiert_und_der_Kunde_nachgemeldet()
    {
        _quotations.Quotations[DossierSample.Quotation] = new DossierQuotationInfo(
            DossierSample.Quotation, "OFF2026-1001", DossierSample.Department, DossierSample.Branch, CustomerId: null, IsDeleted: false);

        var result = await Handler().Handle(DossierSample.Command(quotation: DossierSample.Quotation), default);

        result.IsSuccess.Should().BeTrue();
        var dossier = _repository.All.Should().ContainSingle().Subject;
        dossier.QuotationId.Should().Be(DossierSample.Quotation);
        dossier.QuotationNumber.Should().Be("OFF2026-1001");
        _quotationWriter.Assigned.Should().Equal((DossierSample.Quotation, DossierSample.Customer));
    }

    [Fact]
    public async Task Traegt_die_Offerte_schon_einen_Kunden_wird_nichts_nachgemeldet()
    {
        _quotations.Quotations[DossierSample.Quotation] = new DossierQuotationInfo(
            DossierSample.Quotation, "OFF2026-1001", DossierSample.Department, DossierSample.Branch, DossierSample.OtherCustomer, IsDeleted: false);

        var result = await Handler().Handle(DossierSample.Command(quotation: DossierSample.Quotation), default);

        result.IsSuccess.Should().BeTrue();
        _quotationWriter.Assigned.Should().BeEmpty();
    }

    [Fact]
    public async Task Scheitert_die_Nachmeldung_gilt_das_Dossier_trotzdem()
    {
        _quotationWriter = new FakeDossierQuotationWriter { Fails = true };
        _quotations.Quotations[DossierSample.Quotation] = new DossierQuotationInfo(
            DossierSample.Quotation, "OFF2026-1001", DossierSample.Department, DossierSample.Branch, CustomerId: null, IsDeleted: false);

        var result = await Handler().Handle(DossierSample.Command(quotation: DossierSample.Quotation), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().ContainSingle();
        _quotationWriter.Assigned.Should().ContainSingle();
    }

    [Theory]
    [InlineData("deleted", "project.dossier.quotation_unknown")]
    [InlineData("unknown", "project.dossier.quotation_unknown")]
    [InlineData("other-department", "project.dossier.quotation_other_department")]
    public async Task Die_Offerte_gibt_es_und_sie_gehoert_zum_Bereich(string variant, string rule)
    {
        if (variant != "unknown")
        {
            _quotations.Quotations[DossierSample.Quotation] = new DossierQuotationInfo(
                DossierSample.Quotation,
                "OFF2026-1001",
                variant == "other-department" ? DossierSample.OtherDepartment : DossierSample.Department,
                DossierSample.Branch,
                CustomerId: null,
                IsDeleted: variant == "deleted");
        }

        var result = await Handler().Handle(DossierSample.Command(quotation: DossierSample.Quotation), default);

        RuleOf(result).Should().Be(rule);
        _quotationWriter.Assigned.Should().BeEmpty();
    }

    [Fact]
    public async Task Ein_voller_Nummernkreis_meldet_number_range_exhausted()
    {
        _numbers.Seed(DossierSample.Prefix, DossierNumber.MaxSerial);

        var result = await Handler().Handle(DossierSample.Command(), default);

        RuleOf(result).Should().Be(DossierNumber.NumberRangeExhaustedRule);
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Die_Laufnummer_999_wird_noch_vergeben()
    {
        _numbers.Seed(DossierSample.Prefix, DossierNumber.MaxSerial - 1);

        var result = await Handler().Handle(DossierSample.Command(), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Single().Number.Should().Be(2_261_104_999);
    }

    [Fact]
    public async Task Eine_Sparte_mit_Nummer_ueber_99_passt_nicht_in_die_Nummer()
    {
        _branches.Branches.Clear();
        _branches.Branches.Add(new DossierBranchInfo(DossierSample.Department, DossierSample.Branch, 100, IsDeleted: false));

        var result = await Handler().Handle(DossierSample.Command(), default);

        RuleOf(result).Should().Be(DossierNumber.BranchNumberOutOfRangeRule);
        _numbers.Requested.Should().BeEmpty();
    }

    [Fact]
    public async Task Bestelldatum_und_Sparte_bestimmen_den_Nummernkreis()
    {
        await Handler().Handle(DossierSample.Command(orderDate: new DateOnly(2027, 1, 3)), default);

        _numbers.Requested.Should().Equal(2_270_104L);
        _repository.All.Single().Number.Should().Be(2_270_104_001);
    }

    [Fact]
    public async Task Ohne_Adapter_fuer_Benutzer_Sparte_oder_Kunde_ist_die_Funktion_nicht_verfuegbar()
    {
        var withoutUsers = await Handler(users: new UnavailableDossierUserReader()).Handle(DossierSample.Command(), default);
        var withoutBranches = await Handler(branches: new UnavailableDossierBranchReader()).Handle(DossierSample.Command(), default);
        var withoutCustomers = await Handler(customers: new UnavailableDossierCustomerReader()).Handle(DossierSample.Command(), default);

        RuleError(withoutUsers).Code.Should().Be(ErrorCodes.BusinessRule.ResourceUnavailable);
        RuleOf(withoutUsers).Should().Be("integration.dossier_user_reader.unavailable");
        RuleOf(withoutBranches).Should().Be("integration.dossier_branch_reader.unavailable");
        RuleOf(withoutCustomers).Should().Be("integration.dossier_customer_reader.unavailable");
        _repository.All.Should().BeEmpty();
    }

    // ---- Validator ---------------------------------------------------------

    [Fact]
    public void Der_Validator_verlangt_die_Pflichtfelder()
    {
        var validator = new CreateDossierValidator();
        var empty = new CreateDossier(
            Guid.Empty, Guid.Empty, Guid.Empty, "  ", null, null, default, Guid.Empty, Guid.Empty, Guid.Empty, Guid.Empty);

        var result = validator.Validate(empty);

        result.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo(new[]
        {
            nameof(CreateDossier.DepartmentId),
            nameof(CreateDossier.BranchId),
            nameof(CreateDossier.CustomerId),
            nameof(CreateDossier.OrderDate),
            nameof(CreateDossier.ResponsibleUserId),
            nameof(CreateDossier.ConsultantUserId),
            nameof(CreateDossier.SalesUserId),
            nameof(CreateDossier.QuotationId),
            nameof(CreateDossier.Name1),
        });
    }

    [Fact]
    public void Der_Validator_begrenzt_die_Bezeichnung_auf_40_Zeichen_je_Zeile()
    {
        var validator = new CreateDossierValidator();
        var tooLong = new string('x', 41);

        var result = validator.Validate(DossierSample.Command(name1: tooLong) with { Name3 = tooLong });

        result.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo(new[] { nameof(CreateDossier.Name1), nameof(CreateDossier.Name3) });
        validator.Validate(DossierSample.Command()).IsValid.Should().BeTrue();
    }
}
