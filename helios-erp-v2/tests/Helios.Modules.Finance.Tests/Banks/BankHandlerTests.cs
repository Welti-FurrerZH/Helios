using FluentAssertions;
using Helios.Modules.Finance.Application.Banks;
using Helios.Modules.Finance.Domain.Banks;
using Helios.Modules.Finance.Domain.Currencies;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;

namespace Helios.Modules.Finance.Tests.Banks;

public sealed class BankHandlerTests
{
    private static readonly DateOnly Jan1 = new(2026, 1, 1);
    private static readonly DateOnly Dec31 = new(2026, 12, 31);

    private readonly InMemoryBankRepository _banks = new();
    private readonly InMemoryCurrencyRepository _currencies = new();

    private static ICurrentUser UserWith(params string[] permissions)
    {
        var user = Substitute.For<ICurrentUser>();
        user.UserName.Returns("anna");
        user.HasPermission(Arg.Any<string>()).Returns(call => permissions.Contains(call.Arg<string>()));
        return user;
    }

    private static ICurrentUser Editor() => UserWith(BankPermissions.View, BankPermissions.Edit, BankPermissions.Delete);

    private static BankInput Input(string name = "Zürcher Kantonalbank", Guid? currencyId = null) =>
        new()
        {
            Name = name,
            AccountHolder = "Muster Transport AG",
            City = "Zürich",
            CurrencyId = currencyId,
            Iban = "CH93 0076 2011 6238 5295 7",
            Bic = "zkbkchzz80a",
        };

    private async Task<CurrencyDefinition> SeedCurrencyAsync(string name, string iso)
    {
        var currency = CurrencyDefinition.Create(CurrencyDefinitionId.New(), name, iso, iso, false, 1m, Jan1, Dec31);
        await _currencies.AddAsync(currency);
        return currency;
    }

    private async Task<Bank> SeedBankAsync(string name, string city = "Zürich", CurrencyDefinitionId? currencyId = null)
    {
        var bank = Bank.Create(
            BankId.New(),
            new BankDetails { Name = name, City = city, CurrencyId = currencyId, Iban = BankTests.ValidIban });
        await _banks.AddAsync(bank);
        return bank;
    }

