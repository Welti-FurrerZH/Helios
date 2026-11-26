using FluentAssertions;
using Helios.Modules.Address.Application.Addresses;
using Helios.Modules.Address.Application.Countries;
using Helios.Modules.Address.Application.Salutations;
using Helios.Modules.Customer.Application.Customers;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Item.Application.Prices;
using Helios.Modules.Project.Application.DossierIntegration;
using Helios.Modules.SystemAdmin.Application.Companies;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;

namespace Helios.Api.Tests.Integration.Invoice;

/// <summary>
/// Adapter Rechnung → Dossier, Kunde, Adresse und Artikel, Ports P-R2 bis P-R5
/// (<c>Integration/Invoice/Dossiers|Customers|Addresses|Items/</c>). Alle Namen und Angaben sind
/// erfunden.
/// </summary>
public sealed class InvoiceMasterDataAdaptersTests : IDisposable
{
    private static readonly Guid Department = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7101");
    private static readonly Guid Customer = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7102");
    private static readonly Guid Address = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7103");
    private static readonly Guid Country = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7104");
    private static readonly Guid Madame = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7105");
    private static readonly Guid PriceList = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7106");
    private static readonly Guid StandardList = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7107");
    private static readonly Guid Account = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7108");
    private static readonly DateOnly Day = new(2026, 11, 26);

    private readonly InvoiceAdapterTestServices _services = new();

    public void Dispose() => _services.Dispose();

    // ---- Dossier (P-R2) ----------------------------------------------------------------------

    private static DossierSummaryDto Summary(Guid id, bool isLocked = false, bool isDeleted = false) =>
        new(id, 2026_0042, "Muster AG", "Umzug Büro", "", Department, null, Customer, new BusinessResponsibles(null, null, null),
            null, null, IsActive: true, IsOpen: !isLocked, ClosingDate: new DateOnly(2026, 12, 31), IsLocked: isLocked, IsDeleted: isDeleted);

    [Fact]
    public async Task Dossier_mit_Sperre_und_Abschlussdatum_gebuendelt_ueber_200_aufgeteilt()
    {
        var ids = InvoiceAdapterTestServices.Ids(201);
        _services.Answer<GetDossierSummaries, IReadOnlyList<DossierSummaryDto>>(query => query.Ids.Select(id => Summary(id, isLocked: id == ids[0])).ToList());
        var dossiers = _services.Get<IInvoiceDossierDirectory>();

        var many = await dossiers.GetManyAsync(ids, CancellationToken.None);
        var one = await dossiers.GetAsync(ids[0], CancellationToken.None);
        var none = await dossiers.GetAsync(Guid.Empty, CancellationToken.None);

        dossiers.IsAvailable.Should().BeTrue();
        many.Should().HaveCount(201);
        one.Should().BeEquivalentTo(new InvoiceDossier(
            ids[0], 2026_0042, "Umzug Büro", Department, null, Customer, new BusinessResponsibles(null, null, null),
            IsLocked: true, new DateOnly(2026, 12, 31), IsDeleted: false));
        none.Should().BeNull();
        _services.Sent<GetDossierSummaries>().Select(query => query.Ids.Count).Should().Equal(200, 1, 1);
    }

    [Fact]
    public async Task Dossier_Fehler_der_Abfrage_bricht_ab()
    {
        _services.Fails<GetDossierSummaries, IReadOnlyList<DossierSummaryDto>>(new UnauthorizedError());

        var act = () => _services.Get<IInvoiceDossierDirectory>().GetAsync(Guid.NewGuid(), CancellationToken.None);

        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain(nameof(GetDossierSummaries));
    }

    // ---- Kunde (P-R3) ------------------------------------------------------------------------

    private static CustomerOptionDto CustomerOption(Guid id, int accountProposal = 10) =>
        new(id, null, 4711, "Muster AG", Address, 9001, InvoiceAddressId: Address, null, null, null, 0, 0, CurrencyId: null, null, null, null,
            accountProposal, Department, PaymentTermNumber: 3, DiscountPercent: 5m, 0, 0, "", IsActive: true, IsBlocked: false, IsDeleted: false)
        {
            PriceListId = PriceList,
        };

