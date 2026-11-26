using FluentAssertions;
using FluentResults;
using Helios.Api.Integration;
using Helios.Modules.Customer.Application.Customers;
using Helios.Modules.Finance.Application.Currencies;
using Helios.Modules.Finance.Application.Vat;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Item.Application.Prices;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.SystemAdmin.Application.Companies;
using Helios.Shared.Application.Errors;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Quotation.OfferPositions;

/// <summary>
/// Adapter der Ports des Pakets «Positionen, Preise, Summen» der Offerte: Attrappe für
/// <see cref="ISender"/>, Adapter über ihren Port aus dem Container (Muster
/// <c>UserNameLookupAdapterTests</c>). Setzt die Zeilen des Pakets in <c>AddHeliosIntegration</c> voraus.
/// </summary>
public sealed class OfferPositionAdapterTests : IDisposable
{
    private static readonly Guid ItemId = Guid.Parse("7b2e0000-0000-4000-8000-000000000001");
    private static readonly Guid OtherItemId = Guid.Parse("7b2e0000-0000-4000-8000-000000000002");
    private static readonly Guid VatCodeId = Guid.Parse("7b2e0000-0000-4000-8000-0000000000c1");
    private static readonly Guid CurrencyId = Guid.Parse("7b2e0000-0000-4000-8000-0000000000e1");
    private static readonly Guid PriceListId = Guid.Parse("7b2e0000-0000-4000-8000-0000000000f1");
    private static readonly DateOnly Day = new(2026, 11, 25);

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public OfferPositionAdapterTests()
    {
        var services = IntegrationTestServices.WithSender(_sender);
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());
        _provider = IntegrationTestServices.Build(services);
        _scope = _provider.CreateScope();
    }

    private T Port<T>()
        where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private static ItemOptionDto Item(Guid id, string number) =>
        new(id, number, "Umzugskarton", null, 1, false, null, 4, null, null, VatCodeId, null, null, null,
            IsDiscountAllowed: true, IsFlatPrice: false, IsOverwritable: true, HasSerialNumbers: false, IsWarehouseBox: false,
            PrintOnEmptyMaterialSlip: false, IsHelperItem: false, IsActive: true, Language: "fr");

    // ---- Artikel ----------------------------------------------------------------------------

    [Fact]
    public void Alle_Adapter_melden_verfuegbar()
    {
        Port<IOfferItemCatalog>().IsAvailable.Should().BeTrue();
        Port<IOfferPriceSource>().IsAvailable.Should().BeTrue();
        Port<IOfferVatRates>().IsAvailable.Should().BeTrue();
        Port<IOfferCurrencyRates>().IsAvailable.Should().BeTrue();
    }

    [Fact]
    public async Task Artikel_werden_in_der_Sprache_der_Offerte_gelesen_und_unbekannte_fehlen()
    {
        _sender.Send(new GetItemOption(ItemId, "fr"), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(Item(ItemId, "K-1"))));
        _sender.Send(new GetItemOption(OtherItemId, "fr"), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<ItemOptionDto>(new NotFoundError("Artikel", OtherItemId))));

        var result = await Port<IOfferItemCatalog>().GetItemsAsync([ItemId, OtherItemId, ItemId], "fr", CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().ContainSingle().Which.Should().Be(
            new OfferCatalogItem(ItemId, "K-1", "Umzugskarton", 1, false, 4, VatCodeId, true, false, true, false));
        _sender.ReceivedCalls().Should().HaveCount(2, "jeder Artikel einmal");
    }

    [Fact]
    public async Task Ein_anderer_Fehler_der_Artikelabfrage_geht_unveraendert_zurueck()
    {
        var error = new UnauthorizedError();
        _sender.Send(Arg.Any<GetItemOption>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<ItemOptionDto>(error)));

        var result = await Port<IOfferItemCatalog>().GetItemsAsync([ItemId], "de", CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }

    // ---- Preise -----------------------------------------------------------------------------

    [Fact]
    public async Task Preis_reicht_beide_Preislisten_an_FindItemPrice_weiter()
    {
        var fallback = Guid.NewGuid();
        _sender.Send(Arg.Any<FindItemPrice>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(new PriceQuoteDto(
                ItemId, Day, true, "Preisliste", PriceListId, "Standard", null, null, null,
                95m, 95m, 1m, 1m, 95m, 95m, false, true, true))));

        var result = await Port<IOfferPriceSource>().FindPriceAsync(
            new OfferPriceRequest(ItemId, Day, 1m, new OfferPriceListRef(PriceListId, null), new OfferPriceListRef(fallback, 17)),
            CancellationToken.None);

        result.Value.Should().Be(new OfferPriceQuote(true, 95m, "Preisliste", PriceListId));
        _sender.ReceivedCalls().Should().ContainSingle().Which.GetArguments()[0].Should().Be(
            new FindItemPrice(ItemId, Day, 1m, PriceListId: PriceListId, FallbackPriceListId: fallback, FallbackPriceListLegacyId: 17));
    }

    [Fact]
    public async Task Standardpreisliste_kommt_aus_GetCompanyPricingDefaults_des_Bereichs()
    {
        var department = Guid.NewGuid();
        _sender.Send(new GetCompanyPricingDefaults(department), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(new CompanyPricingDefaultsDto(null, 3, department, PriceListId, null, PriceListId, null))));

        var result = await Port<IOfferPriceSource>().GetFallbackPriceListAsync(department, CancellationToken.None);

        result.Value.Should().Be(new OfferPriceListRef(PriceListId, null));
    }

    [Fact]
    public async Task Preisliste_des_Kunden_kommt_aus_GetCustomerOption()
    {
        var customerId = Guid.NewGuid();
        var customer = new CustomerOptionDto(
            customerId, null, 4711, "Muster AG", null, 0, null, null, null, null, 0, 0, null, null, null,
            PriceListLegacyId: 9, AccountProposalNumber: 0, DepartmentId: null, PaymentTermNumber: 0, DiscountPercent: 0m,
            WarehouseInvoicingPeriod: 0, RentalInvoicingPeriod: 0, CostCenter: string.Empty, IsActive: true, IsBlocked: false, IsDeleted: false)
        {
            PriceListId = PriceListId,
        };
        _sender.Send(new GetCustomerOption(customerId), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok(customer)));

        var result = await Port<IOfferPriceSource>().GetCustomerPriceListAsync(customerId, CancellationToken.None);

        result.Value.Should().Be(new OfferPriceListRef(PriceListId, 9));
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

        var result = await Port<IOfferVatRates>().GetRatesOnAsync(Day, CancellationToken.None);

        result.Value.Should().BeEquivalentTo(new Dictionary<Guid, decimal?> { [VatCodeId] = 8.1m, [withoutRate] = null });
        _sender.ReceivedCalls().Should().ContainSingle();
    }

    // ---- Kurse ------------------------------------------------------------------------------

    [Fact]
    public async Task Kurs_am_Stichtag_aus_GetExchangeRate()
    {
        _sender.Send(new GetExchangeRate(CurrencyId, Day), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(new ExchangeRateOnDateDto(CurrencyId, "EUR", false, 0.9345m, Day, Day, true))));

        var result = await Port<IOfferCurrencyRates>().GetRateAsync(CurrencyId, Day, CancellationToken.None);

        result.Value.Should().Be(new OfferExchangeRate(CurrencyId, "EUR", false, 0.9345m, true));
    }

    [Fact]
    public async Task Hauswaehrung_aus_der_Auswahlliste_der_Waehrungen()
    {
        var chf = Guid.NewGuid();
        IReadOnlyList<CurrencyOptionDto> options = [new(CurrencyId, "EUR – Euro", "EUR", false), new(chf, "CHF – Franken", "CHF", true)];
        _sender.Send(Arg.Any<ListCurrencyOptions>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok(options)));

        var result = await Port<IOfferCurrencyRates>().GetHomeCurrencyAsync(CancellationToken.None);

        result.Value.Should().Be(new OfferHomeCurrency(chf, "CHF"));
    }

    [Fact]
    public async Task Ein_Fehler_der_Kursabfrage_geht_unveraendert_zurueck()
    {
        var error = new NotFoundError("Währung", CurrencyId);
        _sender.Send(Arg.Any<GetExchangeRate>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<ExchangeRateOnDateDto>(error)));

        var result = await Port<IOfferCurrencyRates>().GetRateAsync(CurrencyId, Day, CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }
}
