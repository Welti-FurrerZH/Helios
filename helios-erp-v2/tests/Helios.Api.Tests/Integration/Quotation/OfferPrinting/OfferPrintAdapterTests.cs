using FluentAssertions;
using FluentResults;
using Helios.Api.Integration;
using Helios.Modules.Address.Application.Addresses;
using Helios.Modules.Address.Application.Countries;
using Helios.Modules.Address.Application.Salutations;
using Helios.Modules.Customer.Application.Customers;
using Helios.Modules.Document.Application.PrintLayouts;
using Helios.Modules.Document.Application.Templates;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.SystemAdmin.Application.Types;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Quotation.OfferPrinting;

/// <summary>
/// Adapter der Ports des Pakets «Druck» der Offerte: Attrappe für <see cref="ISender"/>, Adapter
/// über ihren Port aus dem Container (Muster <c>UserNameLookupAdapterTests</c>).
/// </summary>
/// <remarks>
/// Bis die Zeilen der Registrierung bei der Zusammenführung in <c>AddHeliosIntegration</c> stehen,
/// trägt der Test den Adapter selbst ein (<c>TryAdd</c>); danach tut das nichts mehr, und der Test
/// prüft auch die Registrierung (wie <c>ProjectCoreAdapterTestServices</c>).
/// </remarks>
public sealed class OfferPrintAdapterTests : IDisposable
{
    private const string AdapterNamespace = "Helios.Api.Integration.Quotation.OfferPrinting.";

    private static readonly Guid TemplateId = Guid.Parse("5a7e0000-0000-4000-8000-000000000001");
    private static readonly Guid DepartmentId = Guid.Parse("5a7e0000-0000-4000-8000-0000000000d1");
    private static readonly Guid AddressId = Guid.Parse("5a7e0000-0000-4000-8000-0000000000a1");
    private static readonly Guid ContactId = Guid.Parse("5a7e0000-0000-4000-8000-0000000000a2");
    private static readonly Guid MisterId = Guid.Parse("5a7e0000-0000-4000-8000-0000000000b1");
    private static readonly Guid MadamId = Guid.Parse("5a7e0000-0000-4000-8000-0000000000b2");
    private static readonly Guid SwitzerlandId = Guid.Parse("5a7e0000-0000-4000-8000-0000000000c1");
    private static readonly Guid FranceId = Guid.Parse("5a7e0000-0000-4000-8000-0000000000c2");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public OfferPrintAdapterTests()
    {
        var services = IntegrationTestServices.WithSender(_sender);
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());
        Register<IOfferTemplateSource>(services, "OfferTemplateSourceAdapter");
        Register<IOfferAddressBook>(services, "OfferAddressBookAdapter");
        Register<IOfferPeople>(services, "OfferPeopleAdapter");
        Register<IOfferTypeTexts>(services, "OfferTypeTextsAdapter");
        Register<IOfferPrintLayoutSource>(services, "OfferPrintLayoutSourceAdapter");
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

    private static void Register<TPort>(IServiceCollection services, string adapterName)
    {
        var adapterType = typeof(IntegrationRegistration).Assembly.GetType(AdapterNamespace + adapterName, throwOnError: true)!;
        services.TryAdd(ServiceDescriptor.Scoped(typeof(TPort), adapterType));
    }

    [Fact]
    public void Die_Adapter_melden_verfuegbar()
    {
        Port<IOfferTemplateSource>().IsAvailable.Should().BeTrue();
        Port<IOfferAddressBook>().IsAvailable.Should().BeTrue();
        Port<IOfferPeople>().IsAvailable.Should().BeTrue();
        Port<IOfferTypeTexts>().IsAvailable.Should().BeTrue();
        Port<IOfferPrintLayoutSource>().IsAvailable.Should().BeTrue();
    }

    // ---- Druckvorlagen ----------------------------------------------------------------------

    [Fact]
    public async Task Vorlagen_der_Offerte_im_Bereich()
    {
        _sender.Send(Arg.Is<ListTemplateOptions>(query => query.Usage == "quotation" && query.DepartmentId == DepartmentId), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<TemplateOptionDto>>(
            [
                new TemplateOptionDto(TemplateId, DepartmentId, "Offerte PU", "quotation", "Offerte.lst", null, null, null, null, null, 4),
            ])));

