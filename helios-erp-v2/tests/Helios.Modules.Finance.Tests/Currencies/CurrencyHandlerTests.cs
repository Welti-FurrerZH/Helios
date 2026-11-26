using FluentAssertions;
using Helios.Modules.Finance.Application;
using Helios.Modules.Finance.Application.Currencies;
using Helios.Modules.Finance.Domain.Currencies;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;

namespace Helios.Modules.Finance.Tests.Currencies;

public sealed class CurrencyHandlerTests
{
    private static readonly DateOnly Today = new(2026, 11, 11);
    private static readonly DateOnly Jan1 = new(2026, 1, 1);
    private static readonly DateOnly Dec31 = new(2026, 12, 31);
    private static readonly DateTimeOffset Now = new(2026, 11, 11, 10, 0, 0, TimeSpan.Zero);

    private readonly InMemoryCurrencyRepository _repository = new();
    private readonly IDateTimeProvider _clock = Substitute.For<IDateTimeProvider>();

    public CurrencyHandlerTests()
    {
        _clock.Today.Returns(Today);
        _clock.UtcNow.Returns(Now);
    }

    private static ICurrentUser UserWith(params string[] permissions)
    {
        var user = Substitute.For<ICurrentUser>();
        user.UserName.Returns("anna");
        user.HasPermission(Arg.Any<string>()).Returns(call => permissions.Contains(call.Arg<string>()));
        return user;
    }

    private static ICurrentUser Editor() =>
        UserWith(FinancePermissions.Currencies.View, FinancePermissions.Currencies.Edit, FinancePermissions.Currencies.Delete);

    private async Task<CurrencyDefinition> SeedAsync(string name, string iso, params (decimal Rate, DateOnly From, DateOnly To)[] rates)
    {
        var currency = CurrencyDefinition.Create(CurrencyDefinitionId.New(), name, iso, iso, false, 1m, Jan1, Dec31);
        foreach (var (rate, from, to) in rates)
        {
            currency.AddRate(ExchangeRateId.New(), iso, rate, from, to);
        }

        await _repository.AddAsync(currency);
        return currency;
    }

