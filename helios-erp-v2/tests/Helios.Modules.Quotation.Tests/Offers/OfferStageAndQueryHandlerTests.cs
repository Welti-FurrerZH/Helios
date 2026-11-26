using FluentAssertions;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Quotation.Tests.Offers;

public sealed class OfferStageHandlerTests : OfferHandlerTestBase
{
    private readonly OfferTestUser _user = OfferTestUser.Editor();

    [Fact]
    public async Task Neue_Etappe_erhaelt_die_naechste_Nummer()
    {
        var offer = await SeedAsync();

        var result = await new AddOfferStageHandler(Offers, _user).Handle(new AddOfferStage(offer.Id.Value, OfferSamples.Stage("Packen")), default);

        result.IsSuccess.Should().BeTrue();
        offer.Stages.Should().HaveCount(2);
        offer.Stages[1].Id.Value.Should().Be(result.Value);
        offer.Stages[1].Number.Should().Be(2);
    }

    [Fact]
    public async Task Etappe_aendern_prueft_die_Versionsmarke_der_Zeile()
    {
        var offer = await SeedAsync();
        var stage = offer.Stages[0];
        var handler = new UpdateOfferStageHandler(Offers, [Recalculator], _user);

        var conflict = await handler.Handle(new UpdateOfferStage(offer.Id.Value, stage.Id.Value, stage.Version + 1, OfferSamples.Stage("x")), default);
        var changed = await handler.Handle(new UpdateOfferStage(offer.Id.Value, stage.Id.Value, stage.Version, OfferSamples.Stage("Umzug Zürich–Bern", isOption: true)), default);

        conflict.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        changed.IsSuccess.Should().BeTrue();
        stage.Name.Should().Be("Umzug Zürich–Bern");
        stage.IsOption.Should().BeTrue();
        Recalculator.Calls.Should().Equal(offer.Id);
    }

    [Fact]
    public async Task Etappe_loeschen_meldet_es_den_Teilnehmern_und_rechnet_neu()
    {
        var offer = await SeedAsync();
        var second = offer.AddStage(OfferSamples.Stage("Packen"));
        var handler = new RemoveOfferStageHandler(Offers, [Participant], [Recalculator], _user, Clock);

        var result = await handler.Handle(new RemoveOfferStage(offer.Id.Value, second.Id.Value, second.Version), default);

        result.IsSuccess.Should().BeTrue();
        offer.Stages.Should().ContainSingle();
        second.DeletedAt.Should().Be(Clock.UtcNow);
        Participant.StageRemovals.Should().Equal((offer.Id, second.Id));
        Recalculator.Calls.Should().Equal(offer.Id);
    }

    [Fact]
    public async Task Die_letzte_Etappe_bleibt()
    {
        var offer = await SeedAsync();
        var stage = offer.Stages[0];

        var result = await new RemoveOfferStageHandler(Offers, [Participant], [Recalculator], _user, Clock)
            .Handle(new RemoveOfferStage(offer.Id.Value, stage.Id.Value, stage.Version), default);

        RuleOf(result).Should().Be("quotation.offer.last_stage");
        Participant.StageRemovals.Should().BeEmpty();
    }

