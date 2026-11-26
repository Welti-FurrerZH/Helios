using FluentAssertions;
using FluentResults;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferCalculations;
using Helios.Modules.Quotation.Application.OfferPositions;
using Helios.Modules.Quotation.Application.OfferPrinting;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;
using NSubstitute;

namespace Helios.Modules.Quotation.Tests.OfferPrinting;

public sealed class OfferPrintModelLoaderTests
{
    private static readonly Guid _departmentId = Guid.NewGuid();
    private static readonly Guid _branchId = Guid.NewGuid();
    private static readonly Guid _clerkId = Guid.NewGuid();
    private static readonly Guid _addressId = Guid.NewGuid();
    private static readonly Guid _countryId = Guid.NewGuid();
    private static readonly Guid _vatCodeId = Guid.NewGuid();

    private readonly IOfferRepository _offers = Substitute.For<IOfferRepository>();
    private readonly IOfferPositionReader _positions = Substitute.For<IOfferPositionReader>();
    private readonly IOfferCarrierReader _carriers = Substitute.For<IOfferCarrierReader>();
    private readonly IOfferAmountReader _amounts = Substitute.For<IOfferAmountReader>();
    private readonly IOfferDepartmentDirectory _departments = Substitute.For<IOfferDepartmentDirectory>();
    private readonly IOfferCurrencyRates _currencies = Substitute.For<IOfferCurrencyRates>();
    private readonly IOfferAddressBook _addresses = Substitute.For<IOfferAddressBook>();
    private readonly IOfferPeople _people = Substitute.For<IOfferPeople>();
    private readonly IOfferTypeTexts _types = Substitute.For<IOfferTypeTexts>();

    private OfferPrintModelLoader Loader(PricingOptions? options = null) =>
        new(_offers, _positions, _carriers, _amounts, _departments, _currencies, _addresses, _people, _types, options ?? new PricingOptions());

    private static Offer Offer(Guid? currencyId = null) =>
        Domain.Offers.Offer.FromLegacy(new OfferLegacyData
        {
            LegacyId = 1878,
            Number = "3002026-1878",
            Data = new OfferData
            {
                Title = "Umzug",
                OfferDate = new DateOnly(2026, 11, 25),
                DepartmentId = _departmentId,
                BranchId = _branchId,
                ClerkUserId = _clerkId,
                AddressId = _addressId,
                PaymentTermNumber = 2,
                Language = "fr",
                IntroText = "<p>Bonjour</p>",
                ContactPerson1 = "Frau Muster",
            },
            Pricing = new OfferPricingData(null, currencyId, currencyId is null ? 1m : 0.9345m, false, 0m, 0m, 0m),
            Stages =
            [
                new OfferLegacyStage(11, 1, new OfferStageData("Déménagement", "<p>Étage [[LadeStockwerk]]</p>", new DateOnly(2026, 12, 3), null, null, null, null, false),
                [
                    new OfferLegacyStageAddress(21, 1, new OfferStageAddressData { TypeNumber = 1, Street1 = "Rue 1", Zip = "1000", City = "Lausanne", CountryId = _countryId, Floor = "2" }),
                ]),
            ],
        });

    private static OfferPositionDto Position(Guid stageId) =>
        new(Guid.NewGuid(), 1, Guid.NewGuid(), stageId, PriceLineKind.Service, 1, Guid.NewGuid(), "2001", "Déménageur", 5,
            true, false, _vatCodeId, true, 3.5m, 2m, 95m, 101.66m, 0m, 665m, 0m, 665m, 711.62m, 0m, 711.62m);

