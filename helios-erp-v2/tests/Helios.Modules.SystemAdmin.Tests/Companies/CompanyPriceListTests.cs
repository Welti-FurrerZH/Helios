using FluentAssertions;
using Helios.Modules.SystemAdmin.Application.Companies;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Tests.Application;
using Helios.Modules.SystemAdmin.Tests.Departments;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using NSubstitute;

namespace Helios.Modules.SystemAdmin.Tests.Companies;

/// <summary>
/// «Preisliste» der Firma als Verweis auf die Maske «Artikelpreise», der Schlüssel des Altsystems
/// daneben, und die Abfrage der Standardpreislisten für die Preisfindung.
/// </summary>
public sealed class CompanyPriceListTests
{
    private const int LegacyList = 83;
    private const int DepartmentLegacyList = 90;

    private static readonly DateTimeOffset Now = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid List = Guid.NewGuid();
    private static readonly Guid OtherList = Guid.NewGuid();
    private static readonly Guid DepartmentList = Guid.NewGuid();

    private readonly TenantId _companyId = TenantId.New();
    private readonly InMemoryCompanyRepository _companies = new();
    private readonly InMemoryDepartmentRepository _departments;
    private readonly Company _company;

    public CompanyPriceListTests()
    {
        _company = _companies.Seed(_companyId);
        _departments = new InMemoryDepartmentRepository(_companyId, new FixedClock(Now));
    }

    // ---- Hilfen ----------------------------------------------------------

    /// <summary>Angemeldet in der eigenen Firma, ohne jede Berechtigung.</summary>
    private StubCurrentUser SignedInOnly() => new(_companyId);

    private StubCurrentUser Editor() => new(_companyId, CompanyPermissions.View, CompanyPermissions.Edit);

    private GetCompanyPricingDefaultsHandler DefaultsHandler(ICurrentUser currentUser) => new(_companies, _departments, currentUser);

    private async Task<CompanyPricingDefaultsDto> DefaultsAsync(Guid? departmentId = null)
    {
        var result = await DefaultsHandler(SignedInOnly()).Handle(new GetCompanyPricingDefaults(departmentId), default);
        result.IsSuccess.Should().BeTrue();
        return result.Value;
    }

    /// <summary>Die Firma, wie die Datenübernahme sie hinterlässt: nur mit dem Schlüssel des Altsystems.</summary>
    private void LinkLegacyList() => _company.LinkLegacyReferences(languageId: null, priceListId: LegacyList, countryId: null, contactId: null);

    private void SetPriceList(Guid? priceListId) => _company.ChangeProfile(_company.ToProfile() with { PriceListId = priceListId });

    private Department AddDepartment(Guid? priceListId = null, int? priceListLegacyId = null, TenantId? inCompany = null)
    {
        var department = _departments.Seed(3, "ZH", "Umzug Zürich", inCompany);
        department.Change(new DepartmentSettings(3, "ZH", "Umzug Zürich", PriceListLegacyId: priceListLegacyId, PriceListId: priceListId), null);
        return department;
    }

    // ---- Domäne ----------------------------------------------------------

    [Fact]
    public void ChangeProfile_setzt_die_Preisliste_und_ToProfile_gibt_sie_zurueck()
    {
        SetPriceList(List);

        _company.PriceListId.Should().Be(List);
        _company.ToProfile().PriceListId.Should().Be(List);
    }

    [Fact]
    public void Eine_leere_Id_gilt_als_keine_Preisliste()
    {
        SetPriceList(List);

        SetPriceList(Guid.Empty);

        _company.PriceListId.Should().BeNull();
    }

    [Fact]
    public void Waehlt_ein_Benutzer_eine_Preisliste_entfaellt_der_alte_Schluessel()
    {
        LinkLegacyList();

        SetPriceList(List);

        _company.PriceListId.Should().Be(List);
        _company.PriceListLegacyId.Should().BeNull();
    }