    [Fact]
    public async Task Etappe_kopieren_meldet_Quelle_und_Ziel()
    {
        var offer = await SeedAsync();
        var source = offer.Stages[0];

        var result = await new CopyOfferStageHandler(Offers, [Participant], [Recalculator], _user)
            .Handle(new CopyOfferStage(offer.Id.Value, source.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        Participant.StageCopies.Should().Equal((offer.Id, source.Id, OfferStageId.From(result.Value)));
        offer.Stages.Should().HaveCount(2);
    }

    [Fact]
    public async Task Bei_umgewandelter_Offerte_sind_Etappen_gesperrt()
    {
        var offer = await SeedAsync();
        offer.MarkOrdered(Clock.UtcNow);

        var result = await new AddOfferStageHandler(Offers, _user).Handle(new AddOfferStage(offer.Id.Value, OfferSamples.Stage()), default);

        RuleOf(result).Should().Be(OfferGuard.LockedRule);
    }

    [Fact]
    public async Task Ohne_Aenderungsrecht_bleiben_die_Etappen_unberuehrt()
    {
        var offer = await SeedAsync();

        var result = await new AddOfferStageHandler(Offers, OfferTestUser.Reader()).Handle(new AddOfferStage(offer.Id.Value, OfferSamples.Stage()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        offer.Stages.Should().ContainSingle();
    }

    [Fact]
    public async Task Adressen_anlegen_aendern_und_loeschen()
    {
        var offer = await SeedAsync();
        var stage = offer.Stages[0];

        var added = await new AddOfferStageAddressHandler(Offers, _user)
            .Handle(new AddOfferStageAddress(offer.Id.Value, stage.Id.Value, OfferSamples.Address(name: "Muster")), default);
        var address = stage.Addresses.Should().ContainSingle().Subject;
        address.Id.Value.Should().Be(added.Value);

        var conflict = await new UpdateOfferStageAddressHandler(Offers, _user)
            .Handle(new UpdateOfferStageAddress(offer.Id.Value, stage.Id.Value, address.Id.Value, address.Version + 1, OfferSamples.Address(name: "x")), default);
        var changed = await new UpdateOfferStageAddressHandler(Offers, _user)
            .Handle(new UpdateOfferStageAddress(offer.Id.Value, stage.Id.Value, address.Id.Value, address.Version, OfferSamples.Address(OfferStageAddress.UnloadingType, "Beispiel", "Bern")), default);
        var wrongStage = await new RemoveOfferStageAddressHandler(Offers, _user, Clock)
            .Handle(new RemoveOfferStageAddress(offer.Id.Value, Guid.NewGuid(), address.Id.Value, address.Version), default);
        var removed = await new RemoveOfferStageAddressHandler(Offers, _user, Clock)
            .Handle(new RemoveOfferStageAddress(offer.Id.Value, stage.Id.Value, address.Id.Value, address.Version), default);

        conflict.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        changed.IsSuccess.Should().BeTrue();
        address.TypeNumber.Should().Be(OfferStageAddress.UnloadingType);
        address.City.Should().Be("Bern");
        wrongStage.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        removed.IsSuccess.Should().BeTrue();
        stage.Addresses.Should().BeEmpty();
    }

    [Fact]
    public void Validator_der_Etappe_prueft_die_Reihenfolge_der_Daten()
    {
        var result = new AddOfferStageValidator().Validate(
            new AddOfferStage(Guid.NewGuid(), OfferSamples.Stage(from: OfferSamples.Today, to: OfferSamples.Today.AddDays(-1))));

        result.Errors.Should().ContainSingle().Which.PropertyName.Should().Be("Data.DateTo");
    }
}

public sealed class OfferQueryHandlerTests : OfferHandlerTestBase
{
    [Fact]
    public async Task Einzelabruf_liefert_Kopf_Etappen_und_Adressen()
    {
        var offer = await SeedAsync();
        offer.AddStageAddress(offer.Stages[0].Id, OfferSamples.Address());

        var result = await new GetOfferHandler(Offers, OfferTestUser.Reader()).Handle(new GetOffer(offer.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Number.Should().Be("ZH2026-1001");
        result.Value.Data.Title.Should().Be("Umzug Muster");
        result.Value.Pricing.ExchangeRate.Should().Be(1m);
        result.Value.Stages.Should().ContainSingle().Which.Addresses.Should().ContainSingle().Which.Data.City.Should().Be("Zürich");
    }

    [Fact]
    public async Task Einzelabruf_einer_geloeschten_Offerte_meldet_nicht_gefunden()
    {
        var offer = await SeedAsync();
        Offers.Remove(offer);

        var result = await new GetOfferHandler(Offers, OfferTestUser.Reader()).Handle(new GetOffer(offer.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Einzelabruf_verlangt_das_Leserecht()
    {
        var offer = await SeedAsync();

        var result = await new GetOfferHandler(Offers, OfferTestUser.SignedInOnly()).Handle(new GetOffer(offer.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Suche_ohne_Administratorrecht_bleibt_im_eigenen_Bereich()
    {
        await SeedAsync("ZH2026-1001");
        await SeedAsync("BS2026-1001", TestDepartmentDirectory.BaselId);
        var handler = new ListOffersHandler(Offers, Users, [], OfferTestUser.Reader());

        var own = await handler.Handle(new ListOffers(), default);
        var other = await handler.Handle(new ListOffers { DepartmentId = TestDepartmentDirectory.BaselId }, default);

        own.Value.Items.Select(item => item.Number).Should().Equal("ZH2026-1001");
        Offers.LastCriteria!.DepartmentId.Should().Be(TestDepartmentDirectory.ZurichId);
        other.Value.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_eigenen_Bereich_findet_die_Suche_nichts()
    {
        await SeedAsync();
        Users.Departments.Clear();

        var result = await new ListOffersHandler(Offers, Users, [], OfferTestUser.Reader()).Handle(new ListOffers(), default);

        result.Value.TotalCount.Should().Be(0);
    }

    [Fact]
    public async Task Ein_Administrator_sucht_ueber_alle_Bereiche_und_blaettert()
    {
        for (var day = 0; day < 5; day++)
        {
            await SeedAsync($"ZH2026-{1001 + day}", data: OfferSamples.Data() with { OfferDate = OfferSamples.Today.AddDays(-day) });
        }

        await SeedAsync("BS2026-1001", TestDepartmentDirectory.BaselId, OfferSamples.Data(TestDepartmentDirectory.BaselId) with { OfferDate = OfferSamples.Today.AddDays(-10) });
        var handler = new ListOffersHandler(Offers, Users, [new FixedAmountReader(1234.55m)], OfferTestUser.Administrator());

        var page = await handler.Handle(new ListOffers { Page = 2, PageSize = 4 }, default);

        page.Value.TotalCount.Should().Be(6);
        page.Value.Page.Should().Be(2);
        page.Value.Items.Select(item => item.Number).Should().Equal("ZH2026-1005", "BS2026-1001");
        page.Value.Items.Should().AllSatisfy(item => item.TotalExclVat.Should().Be(1234.55m));
    }

    [Fact]
    public async Task Freie_Suche_findet_Namen_der_Etappenadressen()
    {
        var offer = await SeedAsync("ZH2026-1001");
        offer.AddStageAddress(offer.Stages[0].Id, OfferSamples.Address(name: "Huber"));
        await SeedAsync("ZH2026-1002");

        var result = await new ListOffersHandler(Offers, Users, [], OfferTestUser.Administrator()).Handle(new ListOffers { Search = "hub" }, default);

        result.Value.Items.Select(item => item.Number).Should().Equal("ZH2026-1001");
    }

    [Fact]
    public async Task Journal_der_Offerte()
    {
        var offer = await SeedAsync();
        await Journal(OfferTestUser.Editor()).RecordAsync(offer.Id, OfferEventKind.Printed, "Vorlage Standard", default);

        var result = await new ListOfferEventsHandler(Offers, Events, OfferTestUser.Reader()).Handle(new ListOfferEvents(offer.Id.Value), default);

        var entry = result.Value.Should().ContainSingle().Subject;
        entry.Kind.Should().Be("Printed");
        entry.UserName.Should().Be("anna");
        entry.UserId.Should().Be(OfferTestUser.AnnaId);
        entry.OccurredAt.Should().Be(Clock.UtcNow);
    }

    [Fact]
    public async Task Vorgaben_nennen_Administrator_Bereich_und_waehlbare_Status()
    {
        var result = await new GetOfferSettingsHandler(Users, OfferTestUser.Editor()).Handle(new GetOfferSettings(), default);

        result.Value.IsAdministrator.Should().BeFalse();
        result.Value.DepartmentId.Should().Be(TestDepartmentDirectory.ZurichId);
        result.Value.ManualStatusNumbers.Should().Equal(1, 3, 11, 14, 15);
    }

    [Fact]
    public async Task Verwendete_Waehrung_wird_erkannt()
    {
        var currency = Guid.NewGuid();
        var offer = await SeedAsync();
        offer.ChangePricing(new OfferPricingData(null, currency, 1.1m, false, 0m, 0m, 0m));
        var handler = new IsCurrencyUsedHandler(Offers, OfferTestUser.SignedInOnly());

        (await handler.Handle(new IsCurrencyUsed(currency), default)).Value.Should().BeTrue();
        (await handler.Handle(new IsCurrencyUsed(Guid.NewGuid()), default)).Value.Should().BeFalse();
    }
}