    private void Arrange(Offer offer)
    {
        _offers.GetWithStagesAsync(offer.Id, Arg.Any<CancellationToken>()).Returns(offer);
        _positions.ListAsync(offer.Id, Arg.Any<CancellationToken>()).Returns([Position(offer.Stages[0].Id.Value)]);
        _positions.GetVatLinesAsync(offer.Id, Arg.Any<CancellationToken>()).Returns([new VatLine(_vatCodeId, 8.1m, 665m, 53.87m)]);
        _amounts.GetAsync(Arg.Any<IReadOnlyCollection<OfferId>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<OfferId, OfferAmounts> { [offer.Id] = new(665m, 0m, 665m, 53.87m, 718.85m, 711.62m, 0m, 711.62m, false) });
        _carriers.ListAsync(offer.Id, Arg.Any<CancellationToken>()).Returns([]);
        _departments.GetAsync(_departmentId, Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new OfferDepartment(_departmentId, "300", "Déménagements privés", null, false, [new OfferDepartmentBranch(_branchId, "National", false)])));
        _currencies.GetHomeCurrencyAsync(Arg.Any<CancellationToken>()).Returns(Result.Ok<OfferHomeCurrency?>(new OfferHomeCurrency(Guid.NewGuid(), "CHF")));
        _types.IsAvailable.Returns(true);
        _types.GetTextsAsync(OfferTypeGroups.Unit, "fr", Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyDictionary<int, string>>(new Dictionary<int, string> { [5] = "h" }));
        _types.GetTextsAsync(OfferTypeGroups.PaymentTerm, "fr", Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyDictionary<int, string>>(new Dictionary<int, string> { [2] = "30 jours net" }));
        _people.IsAvailable.Returns(true);
        _people.FindManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<OfferPersonEntry>>([new OfferPersonEntry(_clerkId, "Anna Beispiel", "", "", "", "", "", HasContactDetails: false)]));
        _addresses.IsAvailable.Returns(true);
        _addresses.GetAddressAsync(_addressId, null, "fr", Arg.Any<CancellationToken>())
            .Returns(Result.Ok<OfferAddressEntry?>(new OfferAddressEntry(
                _addressId, "Monsieur", "Monsieur", false, "", "Dupont", "Jean", "", "", "Rue 1", "", "1000", "Lausanne", "CH", "Suisse", "fr", "", "", "jean@example.ch", null)));
        _addresses.GetCountryNamesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), "fr", Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string> { [_countryId] = "Suisse" }));
    }

    [Fact]
    public async Task Modell_aus_Offerte_Positionen_Summen_und_Ports()
    {
        var offer = Offer();
        Arrange(offer);

        var result = await Loader().LoadAsync(offer.Id, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var source = result.Value;
        source.DepartmentId.Should().Be(_departmentId);
        var model = source.Model;
        model.Number.Should().Be("3002026-1878");
        model.Language.Should().Be("fr");
        model.DepartmentName.Should().Be("Déménagements privés");
        model.BranchName.Should().Be("National");
        model.PaymentTermText.Should().Be("30 jours net");
        model.ContactDetails.Person1.Should().Be("Frau Muster");
        model.Texts.Intro.Should().Be("<p>Bonjour</p>");
        model.Clerk!.DisplayName.Should().Be("Anna Beispiel");
        model.Recipient!.AddressLines.Should().Equal("Monsieur", "Jean Dupont", "Rue 1", "CH-1000 Lausanne");
        model.Recipient.LetterSalutation.Should().Be("Monsieur Dupont");
        model.Currency.Should().Be(OfferPrintCurrency.Home("CHF"));
        model.Amounts.TotalInclVat.Should().Be(718.85m);
        model.VatLines.Should().ContainSingle().Which.RatePercent.Should().Be(8.1m);
        model.OptionStagesCountInTotal.Should().BeTrue();

        var stage = model.Stages.Should().ContainSingle().Subject;
        stage.Name.Should().Be("Déménagement");
        stage.Addresses.Single().CountryName.Should().Be("Suisse");
        var position = stage.Positions.Should().ContainSingle().Subject;
        position.UnitText.Should().Be("h");
        position.NetAmount.Should().Be(665m);

        source.Warnings.Should().ContainSingle().Which.Should().Contain("TelDirekt");
    }

    [Fact]
    public async Task Kuerzel_des_Sachbearbeiters_aus_dem_Port()
    {
        var offer = Offer();
        Arrange(offer);
        _people.FindManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<OfferPersonEntry>>(
            [
                new OfferPersonEntry(_clerkId, "Anna Beispiel", "Anna", "Beispiel", "Umzugsberaterin", "056 460 00 00", "anna@example.ch", HasContactDetails: true) { Initials = "AB" },
            ]));

        var model = (await Loader().LoadAsync(offer.Id, CancellationToken.None)).Value.Model;

        model.Clerk!.Initials.Should().Be("AB");
        OfferPlaceholderCatalog.Values(model)["SachbearbeiterInitialen"].Should().Be("AB");
    }

    [Fact]
    public async Task Fremdwaehrung_mit_ISO_Code_des_Anbieters()
    {
        var currencyId = Guid.NewGuid();
        var offer = Offer(currencyId);
        Arrange(offer);
        _currencies.GetRateAsync(currencyId, offer.OfferDate, Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new OfferExchangeRate(currencyId, "EUR", false, 0.9345m, true)));

        var model = (await Loader().LoadAsync(offer.Id, CancellationToken.None)).Value.Model;

        model.Currency.Should().Be(new OfferPrintCurrency("EUR", "", "CHF", true));
    }

    [Fact]
    public async Task Ohne_angeschlossene_Ports_druckt_es_mit_Hinweisen()
    {
        var offer = Offer();
        Arrange(offer);
        var loader = new OfferPrintModelLoader(
            _offers, _positions, _carriers, _amounts,
            new UnavailableOfferDepartmentDirectory(),
            new UnavailableOfferCurrencyRates(),
            new UnavailableOfferAddressBook(),
            new UnavailableOfferPeople(),
            new UnavailableOfferTypeTexts(),
            new PricingOptions(OptionStagesCountInTotal: false));

        var result = await loader.LoadAsync(offer.Id, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var model = result.Value.Model;
        model.Recipient.Should().BeNull();
        model.Clerk.Should().BeNull();
        model.DepartmentName.Should().BeEmpty();
        model.Stages.Single().Positions.Single().UnitText.Should().BeEmpty();
        model.Currency.Code.Should().Be("CHF");
        model.OptionStagesCountInTotal.Should().BeFalse();
        result.Value.Warnings.Should().Contain(warning => warning.Contains("Adressen sind noch nicht angeschlossen"));
        result.Value.Warnings.Should().Contain(warning => warning.Contains("Benutzer sind noch nicht angeschlossen"));
        result.Value.Warnings.Should().Contain(warning => warning.Contains("Bereich und Sparte"));
    }

    [Fact]
    public async Task Ohne_Offerte_nicht_gefunden()
    {
        var result = await Loader().LoadAsync(OfferId.New(), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Single().Should().BeOfType<NotFoundError>();
    }
}
