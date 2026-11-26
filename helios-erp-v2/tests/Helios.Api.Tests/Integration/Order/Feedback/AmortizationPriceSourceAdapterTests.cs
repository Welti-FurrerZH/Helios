using FluentAssertions;
using FluentResults;
using Helios.Api.Integration;
using Helios.Api.Integration.Order.Feedback;
using Helios.Modules.Item.Application.Prices;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Feedback.Positions;
using Helios.Shared.Application.Errors;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Order.Feedback;

/// <summary>
/// Adapter des Ports <see cref="IAmortizationPriceSource"/> (Rückmeldung R2; Entwurf 6.2, RF-04):
/// Attrappe für <see cref="ISender"/>, Adapter über seinen Port aus dem Container (Muster
/// <c>UserNameLookupAdapterTests</c>).
/// </summary>
/// <remarks>
/// Bis die Zeilen des Pakets in <c>AddHeliosIntegration</c> eingetragen sind (Zusammenführung der
/// Welle), trägt der Test Einstellungen und Adapter nach dem Aufruf selbst ein – mit denselben
/// Zeilen, die der Bericht nennt; danach ist das ohne Wirkung.
/// </remarks>
public sealed class AmortizationPriceSourceAdapterTests
{
    private const string PriceListKey = "Helios:Order:Feedback:InternalPriceListLegacyId";
    private const string PercentKey = "Helios:Order:Feedback:DefaultAmortizationPercent";

    private static readonly Guid Karton = Guid.Parse("7b2e0000-0000-4000-8000-0000000006a1");
    private static readonly Guid Kleiderbox = Guid.Parse("7b2e0000-0000-4000-8000-0000000006a2");
    private static readonly Guid PriceListId = Guid.Parse("7b2e0000-0000-4000-8000-0000000006f1");
    private static readonly DateOnly Day = new(2026, 11, 26);

    private readonly ISender _sender = Substitute.For<ISender>();

    private static Type AdapterType =>
        typeof(IntegrationRegistration).Assembly.GetType("Helios.Api.Integration.Order.Feedback.AmortizationPriceSourceAdapter", throwOnError: true)!;

    /// <summary>Die Zeilen des Pakets für <c>AddHeliosIntegration</c>, wie sie der Bericht nennt.</summary>
    internal static void AddPackageLines(IServiceCollection services, IConfiguration configuration)
    {
        var orderFeedback = OrderFeedbackConfiguration.Read(configuration);
        services.Replace(ServiceDescriptor.Singleton(Options.Create(orderFeedback)));
        services.Replace(ServiceDescriptor.Singleton(new AmortizationSettings(orderFeedback.DefaultAmortizationPercent)));
        services.Replace(ServiceDescriptor.Scoped(typeof(IAmortizationPriceSource), AdapterType));
    }

    private ServiceProvider Provider(params (string Key, string? Value)[] settings)
    {
        var configuration = IntegrationTestServices.Configuration(settings);
        var services = IntegrationTestServices.WithSender(_sender);
        services.AddHeliosIntegration(configuration);
        AddPackageLines(services, configuration);
        return IntegrationTestServices.Build(services);
    }

    private static PriceQuoteDto Quote(Guid itemId, bool hasPrice, decimal price) =>
        new(itemId, Day, hasPrice, "Preisliste", PriceListId, "Intern", null, null, null, price, price, 1m, 1m, price, price, false, true, true);