    // ---- Anlegen ---------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Berechtigung_wird_abgelehnt()
    {
        var handler = new CreateCurrencyHandler(_repository, UserWith(FinancePermissions.Currencies.View));

        var result = await handler.Handle(new CreateCurrency("Euro", "EUR", "€", false, 0.94m, Jan1, Dec31), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_Waehrung_an()
    {
        var handler = new CreateCurrencyHandler(_repository, Editor());

        var result = await handler.Handle(new CreateCurrency("Euro", "eur", "€", false, 0.94m, Jan1, Dec31), default);

        result.IsSuccess.Should().BeTrue();
        var created = _repository.All.Should().ContainSingle().Subject;
        created.Id.Value.Should().Be(result.Value);
        created.IsoCode.Should().Be("EUR");
    }

    [Fact]
    public async Task Create_lehnt_doppelten_ISO_Code_ab()
    {
        await SeedAsync("Euro", "EUR");
        var handler = new CreateCurrencyHandler(_repository, Editor());

        var result = await handler.Handle(new CreateCurrency("Euro 2", " eur ", "€", false, 0.94m, Jan1, Dec31), default);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.AlreadyExists);
    }

    [Fact]
    public async Task Create_gibt_Regelverletzung_der_Domaene_als_Fehler_zurueck()
    {
        var handler = new CreateCurrencyHandler(_repository, Editor());

        var result = await handler.Handle(new CreateCurrency("Euro", "EURO", "€", false, 0.94m, Jan1, Dec31), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("finance.currency.iso_code_too_long");
    }

    // ---- Ändern ----------------------------------------------------------

    [Fact]
    public async Task Update_aendert_Waehrung()
    {
        var currency = await SeedAsync("Euro", "EUR");
        var handler = new UpdateCurrencyHandler(_repository, Editor());

        var result = await handler.Handle(
            new UpdateCurrency(currency.Id.Value, currency.Version, "Euro (EWU)", "EUR", "€", true, 0.95m, Jan1, Dec31), default);

        result.IsSuccess.Should().BeTrue();
        currency.Name.Should().Be("Euro (EWU)");
        currency.IsBaseCurrency.Should().BeTrue();
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Update_mit_veralteter_Version_meldet_Konflikt()
    {
        var currency = await SeedAsync("Euro", "EUR");
        var handler = new UpdateCurrencyHandler(_repository, Editor());

        var result = await handler.Handle(
            new UpdateCurrency(currency.Id.Value, currency.Version + 5, "Euro", "EUR", "€", false, 0.95m, Jan1, Dec31), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>()
            .Which.Code.Should().Be(ErrorCodes.Resource.Conflict);
        currency.Rate.Should().Be(1m, "die Währung bleibt unverändert");
    }

    [Fact]
    public async Task Update_unbekannter_Waehrung_meldet_nicht_gefunden()
    {
        var handler = new UpdateCurrencyHandler(_repository, Editor());

        var result = await handler.Handle(
            new UpdateCurrency(Guid.NewGuid(), 0, "Euro", "EUR", "€", false, 0.95m, Jan1, Dec31), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Update_darf_den_eigenen_ISO_Code_behalten_aber_keinen_fremden_uebernehmen()
    {
        var euro = await SeedAsync("Euro", "EUR");
        await SeedAsync("US Dollar", "USD");
        var handler = new UpdateCurrencyHandler(_repository, Editor());

        var same = await handler.Handle(
            new UpdateCurrency(euro.Id.Value, euro.Version, "Euro", "EUR", "€", false, 0.95m, Jan1, Dec31), default);
        var taken = await handler.Handle(
            new UpdateCurrency(euro.Id.Value, euro.Version, "Euro", "USD", "€", false, 0.95m, Jan1, Dec31), default);

        same.IsSuccess.Should().BeTrue();
        taken.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
    }

    // ---- Genau eine Hauswährung (Entscheid C-005) -------------------------

    private async Task<CurrencyDefinition> SeedBaseAsync(string name, string iso)
    {
        var currency = CurrencyDefinition.Create(CurrencyDefinitionId.New(), name, iso, iso, true, 1m, Jan1, Dec31);
        await _repository.AddAsync(currency);
        return currency;
    }

    [Fact]
    public async Task Update_macht_Waehrung_zur_Hauswaehrung_und_nimmt_der_bisherigen_das_Kennzeichen()
    {
        var franc = await SeedBaseAsync("Schweizer Franken", "CHF");
        var euro = await SeedAsync("Euro", "EUR");
        var dollar = await SeedAsync("US Dollar", "USD");
        var handler = new UpdateCurrencyHandler(_repository, Editor());

        var result = await handler.Handle(
            new UpdateCurrency(euro.Id.Value, euro.Version, "Euro", "EUR", "€", true, 1m, Jan1, Dec31), default);

        result.IsSuccess.Should().BeTrue();
        euro.IsBaseCurrency.Should().BeTrue();
        franc.IsBaseCurrency.Should().BeFalse("die bisherige Hauswährung gibt das Kennzeichen ab");
        dollar.IsBaseCurrency.Should().BeFalse();
        _repository.All.Should().ContainSingle(currency => currency.IsBaseCurrency);
        _repository.Updates.Should().Be(2, "beide Währungen werden im selben Speichervorgang geschrieben");
    }

    [Fact]
    public async Task Create_als_Hauswaehrung_nimmt_der_bisherigen_das_Kennzeichen()
    {
        var franc = await SeedBaseAsync("Schweizer Franken", "CHF");
        var handler = new CreateCurrencyHandler(_repository, Editor());

        var result = await handler.Handle(new CreateCurrency("Euro", "EUR", "€", true, 1m, Jan1, Dec31), default);

        result.IsSuccess.Should().BeTrue();
        franc.IsBaseCurrency.Should().BeFalse();
        _repository.All.Should().ContainSingle(currency => currency.IsBaseCurrency)
            .Which.Id.Value.Should().Be(result.Value);
    }

    [Fact]
    public async Task Create_ohne_Kennzeichen_laesst_die_Hauswaehrung_unberuehrt()
    {
        var franc = await SeedBaseAsync("Schweizer Franken", "CHF");
        var handler = new CreateCurrencyHandler(_repository, Editor());

        var result = await handler.Handle(new CreateCurrency("Euro", "EUR", "€", false, 1m, Jan1, Dec31), default);

        result.IsSuccess.Should().BeTrue();
        franc.IsBaseCurrency.Should().BeTrue();
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Create_mit_Regelverletzung_laesst_die_Hauswaehrung_unberuehrt()
    {
        var franc = await SeedBaseAsync("Schweizer Franken", "CHF");
        var handler = new CreateCurrencyHandler(_repository, Editor());

        var result = await handler.Handle(new CreateCurrency("Euro", "EURO", "€", true, 1m, Jan1, Dec31), default);

        result.IsFailed.Should().BeTrue();
        franc.IsBaseCurrency.Should().BeTrue();
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_kann_das_Kennzeichen_Hauswaehrung_nicht_abwaehlen()
    {
        var franc = await SeedBaseAsync("Schweizer Franken", "CHF");
        var handler = new UpdateCurrencyHandler(_repository, Editor());

        var result = await handler.Handle(
            new UpdateCurrency(franc.Id.Value, franc.Version, "Franken", "CHF", "Fr.", false, 1m, Jan1, Dec31), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(CurrencyDefinition.BaseCurrencyRequiredRule);
        error.Message.Should().Contain("zuerst eine andere Währung zur Hauswährung machen");
        franc.IsBaseCurrency.Should().BeTrue();
        franc.Name.Should().Be("Schweizer Franken", "die Währung bleibt unverändert");
        _repository.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Update_der_Hauswaehrung_mit_Kennzeichen_aendert_die_uebrigen_Angaben()
    {
        var franc = await SeedBaseAsync("Schweizer Franken", "CHF");
        var handler = new UpdateCurrencyHandler(_repository, Editor());

        var result = await handler.Handle(
            new UpdateCurrency(franc.Id.Value, franc.Version, "Franken", "CHF", "Fr.", true, 1m, Jan1, Dec31), default);

        result.IsSuccess.Should().BeTrue();
        franc.Name.Should().Be("Franken");
        franc.IsBaseCurrency.Should().BeTrue();
        _repository.Updates.Should().Be(1);
    }

    [Fact]
    public async Task DeleteCurrency_lehnt_die_Hauswaehrung_ab()
    {
        var franc = await SeedBaseAsync("Schweizer Franken", "CHF");
        franc.AddRate(ExchangeRateId.New(), "CHF", 1m, Jan1, Dec31);
        var handler = new DeleteCurrencyHandler(_repository, Editor(), _clock);

        var result = await handler.Handle(new DeleteCurrency(franc.Id.Value, franc.Version), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(CurrencyDefinition.BaseCurrencyNotDeletableRule);
        _repository.All.Should().ContainSingle();
        _repository.Removed.Should().BeEmpty();
        franc.ActiveRates.Should().ContainSingle("auch die Kursperioden bleiben erhalten");
    }

    [Fact]
    public async Task DeleteCurrency_der_frueheren_Hauswaehrung_ist_nach_dem_Wechsel_moeglich()
    {
        var franc = await SeedBaseAsync("Schweizer Franken", "CHF");
        var euro = await SeedAsync("Euro", "EUR");
        await new UpdateCurrencyHandler(_repository, Editor()).Handle(
            new UpdateCurrency(euro.Id.Value, euro.Version, "Euro", "EUR", "€", true, 1m, Jan1, Dec31), default);

        var result = await new DeleteCurrencyHandler(_repository, Editor(), _clock)
            .Handle(new DeleteCurrency(franc.Id.Value, franc.Version), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().ContainSingle().Which.Should().BeSameAs(euro);
    }

    // ---- Kursperioden ----------------------------------------------------

    [Fact]
    public async Task AddExchangeRate_verwendet_ISO_Code_als_Bezeichnung_wenn_keine_angegeben()
    {
        var currency = await SeedAsync("Euro", "EUR");
        var handler = new AddExchangeRateHandler(_repository, Editor());

        var result = await handler.Handle(new AddExchangeRate(currency.Id.Value, " ", 0.95m, Jan1, Dec31), default);

        result.IsSuccess.Should().BeTrue();
        var rate = currency.ActiveRates.Should().ContainSingle().Subject;
        rate.Id.Value.Should().Be(result.Value);
        rate.Label.Should().Be("EUR");
    }

    [Fact]
    public async Task AddExchangeRate_lehnt_Ueberschneidung_mit_Regelname_ab()
    {
        var currency = await SeedAsync("Euro", "EUR", (0.95m, Jan1, Dec31));
        var handler = new AddExchangeRateHandler(_repository, Editor());

        var result = await handler.Handle(new AddExchangeRate(currency.Id.Value, "EUR", 0.96m, new DateOnly(2026, 6, 1), Dec31), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("finance.currency.rate_period_overlap");
        currency.ActiveRates.Should().ContainSingle();
    }

    [Fact]
    public async Task UpdateExchangeRate_prueft_Version_und_Existenz()
    {
        var currency = await SeedAsync("Euro", "EUR", (0.95m, Jan1, Dec31));
        var rate = currency.ActiveRates.Single();
        var handler = new UpdateExchangeRateHandler(_repository, Editor());

        var stale = await handler.Handle(
            new UpdateExchangeRate(currency.Id.Value, rate.Id.Value, rate.Version + 1, "EUR", 0.97m, Jan1, Dec31), default);
        var unknown = await handler.Handle(
            new UpdateExchangeRate(currency.Id.Value, Guid.NewGuid(), 0, "EUR", 0.97m, Jan1, Dec31), default);
        var ok = await handler.Handle(
            new UpdateExchangeRate(currency.Id.Value, rate.Id.Value, rate.Version, "EUR", 0.97m, Jan1, Dec31), default);

        stale.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        ok.IsSuccess.Should().BeTrue();
        rate.Rate.Should().Be(0.97m);
    }

    [Fact]
    public async Task DeleteExchangeRate_braucht_Loeschrecht_und_behaelt_die_Historie()
    {
        var currency = await SeedAsync("Euro", "EUR", (0.95m, Jan1, Dec31));
        var rate = currency.ActiveRates.Single();
        var command = new DeleteExchangeRate(currency.Id.Value, rate.Id.Value, rate.Version);

        var denied = await new DeleteExchangeRateHandler(
            _repository, UserWith(FinancePermissions.Currencies.Edit), _clock).Handle(command, default);
        var done = await new DeleteExchangeRateHandler(_repository, Editor(), _clock).Handle(command, default);

        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        done.IsSuccess.Should().BeTrue();
        currency.ActiveRates.Should().BeEmpty();
        var deleted = currency.Rates.Should().ContainSingle().Subject;
        deleted.DeletedBy.Should().Be("anna");
        deleted.DeletedAt.Should().Be(Now);
    }

    // ---- Löschen ---------------------------------------------------------

    [Fact]
    public async Task DeleteCurrency_entfernt_Waehrung_und_loescht_ihre_Kursperioden()
    {
        var currency = await SeedAsync("Euro", "EUR", (0.95m, Jan1, Dec31));
        var handler = new DeleteCurrencyHandler(_repository, Editor(), _clock);

        var result = await handler.Handle(new DeleteCurrency(currency.Id.Value, currency.Version), default);

        result.IsSuccess.Should().BeTrue();
        _repository.All.Should().BeEmpty();
        _repository.Removed.Should().ContainSingle().Which.Should().BeSameAs(currency);
        currency.ActiveRates.Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteCurrency_ohne_Loeschrecht_wird_abgelehnt()
    {
        var currency = await SeedAsync("Euro", "EUR");
        var handler = new DeleteCurrencyHandler(_repository, UserWith(FinancePermissions.Currencies.Edit), _clock);

        var result = await handler.Handle(new DeleteCurrency(currency.Id.Value, currency.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _repository.All.Should().ContainSingle();
    }

    // ---- Abfragen --------------------------------------------------------

    [Fact]
    public async Task List_sortiert_nach_Bezeichnung_und_liefert_den_Kurs_am_Stichtag()
    {
        await SeedAsync("US Dollar", "USD", (0.84m, Jan1, Dec31));
        await SeedAsync("Euro", "EUR", (0.95m, Jan1, new DateOnly(2026, 6, 30)), (0.94m, new DateOnly(2026, 7, 1), Dec31));
        await SeedAsync("Schweizer Franken", "CHF");
        var handler = new ListCurrenciesHandler(_repository, Editor(), _clock);

        var today = await handler.Handle(new ListCurrencies(), default);
        var spring = await handler.Handle(new ListCurrencies(new DateOnly(2026, 3, 1)), default);

        today.Value.Select(c => c.IsoCode).Should().Equal("EUR", "CHF", "USD");
        today.Value[0].CurrentRate.Should().Be(0.94m, "ohne Stichtag gilt das heutige Datum");
        today.Value[0].Rates.Select(r => r.Rate).Should().Equal(0.95m, 0.94m);
        today.Value[1].CurrentRate.Should().Be(0m, "ohne gültige Periode liefert das Altsystem 0");
        spring.Value[0].CurrentRate.Should().Be(0.95m);
    }

    [Fact]
    public async Task Abfragen_brauchen_Leserecht()
    {
        var currency = await SeedAsync("Euro", "EUR");
        var nobody = UserWith();

        var list = await new ListCurrenciesHandler(_repository, nobody, _clock).Handle(new ListCurrencies(), default);
        var single = await new GetCurrencyHandler(_repository, nobody, _clock).Handle(new GetCurrency(currency.Id.Value), default);

        list.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        single.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Get_liefert_Waehrung_oder_nicht_gefunden()
    {
        var currency = await SeedAsync("Euro", "EUR", (0.95m, Jan1, Dec31));
        var handler = new GetCurrencyHandler(_repository, Editor(), _clock);

        var found = await handler.Handle(new GetCurrency(currency.Id.Value), default);
        var missing = await handler.Handle(new GetCurrency(Guid.NewGuid()), default);

        found.Value.Name.Should().Be("Euro");
        found.Value.CurrentRate.Should().Be(0.95m);
        missing.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // ---- Validierung -----------------------------------------------------

    [Fact]
    public void Validator_verlangt_Bezeichnung_gueltigen_Kurs_und_gueltigen_Zeitraum()
    {
        var validator = new CreateCurrencyValidator();

        validator.Validate(new CreateCurrency("Euro", "EUR", "€", false, 0.94m, Jan1, Dec31)).IsValid.Should().BeTrue();
        validator.Validate(new CreateCurrency(" ", "EUR", "€", false, 0.94m, Jan1, Dec31))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(CreateCurrency.Name));
        validator.Validate(new CreateCurrency("Euro", "EUR", "€", false, 0m, Jan1, Dec31))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(CreateCurrency.Rate));
        validator.Validate(new CreateCurrency("Euro", "EUR", "€", false, 0.94m, Dec31, Jan1))
            .Errors.Should().ContainSingle(e => e.PropertyName == nameof(CreateCurrency.ValidTo))
            .Which.ErrorMessage.Should().Be(CurrencyRules.ValidityMessage);
    }

    [Fact]
    public void Validator_fuer_Kursperioden_prueft_Kurs_und_Zeitraum()
    {
        var validator = new AddExchangeRateValidator();

        validator.Validate(new AddExchangeRate(Guid.NewGuid(), "EUR", 0.0001m, Jan1, Jan1)).IsValid.Should().BeTrue();
        validator.Validate(new AddExchangeRate(Guid.NewGuid(), "EUR", 0.00001m, Jan1, Jan1)).IsValid.Should().BeFalse();
        validator.Validate(new AddExchangeRate(Guid.Empty, "EUR", 1m, Jan1, Jan1)).IsValid.Should().BeFalse();
        validator.Validate(new AddExchangeRate(Guid.NewGuid(), "EUR", 1m, Dec31, Jan1)).IsValid.Should().BeFalse();
    }

    private sealed class InMemoryCurrencyRepository : ICurrencyDefinitionRepository
    {
        private readonly List<CurrencyDefinition> _items = [];

        public IReadOnlyList<CurrencyDefinition> All => _items;

        public List<CurrencyDefinition> Removed { get; } = [];

        public int Updates { get; private set; }

        public Task<CurrencyDefinition?> GetByIdAsync(CurrencyDefinitionId id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_items.FirstOrDefault(currency => currency.Id == id));

        public Task AddAsync(CurrencyDefinition entity, CancellationToken cancellationToken = default)
        {
            _items.Add(entity);
            return Task.CompletedTask;
        }

        public void Update(CurrencyDefinition entity) => Updates++;

        public void Remove(CurrencyDefinition entity)
        {
            _items.Remove(entity);
            Removed.Add(entity);
        }

        public Task<bool> ExistsAsync(CurrencyDefinitionId id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_items.Any(currency => currency.Id == id));

        public Task<IReadOnlyList<CurrencyDefinition>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CurrencyDefinition>>(_items.ToList());
    }
}
