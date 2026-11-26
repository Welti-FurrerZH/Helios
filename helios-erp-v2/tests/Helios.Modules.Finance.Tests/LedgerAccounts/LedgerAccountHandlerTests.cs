using FluentAssertions;
using FluentValidation.TestHelper;
using Helios.Modules.Finance.Application.LedgerAccounts;
using Helios.Modules.Finance.Domain.LedgerAccounts;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Finance.Tests.LedgerAccounts;

public sealed class LedgerAccountHandlerTests
{
    private const int Revenue = 1;
    private const int Wage = 2;

    private static readonly Guid Transport = Guid.Parse("0197a000-0000-7000-8000-000000000001");
    private static readonly Guid Storage = Guid.Parse("0197a000-0000-7000-8000-000000000002");

    private readonly InMemoryLedgerAccountRepository _repository = new();

    private async Task<LedgerAccount> SeedAsync(string number, string description, int typeNumber = Revenue, Guid? departmentId = null, int? legacyId = null)
    {
        var account = LedgerAccount.Create(LedgerAccountId.New(), number, description, typeNumber, departmentId, legacyId);
        await _repository.AddAsync(account);
        return account;
    }

    // ---- Anlegen ---------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var handler = new CreateLedgerAccountHandler(_repository, FakeLedgerUser.Reader());

