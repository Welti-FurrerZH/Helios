using FluentAssertions;
using FluentResults;
using Helios.Api.Integration;
using Helios.Modules.Finance.Application.Currencies;
using Helios.Modules.Finance.Application.Vat;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Item.Application.Prices;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.SystemAdmin.Application.Companies;
using Helios.Shared.Application.Errors;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Order.Tasks;

/// <summary>
/// Adapter der Ports des Pakets «Etappe» des Auftrags (A4): Attrappe für <see cref="ISender"/>,
/// Adapter über ihren Port aus dem Container (Muster <c>UserNameLookupAdapterTests</c>).
/// </summary>
/// <remarks>
/// Bis die Zeilen des Pakets in <c>AddHeliosIntegration</c> eingetragen sind (Zusammenführung der
/// Welle), trägt der Test die Adapter nach dem Aufruf selbst ein; danach ist das ohne Wirkung, und
/// <see cref="Nach_der_Zusammenfuehrung_traegt_AddHeliosIntegration_die_Adapter_ein"/> prüft die Registrierung.
/// </remarks>
public sealed class OrderTaskAdapterTests : IDisposable
{
    private static readonly Guid ItemId = Guid.Parse("7b2e0000-0000-4000-8000-0000000004a1");
    private static readonly Guid VatCodeId = Guid.Parse("7b2e0000-0000-4000-8000-0000000004c1");
    private static readonly Guid CurrencyId = Guid.Parse("7b2e0000-0000-4000-8000-0000000004e1");
    private static readonly Guid PriceListId = Guid.Parse("7b2e0000-0000-4000-8000-0000000004f1");
    private static readonly Guid FallbackId = Guid.Parse("7b2e0000-0000-4000-8000-0000000004f2");
    private static readonly Guid DepartmentId = Guid.Parse("7b2e0000-0000-4000-8000-0000000004d1");
    private static readonly DateOnly Day = new(2026, 11, 25);

    private static readonly (Type Port, string Adapter)[] Adapters =
    [
        (typeof(IItemCatalog), "ItemCatalogAdapter"),
        (typeof(ICurrencyRates), "CurrencyRatesAdapter"),
        (typeof(IOrderPriceSource), "OrderPriceSourceAdapter"),
        (typeof(IOrderVatRates), "OrderVatRatesAdapter"),
    ];

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public OrderTaskAdapterTests()
    {
        var services = IntegrationTestServices.WithSender(_sender);
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());
        foreach (var (port, adapter) in Adapters)
        {
            services.Replace(ServiceDescriptor.Scoped(port, AdapterType(adapter)));
        }

        _provider = IntegrationTestServices.Build(services);
        _scope = _provider.CreateScope();
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private static Type AdapterType(string name) =>
        typeof(IntegrationRegistration).Assembly.GetType("Helios.Api.Integration.Order.Tasks." + name, throwOnError: true)!;

    private T Port<T>()
        where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();

    private static ItemOptionDto Item(bool isActive = true) =>
        new(ItemId, "D-100", "Möbelpacker", null, 2, false, null, 7, null, null, VatCodeId, null, null, null,
            IsDiscountAllowed: true, IsFlatPrice: false, IsOverwritable: true, HasSerialNumbers: false, IsWarehouseBox: false,
            PrintOnEmptyMaterialSlip: false, IsHelperItem: false, IsActive: isActive, Language: "fr");

    private static PriceQuoteDto Quote(bool hasPrice, decimal price) =>
        new(ItemId, Day, hasPrice, "Preisliste", PriceListId, "Standard", null, null, null, price, price, 1m, 1m, price, price, false, true, true);

