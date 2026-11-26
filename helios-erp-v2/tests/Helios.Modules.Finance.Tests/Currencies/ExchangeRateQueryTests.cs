using FluentAssertions;
using Helios.Modules.Finance.Application.Currencies;
using Helios.Modules.Finance.Domain.Currencies;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;

namespace Helios.Modules.Finance.Tests.Currencies;

public sealed class ExchangeRateQueryTests
{
    private static readonly DateOnly Jan1 = new(2026, 1, 1);
    private static readonly DateOnly Jun30 = new(2026, 6, 30);
    private static readonly DateOnly Jul1 = new(2026, 7, 1);
    private static readonly DateOnly Sep30 = new(2026, 9, 30);
    private static readonly DateOnly Nov1 = new(2026, 11, 1);
    private static readonly DateOnly Dec31 = new(2026, 12, 31);
    private static readonly DateTimeOffset Now = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

    /// <summary>Kurs, den die Währung selbst führt (Feld «Kurs» der Währung).</summary>
    private const decimal OwnRate = 0.95m;

    private readonly RateCurrencyRepository _repository = new();

    /// <summary>Benutzer ohne jede Berechtigung; angemeldet oder nicht.</summary>
    private static ICurrentUser UserWithoutRights(bool authenticated = true)
    {
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(authenticated);
        user.HasPermission(Arg.Any<string>()).Returns(false);
        return user;
    }

    private CurrencyDefinition Seed(string iso, bool isBaseCurrency, params (decimal Rate, DateOnly From, DateOnly To)[] rates)
    {
        var currency = CurrencyDefinition.Create(
            CurrencyDefinitionId.New(), $"Währung {iso}", iso, iso, isBaseCurrency, isBaseCurrency ? 1m : OwnRate, Jan1, Dec31);
        foreach (var (rate, from, to) in rates)
        {
            currency.AddRate(ExchangeRateId.New(), iso, rate, from, to);
        }

        _repository.Items.Add(currency);
        return currency;
    }

    private async Task<ExchangeRateOnDateDto> RateAsync(CurrencyDefinition currency, DateOnly date)
    {
        var handler = new GetExchangeRateHandler(_repository, UserWithoutRights());
        var result = await handler.Handle(new GetExchangeRate(currency.Id.Value, date), default);
        result.IsSuccess.Should().BeTrue();
        return result.Value;
    }

    // ---- Berechtigung und Eingabe ------------------------------------------

    [Fact]
    public async Task Kurs_verlangt_nur_eine_Anmeldung()
    {
        var eur = Seed("EUR", false, (0.9437m, Jan1, Dec31));
        var handler = new GetExchangeRateHandler(_repository, UserWithoutRights(authenticated: true));

        var result = await handler.Handle(new GetExchangeRate(eur.Id.Value, Nov1), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new ExchangeRateOnDateDto(eur.Id.Value, "EUR", false, 0.9437m, Jan1, Dec31, true));
    }