        var result = await Port<IOfferTemplateSource>().ListAsync(DepartmentId, CancellationToken.None);

        result.Value.Should().Equal(new OfferTemplateOption(TemplateId, "Offerte PU", DepartmentId, "quotation"));
    }

    [Fact]
    public async Task Vorlage_mit_Vertrag_wird_gekennzeichnet()
    {
        _sender.Send(Arg.Any<ListTemplateOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<TemplateOptionDto>>(
            [
                new TemplateOptionDto(TemplateId, DepartmentId, "Offerte PU", "quotation", "Offerte.lst", Guid.NewGuid(), Guid.NewGuid(), null, null, null, 4),
                new TemplateOptionDto(Guid.NewGuid(), null, "Allgemein", "general", "", Guid.NewGuid(), null, null, null, null, null),
            ])));

        var result = await Port<IOfferTemplateSource>().ListAsync(DepartmentId, CancellationToken.None);

        result.Value.Select(option => option.HasContract).Should().Equal(true, false);
    }

    // ---- Drucklayout ------------------------------------------------------------------------

    [Fact]
    public async Task Wirksames_Drucklayout_der_Vorlage_fuer_den_Bereich()
    {
        var layoutId = Guid.NewGuid();
        var logo = new PrintImage([0x89, 0x50, 0x4E, 0x47], "image/png");
        var page = PrintPageSetup.A4Portrait with { MarginTopMm = 15, AddressWindowSide = PrintAddressWindowSide.Right };
        var letterhead = new PrintLetterhead { Logo = logo, SenderLine = "Muster AG", FooterRichText = "<p>Fuss</p>" };
        _sender.Send(Arg.Is<GetEffectivePrintLayout>(query => query.TemplateId == TemplateId && query.DepartmentId == DepartmentId), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(new EffectivePrintLayoutDto(layoutId, "Briefkopf PU", PrintLayoutSources.Department, page, letterhead))));

        var layout = (await Port<IOfferPrintLayoutSource>().GetEffectiveAsync(TemplateId, DepartmentId, CancellationToken.None)).Value!;

        layout.LayoutId.Should().Be(layoutId);
        layout.Name.Should().Be("Briefkopf PU");
        layout.Source.Should().Be(OfferPrintLayoutSources.Department);
        layout.Page.Should().Be(page);
        layout.Letterhead.Should().Be(letterhead);
        var ours = layout.ApplyTo(new PrintDocument { Title = "Offerte" });
        var theirs = new EffectivePrintLayoutDto(layoutId, "Briefkopf PU", PrintLayoutSources.Department, page, letterhead)
            .ApplyTo(new PrintDocument { Title = "Offerte" });
        (ours.Page, ours.Letterhead).Should().Be((theirs.Page, theirs.Letterhead), "der Port setzt Seite und Briefkopf wie ApplyTo des Moduls Dokumente");
    }

    [Fact]
    public async Task Drucklayout_ohne_Bereich_und_Fehler_des_Anbieters()
    {
        _sender.Send(Arg.Is<GetEffectivePrintLayout>(query => query.TemplateId == TemplateId && query.DepartmentId == null), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(new EffectivePrintLayoutDto(null, "Eingebaute Vorgabe", PrintLayoutSources.BuiltIn, PrintPageSetup.A4Portrait, new PrintLetterhead()))));

        var builtIn = (await Port<IOfferPrintLayoutSource>().GetEffectiveAsync(TemplateId, Guid.Empty, CancellationToken.None)).Value!;
        builtIn.Source.Should().Be(OfferPrintLayoutSources.BuiltIn);
        builtIn.LayoutId.Should().BeNull();

        var error = new NotFoundError("Druckvorlage", TemplateId);
        _sender.Send(Arg.Is<GetEffectivePrintLayout>(query => query.DepartmentId == DepartmentId), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<EffectivePrintLayoutDto>(error)));

        var failed = await Port<IOfferPrintLayoutSource>().GetEffectiveAsync(TemplateId, DepartmentId, CancellationToken.None);
        failed.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }

    [Fact]
    public async Task Inhalt_der_Vorlage_in_der_Sprache()
    {
        var mailTextId = Guid.NewGuid();
        _sender.Send(Arg.Is<GetTemplateContent>(query => query.Id == TemplateId && query.Language == "fr"), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(new TemplateContentDto(
                TemplateId, DepartmentId, "Offerte PU", "quotation", "Offerte.lst", null, null, mailTextId, null, null, "fr",
                "<p>Corps</p>", "<p>Pub</p>", "<p>Pied</p>", "<p>Salutations</p>", "Corps", "Pub", "Pied", "Salutations"))));

        var content = (await Port<IOfferTemplateSource>().GetContentAsync(TemplateId, "fr", CancellationToken.None)).Value;

        content.Should().Be(new OfferTemplateContent(
            TemplateId, "Offerte PU", "quotation", "fr", "<p>Corps</p>", "<p>Pub</p>", "<p>Pied</p>", "<p>Salutations</p>", mailTextId, null, null, null));
    }

    [Fact]
    public async Task Fehler_des_Anbieters_werden_durchgereicht()
    {
        var error = new NotFoundError("Druckvorlage", TemplateId);
        _sender.Send(Arg.Any<GetTemplateContent>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<TemplateContentDto>(error)));

        var result = await Port<IOfferTemplateSource>().GetContentAsync(TemplateId, "de", CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }

    // ---- Adressbuch -------------------------------------------------------------------------

    private static AddressContactOptionDto Contact() =>
        new(ContactId, null, 1, MadamId, "", "Meier", "Eva", "Eva Meier", "", "", "eva@example.ch", "Einkauf", "", true, true, false);

    private static AddressOptionDto Address(params AddressContactOptionDto[] contacts) =>
        new(AddressId, null, 4711, MisterId, "Dr.", "Muster", "Hans", "Muster Hans", "c/o Beispiel AG", "", "Bahnhofstrasse 10", "",
            "5210", "Windisch", SwitzerlandId, "de", "056 000 00 00", "", "hans@example.ch", false, true, false, contacts);

    private void AddressBookHas(AddressOptionDto address)
    {
        _sender.Send(Arg.Is<GetAddressOption>(query => query.Id == AddressId), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(address)));
        _sender.Send(Arg.Any<ListSalutationOptions>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<SalutationOptionDto>>(
            [
                new SalutationOptionDto(MisterId, 1, false, false, [new("de", "Herr", "Sehr geehrter Herr"), new("fr", "Monsieur", "Monsieur")]),
                new SalutationOptionDto(MadamId, 2, false, false, [new("de", "Frau", "Sehr geehrte Frau")]),
            ])));
        _sender.Send(Arg.Is<GetCountryOption>(query => query.Id == SwitzerlandId), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(Result.Ok(new CountryOptionDto(
                SwitzerlandId, 1, "CH", "CHE", "CH", 756, "+41", call.Arg<GetCountryOption>().Language == "fr" ? "Suisse" : "Schweiz", false, []))));
    }

    [Fact]
    public async Task Adresse_mit_Anrede_Land_und_Kontaktperson_in_der_Sprache()
    {
        AddressBookHas(Address(Contact()));

        var entry = (await Port<IOfferAddressBook>().GetAddressAsync(AddressId, ContactId, "fr", CancellationToken.None)).Value!;

        entry.SalutationName.Should().Be("Monsieur");
        entry.LetterSalutation.Should().Be("Monsieur");
        entry.Title.Should().Be("Dr.");
        entry.AddressLine1.Should().Be("c/o Beispiel AG");
        entry.StreetAndNumber.Should().Be("Bahnhofstrasse 10");
        entry.CountryCode.Should().Be("CH");
        entry.CountryName.Should().Be("Suisse");
        entry.Email.Should().Be("hans@example.ch");
        var contact = entry.Contact!;
        contact.SalutationName.Should().Be("Frau", "ohne französischen Text gilt der deutsche");
        contact.LetterSalutation.Should().Be("Sehr geehrte Frau");
        contact.Department.Should().Be("Einkauf");
        contact.Name.Should().Be("Meier");
    }

    [Fact]
    public async Task Unbekannte_Kontaktperson_ergibt_eine_Anschrift_ohne_Kontakt()
    {
        AddressBookHas(Address());

        var entry = (await Port<IOfferAddressBook>().GetAddressAsync(AddressId, Guid.NewGuid(), "de", CancellationToken.None)).Value!;

        entry.Contact.Should().BeNull();
        entry.LetterSalutation.Should().Be("Sehr geehrter Herr");
        entry.CountryName.Should().Be("Schweiz");
    }

    [Fact]
    public async Task Fehlende_Adresse_wird_durchgereicht()
    {
        var error = new NotFoundError("Adresse", AddressId);
        _sender.Send(Arg.Any<GetAddressOption>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<AddressOptionDto>(error)));

        var result = await Port<IOfferAddressBook>().GetAddressAsync(AddressId, null, "de", CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }

    [Fact]
    public async Task Laendernamen_in_einem_Aufruf()
    {
        _sender.Send(Arg.Is<ListCountryOptions>(query => query.Language == "it" && query.IncludeDeleted), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<CountryOptionDto>>(
            [
                new CountryOptionDto(SwitzerlandId, 1, "CH", "CHE", "CH", 756, "+41", "Svizzera", false, []),
                new CountryOptionDto(FranceId, 2, "FR", "FRA", "F", 250, "+33", "Francia", false, []),
            ])));

        var names = (await Port<IOfferAddressBook>().GetCountryNamesAsync([FranceId, Guid.NewGuid()], "it", CancellationToken.None)).Value;

        names.Should().BeEquivalentTo(new Dictionary<Guid, string> { [FranceId] = "Francia" });
        await _sender.Received(1).Send(Arg.Any<ListCountryOptions>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Kundennummer()
    {
        var customerId = Guid.NewGuid();
        _sender.Send(Arg.Is<GetCustomerOption>(query => query.Id == customerId), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok(new CustomerOptionDto(
                customerId, null, 31415, "Muster", AddressId, 4711, null, null, null, null, 0, 1, null, null, null, null, 0, null, 0, 0m, 0, 0, "", true, false, false))));

        (await Port<IOfferAddressBook>().GetCustomerNumberAsync(customerId, CancellationToken.None)).Value.Should().Be(31415);
    }

    // ---- Personen und Typen -----------------------------------------------------------------

    [Fact]
    public async Task Personen_mit_Kontaktangaben_je_200_Ids()
    {
        var ids = Enumerable.Range(0, 250).Select(_ => Guid.NewGuid()).ToList();
        _sender.Send(Arg.Any<ListUserContactsByIds>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(Result.Ok<IReadOnlyList<UserContactDto>>(
                call.Arg<ListUserContactsByIds>().Ids
                    .Select(id => new UserContactDto(id, "Anna Beispiel", "Anna", "Beispiel", "Umzugsberaterin", "044 000 00 00", "", "anna@example.ch", false) { Initials = "AB" })
                    .ToList())));

        var people = (await Port<IOfferPeople>().FindManyAsync(ids, CancellationToken.None)).Value;

        people.Should().HaveCount(250);
        people.Should().OnlyContain(person =>
            person.DisplayName == "Anna Beispiel"
            && person.HasContactDetails
            && person.FirstName == "Anna"
            && person.LastName == "Beispiel"
            && person.Function == "Umzugsberaterin"
            && person.Phone == "044 000 00 00"
            && person.Email == "anna@example.ch"
            && person.Initials == "AB");
        await _sender.Received(2).Send(Arg.Any<ListUserContactsByIds>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Bezeichnungen_eines_Typs_mit_geloeschten_Werten()
    {
        _sender.Send(Arg.Is<ListTypeValues>(query => query.GroupKey == OfferTypeGroups.Unit && query.Language == "de" && query.IncludeDeleted), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<TypeValueItem>>(
            [
                new TypeValueItem(Guid.NewGuid(), 1, "Std. (alt)", "", true),
                new TypeValueItem(Guid.NewGuid(), 1, "Std.", "", false),
                new TypeValueItem(Guid.NewGuid(), 2, "Stk.", "", false),
            ])));

        var texts = (await Port<IOfferTypeTexts>().GetTextsAsync(OfferTypeGroups.Unit, "de", CancellationToken.None)).Value;

        texts.Should().BeEquivalentTo(new Dictionary<int, string> { [1] = "Std.", [2] = "Stk." });
    }
}
