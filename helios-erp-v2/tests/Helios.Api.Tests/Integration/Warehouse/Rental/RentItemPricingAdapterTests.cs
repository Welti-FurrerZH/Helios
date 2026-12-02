using FluentAssertions;
using FluentResults;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.SystemAdmin.Application.Companies;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Shared.Application.Errors;
using MediatR;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Warehouse.Rental;

/// <summary>Adapter Mietkonto → Artikel (<c>Integration/Warehouse/Rental/RentItemPricingAdapter.cs</c>; ME 6.3, VM-6).</summary>
public sealed class RentItemPricingAdapterTests : IDisposable
{
    private static readonly Guid Rent = Guid.Parse("7f310000-0000-4000-8000-0000000000c1");
    private static readonly Guid Sale = Guid.Parse("7f310000-0000-4000-8000-0000000000c2");
    private static readonly Guid Standard = Guid.Parse("7f310000-0000-4000-8000-0000000000b1");
    private static readonly DateOnly Day = new(2026, 11, 30);

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly RentalAdapterTestServices _services;

    public RentItemPricingAdapterTests()
    {
        _services = RentalAdapterTestServices.Create(_sender);
        _sender.Send(Arg.Any<GetCompanyPricingDefaults>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(new CompanyPricingDefaultsDto(Standard, 1, null, null, null, Standard, 1))));
    }

    private IRentItemPricing Pricing => _services.Get<IRentItemPricing>();

    public void Dispose() => _services.Dispose();

    private static BusinessRuleError ListMissing() => new("item.price.price_list_not_found", "Die Preisliste ist nicht (mehr) vorhanden.");

    private List<FindItemPrices> PriceQueries() =>
        [.. _sender.ReceivedCalls().Select(call => call.GetArguments()[0]).OfType<FindItemPrices>()];

    [Fact]
    public void Der_Adapter_meldet_verfuegbar()
    {
        Pricing.IsAvailable.Should().BeTrue();
        Pricing.GetType().Name.Should().Be("RentItemPricingAdapter");
    }

    [Fact]
    public async Task Verkaufsartikel_ueber_ListRentSaleItems_in_Teilen_zu_200()
    {
        _sender.Send(Arg.Any<ListRentSaleItems>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<RentSaleItemDto>>([new RentSaleItemDto(Rent, [Sale])])));

        var result = await Pricing.FindSaleItemsAsync([.. Enumerable.Range(0, 201).Select(_ => Guid.NewGuid())], CancellationToken.None);

        result.Should().HaveCount(2).And.AllBeEquivalentTo(new RentSaleItem(Rent, [Sale]));
        _sender.ReceivedCalls().Select(call => ((ListRentSaleItems)call.GetArguments()[0]!).RentItemIds.Count).Should().Equal(200, 1);
    }

    [Fact]
    public async Task Preise_der_Liste_nach_altem_Schluessel_mit_der_Standardpreisliste_der_Firma()
    {
        _sender.Send(Arg.Any<FindItemPrices>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<ItemPriceQuoteDto>>(
            [
                new ItemPriceQuoteDto(Rent, true, 4.5m, "PriceList", Guid.NewGuid()),
                new ItemPriceQuoteDto(Sale, false, 7m, "None", null),
            ])));

        var result = await Pricing.GetRatesAsync([Rent, Sale], Day, 83, CancellationToken.None);

        result.Should().Equal(new RentItemRate(Rent, true, 4.5m), new RentItemRate(Sale, false, 0m));
        PriceQueries().Should().ContainSingle().Which.Should().BeEquivalentTo(
            new FindItemPrices([Rent, Sale], Day, PriceListLegacyId: 83, FallbackPriceListId: Standard, FallbackPriceListLegacyId: 1));
    }

    [Fact]
    public async Task Fehlt_die_Liste_gilt_allein_die_Standardpreisliste_fehlt_auch_sie_kein_Preis()
    {
        _sender.Send(Arg.Is<FindItemPrices>(query => query.PriceListLegacyId == 83), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<ItemPriceQuoteDto>>(ListMissing())));
        _sender.Send(Arg.Is<FindItemPrices>(query => query.PriceListLegacyId == null), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<ItemPriceQuoteDto>>([new ItemPriceQuoteDto(Rent, true, 3m, "Standard", Standard)])));

        var standard = await Pricing.GetRatesAsync([Rent], Day, 83, CancellationToken.None);

        standard.Should().Equal(new RentItemRate(Rent, true, 3m));
        PriceQueries().Select(query => query.PriceListLegacyId).Should().Equal(83, null);

        _sender.Send(Arg.Is<FindItemPrices>(query => query.PriceListLegacyId == null), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<ItemPriceQuoteDto>>(ListMissing())));

        var none = await Pricing.GetRatesAsync([Rent], Day, 83, CancellationToken.None);

        none.Should().Equal(new RentItemRate(Rent, false, 0m));
    }

    [Fact]
    public async Task Fehlt_die_Standardpreisliste_gilt_allein_die_verlangte_Liste_auch_fuer_die_uebrigen_Teile()
    {
        // Nachprüfung W1/MV 3: Die Preisfindung lehnt ab, solange die fehlende Standardpreisliste mitgeht.
        _sender.Send(Arg.Is<FindItemPrices>(query => query.FallbackPriceListId != null || query.FallbackPriceListLegacyId != null), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<ItemPriceQuoteDto>>(
                new BusinessRuleError("item.price.price_list_not_found", "Die Standardpreisliste ist nicht (mehr) vorhanden."))));
        _sender.Send(Arg.Is<FindItemPrices>(query => query.PriceListLegacyId == 83 && query.FallbackPriceListId == null && query.FallbackPriceListLegacyId == null), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(Result.Ok<IReadOnlyList<ItemPriceQuoteDto>>(
                [.. ((FindItemPrices)call[0]).ItemIds.Select(id => new ItemPriceQuoteDto(id, true, 4.5m, "PriceList", Guid.NewGuid()))])));
        var ids = Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToList();

        var result = await Pricing.GetRatesAsync(ids, Day, 83, CancellationToken.None);

        result.Should().HaveCount(201).And.OnlyContain(rate => rate.HasPrice && rate.UnitPrice == 4.5m, "Liste 83 führt Preise (R-55)");
        PriceQueries().Select(query => (query.PriceListLegacyId, query.FallbackPriceListId)).Should().Equal(
            (83, Standard),
            (null, Standard),
            (83, null),
            (83, null));
    }

    [Fact]
    public async Task Ohne_Ids_keine_Abfrage_unerwartete_Fehler_brechen_ab()
    {
        (await Pricing.GetRatesAsync([Guid.Empty], Day, 83, CancellationToken.None)).Should().BeEmpty();
        _sender.ReceivedCalls().Should().BeEmpty();

        _sender.Send(Arg.Any<FindItemPrices>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<ItemPriceQuoteDto>>(new UnauthorizedError())));

        var act = () => Pricing.GetRatesAsync([Rent], Day, null, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*FindItemPrices*");
    }
}