    [Fact]
    public async Task Kunde_mit_Vorgaben_fuer_den_Kopf_einzeln_und_gebuendelt()
    {
        var ids = InvoiceAdapterTestServices.Ids(2);
        _services.Answer<GetCustomerOption, CustomerOptionDto>(query => CustomerOption(query.Id, accountProposal: 20));
        _services.Answer<ListCustomerOptionsByIds, IReadOnlyList<CustomerOptionDto>>(query => query.Ids.Select(id => CustomerOption(id)).ToList());
        var customers = _services.Get<IInvoiceCustomerDirectory>();

        var one = await customers.GetAsync(Customer, CancellationToken.None);
        var many = await customers.GetManyAsync([ids[0], ids[1], ids[0], Guid.Empty], CancellationToken.None);

        one.Should().BeEquivalentTo(new InvoiceCustomer(Customer, 4711, "Muster AG", Address, Address, null, 3, 5m, 20, PriceList, true, false, false));
        one!.IsInternal.Should().BeTrue("Kontierungsvorschlag 20 (die Regel liegt im Port der Rechnung)");
        many.Select(customer => customer.Id).Should().Equal(ids);
        _services.Sent<ListCustomerOptionsByIds>().Should().ContainSingle().Which.Ids.Should().Equal(ids);
    }