    private void PriceIs(Guid itemId, int priceList, bool hasPrice, decimal price) =>
        _sender.Send(new FindItemPrice(itemId, Day, PriceListLegacyId: priceList), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(Quote(itemId, hasPrice, price))));

    [Fact]
    public async Task Der_Adapter_ist_verfuegbar_und_fragt_die_interne_Preisliste_83_je_Artikel_am_Stichtag()
    {
        PriceIs(Karton, 83, true, 2.35m);
        PriceIs(Kleiderbox, 83, false, 0m);
        using var provider = Provider();
        using var scope = provider.CreateScope();
        var port = scope.ServiceProvider.GetRequiredService<IAmortizationPriceSource>();

        var prices = await port.FindAsync([Karton, Kleiderbox, Karton, Guid.Empty], Day, CancellationToken.None);

        port.IsAvailable.Should().BeTrue();
        port.GetType().Should().Be(AdapterType);
        prices.Should().Equal(new Dictionary<Guid, decimal> { [Karton] = 2.35m }, "ein Artikel ohne Preis fehlt im Ergebnis und gilt als 0");
        await _sender.Received(1).Send(new FindItemPrice(Karton, Day, PriceListLegacyId: 83), Arg.Any<CancellationToken>());
        await _sender.Received(1).Send(new FindItemPrice(Kleiderbox, Day, PriceListLegacyId: 83), Arg.Any<CancellationToken>());
        await _sender.Received(2).Send(Arg.Any<FindItemPrice>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task C063_Die_Preisliste_ist_eine_Einstellung_der_Firma()
    {
        PriceIs(Karton, 91, true, 4.10m);
        using var provider = Provider((PriceListKey, "91"));
        using var scope = provider.CreateScope();

        var prices = await scope.ServiceProvider.GetRequiredService<IAmortizationPriceSource>().FindAsync([Karton], Day, CancellationToken.None);

        prices.Should().Equal(new Dictionary<Guid, decimal> { [Karton] = 4.10m });
        await _sender.DidNotReceive().Send(new FindItemPrice(Karton, Day, PriceListLegacyId: 83), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ein_unbekannter_Artikel_und_eine_fehlende_Preisliste_gelten_als_kein_Preis()
    {
        _sender.Send(new FindItemPrice(Karton, Day, PriceListLegacyId: 83), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<PriceQuoteDto>(new NotFoundError("Artikel", Karton))));
        _sender.Send(new FindItemPrice(Kleiderbox, Day, PriceListLegacyId: 83), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<PriceQuoteDto>(new BusinessRuleError("Die Preisliste ist nicht (mehr) vorhanden."))));
        using var provider = Provider();
        using var scope = provider.CreateScope();

        var prices = await scope.ServiceProvider.GetRequiredService<IAmortizationPriceSource>().FindAsync([Karton, Kleiderbox], Day, CancellationToken.None);

        prices.Should().BeEmpty();
    }

    [Fact]
    public async Task Ein_anderer_Fehler_bricht_ab_statt_still_als_kein_Preis_zu_gelten()
    {
        _sender.Send(Arg.Any<FindItemPrice>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<PriceQuoteDto>(new UnauthorizedError())));
        using var provider = Provider();
        using var scope = provider.CreateScope();
        var port = scope.ServiceProvider.GetRequiredService<IAmortizationPriceSource>();

        var unexpected = () => port.FindAsync([Karton], Day, CancellationToken.None);

        await unexpected.Should().ThrowAsync<InvalidOperationException>().WithMessage("*FindItemPrice*");
    }

    [Fact]
    public async Task Uebergang_Hoechstens_200_verschiedene_Artikel_je_Aufruf_erhalten_einen_Preis()
    {
        _sender.Send(Arg.Any<FindItemPrice>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(Result.Ok(Quote(call.Arg<FindItemPrice>().ItemId, true, 1m))));
        var items = Enumerable.Range(0, AmortizationPriceLimits.MaxItemsPerCall + 7).Select(_ => Guid.NewGuid()).ToList();
        using var provider = Provider();
        using var scope = provider.CreateScope();

        var prices = await scope.ServiceProvider.GetRequiredService<IAmortizationPriceSource>().FindAsync(items, Day, CancellationToken.None);

        prices.Keys.Should().BeEquivalentTo(items.Take(AmortizationPriceLimits.MaxItemsPerCall));
        await _sender.Received(AmortizationPriceLimits.MaxItemsPerCall).Send(Arg.Any<FindItemPrice>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ohne_Artikel_gibt_es_keinen_Aufruf()
    {
        using var provider = Provider();
        using var scope = provider.CreateScope();

        var prices = await scope.ServiceProvider.GetRequiredService<IAmortizationPriceSource>().FindAsync([], Day, CancellationToken.None);

        prices.Should().BeEmpty();
        await _sender.DidNotReceive().Send(Arg.Any<FindItemPrice>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void C063_Die_Zeilen_des_Pakets_geben_Preisliste_und_Prozentsatz_weiter()
    {
        using var defaults = Provider();
        using var custom = Provider((PriceListKey, "91"), (PercentKey, "62.5"));

        defaults.GetRequiredService<IOptions<OrderFeedbackOptions>>().Value.InternalPriceListLegacyId.Should().Be(83);
        defaults.GetRequiredService<AmortizationSettings>().Should().Be(new AmortizationSettings(75m));
        custom.GetRequiredService<IOptions<OrderFeedbackOptions>>().Value.InternalPriceListLegacyId.Should().Be(91);
        custom.GetRequiredService<AmortizationSettings>().Should().Be(new AmortizationSettings(62.5m));
    }

    [Fact]
    public void Traegt_AddHeliosIntegration_den_Port_ein_dann_mit_diesem_Adapter()
    {
        // Vor der Zusammenführung kennt AddHeliosIntegration den Port noch nicht; danach genau einmal.
        var services = IntegrationTestServices.WithSender(Substitute.For<ISender>());
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());

        var registered = services.Where(descriptor => descriptor.ServiceType == typeof(IAmortizationPriceSource)).ToList();

        registered.Should().HaveCountLessThanOrEqualTo(1);
        registered.Should().OnlyContain(descriptor => descriptor.ImplementationType == AdapterType);
    }
}