    [Fact]
    public void Aendert_oder_leert_ein_Benutzer_die_nachgetragene_Preisliste_entfaellt_der_alte_Schluessel()
    {
        LinkLegacyList();
        _company.AdoptLegacyPriceList(List);
        var other = _companies.Seed(TenantId.New(), "Andere Firma AG");
        other.LinkLegacyReferences(languageId: null, priceListId: LegacyList, countryId: null, contactId: null);
        other.AdoptLegacyPriceList(List);

        SetPriceList(OtherList);
        other.ChangeProfile(other.ToProfile() with { PriceListId = null });

        _company.PriceListId.Should().Be(OtherList);
        _company.PriceListLegacyId.Should().BeNull();
        other.PriceListId.Should().BeNull();
        other.PriceListLegacyId.Should().BeNull();
    }

    [Fact]
    public void Eine_Aenderung_an_anderen_Feldern_laesst_Preisliste_und_alten_Schluessel_stehen()
    {
        LinkLegacyList();
        _company.ChangeProfile(_company.ToProfile() with { City = "Bern" });
        _company.PriceListLegacyId.Should().Be(LegacyList);

        _company.AdoptLegacyPriceList(List);
        _company.ChangeProfile(_company.ToProfile() with { City = "Zürich" });

        _company.PriceListId.Should().Be(List);
        _company.PriceListLegacyId.Should().Be(LegacyList);
    }

    // ---- Nachtragen durch die Datenübernahme ---------------------------------

    [Fact]
    public void AdoptLegacyPriceList_traegt_die_Preisliste_ein_und_behaelt_den_alten_Schluessel()
    {
        LinkLegacyList();

        var adopted = _company.AdoptLegacyPriceList(List);
        var again = _company.AdoptLegacyPriceList(OtherList);

        adopted.Should().BeTrue();
        again.Should().BeFalse("eine eingetragene Preisliste wird nicht überschrieben");
        _company.PriceListId.Should().Be(List);
        _company.PriceListLegacyId.Should().Be(LegacyList);
    }

    [Fact]
    public void AdoptLegacyPriceList_ohne_alten_Schluessel_oder_ohne_Preisliste_aendert_nichts()
    {
        _company.AdoptLegacyPriceList(List).Should().BeFalse("die Firma führt keinen Schlüssel des Altsystems");

        LinkLegacyList();
        _company.AdoptLegacyPriceList(null).Should().BeFalse();
        _company.AdoptLegacyPriceList(Guid.Empty).Should().BeFalse();

        _company.PriceListId.Should().BeNull();
        _company.PriceListLegacyId.Should().Be(LegacyList);
    }

    [Fact]
    public void AdoptLegacyPriceList_laesst_die_Entscheidung_eines_Benutzers_in_Ruhe()
    {
        // Der Benutzer hat die nachgetragene Preisliste geleert: Der alte Schlüssel ist weg.
        LinkLegacyList();
        _company.AdoptLegacyPriceList(List);
        SetPriceList(null);

        var adopted = _company.AdoptLegacyPriceList(List);

        adopted.Should().BeFalse();
        _company.PriceListId.Should().BeNull();
    }

    // ---- Maske «Firma» -----------------------------------------------------

    [Fact]
    public async Task Update_speichert_die_Preisliste_und_Get_liefert_sie()
    {
        LinkLegacyList();
        var update = new UpdateCompanyHandler(_companies, Editor());

        var pending = await new GetCompanyHandler(_companies, Editor()).Handle(new GetCompany(), default);
        var updated = await update.Handle(
            new UpdateCompany(_company.Version, _company.IsLoginAllowed, _company.ToProfile() with { PriceListId = List }),
            default);
        var saved = await new GetCompanyHandler(_companies, Editor()).Handle(new GetCompany(), default);

        pending.Value.PriceListId.Should().BeNull();
        pending.Value.PriceListLegacyId.Should().Be(LegacyList, "die Maske zeigt damit den Hinweis auf die Preisliste des Altsystems");
        updated.IsSuccess.Should().BeTrue();
        saved.Value.PriceListId.Should().Be(List);
        saved.Value.PriceListLegacyId.Should().BeNull();
    }