        var result = await handler.Handle(new CreateLedgerAccount("3400", "Ertrag", Revenue, null), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_Konto_an_und_gibt_seine_Id_zurueck()
    {
        var handler = new CreateLedgerAccountHandler(_repository, FakeLedgerUser.Editor());

        var result = await handler.Handle(new CreateLedgerAccount(" 3400 ", " Ertrag Transporte ", Revenue, Transport), default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.AccountNumber.Should().Be("3400");
        created.Description.Should().Be("Ertrag Transporte");
        created.TypeNumber.Should().Be(Revenue);
        created.DepartmentId.Should().Be(Transport);
        created.LegacyId.Should().BeNull();
    }

    [Fact]
    public async Task Create_lehnt_gleiche_Kontonummer_im_selben_Bereich_und_Typ_ab()
    {
        await SeedAsync("3400", "Ertrag", Revenue, Transport);
        var handler = new CreateLedgerAccountHandler(_repository, FakeLedgerUser.Editor());

        var result = await handler.Handle(new CreateLedgerAccount("  3400 ", "Noch einmal", Revenue, Transport), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
        _repository.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Create_lehnt_gleiche_Kontonummer_ohne_Bereich_ab()
    {
        await SeedAsync("3400", "Ertrag", Revenue, null);
        var handler = new CreateLedgerAccountHandler(_repository, FakeLedgerUser.Editor());

        var result = await handler.Handle(new CreateLedgerAccount("3400", "Noch einmal", Revenue, null), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
    }

    [Fact]
    public async Task Create_erlaubt_dieselbe_Kontonummer_in_anderem_Bereich_oder_Typ()
    {
        await SeedAsync("3400", "Ertrag", Revenue, Transport);
        var handler = new CreateLedgerAccountHandler(_repository, FakeLedgerUser.Editor());

        var otherDepartment = await handler.Handle(new CreateLedgerAccount("3400", "Ertrag Lager", Revenue, Storage), default);
        var noDepartment = await handler.Handle(new CreateLedgerAccount("3400", "Ertrag allgemein", Revenue, null), default);
        var otherType = await handler.Handle(new CreateLedgerAccount("3400", "Lohnart", Wage, Transport), default);

        otherDepartment.IsSuccess.Should().BeTrue();
        noDepartment.IsSuccess.Should().BeTrue();
        otherType.IsSuccess.Should().BeTrue();
        _repository.All.Should().HaveCount(4);
    }

    [Fact]
    public async Task Create_gibt_Regelverletzung_der_Domaene_als_Fehler_zurueck()
    {
        var handler = new CreateLedgerAccountHandler(_repository, FakeLedgerUser.Editor());

        var tooLong = await handler.Handle(
            new CreateLedgerAccount(new string('1', LedgerAccount.AccountNumberMaxLength + 1), "Ertrag", Revenue, null), default);
        var negative = await handler.Handle(new CreateLedgerAccount("3400", "Ertrag", -1, null), default);
        var emptyDepartment = await handler.Handle(new CreateLedgerAccount("3400", "Ertrag", Revenue, Guid.Empty), default);

        var error = tooLong.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("finance.ledgeraccount.account_number_too_long");
        error = negative.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("finance.ledgeraccount.type_negative");
        error = emptyDepartment.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("finance.ledgeraccount.department_empty");
        _repository.All.Should().BeEmpty();
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var account = await SeedAsync("3400", "Ertrag");
        var handler = new UpdateLedgerAccountHandler(_repository, FakeLedgerUser.Reader());

        var result = await handler.Handle(
            new UpdateLedgerAccount(account.Id.Value, account.Version, "6200", "Aufwand", Wage, Storage), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        account.AccountNumber.Should().Be("3400");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_aendert_alle_Angaben()
    {
        var account = await SeedAsync("3400", "Ertrag", Revenue, Transport);
        var handler = new UpdateLedgerAccountHandler(_repository, FakeLedgerUser.Editor());

        var result = await handler.Handle(
            new UpdateLedgerAccount(account.Id.Value, account.Version, "6200", "Aufwand", Wage, null), default);

        result.IsSuccess.Should().BeTrue();
        account.AccountNumber.Should().Be("6200");
        account.Description.Should().Be("Aufwand");
        account.TypeNumber.Should().Be(Wage);
        account.DepartmentId.Should().BeNull();
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_mit_veralteter_Version_meldet_Konflikt()
    {
        var account = await SeedAsync("3400", "Ertrag");
        var handler = new UpdateLedgerAccountHandler(_repository, FakeLedgerUser.Editor());

        var result = await handler.Handle(
            new UpdateLedgerAccount(account.Id.Value, account.Version + 5, "6200", "Aufwand", Revenue, null), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        account.AccountNumber.Should().Be("3400", "das Konto bleibt unverändert");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_unbekannten_Kontos_meldet_nicht_gefunden()
    {
        var handler = new UpdateLedgerAccountHandler(_repository, FakeLedgerUser.Editor());

        var result = await handler.Handle(new UpdateLedgerAccount(Guid.NewGuid(), 0, "3400", "Ertrag", Revenue, null), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Update_darf_die_eigene_Kontonummer_behalten_aber_keine_fremde_uebernehmen()
    {
        var revenue = await SeedAsync("3400", "Ertrag", Revenue, Transport);
        await SeedAsync("3410", "Ertrag Lager", Revenue, Transport);
        await SeedAsync("3420", "Ertrag Umzug", Revenue, Storage);
        var handler = new UpdateLedgerAccountHandler(_repository, FakeLedgerUser.Editor());

        var same = await handler.Handle(
            new UpdateLedgerAccount(revenue.Id.Value, revenue.Version, "3400", "Ertrag Transporte", Revenue, Transport), default);
        var foreign = await handler.Handle(
            new UpdateLedgerAccount(revenue.Id.Value, revenue.Version, "3410", "Ertrag Transporte", Revenue, Transport), default);
        var otherDepartment = await handler.Handle(
            new UpdateLedgerAccount(revenue.Id.Value, revenue.Version, "3420", "Ertrag Transporte", Revenue, Transport), default);

        same.IsSuccess.Should().BeTrue();
        foreign.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
        otherDepartment.IsSuccess.Should().BeTrue("dieselbe Kontonummer darf es in einem anderen Bereich geben");
        revenue.AccountNumber.Should().Be("3420");
    }

    [Fact]
    public async Task Update_in_einen_Bereich_mit_derselben_Kontonummer_wird_abgelehnt()
    {
        var transport = await SeedAsync("3400", "Ertrag", Revenue, Transport);
        await SeedAsync("3400", "Ertrag", Revenue, Storage);
        var handler = new UpdateLedgerAccountHandler(_repository, FakeLedgerUser.Editor());

        var result = await handler.Handle(
            new UpdateLedgerAccount(transport.Id.Value, transport.Version, "3400", "Ertrag", Revenue, Storage), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
        transport.DepartmentId.Should().Be(Transport);
    }

    [Fact]
    public async Task Update_gibt_Regelverletzung_der_Domaene_als_Fehler_zurueck()
    {
        var account = await SeedAsync("3400", "Ertrag");
        var handler = new UpdateLedgerAccountHandler(_repository, FakeLedgerUser.Editor());

        var result = await handler.Handle(
            new UpdateLedgerAccount(account.Id.Value, account.Version, "3400", new string('x', LedgerAccount.DescriptionMaxLength + 1), Revenue, null),
            default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("finance.ledgeraccount.description_too_long");
        account.Description.Should().Be("Ertrag");
        _repository.Updates.Should().Be(0);
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_ohne_Loeschrecht_wird_abgelehnt()
    {
        var account = await SeedAsync("3400", "Ertrag");
        var editorWithoutDelete = new FakeLedgerUser(LedgerAccountPermissions.View, LedgerAccountPermissions.Edit);
        var handler = new DeleteLedgerAccountHandler(_repository, editorWithoutDelete);

        var result = await handler.Handle(new DeleteLedgerAccount(account.Id.Value, account.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_entfernt_das_Konto()
    {
        var account = await SeedAsync("3400", "Ertrag");
        var handler = new DeleteLedgerAccountHandler(_repository, FakeLedgerUser.Editor());

        var result = await handler.Handle(new DeleteLedgerAccount(account.Id.Value, account.Version), default);

        result.IsSuccess.Should().BeTrue();
        _repository.Removed.Should().ContainSingle().Which.Should().BeSameAs(account);
    }

    [Fact]
    public async Task Delete_mit_veralteter_Version_meldet_Konflikt()
    {
        var account = await SeedAsync("3400", "Ertrag");
        var handler = new DeleteLedgerAccountHandler(_repository, FakeLedgerUser.Editor());

        var result = await handler.Handle(new DeleteLedgerAccount(account.Id.Value, account.Version + 1), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        _repository.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_unbekannten_Kontos_meldet_nicht_gefunden()
    {
        var handler = new DeleteLedgerAccountHandler(_repository, FakeLedgerUser.Editor());

        var result = await handler.Handle(new DeleteLedgerAccount(Guid.NewGuid(), 0), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Lesen -----------------------------------------------------------

    [Fact]
    public async Task List_ohne_Leserecht_wird_abgelehnt()
    {
        await SeedAsync("3400", "Ertrag");
        var handler = new ListLedgerAccountsHandler(_repository, FakeLedgerUser.WithoutPermissions());

        var result = await handler.Handle(new ListLedgerAccounts(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task List_liefert_alle_Konten_nach_Kontonummer_sortiert()
    {
        await SeedAsync("6200", "Aufwand", Wage, Storage);
        await SeedAsync("3400", "Ertrag", Revenue, Transport, legacyId: 42);
        await SeedAsync("3400", "Ertrag allgemein", Revenue, null);
        var handler = new ListLedgerAccountsHandler(_repository, FakeLedgerUser.Reader());

        var result = await handler.Handle(new ListLedgerAccounts(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(account => account.Description).Should().Equal("Ertrag", "Ertrag allgemein", "Aufwand");
        var first = result.Value[0];
        first.AccountNumber.Should().Be("3400");
        first.TypeNumber.Should().Be(Revenue);
        first.DepartmentId.Should().Be(Transport);
        first.LegacyId.Should().Be(42);
    }

    [Fact]
    public async Task Get_liefert_das_Konto_oder_nicht_gefunden()
    {
        var account = await SeedAsync("3400", "Ertrag", Revenue, Transport);
        var handler = new GetLedgerAccountHandler(_repository, FakeLedgerUser.Reader());

        var found = await handler.Handle(new GetLedgerAccount(account.Id.Value), default);
        var missing = await handler.Handle(new GetLedgerAccount(Guid.NewGuid()), default);

        found.Value.Id.Should().Be(account.Id.Value);
        found.Value.Version.Should().Be(account.Version);
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Get_ohne_Leserecht_wird_abgelehnt()
    {
        var account = await SeedAsync("3400", "Ertrag");
        var handler = new GetLedgerAccountHandler(_repository, FakeLedgerUser.WithoutPermissions());

        var result = await handler.Handle(new GetLedgerAccount(account.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    // ---- Auswahlliste für andere Masken ----------------------------------

    [Fact]
    public async Task Options_verlangt_eine_Anmeldung_aber_kein_Recht_auf_die_Maske()
    {
        await SeedAsync("3400", "Ertrag");

        var anonymous = await new ListLedgerAccountOptionsHandler(_repository, FakeLedgerUser.Anonymous())
            .Handle(new ListLedgerAccountOptions(), default);
        var signedIn = await new ListLedgerAccountOptionsHandler(_repository, FakeLedgerUser.WithoutPermissions())
            .Handle(new ListLedgerAccountOptions(), default);

        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        signedIn.IsSuccess.Should().BeTrue();
        signedIn.Value.Should().ContainSingle();
    }

    [Fact]
    public async Task Options_filtert_nach_Bereich_und_Typ()
    {
        await SeedAsync("3400", "Ertrag Transport", Revenue, Transport);
        await SeedAsync("3410", "Ertrag Lager", Revenue, Storage);
        await SeedAsync("3420", "Ertrag allgemein", Revenue, null);
        await SeedAsync("5000", "Lohnart Transport", Wage, Transport);
        var handler = new ListLedgerAccountOptionsHandler(_repository, FakeLedgerUser.WithoutPermissions());

        var all = await handler.Handle(new ListLedgerAccountOptions(), default);
        var transport = await handler.Handle(new ListLedgerAccountOptions(Transport), default);
        var revenue = await handler.Handle(new ListLedgerAccountOptions(TypeNumber: Revenue), default);
        var both = await handler.Handle(new ListLedgerAccountOptions(Transport, Revenue), default);

        all.Value.Select(option => option.AccountNumber).Should().Equal("3400", "3410", "3420", "5000");
        transport.Value.Select(option => option.AccountNumber).Should().Equal(
            new[] { "3400", "5000" }, "Konten ohne Bereich gehören wie im Altsystem nicht zu einem Bereich");
        revenue.Value.Select(option => option.AccountNumber).Should().Equal("3400", "3410", "3420");
        both.Value.Select(option => option.AccountNumber).Should().Equal("3400");
    }

    // ---- Eingabeprüfung --------------------------------------------------

    [Fact]
    public void Validator_verlangt_Kontonummer_und_gueltige_Form()
    {
        var validator = new CreateLedgerAccountValidator();

        var result = validator.TestValidate(new CreateLedgerAccount("  ", new string('x', LedgerAccount.DescriptionMaxLength + 1), -1, Guid.Empty));

        result.ShouldHaveValidationErrorFor(command => command.AccountNumber);
        result.ShouldHaveValidationErrorFor(command => command.Description);
        result.ShouldHaveValidationErrorFor(command => command.TypeNumber);
        result.ShouldHaveValidationErrorFor(command => command.DepartmentId);
    }

    [Fact]
    public void Validator_laesst_gueltige_Eingaben_durch()
    {
        var create = new CreateLedgerAccountValidator().TestValidate(new CreateLedgerAccount("3400", null, 0, null));
        var update = new UpdateLedgerAccountValidator().TestValidate(
            new UpdateLedgerAccount(Guid.NewGuid(), 1, "3400", "Ertrag", Revenue, Transport));

        create.ShouldNotHaveAnyValidationErrors();
        update.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validator_fuer_Aendern_und_Loeschen_verlangt_eine_Id()
    {
        var update = new UpdateLedgerAccountValidator().TestValidate(new UpdateLedgerAccount(Guid.Empty, 1, "3400", null, 0, null));
        var delete = new DeleteLedgerAccountValidator().TestValidate(new DeleteLedgerAccount(Guid.Empty, 1));

        update.ShouldHaveValidationErrorFor(command => command.Id);
        delete.ShouldHaveValidationErrorFor(command => command.Id);
    }
}
