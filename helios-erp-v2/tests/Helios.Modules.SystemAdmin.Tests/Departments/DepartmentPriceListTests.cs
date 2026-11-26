using FluentAssertions;
using FluentValidation.TestHelper;
using Helios.Modules.SystemAdmin.Application.Departments;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Tests.Application;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Departments;

/// <summary>
/// «Preisliste» des Bereichs als Verweis auf die Maske «Artikelpreise»; daneben der Schlüssel des
/// Altsystems, aus dem die Datenübernahme den Verweis nachträgt.
/// </summary>
public sealed class DepartmentPriceListTests
{
    private const int LegacyList = 12;

    private static readonly DateTimeOffset Now = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid List = Guid.NewGuid();
    private static readonly Guid OtherList = Guid.NewGuid();

    private readonly TenantId _company = TenantId.New();
    private readonly FixedClock _clock = new(Now);
    private readonly InMemoryDepartmentRepository _repository;

    public DepartmentPriceListTests()
    {
        _repository = new InMemoryDepartmentRepository(_company, _clock);
    }

    private StubCurrentUser Editor() =>
        new(_company, DepartmentPermissions.View, DepartmentPermissions.Edit, DepartmentPermissions.Delete);

    private static DepartmentSettings Settings(Guid? priceListId = null, int? priceListLegacyId = null, string name = "Umzug Zürich") =>
        new(3, "ZH", name, PriceListLegacyId: priceListLegacyId, PriceListId: priceListId);

    /// <summary>Ein Bereich, wie die Datenübernahme ihn anlegt: nur mit dem Schlüssel des Altsystems.</summary>
    private static Department Imported() =>
        Department.Create(DepartmentId.New(), Settings(priceListLegacyId: LegacyList), null, legacyId: 30);

    private static DepartmentInput Input(Guid? priceListId = null, int? priceListLegacyId = null, string name = "Umzug Zürich") =>
        new(
            3,
            "ZH",
            name,
            IsSchedulingDepartment: false,
            Email: null,
            priceListLegacyId,
            DocumentPath: null,
            TemplatePath: null,
            SavePath: null,
            FirstPageTray: null,
            OtherPagesTray: null,
            HighValueQuotationText: null,
            Texts: null,
            Branches: null,
            Locations: null)
        {
            PriceListId = priceListId,
        };

    // ---- Domäne ----------------------------------------------------------

    [Fact]
    public void Create_uebernimmt_die_Preisliste()
    {
        var without = Department.Create(DepartmentId.New(), Settings());
        var with = Department.Create(DepartmentId.New(), Settings(List));

        without.PriceListId.Should().BeNull();
        without.PriceListLegacyId.Should().BeNull();
        with.PriceListId.Should().Be(List);
    }

    [Fact]
    public void Eine_leere_Id_ist_keine_Preisliste()
    {
        var act = () => Department.Create(DepartmentId.New(), Settings(Guid.Empty));

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.department.price_list_invalid");
    }

    [Fact]
    public void Waehlt_ein_Benutzer_eine_Preisliste_entfaellt_der_alte_Schluessel()
    {
        var department = Imported();

        // Die Maske gibt den gelesenen Schlüssel unverändert zurück.
        department.Change(Settings(List, LegacyList), null);

        department.PriceListId.Should().Be(List);
        department.PriceListLegacyId.Should().BeNull();
    }

    [Fact]
    public void Aendert_oder_leert_ein_Benutzer_die_nachgetragene_Preisliste_entfaellt_der_alte_Schluessel()
    {
        var changed = Imported();
        changed.AdoptLegacyPriceList(List);
        var cleared = Imported();
        cleared.AdoptLegacyPriceList(List);

        changed.Change(Settings(OtherList, LegacyList), null);
        cleared.Change(Settings(null, LegacyList), null);

        changed.PriceListId.Should().Be(OtherList);
        changed.PriceListLegacyId.Should().BeNull();
        cleared.PriceListId.Should().BeNull();
        cleared.PriceListLegacyId.Should().BeNull();
    }

    [Fact]
    public void Eine_Aenderung_an_anderen_Feldern_laesst_Preisliste_und_alten_Schluessel_stehen()
    {
        var pending = Imported();
        var adopted = Imported();
        adopted.AdoptLegacyPriceList(List);

        pending.Change(Settings(null, LegacyList, "Umzug Zürich Nord"), null);
        adopted.Change(Settings(List, LegacyList, "Umzug Zürich Nord"), null);

        pending.PriceListId.Should().BeNull();
        pending.PriceListLegacyId.Should().Be(LegacyList);
        adopted.PriceListId.Should().Be(List);
        adopted.PriceListLegacyId.Should().Be(LegacyList);
    }

    // ---- Nachtragen durch die Datenübernahme ---------------------------------