    [Fact]
    public async Task Kurs_ohne_Anmeldung_wird_abgelehnt()
    {
        var eur = Seed("EUR", false, (0.94m, Jan1, Dec31));
        var handler = new GetExchangeRateHandler(_repository, UserWithoutRights(authenticated: false));

        var result = await handler.Handle(new GetExchangeRate(eur.Id.Value, Nov1), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Kurs_einer_unbekannten_Waehrung_meldet_nicht_gefunden()
    {
        var handler = new GetExchangeRateHandler(_repository, UserWithoutRights());

        var result = await handler.Handle(new GetExchangeRate(Guid.NewGuid(), Nov1), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Kurs_ohne_Stichtag_wird_als_Eingabefehler_abgelehnt()
    {
        var eur = Seed("EUR", false, (0.94m, Jan1, Dec31));
        var handler = new GetExchangeRateHandler(_repository, UserWithoutRights());

        var result = await handler.Handle(new GetExchangeRate(eur.Id.Value, default), default);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>().Subject;
        error.PropertyName.Should().Be("Date");
        error.Message.Should().Be(GetExchangeRateHandler.DateRequiredMessage);
    }

    // ---- Regel -------------------------------------------------------------

    [Fact]
    public async Task Hauswaehrung_hat_immer_den_Kurs_1()
    {
        // Auch eine Kursperiode und ein eigener Kurs ändern daran nichts.
        var chf = Seed("CHF", true, (1.2345m, Jan1, Dec31));

        var rate = await RateAsync(chf, Nov1);

        rate.Should().Be(new ExchangeRateOnDateDto(chf.Id.Value, "CHF", true, 1m, null, null, true));
    }

    [Fact]
    public async Task Hauswaehrung_hat_den_Kurs_1_auch_ausserhalb_jeder_Periode()
    {
        var chf = Seed("CHF", true);

        var rate = await RateAsync(chf, new DateOnly(1999, 1, 1));

        rate.Rate.Should().Be(1m);
        rate.Found.Should().BeTrue();
    }

    [Fact]
    public async Task Beide_Grenztage_einer_Periode_gehoeren_dazu()
    {
        var eur = Seed("EUR", false, (0.9437m, Jul1, Sep30));

        var first = await RateAsync(eur, Jul1);
        var last = await RateAsync(eur, Sep30);

        first.Should().Be(new ExchangeRateOnDateDto(eur.Id.Value, "EUR", false, 0.9437m, Jul1, Sep30, true));
        last.Should().Be(first);
    }

    [Fact]
    public async Task Der_Tag_vor_und_der_Tag_nach_einer_Periode_gehoeren_nicht_dazu()
    {
        var eur = Seed("EUR", false, (0.9437m, Jul1, Sep30));

        var before = await RateAsync(eur, Jun30);
        var after = await RateAsync(eur, Sep30.AddDays(1));

        before.Found.Should().BeFalse();
        after.Found.Should().BeFalse();
    }

    [Fact]
    public async Task Ohne_Periode_zum_Stichtag_gilt_der_Kurs_der_Waehrung_als_Rueckfall()
    {
        var eur = Seed("EUR", false, (0.9437m, Jul1, Sep30));

        var rate = await RateAsync(eur, Nov1);

        rate.Should().Be(new ExchangeRateOnDateDto(eur.Id.Value, "EUR", false, OwnRate, null, null, false));
    }

    [Fact]
    public async Task Waehrung_ganz_ohne_Perioden_liefert_den_eigenen_Kurs_als_Rueckfall()
    {
        var usd = Seed("USD", false);

        var rate = await RateAsync(usd, Nov1);

        rate.Found.Should().BeFalse();
        rate.Rate.Should().Be(OwnRate);
        rate.ValidFrom.Should().BeNull();
        rate.ValidTo.Should().BeNull();
    }

    [Fact]
    public async Task Von_mehreren_Perioden_gilt_jene_die_den_Stichtag_einschliesst()
    {
        // Das Altsystem sucht mit «ab <= Stichtag ODER bis >= Stichtag» und träfe hier jede Periode.
        var eur = Seed("EUR", false, (0.91m, Jan1, Jun30), (0.94m, Jul1, Sep30), (0.97m, Nov1, Dec31));

        (await RateAsync(eur, Jun30)).Rate.Should().Be(0.91m);
        (await RateAsync(eur, Jul1)).Rate.Should().Be(0.94m);
        (await RateAsync(eur, Dec31)).Rate.Should().Be(0.97m);

        // Lücke zwischen zwei Perioden: keine gilt.
        var gap = await RateAsync(eur, new DateOnly(2026, 10, 15));
        gap.Found.Should().BeFalse();
        gap.Rate.Should().Be(OwnRate);
    }

    [Fact]
    public async Task Eine_geloeschte_Periode_gilt_nicht()
    {
        var eur = Seed("EUR", false, (0.9437m, Jan1, Dec31));
        eur.RemoveRate(eur.ActiveRates.Single().Id, Now, "tester");

        var rate = await RateAsync(eur, Nov1);

        rate.Found.Should().BeFalse();
        rate.Rate.Should().Be(OwnRate);
    }

    [Fact]
    public async Task Der_Kurs_behaelt_alle_Stellen()
    {
        var jpy = Seed("JPY", false, (0.0053m, Jan1, Dec31));

        var rate = await RateAsync(jpy, Nov1);

        rate.Rate.Should().Be(0.0053m);
    }

    /// <summary>Wie das echte Repository: es liefert nur, was nicht gelöscht ist.</summary>
    private sealed class RateCurrencyRepository : ICurrencyDefinitionRepository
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
