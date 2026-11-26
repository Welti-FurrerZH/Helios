using FluentAssertions;
using FluentResults;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferCalculations;
using Helios.Modules.Quotation.Application.OfferPositions;
using Helios.Modules.Quotation.Domain.OfferCalculations;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Business;
using Helios.Shared.Domain.Pricing;
using NSubstitute;

namespace Helios.Modules.Quotation.Tests.OfferCalculations;

/// <summary>Sätze, Kurse und Summen der Positionen für die Rechnung der Kalkulation (Ports und Leser von Paket 2).</summary>
public sealed class OfferCalculationSourcesTests
{
    private static readonly DateOnly OfferDate = new(2026, 11, 20);

    private readonly IOfferVatRates _vatRates = Substitute.For<IOfferVatRates>();
    private readonly IOfferCurrencyRates _currencyRates = Substitute.For<IOfferCurrencyRates>();
    private readonly IOfferPositionReader _positions = Substitute.For<IOfferPositionReader>();

    private OfferCalculationSources Sources => new(_vatRates, _currencyRates, _positions);

    [Fact]
    public async Task Summen_der_Positionen_je_Etappe_nach_Dienstleistung_und_Verkauf()
    {
        var offer = OfferId.New();
        var stageA = Guid.NewGuid();
        var stageB = Guid.NewGuid();
        _vatRates.GetRatesOnAsync(OfferDate, Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyDictionary<Guid, decimal?>>(new Dictionary<Guid, decimal?>()));
        _positions.GetStageKindTotalsAsync(offer, Arg.Any<CancellationToken>()).Returns(new List<OfferStageKindTotal>
        {
            new(stageA, PriceLineKind.Service, 598.50m, 0m),
            new(stageA, PriceLineKind.Sales, 37.05m, 0m),
            new(stageA, PriceLineKind.Rent, 101.24m, 0m),
            new(stageB, PriceLineKind.Sales, 12m, 0m),
        });

        var context = await Sources.GetContextAsync(offer, OfferDate, default);

        context.PositionTotalsByStage.Should().NotBeNull();
        context.PositionTotalsByStage![OfferStageId.From(stageA)].Should().Be(new StagePositionTotals(598.50m, 37.05m));
        context.PositionTotalsByStage![OfferStageId.From(stageB)].Should().Be(new StagePositionTotals(0m, 12m));
    }

    [Fact]
    public async Task Ohne_erreichbare_Saetze_rechnet_die_Kalkulation_ohne_MwSt()
    {
        var offer = OfferId.New();
        _vatRates.GetRatesOnAsync(OfferDate, Arg.Any<CancellationToken>())
            .Returns(Result.Fail<IReadOnlyDictionary<Guid, decimal?>>(IntegrationErrors.Unavailable("offer_vat_rates")));
        _positions.GetStageKindTotalsAsync(offer, Arg.Any<CancellationToken>()).Returns(new List<OfferStageKindTotal>());

        var context = await Sources.GetContextAsync(offer, OfferDate, default);

        context.VatRatePercentByCode.Should().BeEmpty();
    }

    [Fact]
    public async Task Kurs_am_Offertdatum_und_Fehler_unveraendert()
    {
        var usd = Guid.NewGuid();
        _currencyRates.GetRateAsync(usd, OfferDate, Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new OfferExchangeRate(usd, "USD", false, 0.8812m, true)));
        var error = IntegrationErrors.Unavailable("offer_currency_rates");
        var eur = Guid.NewGuid();
        _currencyRates.GetRateAsync(eur, OfferDate, Arg.Any<CancellationToken>())
            .Returns(Result.Fail<OfferExchangeRate>(error));

        (await Sources.GetExchangeRateAsync(usd, OfferDate, default)).Value.Should().Be(0.8812m);
        (await Sources.GetExchangeRateAsync(eur, OfferDate, default)).Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }
}
