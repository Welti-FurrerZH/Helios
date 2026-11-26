using FluentAssertions;
using FluentValidation.TestHelper;
using Helios.Modules.SystemAdmin.Application;
using Helios.Modules.SystemAdmin.Application.Companies;
using Helios.Modules.SystemAdmin.Domain.Companies;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Tests.Application;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Companies;

public sealed class CompanyHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 9, 0, 0, TimeSpan.Zero);

    private readonly TenantId _companyId = TenantId.New();
    private readonly InMemoryCompanyRepository _repository = new();
    private readonly Company _company;

    public CompanyHandlerTests()
    {
        _company = _repository.Seed(_companyId);
    }

    private StubCurrentUser UserWith(params string[] permissions) => new(_companyId, permissions);

    private StubCurrentUser Editor() => UserWith(CompanyPermissions.View, CompanyPermissions.Edit);

    private StubCurrentUser Administrator() =>
        UserWith(CompanyPermissions.View, CompanyPermissions.Edit, SystemAdminPermissions.Administrator);

    private static CompanyProfile Profile(string name = "Muster Umzüge AG") => new()
    {
        Name = name,
        Business = "Umzüge",
        City = "Zürich",
        QrIban = "CH44 3199 9123 0008 8901 2",
        IsInvoiceValueDateEditable = true,
    };

    // ---- Berechtigungen ----------------------------------------------------

    [Fact]
    public void Berechtigungen_tragen_das_Praefix_der_Maske()
    {
        CompanyPermissions.Prefix.Should().Be("systemadmin.companies");
        CompanyPermissions.View.Should().Be("systemadmin.companies.view");
        CompanyPermissions.Edit.Should().Be("systemadmin.companies.edit");
    }

    // ---- Abfrage -------------------------------------------------------------

    [Fact]
    public async Task Get_liefert_die_eigene_Firma()
    {
        _company.ChangeProfile(Profile());
        _repository.Seed(TenantId.New(), "Andere Firma AG");
        var handler = new GetCompanyHandler(_repository, UserWith(CompanyPermissions.View));

        var result = await handler.Handle(new GetCompany(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Id.Should().Be(_companyId.Value);
        result.Value.Name.Should().Be("Muster Umzüge AG");
        result.Value.IsLoginAllowed.Should().BeTrue();
        result.Value.Business.Should().Be("Umzüge");
        result.Value.City.Should().Be("Zürich");
        result.Value.QrIban.Should().Be("CH4431999123000889012");
        result.Value.IsInvoiceValueDateEditable.Should().BeTrue();
        result.Value.CurrencyId.Should().BeNull();
        result.Value.Version.Should().Be(_company.Version);
    }

    [Fact]
    public async Task Get_braucht_Leserecht()
    {
        var handler = new GetCompanyHandler(_repository, UserWith(CompanyPermissions.Edit));

        var result = await handler.Handle(new GetCompany(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.Reads.Should().Be(0, "ohne Recht wird nichts gelesen");
    }

    [Fact]
    public async Task Get_ohne_Firma_in_der_Anmeldung_wird_abgelehnt()
    {
        var withoutCompany = new StubCurrentUser(null, CompanyPermissions.View);

        var result = await new GetCompanyHandler(_repository, withoutCompany).Handle(new GetCompany(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        _repository.Reads.Should().Be(0);
    }

    [Fact]
    public async Task Get_findet_eine_geloeschte_Firma_nicht()
    {
        _company.MarkDeleted(Now, "test");

        var result = await new GetCompanyHandler(_repository, Editor()).Handle(new GetCompany(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Ändern --------------------------------------------------------------

    [Fact]
    public async Task Update_aendert_die_eigene_Firma_und_keine_andere()
    {
        var other = _repository.Seed(TenantId.New(), "Andere Firma AG");
        var handler = new UpdateCompanyHandler(_repository, Editor());

        var result = await handler.Handle(new UpdateCompany(_company.Version, true, Profile("  Neuer Name AG ")), default);

        result.IsSuccess.Should().BeTrue();
        _company.Name.Should().Be("Neuer Name AG");
        _company.Business.Should().Be("Umzüge");
        _company.City.Should().Be("Zürich");
        _company.QrIban.Should().Be("CH4431999123000889012");
        _company.IsLoginAllowed.Should().BeTrue();
        _repository.Updates.Should().Be(1);
        other.Name.Should().Be("Andere Firma AG");
        other.City.Should().BeEmpty();
    }

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var handler = new UpdateCompanyHandler(_repository, UserWith(CompanyPermissions.View));

        var result = await handler.Handle(new UpdateCompany(_company.Version, true, Profile("Neuer Name AG")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _company.Name.Should().Be("Muster Umzüge AG");
        _repository.Reads.Should().Be(0, "ohne Recht wird nichts gelesen");
    }

    [Fact]
    public async Task Update_ohne_Firma_in_der_Anmeldung_wird_abgelehnt()
    {
        var withoutCompany = new StubCurrentUser(null, CompanyPermissions.Edit);

        var result = await new UpdateCompanyHandler(_repository, withoutCompany)
            .Handle(new UpdateCompany(_company.Version, true, Profile()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_mit_veralteter_Versionsmarke_meldet_Konflikt()
    {
        var handler = new UpdateCompanyHandler(_repository, Editor());

        var result = await handler.Handle(new UpdateCompany(_company.Version + 1, true, Profile("Neuer Name AG")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        _company.Name.Should().Be("Muster Umzüge AG");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_einer_geloeschten_Firma_meldet_nicht_gefunden()
    {
        _company.MarkDeleted(Now, "test");

        var result = await new UpdateCompanyHandler(_repository, Editor())
            .Handle(new UpdateCompany(_company.Version, true, Profile()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Update_meldet_verletzte_Regel_und_aendert_nichts()
    {
        var handler = new UpdateCompanyHandler(_repository, Editor());

        var result = await handler.Handle(
            new UpdateCompany(_company.Version, true, Profile("Neuer Name AG") with { QrIban = "CH93 0076 2011 6238 5295 8" }), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("systemadmin.company.qr_iban_invalid");
        _company.Name.Should().Be("Muster Umzüge AG");
        _repository.Updates.Should().Be(0);
    }

    // ---- Anmeldung erlaubt -----------------------------------------------------

    [Fact]
    public async Task Anmeldung_sperren_verlangt_das_Kennzeichen_Administrator()
    {
        var handler = new UpdateCompanyHandler(_repository, Editor());

        var result = await handler.Handle(new UpdateCompany(_company.Version, false, Profile("Neuer Name AG")), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>().Subject;
        error.Message.Should().Be(CompanyRules.LoginAllowedNeedsAdministratorMessage);
        _company.IsLoginAllowed.Should().BeTrue();
        _company.Name.Should().Be("Muster Umzüge AG", "mit der abgelehnten Markierung wird auch sonst nichts geändert");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Anmeldung_wieder_erlauben_verlangt_ebenfalls_das_Kennzeichen_Administrator()
    {
        _company.SetLoginAllowed(false);

        var result = await new UpdateCompanyHandler(_repository, Editor())
            .Handle(new UpdateCompany(_company.Version, true, Profile()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _company.IsLoginAllowed.Should().BeFalse();
    }

    [Fact]
    public async Task Administrator_darf_die_Anmeldung_sperren()
    {
        var handler = new UpdateCompanyHandler(_repository, Administrator());

        var result = await handler.Handle(new UpdateCompany(_company.Version, false, Profile()), default);

        result.IsSuccess.Should().BeTrue();
        _company.IsLoginAllowed.Should().BeFalse();
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Das_Kennzeichen_Administrator_ersetzt_das_Aenderungsrecht_nicht()
    {
        var handler = new UpdateCompanyHandler(_repository, UserWith(CompanyPermissions.View, SystemAdminPermissions.Administrator));

        var result = await handler.Handle(new UpdateCompany(_company.Version, false, Profile()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _company.IsLoginAllowed.Should().BeTrue();
    }

    [Fact]
    public async Task Ohne_Aenderung_der_Markierung_braucht_es_das_Kennzeichen_nicht()
    {
        _company.SetLoginAllowed(false);

        var result = await new UpdateCompanyHandler(_repository, Editor())
            .Handle(new UpdateCompany(_company.Version, false, Profile("Neuer Name AG")), default);

        result.IsSuccess.Should().BeTrue();
        _company.Name.Should().Be("Neuer Name AG");
        _company.IsLoginAllowed.Should().BeFalse();
    }

    // ---- Eingabeprüfung ----------------------------------------------------------

    [Fact]
    public void Validator_verlangt_den_Namen_und_begrenzt_Laengen_und_Zahlen()
    {
        var result = new UpdateCompanyValidator().TestValidate(new UpdateCompany(0, true, new CompanyProfile
        {
            Name = " ",
            Business = new string('b', Company.BusinessMaxLength + 1),
            PostAccountNumber = -1,
            EsrRecordType = 100,
            Email = new string('e', Company.EmailMaxLength + 1),
        }));

        result.ShouldHaveValidationErrorFor(nameof(CompanyProfile.Name)).WithErrorMessage(CompanyRules.NameRequiredMessage);
        result.ShouldHaveValidationErrorFor(nameof(CompanyProfile.Business));
        result.ShouldHaveValidationErrorFor(nameof(CompanyProfile.PostAccountNumber));
        result.ShouldHaveValidationErrorFor(nameof(CompanyProfile.EsrRecordType));
        result.ShouldHaveValidationErrorFor(nameof(CompanyProfile.Email));
        result.ShouldNotHaveValidationErrorFor(nameof(CompanyProfile.City));
    }

    [Fact]
    public void Validator_laesst_gueltige_und_leere_Angaben_durch()
    {
        var filled = new UpdateCompanyValidator().TestValidate(new UpdateCompany(3, true, Profile() with
        {
            Business = new string('b', Company.BusinessMaxLength),
            PostAccountNumber = Company.PostAccountNumberMax,
            EsrRecordType = 0,
        }));
        var minimal = new UpdateCompanyValidator().TestValidate(new UpdateCompany(3, false, new CompanyProfile { Name = "Muster AG" }));

        filled.ShouldNotHaveAnyValidationErrors();
        minimal.ShouldNotHaveAnyValidationErrors();
    }
}