    [Fact]
    public void AdoptLegacyPriceList_traegt_die_Preisliste_ein_und_behaelt_den_alten_Schluessel()
    {
        var department = Imported();
        var revision = department.Revision;

        var adopted = department.AdoptLegacyPriceList(List);

        adopted.Should().BeTrue();
        department.PriceListId.Should().Be(List);
        department.PriceListLegacyId.Should().Be(LegacyList);
        department.Revision.Should().Be(revision + 1);
    }

    [Fact]
    public void AdoptLegacyPriceList_ist_wiederholbar_und_ueberschreibt_nichts()
    {
        var department = Imported();
        department.AdoptLegacyPriceList(List);
        var revision = department.Revision;

        var again = department.AdoptLegacyPriceList(OtherList);

        again.Should().BeFalse();
        department.PriceListId.Should().Be(List);
        department.Revision.Should().Be(revision);
    }

    [Fact]
    public void AdoptLegacyPriceList_ohne_alten_Schluessel_oder_ohne_Preisliste_aendert_nichts()
    {
        var withoutLegacy = Department.Create(DepartmentId.New(), Settings());
        var withLegacy = Imported();

        withoutLegacy.AdoptLegacyPriceList(List).Should().BeFalse();
        withLegacy.AdoptLegacyPriceList(null).Should().BeFalse();
        withLegacy.AdoptLegacyPriceList(Guid.Empty).Should().BeFalse();

        withoutLegacy.PriceListId.Should().BeNull();
        withLegacy.PriceListId.Should().BeNull();
        withLegacy.PriceListLegacyId.Should().Be(LegacyList);
    }

    [Fact]
    public void AdoptLegacyPriceList_laesst_die_Entscheidung_eines_Benutzers_in_Ruhe()
    {
        // Der Benutzer hat die nachgetragene Preisliste geleert: Der alte Schlüssel ist weg.
        var department = Imported();
        department.AdoptLegacyPriceList(List);
        department.Change(Settings(null, LegacyList), null);

        var adopted = department.AdoptLegacyPriceList(List);

        adopted.Should().BeFalse();
        department.PriceListId.Should().BeNull();
    }

    // ---- Befehle und Abfragen ----------------------------------------------

    [Fact]
    public async Task Create_und_Get_fuehren_die_Preisliste()
    {
        var create = new CreateDepartmentHandler(_repository, Editor(), _clock);

        var created = await create.Handle(new CreateDepartment(Input(List)), default);
        var read = await new GetDepartmentHandler(_repository, new StubCurrentUser(_company)).Handle(new GetDepartment(created.Value), default);

        created.IsSuccess.Should().BeTrue();
        read.IsSuccess.Should().BeTrue();
        read.Value.PriceListId.Should().Be(List);
        read.Value.PriceListLegacyId.Should().BeNull();
    }

    [Fact]
    public async Task Update_mit_neuer_Preisliste_leert_den_alten_Schluessel()
    {
        var department = Imported();
        await _repository.AddAsync(department);
        var handler = new UpdateDepartmentHandler(_repository, Editor(), _clock);

        var result = await handler.Handle(
            new UpdateDepartment(department.Id.Value, department.Version, Input(List, LegacyList)), default);

        result.IsSuccess.Should().BeTrue();
        department.PriceListId.Should().Be(List);
        department.PriceListLegacyId.Should().BeNull();
    }

    [Fact]
    public async Task Update_ohne_Aenderung_der_Preisliste_behaelt_den_alten_Schluessel()
    {
        var department = Imported();
        await _repository.AddAsync(department);
        var handler = new UpdateDepartmentHandler(_repository, Editor(), _clock);

        var result = await handler.Handle(
            new UpdateDepartment(department.Id.Value, department.Version, Input(null, LegacyList, "Umzug Zürich Nord")), default);

        result.IsSuccess.Should().BeTrue();
        department.Name.Should().Be("Umzug Zürich Nord");
        department.PriceListId.Should().BeNull();
        department.PriceListLegacyId.Should().Be(LegacyList);
    }

    [Fact]
    public async Task Auswahlliste_liefert_Preisliste_und_alten_Schluessel()
    {
        var adopted = Imported();
        adopted.AdoptLegacyPriceList(List);
        await _repository.AddAsync(adopted);
        var handler = new ListDepartmentOptionsHandler(_repository, new StubCurrentUser(_company));

        var result = await handler.Handle(new ListDepartmentOptions(), default);

        var option = result.Value.Should().ContainSingle().Subject;
        option.PriceListId.Should().Be(List);
        option.PriceListLegacyId.Should().Be(LegacyList);
    }

    [Fact]
    public void Validator_lehnt_eine_leere_Id_als_Preisliste_ab()
    {
        var validator = new DepartmentInputValidator();

        validator.TestValidate(Input(Guid.Empty))
            .ShouldHaveValidationErrorFor(input => input.PriceListId)
            .WithErrorMessage(DepartmentRules.PriceListInvalidMessage);
        validator.TestValidate(Input(List)).ShouldNotHaveValidationErrorFor(input => input.PriceListId);
        validator.TestValidate(Input()).ShouldNotHaveValidationErrorFor(input => input.PriceListId);
    }
}
