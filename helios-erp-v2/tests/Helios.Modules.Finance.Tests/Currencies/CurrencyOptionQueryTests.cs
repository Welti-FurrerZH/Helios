using FluentAssertions;
using Helios.Modules.Finance.Application.Currencies;
using Helios.Modules.Finance.Domain.Currencies;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;

namespace Helios.Modules.Finance.Tests.Currencies;

public sealed class CurrencyOptionQueryTests
{
    private static readonly DateOnly Jan1 = new(2026, 1, 1);
    private static readonly DateOnly Dec31 = new(2026, 12, 31);

    private readonly OptionCurrencyRepository _repository = new();

    /// <summary>Benutzer ohne jede Berechtigung; angemeldet oder nicht.</summary>
    private static ICurrentUser UserWithoutRights(bool authenticated)
    {
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(authenticated);
        user.HasPermission(Arg.Any<string>()).Returns(false);
        return user;
    }

    private CurrencyDefinition Seed(string name, string iso, bool isBaseCurrency = false)
    {
        var currency = CurrencyDefinition.Create(CurrencyDefinitionId.New(), name, iso, iso, isBaseCurrency, 1m, Jan1, Dec31);
        _repository.Items.Add(currency);
        return currency;
    }

    [Fact]
    public async Task Options_verlangt_nur_eine_Anmeldung()
    {
        var chf = Seed("Schweizer Franken", "CHF", isBaseCurrency: true);
        var handler = new ListCurrencyOptionsHandler(_repository, UserWithoutRights(authenticated: true));

        var result = await handler.Handle(new ListCurrencyOptions(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().ContainSingle().Which.Should().Be(
            new CurrencyOptionDto(chf.Id.Value, "CHF – Schweizer Franken", "CHF", true));
    }

    [Fact]
    public async Task Options_ohne_Anmeldung_wird_abgelehnt()
    {
        Seed("Euro", "EUR");
        var handler = new ListCurrencyOptionsHandler(_repository, UserWithoutRights(authenticated: false));

        var result = await handler.Handle(new ListCurrencyOptions(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Options_sortiert_nach_Bezeichnung_und_kennzeichnet_die_Hauswaehrung()
    {
        Seed("US-Dollar", "USD");
        Seed("Schweizer Franken", "CHF", isBaseCurrency: true);
        Seed("euro", "EUR");
        var handler = new ListCurrencyOptionsHandler(_repository, UserWithoutRights(authenticated: true));

        var result = await handler.Handle(new ListCurrencyOptions(), default);

        result.Value.Select(option => option.IsoCode).Should().Equal("EUR", "CHF", "USD");
        result.Value.Where(option => option.IsBaseCurrency).Select(option => option.IsoCode).Should().Equal("CHF");
    }

    [Fact]
    public async Task Options_beschriftet_eine_Waehrung_ohne_ISO_Code_nur_mit_der_Bezeichnung()
    {
        Seed("WIR", string.Empty);
        var handler = new ListCurrencyOptionsHandler(_repository, UserWithoutRights(authenticated: true));

        var result = await handler.Handle(new ListCurrencyOptions(), default);

        var option = result.Value.Should().ContainSingle().Subject;
        option.Label.Should().Be("WIR");
        option.IsoCode.Should().BeEmpty();
    }

    /// <summary>Wie das echte Repository: es liefert nur, was nicht gelöscht ist.</summary>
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