    private void DefaultsAre(GetCompanyPricingDefaults query, Guid? fallbackId, int? fallbackLegacyId) =>
        _sender.Send(query, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(new CompanyPricingDefaultsDto(null, null, query.DepartmentId, null, null, fallbackId, fallbackLegacyId))));

    [Fact]
    public void Alle_Adapter_melden_verfuegbar()
    {
        Port<IItemCatalog>().IsAvailable.Should().BeTrue();
        Port<ICurrencyRates>().IsAvailable.Should().BeTrue();
        Port<IOrderPriceSource>().IsAvailable.Should().BeTrue();
        Port<IOrderVatRates>().IsAvailable.Should().BeTrue();
    }

    [Fact]
    public void Nach_der_Zusammenfuehrung_traegt_AddHeliosIntegration_die_Adapter_ein()
    {
        var services = IntegrationTestServices.WithSender(Substitute.For<ISender>());
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());

        foreach (var (port, adapter) in Adapters)
        {
            services.Should().ContainSingle(descriptor => descriptor.ServiceType == port)
                .Which.ImplementationType.Should().Be(AdapterType(adapter));
        }
    }

    // ---- Artikel ----------------------------------------------------------------------------

    [Fact]
    public async Task Artikel_in_der_Sprache_des_Auftrags_als_Momentaufnahme()
    {
        _sender.Send(new GetItemOption(ItemId, "fr"), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok(Item())));

        var item = await Port<IItemCatalog>().GetAsync(ItemId, "fr", CancellationToken.None);

        item.Should().Be(new ItemSnapshot(ItemId, "D-100", "Möbelpacker", 2, false, true, false, true, 7, VatCodeId));
    }

    [Fact]
    public async Task Ein_unbekannter_Artikel_ist_leer_ein_anderer_Fehler_bricht_ab()
    {
        _sender.Send(Arg.Any<GetItemOption>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<ItemOptionDto>(new NotFoundError("Artikel", ItemId))));

        (await Port<IItemCatalog>().GetAsync(ItemId, "de", CancellationToken.None)).Should().BeNull();

        _sender.Send(Arg.Any<GetItemOption>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<ItemOptionDto>(new UnauthorizedError())));
        var unexpected = () => Port<IItemCatalog>().GetAsync(ItemId, "de", CancellationToken.None);

        await unexpected.Should().ThrowAsync<InvalidOperationException>().WithMessage("*GetItemOption*");
    }

    [Fact]
    public async Task Preis_des_Katalogs_faellt_auf_die_Standardpreisliste_der_Firma_zurueck()
    {
        DefaultsAre(new GetCompanyPricingDefaults(), FallbackId, 17);
        _sender.Send(Arg.Any<FindItemPrice>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok(Quote(true, 95.5m))));

        var price = await Port<IItemCatalog>().FindUnitPriceAsync(ItemId, Day, PriceListId, CancellationToken.None);

        price.Should().Be(95.5m);
        await _sender.Received().Send(
            new FindItemPrice(ItemId, Day, PriceListId: PriceListId, FallbackPriceListId: FallbackId, FallbackPriceListLegacyId: 17),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ohne_Preis_oder_mit_verlorener_Preisliste_ist_der_Preis_des_Katalogs_0()
    {
        DefaultsAre(new GetCompanyPricingDefaults(), null, null);
        _sender.Send(Arg.Any<FindItemPrice>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok(Quote(false, 0m))));

        (await Port<IItemCatalog>().FindUnitPriceAsync(ItemId, Day, null, CancellationToken.None)).Should().Be(0m);

        _sender.Send(Arg.Any<FindItemPrice>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<PriceQuoteDto>(new BusinessRuleError("Die Preisliste ist nicht (mehr) vorhanden."))));

        (await Port<IItemCatalog>().FindUnitPriceAsync(ItemId, Day, PriceListId, CancellationToken.None)).Should().Be(0m);
    }

    // ---- Preisfindung mit Bereich -----------------------------------------------------------

    [Fact]
    public async Task Preisfindung_nimmt_die_Standardpreisliste_des_Bereichs()
    {
        DefaultsAre(new GetCompanyPricingDefaults(DepartmentId), FallbackId, null);
        _sender.Send(Arg.Any<FindItemPrice>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok(Quote(true, 12m))));

        var result = await Port<IOrderPriceSource>().FindPriceAsync(new OrderPriceRequest(ItemId, Day, PriceListId, DepartmentId), CancellationToken.None);

        result.Value.Should().Be(new OrderPriceQuote(true, 12m));
        await _sender.Received().Send(
            new FindItemPrice(ItemId, Day, PriceListId: PriceListId, FallbackPriceListId: FallbackId),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ein_Fehler_der_Preisfindung_geht_unveraendert_zurueck()
    {
        var error = new BusinessRuleError("Die Preisliste ist nicht (mehr) vorhanden.");
        DefaultsAre(new GetCompanyPricingDefaults(DepartmentId), null, null);
        _sender.Send(Arg.Any<FindItemPrice>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Fail<PriceQuoteDto>(error)));

        var result = await Port<IOrderPriceSource>().FindPriceAsync(new OrderPriceRequest(ItemId, Day, PriceListId, DepartmentId), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }

    // ---- Kurse ------------------------------------------------------------------------------

    [Fact]
    public async Task Kurs_am_Stichtag_aus_GetExchangeRate()
    {
        _sender.Send(new GetExchangeRate(CurrencyId, Day), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(new ExchangeRateOnDateDto(CurrencyId, "EUR", false, 0.9345m, Day, Day, true))));

        var rate = await Port<ICurrencyRates>().GetRateAsync(CurrencyId, Day, CancellationToken.None);

        rate.Should().Be(new CurrencyRate(CurrencyId, "EUR", 0.9345m, true));
    }

    [Fact]
    public async Task Ohne_gueltige_Periode_oder_ohne_Waehrung_gilt_Kurs_1()
    {
        _sender.Send(new GetExchangeRate(CurrencyId, Day), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(new ExchangeRateOnDateDto(CurrencyId, "EUR", false, 0.95m, null, null, false))));

        (await Port<ICurrencyRates>().GetRateAsync(CurrencyId, Day, CancellationToken.None))
            .Should().Be(new CurrencyRate(CurrencyId, "EUR", 1m, false));

        _sender.Send(new GetExchangeRate(CurrencyId, Day), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<ExchangeRateOnDateDto>(new NotFoundError("Währung", CurrencyId))));

        (await Port<ICurrencyRates>().GetRateAsync(CurrencyId, Day, CancellationToken.None))
            .Should().Be(new CurrencyRate(CurrencyId, string.Empty, 1m, false));
    }

    [Fact]
    public async Task Hauswaehrung_aus_der_Auswahlliste_ohne_Eintrag_leer()
    {
        var chf = Guid.NewGuid();
        IReadOnlyList<CurrencyOptionDto> options = [new(CurrencyId, "EUR – Euro", "EUR", false), new(chf, "CHF – Franken", "CHF", true)];
        _sender.Send(Arg.Any<ListCurrencyOptions>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok(options)));

        (await Port<ICurrencyRates>().GetBaseCurrencyAsync(CancellationToken.None)).Should().Be(new BaseCurrency(chf, "CHF"));

        IReadOnlyList<CurrencyOptionDto> none = [];
        _sender.Send(Arg.Any<ListCurrencyOptions>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok(none)));

        (await Port<ICurrencyRates>().GetBaseCurrencyAsync(CancellationToken.None)).Should().Be(new BaseCurrency(Guid.Empty, string.Empty));
    }

    // ---- MwSt. ------------------------------------------------------------------------------

    [Fact]
    public async Task MwSt_Saetze_aller_Codes_mit_einem_Aufruf_und_ohne_Satz_als_leer()
    {
        var withoutRate = Guid.NewGuid();
        IReadOnlyList<VatRateOnDateDto> rates =
        [
            new(VatCodeId, "Normal", "N", Day, Guid.NewGuid(), 8.1m, "N", new DateOnly(2024, 1, 1), null),
            new(withoutRate, "Alt", "A", Day, null, null, string.Empty, null, null),
        ];
        _sender.Send(new ListVatRatesOn(Day), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok(rates)));

        var result = await Port<IOrderVatRates>().GetRatesOnAsync(Day, CancellationToken.None);

        result.Value.Should().BeEquivalentTo(new Dictionary<Guid, decimal?> { [VatCodeId] = 8.1m, [withoutRate] = null });
        _sender.ReceivedCalls().Should().ContainSingle();
    }
}