    // ---- Standardpreislisten für die Preisfindung ----------------------------

    [Fact]
    public async Task Standardpreislisten_verlangen_nur_eine_Anmeldung()
    {
        SetPriceList(List);

        var result = await DefaultsHandler(SignedInOnly()).Handle(new GetCompanyPricingDefaults(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new CompanyPricingDefaultsDto(List, null, null, null, null, List, null));
    }

    [Fact]
    public async Task Standardpreislisten_ohne_Anmeldung_oder_ohne_Firma_werden_abgelehnt()
    {
        var anonymous = Substitute.For<ICurrentUser>();
        anonymous.IsAuthenticated.Returns(false);

        var withoutSignIn = await DefaultsHandler(anonymous).Handle(new GetCompanyPricingDefaults(), default);
        var withoutCompany = await DefaultsHandler(new StubCurrentUser(null)).Handle(new GetCompanyPricingDefaults(), default);

        withoutSignIn.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        withoutCompany.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Ohne_Preisliste_an_Firma_und_Bereich_ist_alles_leer()
    {
        var department = AddDepartment();

        var defaults = await DefaultsAsync(department.Id.Value);

        defaults.Should().Be(new CompanyPricingDefaultsDto(null, null, department.Id.Value, null, null, null, null));
    }

    [Fact]
    public async Task Der_Bereich_geht_der_Firma_vor()
    {
        SetPriceList(List);
        var department = AddDepartment(DepartmentList);

        var defaults = await DefaultsAsync(department.Id.Value);

        defaults.Should().Be(new CompanyPricingDefaultsDto(List, null, department.Id.Value, DepartmentList, null, DepartmentList, null));
    }

    [Fact]
    public async Task Ein_Bereich_ohne_Preisliste_faellt_auf_die_Firma_zurueck()
    {
        SetPriceList(List);
        var department = AddDepartment();

        var defaults = await DefaultsAsync(department.Id.Value);

        defaults.DepartmentId.Should().Be(department.Id.Value);
        defaults.DepartmentPriceListId.Should().BeNull();
        defaults.FallbackPriceListId.Should().Be(List);
    }

    [Fact]
    public async Task Alte_Schluessel_werden_mitgeliefert_solange_die_Preisliste_nicht_zugeordnet_ist()
    {
        LinkLegacyList();
        var department = AddDepartment(priceListLegacyId: DepartmentLegacyList);

        var forCompany = await DefaultsAsync();
        var forDepartment = await DefaultsAsync(department.Id.Value);

        forCompany.Should().Be(new CompanyPricingDefaultsDto(null, LegacyList, null, null, null, null, LegacyList));
        forDepartment.Should().Be(
            new CompanyPricingDefaultsDto(null, LegacyList, department.Id.Value, null, DepartmentLegacyList, null, DepartmentLegacyList));
    }

    [Fact]
    public async Task Ein_unbekannter_geloeschter_oder_fremder_Bereich_hat_keine_Preisliste()
    {
        SetPriceList(List);
        var deleted = AddDepartment(DepartmentList);
        deleted.MarkDeleted(Now, "test");
        var foreign = AddDepartment(DepartmentList, inCompany: TenantId.New());

        var unknown = await DefaultsAsync(Guid.NewGuid());
        var ofDeleted = await DefaultsAsync(deleted.Id.Value);
        var ofForeign = await DefaultsAsync(foreign.Id.Value);

        var companyOnly = new CompanyPricingDefaultsDto(List, null, null, null, null, List, null);
        unknown.Should().Be(companyOnly);
        ofDeleted.Should().Be(companyOnly);
        ofForeign.Should().Be(companyOnly);
    }
}
