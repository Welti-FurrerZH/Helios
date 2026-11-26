using FluentAssertions;
using Helios.Modules.Finance.Application.Banks;
using Helios.Modules.Finance.Domain.Banks;
using Helios.Modules.Finance.Domain.Currencies;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;

namespace Helios.Modules.Finance.Tests.Banks;

public sealed class BankOptionQueryTests
{
    private static readonly DateOnly Jan1 = new(2026, 1, 1);
    private static readonly DateOnly Dec31 = new(2026, 12, 31);

    private readonly OptionBankRepository _banks = new();
    private readonly OptionCurrencyRepository _currencies = new();

    /// <summary>Benutzer ohne jede Berechtigung; angemeldet oder nicht.</summary>
    private static ICurrentUser UserWithoutRights(bool authenticated)
    {
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(authenticated);
        user.HasPermission(Arg.Any<string>()).Returns(false);
        return user;
    }

    private CurrencyDefinition SeedCurrency(string name, string iso)
    {
        var currency = CurrencyDefinition.Create(CurrencyDefinitionId.New(), name, iso, iso, false, 1m, Jan1, Dec31);
        _currencies.Items.Add(currency);
        return currency;
    }

    private Bank SeedBank(string name, string city = "", CurrencyDefinitionId? currencyId = null)
    {
        var bank = Bank.Create(
            BankId.New(),
            new BankDetails
            {
                Name = name,
                City = city,
                CurrencyId = currencyId,
                AccountNumber = "1100-4711.220",
                Iban = BankTests.ValidIban,
                QrIban = BankTests.ValidQrIban,
            });
        _banks.Items.Add(bank);
        return bank;
    }

    private ListBankOptionsHandler Handler(bool authenticated = true) =>
        new(_banks, _currencies, UserWithoutRights(authenticated));

    [Fact]
    public async Task Options_verlangt_nur_eine_Anmeldung()
    {
        var chf = SeedCurrency("Schweizer Franken", "CHF");
        var bank = SeedBank("Zürcher Kantonalbank", "Zürich", chf.Id);

        var result = await Handler().Handle(new ListBankOptions(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().ContainSingle().Which.Should().Be(
            new BankOptionDto(bank.Id.Value, "Zürcher Kantonalbank · Zürich · CHF", "Zürcher Kantonalbank", "Zürich · CHF"));
    }

    [Fact]
    public async Task Options_ohne_Anmeldung_wird_abgelehnt()
    {
        SeedBank("ZKB");

        var result = await Handler(authenticated: false).Handle(new ListBankOptions(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Options_enthaelt_keine_Kontoangaben()
    {
        var chf = SeedCurrency("Schweizer Franken", "CHF");
        SeedBank("Zürcher Kantonalbank", "Zürich", chf.Id);

        var result = await Handler().Handle(new ListBankOptions(), default);

        var option = result.Value.Should().ContainSingle().Subject;
        var texts = new[] { option.Label, option.Name, option.Hint, option.ToString() };
        texts.Should().OnlyContain(text => !text.Contains(BankTests.ValidIban, StringComparison.Ordinal));
        texts.Should().OnlyContain(text => !text.Contains(BankTests.ValidQrIban, StringComparison.Ordinal));
        texts.Should().OnlyContain(text => !text.Contains("4711", StringComparison.Ordinal));
        typeof(BankOptionDto).GetProperties().Select(property => property.Name)
            .Should().BeEquivalentTo("Id", "Label", "Name", "Hint");
    }

    [Fact]
    public async Task Options_sortiert_nach_Name_und_Ort()
    {
        SeedBank("UBS", "Zürich");
        SeedBank("ZKB", "Zürich");
        SeedBank("UBS", "Basel");

        var result = await Handler().Handle(new ListBankOptions(), default);

        result.Value.Select(option => option.Label).Should().Equal("UBS · Basel", "UBS · Zürich", "ZKB · Zürich");
    }

    [Fact]
    public async Task Options_laesst_fehlende_Teile_der_Kurzangabe_weg()
    {
        var eur = SeedCurrency("Euro", "EUR");
        var gone = SeedCurrency("US-Dollar", "USD");
        _currencies.Items.Remove(gone);
        SeedBank("A ohne alles");
        SeedBank("B nur Währung", currencyId: eur.Id);
        SeedBank("C gelöschte Währung", "Bern", gone.Id);

        var result = await Handler().Handle(new ListBankOptions(), default);

        result.Value.Select(option => option.Label).Should().Equal(
            "A ohne alles",
            "B nur Währung · EUR",
            "C gelöschte Währung · Bern");
        result.Value[0].Hint.Should().BeEmpty();
    }

    /// <summary>Wie das echte Repository: es liefert nur, was nicht gelöscht ist.</summary>
    private sealed class OptionBankRepository : IBankRepository
    {
        public List<Bank> Items { get; } = [];

        public Task<Bank?> GetByIdAsync(BankId id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(bank => bank.Id == id));

        public Task AddAsync(Bank entity, CancellationToken cancellationToken = default)
        {
            Items.Add(entity);
            return Task.CompletedTask;
        }

        public void Update(Bank entity)
        {
        }

        public void Remove(Bank entity) => Items.Remove(entity);

        public Task<bool> ExistsAsync(BankId id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.Any(bank => bank.Id == id));

        public Task<IReadOnlyList<Bank>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Bank>>(Items.ToList());
    }

    private sealed class OptionCurrencyRepository : ICurrencyDefinitionRepository
    {
        public List<CurrencyDefinition> Items { get; } = [];

        public Task<CurrencyDefinition?> GetByIdAsync(CurrencyDefinitionId id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.FirstOrDefault(currency => currency.Id == id));

        public Task AddAsync(CurrencyDefinition entity, CancellationToken cancellationToken = default)
        {
            Items.Add(entity);
            return Task.CompletedTask;
        }

        public void Update(CurrencyDefinition entity)
        {
        }

        public void Remove(CurrencyDefinition entity) => Items.Remove(entity);

        public Task<bool> ExistsAsync(CurrencyDefinitionId id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.Any(currency => currency.Id == id));

        public Task<IReadOnlyList<CurrencyDefinition>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CurrencyDefinition>>(Items.ToList());
    }
}