    [Fact]
    public async Task Kunde_unbekannt_ist_null_jeder_andere_Fehler_bricht_ab()
    {
        _services.Fails<GetCustomerOption, CustomerOptionDto>(new NotFoundError("Kunde", Customer));
        var customers = _services.Get<IInvoiceCustomerDirectory>();

        (await customers.GetAsync(Customer, CancellationToken.None)).Should().BeNull();

        _services.Fails<GetCustomerOption, CustomerOptionDto>(new UnauthorizedError());
        var act = () => customers.GetAsync(Customer, CancellationToken.None);
        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    // ---- Adresse (P-R4) ----------------------------------------------------------------------

    private static AddressOptionDto AddressOption(Guid id, Guid? countryId, params AddressContactOptionDto[] contacts) =>
        new(id, null, 9001, null, "", "Muster", "Hanna", "Muster Hanna", "c/o Beispiel GmbH", "", "Beispielweg 12", "", "8000", "Zürich",
            countryId, "fr", "", "", "hanna.muster@example.org", IsBusiness: false, IsActive: true, IsDeleted: false, contacts);

    [Fact]
    public async Task Adresse_mit_Adressblock_Land_Sprache_und_Kontakten_Laender_und_Anreden_je_einmal()
    {
        var contactId = Guid.NewGuid();
        var contact = new AddressContactOptionDto(contactId, null, 2, Madame, "", "Beispiel", "Clara", "Beispiel Clara", "", "", "clara@example.org", "", "", true, true, false);
        _services.Answer<ListAddressOptionsByIds, IReadOnlyList<AddressOptionDto>>(query => query.Ids.Select(id => AddressOption(id, Country, contact)).ToList());
        _services.Answer<ListCountryOptions, IReadOnlyList<CountryOptionDto>>(_ => [new CountryOptionDto(Country, null, "CH", "CHE", "CH", 756, "+41", "Schweiz", false, [])]);
        _services.Answer<ListSalutationOptions, IReadOnlyList<SalutationOptionDto>>(_ =>
            [new SalutationOptionDto(Madame, null, false, false, [new SalutationTextDto("de", "Frau", "Sehr geehrte Frau"), new SalutationTextDto("fr", "Madame", "Madame")])]);
        var book = _services.Get<IInvoiceAddressBook>();

        var addresses = await book.GetManyAsync([Address, Guid.NewGuid()], CancellationToken.None);

        book.IsAvailable.Should().BeTrue();
        addresses.Should().HaveCount(2);
        var address = addresses[0];
        address.Id.Should().Be(Address);
        address.Number.Should().Be(9001);
        address.Name.Should().Be("Hanna Muster");
        address.BlockLines.Should().Equal("Hanna Muster", "c/o Beispiel GmbH", "Beispielweg 12", "8000 Zürich");
        address.StreetAndNumber.Should().Be("Beispielweg 12");
        address.CountryIsoCode.Should().Be("CH");
        address.Language.Should().Be("fr");
        address.Email.Should().Be("hanna.muster@example.org");
        address.Contacts.Should().ContainSingle().Which.Should().Be(new InvoiceAddressContact(contactId, 2, "Madame", "Clara Beispiel", "clara@example.org"));
        _services.SentCount.Should().Be(3, "Adressen, Länder und Anreden je in einem Aufruf");
        _services.Sent<ListCountryOptions>().Should().ContainSingle().Which.IncludeDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task Adresse_ohne_Land_und_Kontakte_fragt_weder_Laender_noch_Anreden()
    {
        _services.Answer<ListAddressOptionsByIds, IReadOnlyList<AddressOptionDto>>(query => query.Ids.Select(id => AddressOption(id, null)).ToList());
        var book = _services.Get<IInvoiceAddressBook>();

        var addresses = await book.GetManyAsync([Address], CancellationToken.None);
        var nothing = await book.GetManyAsync([], CancellationToken.None);

        addresses.Should().ContainSingle().Which.CountryIsoCode.Should().BeEmpty();
        nothing.Should().BeEmpty();
        _services.SentCount.Should().Be(1);
    }

    // ---- Artikel (P-R5) ----------------------------------------------------------------------

    private static ItemOptionDto ItemOption(Guid id, int groupType, bool isWarehouseRent = false) =>
        new(id, "D-100", "Collaborateur", null, groupType, isWarehouseRent, null, 3, Account, Guid.NewGuid(), null, null, null, null,
            IsDiscountAllowed: true, IsFlatPrice: false, IsOverwritable: true, false, false, false, IsHelperItem: false, IsActive: true);

    [Fact]
    public async Task Artikel_gebuendelt_in_der_Sprache_der_Rechnung_mit_Art_und_Inlandkonto()
    {
        var ids = InvoiceAdapterTestServices.Ids(201);
        _services.Answer<ListItemOptionsByIds, IReadOnlyList<ItemOptionDto>>(query => query.Ids.Select(id => ItemOption(id, 3, isWarehouseRent: true)).ToList());
        var catalog = _services.Get<IInvoiceItemCatalog>();

        var items = await catalog.GetManyAsync(ids, "fr", CancellationToken.None);

        catalog.IsAvailable.Should().BeTrue();
        items.Should().HaveCount(201);
        items[0].Should().Be(new InvoiceItem(ids[0], "D-100", "Collaborateur", 3, PriceLineKind.WarehouseRent, Account, true, false, true, false, true));
        var sent = _services.Sent<ListItemOptionsByIds>();
        sent.Select(query => query.Ids.Count).Should().Equal(200, 1);
        sent.Should().OnlyContain(query => query.Language == "fr");
    }

    [Fact]
    public async Task Standardpositionen_nach_Artikelnummern_in_einem_Aufruf_ueber_200_aufgeteilt()
    {
        var numbers = Enumerable.Range(1, 201).Select(number => $"S-{number:000}").ToList();
        _services.Answer<ListItemOptionsByNumbers, IReadOnlyList<ItemOptionDto>>(query =>
            query.Numbers.Take(1).Select(_ => ItemOption(Guid.NewGuid(), 2)).ToList());
        var catalog = _services.Get<IInvoiceItemCatalog>();

        var items = await catalog.FindByNumbersAsync([.. numbers, " S-001 ", "", "S-002"], "it", CancellationToken.None);
        var none = await catalog.FindByNumbersAsync([" ", ""], "it", CancellationToken.None);

        items.Should().HaveCount(2).And.OnlyContain(item => item.Kind == PriceLineKind.Service);
        none.Should().BeEmpty();
        var sent = _services.Sent<ListItemOptionsByNumbers>();
        sent.Select(query => query.Numbers.Count).Should().Equal(200, 1);
        sent[0].Numbers[0].Should().Be("S-001");
        sent.Should().OnlyContain(query => query.Language == "it");

        _services.Fails<ListItemOptionsByNumbers, IReadOnlyList<ItemOptionDto>>(new UnauthorizedError());
        var act = () => catalog.FindByNumbersAsync(["S-001"], "de", CancellationToken.None);
        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain(nameof(ListItemOptionsByNumbers));
    }

    private static PriceQuoteDto Quote(Guid itemId, bool hasPrice, decimal price) =>
        new(itemId, Day, hasPrice, hasPrice ? "priceList" : "none", hasPrice ? PriceList : (Guid?)null, "", null, null, null, price, price, 1m, 1m, price, price, false, false, true);

    [Fact]
    public async Task Preis_mit_der_Preisliste_der_Anfrage_und_der_Standardpreisliste_des_Bereichs()
    {
        var item = Guid.NewGuid();
        _services.Answer<GetCompanyPricingDefaults, CompanyPricingDefaultsDto>(_ => new CompanyPricingDefaultsDto(null, 1, Department, StandardList, null, StandardList, null));
        _services.Answer<FindItemPrice, PriceQuoteDto>(query => Quote(query.ItemId, hasPrice: true, 95m));
        var catalog = _services.Get<IInvoiceItemCatalog>();

        var price = await catalog.FindPriceAsync(new InvoicePriceRequest(item, Day, 2m, PriceList, Department), CancellationToken.None);

        price.Should().Be(95m);
        _services.Sent<GetCompanyPricingDefaults>().Should().Equal(new GetCompanyPricingDefaults(Department));
        _services.Sent<FindItemPrice>().Should().Equal(new FindItemPrice(item, Day, 2m, PriceListId: PriceList, FallbackPriceListId: StandardList));
    }

    [Fact]
    public async Task Die_Standardpreisliste_eines_Bereichs_wird_je_Anfrage_einmal_gelesen()
    {
        _services.Answer<GetCompanyPricingDefaults, CompanyPricingDefaultsDto>(_ => new CompanyPricingDefaultsDto(null, 1, Department, StandardList, null, StandardList, null));
        _services.Answer<FindItemPrice, PriceQuoteDto>(query => Quote(query.ItemId, hasPrice: true, 95m));
        var catalog = _services.Get<IInvoiceItemCatalog>();

        foreach (var item in InvoiceAdapterTestServices.Ids(3))
        {
            await catalog.FindPriceAsync(new InvoicePriceRequest(item, Day, 1m, null, Department), CancellationToken.None);
        }

        await catalog.FindPriceAsync(new InvoicePriceRequest(Guid.NewGuid(), Day, 1m, null, null), CancellationToken.None);

        _services.Sent<GetCompanyPricingDefaults>().Should().Equal(new GetCompanyPricingDefaults(Department), new GetCompanyPricingDefaults(null));
        _services.Sent<FindItemPrice>().Should().HaveCount(4);
    }

    [Fact]
    public async Task Kein_Preis_ist_kein_Fehler()
    {
        var item = Guid.NewGuid();
        var request = new InvoicePriceRequest(item, Day, 1m, null, null);
        _services.Answer<GetCompanyPricingDefaults, CompanyPricingDefaultsDto>(_ => new CompanyPricingDefaultsDto(null, null, null, null, null, null, null));
        var catalog = _services.Get<IInvoiceItemCatalog>();

        _services.Answer<FindItemPrice, PriceQuoteDto>(query => Quote(query.ItemId, hasPrice: false, 0m));
        (await catalog.FindPriceAsync(request, CancellationToken.None)).Should().BeNull("keine Liste führt einen Preis");

        _services.Fails<FindItemPrice, PriceQuoteDto>(new NotFoundError("Artikel", item));
        (await catalog.FindPriceAsync(request, CancellationToken.None)).Should().BeNull("unbekannter Artikel");

        _services.Fails<FindItemPrice, PriceQuoteDto>(new BusinessRuleError("Die Preisliste ist nicht (mehr) vorhanden."));
        (await catalog.FindPriceAsync(request, CancellationToken.None)).Should().BeNull("eine Regel der Preisfindung");

        _services.Fails<FindItemPrice, PriceQuoteDto>(new UnauthorizedError());
        var act = () => catalog.FindPriceAsync(request, CancellationToken.None);
        await act.Should().ThrowAsync<InvalidOperationException>();
    }
}