    // ---- Anlegen ---------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Berechtigung_wird_abgelehnt()
    {
        var handler = new CreateBankHandler(_banks, _currencies, UserWith(BankPermissions.View));

        var result = await handler.Handle(new CreateBank(Input()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _banks.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_Bank_an_und_speichert_die_IBAN_ohne_Leerzeichen()
    {
        var chf = await SeedCurrencyAsync("Schweizer Franken", "CHF");
        var handler = new CreateBankHandler(_banks, _currencies, Editor());

        var result = await handler.Handle(new CreateBank(Input(currencyId: chf.Id.Value)), default);

        result.IsSuccess.Should().BeTrue();
        var created = _banks.All.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.Iban.Should().Be(BankTests.ValidIban);
        created.Bic.Should().Be("ZKBKCHZZ80A");
        created.CurrencyId.Should().Be(chf.Id);
    }

    [Fact]
    public async Task Create_ohne_Waehrung_ist_erlaubt()
    {
        var handler = new CreateBankHandler(_banks, _currencies, Editor());

        var result = await handler.Handle(new CreateBank(Input()), default);

        result.IsSuccess.Should().BeTrue();
        _banks.All.Should().ContainSingle().Which.CurrencyId.Should().BeNull();
    }

    [Fact]
    public async Task Create_lehnt_unbekannte_oder_geloeschte_Waehrung_beim_Feld_ab()
    {
        var deleted = await SeedCurrencyAsync("Euro", "EUR");
        _currencies.Remove(deleted);
        var handler = new CreateBankHandler(_banks, _currencies, Editor());

        var unknown = await handler.Handle(new CreateBank(Input(currencyId: Guid.NewGuid())), default);
        var gone = await handler.Handle(new CreateBank(Input(currencyId: deleted.Id.Value)), default);

        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>()
            .Which.PropertyName.Should().Be(nameof(BankInput.CurrencyId));
        gone.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>();
        _banks.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_gibt_Regelverletzung_der_Domaene_als_Fehler_zurueck_ohne_die_IBAN_zu_nennen()
    {
        var handler = new CreateBankHandler(_banks, _currencies, Editor());

        var result = await handler.Handle(
            new CreateBank(Input() with { Iban = "CH93 0076 2011 6238 5295 8" }), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("finance.bank.iban_invalid");
        error.Message.Should().NotContain("5295");
        _banks.All.Should().BeEmpty();
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_aendert_Bank()
    {
        var eur = await SeedCurrencyAsync("Euro", "EUR");
        var bank = await SeedBankAsync("ZKB");
        var handler = new UpdateBankHandler(_banks, _currencies, Editor());

        var result = await handler.Handle(
            new UpdateBank(
                bank.Id.Value,
                bank.Version,
                Input("Zürcher Kantonalbank", eur.Id.Value) with { QrIban = "CH44 3199 9123 0008 8901 2", UseQrReference = true }),
            default);

        result.IsSuccess.Should().BeTrue();
        bank.Name.Should().Be("Zürcher Kantonalbank");
        bank.CurrencyId.Should().Be(eur.Id);
        bank.QrIban.Should().Be(BankTests.ValidQrIban);
        bank.UseQrReference.Should().BeTrue();
        _banks.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_mit_veralteter_Version_meldet_Konflikt()
    {
        var bank = await SeedBankAsync("ZKB");
        var handler = new UpdateBankHandler(_banks, _currencies, Editor());

        var result = await handler.Handle(new UpdateBank(bank.Id.Value, bank.Version + 5, Input("Andere Bank")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        bank.Name.Should().Be("ZKB", "die Bank bleibt unverändert");
        _banks.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_unbekannter_Bank_meldet_nicht_gefunden()
    {
        var handler = new UpdateBankHandler(_banks, _currencies, Editor());

        var result = await handler.Handle(new UpdateBank(Guid.NewGuid(), 0, Input()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Update_ohne_Berechtigung_wird_abgelehnt()
    {
        var bank = await SeedBankAsync("ZKB");
        var handler = new UpdateBankHandler(_banks, _currencies, UserWith(BankPermissions.View, BankPermissions.Delete));

        var result = await handler.Handle(new UpdateBank(bank.Id.Value, bank.Version, Input("Andere Bank")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        bank.Name.Should().Be("ZKB");
    }

    [Fact]
    public async Task Update_lehnt_geloeschte_Waehrung_und_Regelverletzung_ab()
    {
        var eur = await SeedCurrencyAsync("Euro", "EUR");
        var bank = await SeedBankAsync("ZKB", currencyId: eur.Id);
        _currencies.Remove(eur);
        var handler = new UpdateBankHandler(_banks, _currencies, Editor());

        var goneCurrency = await handler.Handle(
            new UpdateBank(bank.Id.Value, bank.Version, Input("ZKB", eur.Id.Value)), default);
        var wrongBic = await handler.Handle(
            new UpdateBank(bank.Id.Value, bank.Version, Input("ZKB") with { Bic = "ZKB" }), default);

        goneCurrency.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>()
            .Which.PropertyName.Should().Be(nameof(BankInput.CurrencyId));
        var error = wrongBic.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("finance.bank.bic_invalid");
        bank.Bic.Should().BeEmpty();
        _banks.Updates.Should().Be(0);
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task Delete_entfernt_die_Bank()
    {
        var bank = await SeedBankAsync("ZKB");
        var handler = new DeleteBankHandler(_banks, Editor());

        var result = await handler.Handle(new DeleteBank(bank.Id.Value, bank.Version), default);

        result.IsSuccess.Should().BeTrue();
        _banks.All.Should().BeEmpty();
        _banks.Removed.Should().ContainSingle().Which.Should().BeSameAs(bank);
    }

    [Fact]
    public async Task Delete_braucht_Loeschrecht_passende_Version_und_eine_vorhandene_Bank()
    {
        var bank = await SeedBankAsync("ZKB");

        var denied = await new DeleteBankHandler(_banks, UserWith(BankPermissions.View, BankPermissions.Edit))
            .Handle(new DeleteBank(bank.Id.Value, bank.Version), default);
        var stale = await new DeleteBankHandler(_banks, Editor())
            .Handle(new DeleteBank(bank.Id.Value, bank.Version + 1), default);
        var unknown = await new DeleteBankHandler(_banks, Editor())
            .Handle(new DeleteBank(Guid.NewGuid(), 0), default);

        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        stale.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _banks.All.Should().ContainSingle();
    }

    // ---- Abfragen --------------------------------------------------------

    [Fact]
    public async Task List_sortiert_nach_Name_und_Ort_und_liefert_Waehrung_und_formatierte_IBAN()
    {
        var chf = await SeedCurrencyAsync("Schweizer Franken", "CHF");
        var gone = await SeedCurrencyAsync("Euro", "EUR");
        await SeedBankAsync("UBS", "Zürich", chf.Id);
        await SeedBankAsync("UBS", "Basel", gone.Id);
        await SeedBankAsync("Credit Suisse");
        _currencies.Remove(gone);
        var handler = new ListBanksHandler(_banks, _currencies, UserWith(BankPermissions.View));

        var result = await handler.Handle(new ListBanks(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(bank => $"{bank.Name}/{bank.City}").Should().Equal("Credit Suisse/Zürich", "UBS/Basel", "UBS/Zürich");
        result.Value[0].CurrencyId.Should().BeNull();
        result.Value[0].CurrencyIsoCode.Should().BeEmpty();
        result.Value[1].CurrencyId.Should().Be(gone.Id.Value, "der Verweis auf die gelöschte Währung bleibt sichtbar");
        result.Value[1].CurrencyIsoCode.Should().BeEmpty();
        result.Value[2].CurrencyIsoCode.Should().Be("CHF");
        result.Value[2].CurrencyName.Should().Be("Schweizer Franken");
        result.Value[2].Iban.Should().Be(BankTests.ValidIban);
        result.Value[2].IbanFormatted.Should().Be("CH93 0076 2011 6238 5295 7");
    }

    [Fact]
    public async Task Abfragen_brauchen_Leserecht()
    {
        var bank = await SeedBankAsync("ZKB");
        var nobody = UserWith(BankPermissions.Edit, BankPermissions.Delete);

        var list = await new ListBanksHandler(_banks, _currencies, nobody).Handle(new ListBanks(), default);
        var single = await new GetBankHandler(_banks, _currencies, nobody).Handle(new GetBank(bank.Id.Value), default);

        list.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        single.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Get_liefert_Bank_oder_nicht_gefunden()
    {
        var chf = await SeedCurrencyAsync("Schweizer Franken", "CHF");
        var bank = await SeedBankAsync("ZKB", currencyId: chf.Id);
        var handler = new GetBankHandler(_banks, _currencies, Editor());

        var found = await handler.Handle(new GetBank(bank.Id.Value), default);
        var missing = await handler.Handle(new GetBank(Guid.NewGuid()), default);

        found.Value.Name.Should().Be("ZKB");
        found.Value.CurrencyIsoCode.Should().Be("CHF");
        found.Value.Version.Should().Be(bank.Version);
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Validierung -----------------------------------------------------

    [Fact]
    public void Validator_meldet_jeden_Verstoss_beim_Feld_und_ohne_den_eingegebenen_Wert()
    {
        var validator = new CreateBankValidator();

        validator.Validate(new CreateBank(Input())).IsValid.Should().BeTrue();

        var result = validator.Validate(new CreateBank(Input(" ") with
        {
            Iban = "CH93 0076 2011 6238 5295 8",
            QrIban = "CH93 0076 2011 6238 5295 7",
            Bic = "ZKB",
            ClearingNumber = -1,
        }));

        result.Errors.Select(failure => failure.PropertyName).Should().BeEquivalentTo(
            nameof(BankInput.Name),
            nameof(BankInput.Iban),
            nameof(BankInput.QrIban),
            nameof(BankInput.Bic),
            nameof(BankInput.ClearingNumber));
        result.Errors.Should().OnlyContain(failure => failure.AttemptedValue == null);
        result.Errors.Should().OnlyContain(failure => !failure.ErrorMessage.Contains("5295", StringComparison.Ordinal));
    }

    [Fact]
    public void Validator_fuer_Aendern_und_Loeschen_verlangt_eine_Id()
    {
        new UpdateBankValidator().Validate(new UpdateBank(Guid.Empty, 0, Input()))
            .Errors.Should().ContainSingle(failure => failure.PropertyName == nameof(UpdateBank.Id));
        new UpdateBankValidator().Validate(new UpdateBank(Guid.NewGuid(), 0, Input())).IsValid.Should().BeTrue();
        new DeleteBankValidator().Validate(new DeleteBank(Guid.Empty, 0)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Textform_der_Befehle_nennt_keine_Kontoangaben()
    {
        var text = new CreateBank(Input()).ToString();

        text.Should().Contain("Zürcher Kantonalbank");
        text.Should().NotContain("5295");
        text.Should().NotContain("zkbkchzz80a");
    }

    private sealed class InMemoryBankRepository : IBankRepository
    {
        private readonly List<Bank> _items = [];

        public IReadOnlyList<Bank> All => _items;

        public List<Bank> Removed { get; } = [];

        public int Updates { get; private set; }

        public Task<Bank?> GetByIdAsync(BankId id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_items.FirstOrDefault(bank => bank.Id == id));

        public Task AddAsync(Bank entity, CancellationToken cancellationToken = default)
        {
            _items.Add(entity);
            return Task.CompletedTask;
        }

        public void Update(Bank entity) => Updates++;

        public void Remove(Bank entity)
        {
            _items.Remove(entity);
            Removed.Add(entity);
        }

        public Task<bool> ExistsAsync(BankId id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_items.Any(bank => bank.Id == id));

        public Task<IReadOnlyList<Bank>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Bank>>(_items.ToList());
    }

    /// <summary>Wie das echte Repository: gelöschte Währungen sind nicht mehr sichtbar.</summary>
    private sealed class InMemoryCurrencyRepository : ICurrencyDefinitionRepository
    {
        private readonly List<CurrencyDefinition> _items = [];

        public Task<CurrencyDefinition?> GetByIdAsync(CurrencyDefinitionId id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_items.FirstOrDefault(currency => currency.Id == id));

        public Task AddAsync(CurrencyDefinition entity, CancellationToken cancellationToken = default)
        {
            _items.Add(entity);
            return Task.CompletedTask;
        }

        public void Update(CurrencyDefinition entity)
        {
        }

        public void Remove(CurrencyDefinition entity) => _items.Remove(entity);

        public Task<bool> ExistsAsync(CurrencyDefinitionId id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_items.Any(currency => currency.Id == id));

        public Task<IReadOnlyList<CurrencyDefinition>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CurrencyDefinition>>(_items.ToList());
    }
}
