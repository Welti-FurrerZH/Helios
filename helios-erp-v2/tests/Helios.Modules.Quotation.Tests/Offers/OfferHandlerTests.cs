using FluentAssertions;
using FluentResults;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Quotation.Tests.Offers;

/// <summary>Gemeinsame Teile der Tests der Befehle und Abfragen.</summary>
public abstract class OfferHandlerTestBase
{
    internal InMemoryOfferRepository Offers { get; } = new();

    internal InMemoryOfferEventRepository Events { get; } = new();

    internal OfferTestClock Clock { get; } = new();

    internal TestDepartmentDirectory Departments { get; } = new();

    internal TestUserContext Users { get; } = new();

    internal RecordingParticipant Participant { get; } = new();

    internal RecordingRecalculator Recalculator { get; } = new();

    internal TestOfferNumberAllocator Numbers { get; }

    protected OfferHandlerTestBase()
    {
        Numbers = new TestOfferNumberAllocator(Offers);
    }

    internal OfferJournal Journal(OfferTestUser user) => new(Events, user, Clock);

    internal OfferCopier Copier(OfferTestUser user) => new(Offers, Numbers, Departments, Journal(user), [Participant], Clock);

    internal async Task<Offer> SeedAsync(string number = "ZH2026-1001", Guid? departmentId = null, OfferData? data = null)
    {
        var offer = OfferSamples.NewOffer(number, departmentId, data);
        await Offers.AddAsync(offer);
        return offer;
    }

    internal static string? RuleOf(IResultBase result) =>
        result.Errors.OfType<BusinessRuleError>().Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null).FirstOrDefault();
}

public sealed class CreateOfferHandlerTests : OfferHandlerTestBase
{
    private CreateOfferHandler Handler(OfferTestUser user, OfferCreationDefaults? defaults = null) =>
        new(Offers, Numbers, Departments, Users, Journal(user), defaults ?? OfferCreationDefaults.None, user, Clock);

    [Fact]
    public async Task Ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var result = await Handler(OfferTestUser.Reader()).Handle(new CreateOffer(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        Offers.All.Should().BeEmpty();
        Numbers.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Neu_legt_Offerte_mit_Nummer_Vorgaben_und_Etappe_1_an()
    {
        Numbers.SetCounter("ZH2026", 1877);
        var customer = Guid.NewGuid();
        var address = Guid.NewGuid();

        var result = await Handler(OfferTestUser.Editor()).Handle(new CreateOffer(CustomerId: customer, AddressId: address, Language: "FR"), default);

        result.IsSuccess.Should().BeTrue();
        var offer = Offers.All.Should().ContainSingle().Subject;
        offer.Id.Value.Should().Be(result.Value);
        offer.Number.Should().Be("ZH2026-1878");
        Numbers.Calls.Should().Equal(("ZH", 2026));
        offer.StatusNumber.Should().Be(OfferStatus.Captured);
        offer.EditionNumber.Should().Be(1);
        offer.OfferDate.Should().Be(OfferSamples.Today);
        offer.FirstContactDate.Should().Be(OfferSamples.Today);
        offer.DepartmentId.Should().Be(TestDepartmentDirectory.ZurichId);
        offer.ClerkUserId.Should().Be(OfferTestUser.AnnaId);
        offer.ConsultantUserId.Should().BeNull();
        offer.CustomerId.Should().Be(customer);
        offer.AddressId.Should().Be(address);
        offer.Language.Should().Be("fr");
        var stage = offer.Stages.Should().ContainSingle().Subject;
        stage.Number.Should().Be(1);
        stage.DateFrom.Should().Be(OfferSamples.Today);
        Events.Entries.Should().ContainSingle().Which.Kind.Should().Be(OfferEventKind.Created);
    }

    [Fact]
    public async Task Die_erste_Nummer_eines_Jahres_ist_1001()
    {
        var result = await Handler(OfferTestUser.Editor()).Handle(new CreateOffer(), default);

        Offers.All.Single(offer => offer.Id.Value == result.Value).Number.Should().Be("ZH2026-1001");
    }

    [Fact]
    public async Task Berater_und_Verkaeufer_kommen_aus_den_Vorgaben()
    {
        var consultant = Guid.NewGuid();
        Users.LegacyUsers[41] = consultant;

        var result = await Handler(OfferTestUser.Editor(), new OfferCreationDefaults(41, 99)).Handle(new CreateOffer(), default);

        result.IsSuccess.Should().BeTrue();
        Offers.All[0].ConsultantUserId.Should().Be(consultant);
        Offers.All[0].SalesUserId.Should().BeNull();
    }

    [Fact]
    public async Task Ohne_Administratorrecht_gilt_der_eigene_Bereich()
    {
        var other = await Handler(OfferTestUser.Editor()).Handle(new CreateOffer(DepartmentId: TestDepartmentDirectory.BaselId), default);
        var own = await Handler(OfferTestUser.Editor()).Handle(new CreateOffer(DepartmentId: TestDepartmentDirectory.ZurichId), default);

        other.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        own.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Ein_Administrator_waehlt_den_Bereich()
    {
        var result = await Handler(OfferTestUser.Administrator()).Handle(new CreateOffer(DepartmentId: TestDepartmentDirectory.BaselId), default);

        result.IsSuccess.Should().BeTrue();
        Offers.All[0].DepartmentId.Should().Be(TestDepartmentDirectory.BaselId);
        Offers.All[0].Number.Should().Be("BS2026-1001");
    }

    [Fact]
    public async Task Ohne_Bereich_laesst_sich_nichts_anlegen()
    {
        Users.Departments.Clear();

        var result = await Handler(OfferTestUser.Editor()).Handle(new CreateOffer(), default);

        RuleOf(result).Should().Be("quotation.offer.no_department");
        Numbers.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_Systemverwaltung_scheitert_das_Anlegen_mit_nicht_verfuegbar()
    {
        var handler = new CreateOfferHandler(
            Offers,
            Numbers,
            new Application.Common.Ports.UnavailableOfferDepartmentDirectory(),
            Users,
            Journal(OfferTestUser.Editor()),
            OfferCreationDefaults.None,
            OfferTestUser.Editor(),
            Clock);

        var result = await handler.Handle(new CreateOffer(), default);

        RuleOf(result).Should().Be("integration.offer_department_directory.unavailable");
        Offers.All.Should().BeEmpty();
    }

    [Fact]
    public void Eine_unbekannte_Sprache_lehnt_der_Validator_ab()
    {
        new CreateOfferValidator().Validate(new CreateOffer(Language: "es")).IsValid.Should().BeFalse();
        new CreateOfferValidator().Validate(new CreateOffer(Language: null)).IsValid.Should().BeTrue();
    }
}

public sealed class UpdateOfferHandlerTests : OfferHandlerTestBase
{
    private UpdateOfferHandler Handler(OfferTestUser user) => new(Offers, Departments, [Recalculator], Journal(user), user);

    [Fact]
    public async Task Speichern_aendert_Kopf_und_Texte()
    {
        var offer = await SeedAsync();

        var result = await Handler(OfferTestUser.Editor()).Handle(
            new UpdateOffer(offer.Id.Value, offer.Version, OfferSamples.Data(title: "Neuer Titel") with { ClosingText = "Freundliche Grüsse" }),
            default);

        result.IsSuccess.Should().BeTrue();
        offer.Title.Should().Be("Neuer Titel");
        offer.ClosingText.Should().Be("<p>Freundliche Grüsse</p>");
        Offers.Updates.Should().Be(1);
        Recalculator.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Abweichende_Versionsmarke_ist_ein_Konflikt()
    {
        var offer = await SeedAsync();

        var result = await Handler(OfferTestUser.Editor()).Handle(new UpdateOffer(offer.Id.Value, offer.Version + 1, OfferSamples.Data(title: "x")), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        offer.Title.Should().Be("Umzug Muster");
    }

    [Fact]
    public async Task Umgewandelte_Offerte_ist_schreibgeschuetzt()
    {
        var offer = await SeedAsync();
        offer.MarkOrdered(Clock.UtcNow);

        var result = await Handler(OfferTestUser.Editor()).Handle(new UpdateOffer(offer.Id.Value, offer.Version, OfferSamples.Data(statusNumber: OfferStatus.Ordered)), default);

        RuleOf(result).Should().Be(OfferGuard.LockedRule);
    }

    [Fact]
    public async Task Den_Bereich_aendert_nur_ein_Administrator()
    {
        var offer = await SeedAsync();
        var data = OfferSamples.Data(TestDepartmentDirectory.BaselId);

        var refused = await Handler(OfferTestUser.Editor()).Handle(new UpdateOffer(offer.Id.Value, offer.Version, data), default);
        var accepted = await Handler(OfferTestUser.Administrator()).Handle(new UpdateOffer(offer.Id.Value, offer.Version, data), default);

        refused.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        accepted.IsSuccess.Should().BeTrue();
        offer.DepartmentId.Should().Be(TestDepartmentDirectory.BaselId);
    }

    [Fact]
    public async Task Die_Sparte_muss_zum_Bereich_gehoeren()
    {
        var offer = await SeedAsync();

        var wrong = await Handler(OfferTestUser.Editor()).Handle(
            new UpdateOffer(offer.Id.Value, offer.Version, OfferSamples.Data() with { BranchId = TestDepartmentDirectory.BaselStorageId }),
            default);
        var right = await Handler(OfferTestUser.Editor()).Handle(
            new UpdateOffer(offer.Id.Value, offer.Version, OfferSamples.Data() with { BranchId = TestDepartmentDirectory.ZurichRemovalsId }),
            default);

        RuleOf(wrong).Should().Be("quotation.offer.branch_invalid");
        right.IsSuccess.Should().BeTrue();
        offer.BranchId.Should().Be(TestDepartmentDirectory.ZurichRemovalsId);
    }

    [Fact]
    public async Task Statuswechsel_und_neues_Datum_kommen_ins_Journal_bzw_rechnen_neu()
    {
        var offer = await SeedAsync();

        var result = await Handler(OfferTestUser.Editor()).Handle(
            new UpdateOffer(offer.Id.Value, offer.Version, OfferSamples.Data(statusNumber: OfferStatus.Negotiating) with { OfferDate = OfferSamples.Today.AddDays(3) }),
            default);

        result.IsSuccess.Should().BeTrue();
        Events.Entries.Should().ContainSingle().Which.Details.Should().Be("Status 1 → 3");
        Recalculator.Calls.Should().Equal(offer.Id);
    }

    [Fact]
    public void Berater_und_Sachbearbeiter_sind_Pflicht()
    {
        var result = new UpdateOfferValidator().Validate(
            new UpdateOffer(Guid.NewGuid(), 0, OfferSamples.Data() with { ConsultantUserId = null, ClerkUserId = Guid.Empty }));

        result.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo("Data.ConsultantUserId", "Data.ClerkUserId");
        result.Errors.Select(error => error.ErrorMessage).Should().Contain(OfferMessages.ConsultantRequired);
    }
}

public sealed class OfferStatusAndAgentsHandlerTests : OfferHandlerTestBase
{
    [Fact]
    public async Task Status_laesst_sich_auch_bei_umgewandelter_Offerte_wechseln()
    {
        var offer = await SeedAsync();
        offer.MarkOrdered(Clock.UtcNow);
        var user = OfferTestUser.Editor();

        var result = await new ChangeOfferStatusHandler(Offers, Journal(user), user)
            .Handle(new ChangeOfferStatus(offer.Id.Value, OfferStatus.Declined, 2, "zu spät", offer.Version), default);

        result.IsSuccess.Should().BeTrue();
        offer.StatusNumber.Should().Be(OfferStatus.Declined);
        offer.DeclineReasonNumber.Should().Be(2);
        Events.Entries.Should().ContainSingle().Which.Kind.Should().Be(OfferEventKind.StatusChanged);
    }

    [Fact]
    public async Task Status_2_ist_von_Hand_nicht_waehlbar()
    {
        var offer = await SeedAsync();
        var user = OfferTestUser.Editor();

        var result = await new ChangeOfferStatusHandler(Offers, Journal(user), user)
            .Handle(new ChangeOfferStatus(offer.Id.Value, OfferStatus.FollowedUp, null, null, offer.Version), default);

        RuleOf(result).Should().Be("quotation.offer.status_not_selectable");
        Events.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task Agenten_werden_mit_eigenem_Befehl_gesetzt()
    {
        var offer = await SeedAsync();
        var agent = Guid.NewGuid();
        var contact = Guid.NewGuid();

        var result = await new ChangeOfferAgentsHandler(Offers, OfferTestUser.Editor())
            .Handle(new ChangeOfferAgents(offer.Id.Value, offer.Version, OfferAgentsData.None with { OriginAgentAddressId = agent, OriginAgentContactId = contact, BookingAgentContactId = contact }), default);

        result.IsSuccess.Should().BeTrue();
        offer.OriginAgentAddressId.Should().Be(agent);
        offer.OriginAgentContactId.Should().Be(contact);
        offer.BookingAgentContactId.Should().BeNull();
    }
}

public sealed class DeleteOfferHandlerTests : OfferHandlerTestBase
{
    private DeleteOfferHandler Handler(OfferTestUser user, params IOfferDeletionGuard[] guards) => new(Offers, guards, user);

    [Fact]
    public async Task Loeschen_verlangt_das_Loeschrecht()
    {
        var offer = await SeedAsync();

        var result = await Handler(new OfferTestUser(OfferPermissions.View, OfferPermissions.Edit)).Handle(new DeleteOffer(offer.Id.Value, offer.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        offer.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Loeschen_ist_weich()
    {
        var offer = await SeedAsync();

        var result = await Handler(OfferTestUser.Editor()).Handle(new DeleteOffer(offer.Id.Value, offer.Version), default);

        result.IsSuccess.Should().BeTrue();
        offer.IsDeleted.Should().BeTrue();
        Offers.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Eine_umgewandelte_Offerte_laesst_sich_nicht_loeschen()
    {
        var offer = await SeedAsync();
        offer.MarkOrdered(Clock.UtcNow);

        var result = await Handler(OfferTestUser.Editor()).Handle(new DeleteOffer(offer.Id.Value, offer.Version), default);

        RuleOf(result).Should().Be("quotation.offer.ordered");
        offer.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Der_Ursprung_einer_Nachfass_Kopie_laesst_sich_nicht_loeschen()
    {
        var offer = await SeedAsync();
        await Copier(OfferTestUser.Editor()).CopyAsync(offer.Id, OfferCopyMode.FollowUp, default);

        var result = await Handler(OfferTestUser.Editor()).Handle(new DeleteOffer(offer.Id.Value, offer.Version), default);

        RuleOf(result).Should().Be("quotation.offer.has_follow_up_copies");
    }

    [Fact]
    public async Task Eine_weitere_Loeschsperre_wird_beachtet()
    {
        var offer = await SeedAsync();

        var result = await Handler(OfferTestUser.Editor(), new RefusingDeletionGuard()).Handle(new DeleteOffer(offer.Id.Value, offer.Version), default);

        result.Errors.Should().ContainSingle().Which.Message.Should().Be("Ein Dossier führt diese Offerte.");
        offer.IsDeleted.Should().BeFalse();
    }
}

public sealed class CopyOfferTests : OfferHandlerTestBase
{
    private CopyOfferHandler Handler(OfferTestUser user) => new(Offers, Copier(user), Users, user);

    [Fact]
    public async Task Kopie_erhaelt_neue_Nummer_Status_1_Datum_heute_und_alle_Etappen()
    {
        var source = await SeedAsync(data: OfferSamples.Data() with { OfferDate = OfferSamples.Today.AddDays(-30), EditionNumber = 3, IntroText = "Hallo" });
        source.ChangeStatus(OfferStatus.Declined, 2, "zu teuer");
        source.ChangePricing(new OfferPricingData(null, Guid.NewGuid(), 0.9345m, false, 0m, 0m, 7.5m));
        var second = source.AddStage(OfferSamples.Stage("Reinigung"));
        source.AddStageAddress(second.Id, OfferSamples.Address());

        var result = await Handler(OfferTestUser.Editor()).Handle(new CopyOffer(source.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        var copy = Offers.All.Single(offer => offer.Id.Value == result.Value);
        copy.Number.Should().Be("ZH2026-1002");
        copy.StatusNumber.Should().Be(OfferStatus.Captured);
        copy.DeclineReasonNumber.Should().BeNull();
        copy.EditionNumber.Should().Be(1);
        copy.OfferDate.Should().Be(OfferSamples.Today);
        copy.IntroText.Should().Be(source.IntroText);
        copy.ClerkUserId.Should().Be(source.ClerkUserId);
        copy.ExchangeRate.Should().Be(0.9345m);
        copy.DiscountPercent.Should().Be(7.5m);
        copy.FollowUpOfOfferId.Should().BeNull();
        copy.Stages.Select(stage => (stage.Number, stage.Name)).Should().Equal((1, "Umzug"), (2, "Reinigung"));
        copy.Stages[1].Addresses.Should().ContainSingle();

        var context = Participant.Copies.Should().ContainSingle().Subject;
        context.Mode.Should().Be(OfferCopyMode.Manual);
        context.Source.Should().Be(source.Id);
        context.Target.Should().Be(copy.Id);
        context.StageMap[second.Id].Should().Be(copy.Stages[1].Id);
        Events.Entries.Select(entry => (entry.OfferId, entry.Kind)).Should().BeEquivalentTo(new[] { (copy.Id, OfferEventKind.Copied), (source.Id, OfferEventKind.Copied) });
    }

    [Fact]
    public async Task Eine_umgewandelte_Offerte_laesst_sich_kopieren()
    {
        var source = await SeedAsync();
        source.MarkOrdered(Clock.UtcNow);

        var result = await Handler(OfferTestUser.Editor()).Handle(new CopyOffer(source.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        Offers.All.Single(offer => offer.Id.Value == result.Value).IsLocked.Should().BeFalse();
    }

    [Fact]
    public async Task Offerte_eines_anderen_Bereichs_kopiert_nur_ein_Administrator()
    {
        var source = await SeedAsync("BS2026-1001", TestDepartmentDirectory.BaselId);

        var refused = await Handler(OfferTestUser.Editor()).Handle(new CopyOffer(source.Id.Value), default);
        var accepted = await Handler(OfferTestUser.Administrator()).Handle(new CopyOffer(source.Id.Value), default);

        RuleOf(refused).Should().Be("quotation.offer.copy_other_department");
        accepted.IsSuccess.Should().BeTrue();
        Offers.All.Single(offer => offer.Id.Value == accepted.Value).Number.Should().Be("BS2026-1002");
    }

    [Fact]
    public async Task Nachfassen_kopiert_mit_Nummer_des_Originals_und_Folge()
    {
        var source = await SeedAsync(data: OfferSamples.Data() with { OfferDate = OfferSamples.Today.AddDays(-14) });
        var copier = Copier(OfferTestUser.Editor());

        var first = await copier.CopyAsync(source.Id, OfferCopyMode.FollowUp, default);
        var second = await copier.CopyAsync(source.Id, OfferCopyMode.FollowUp, default);

        var copies = Offers.All.Where(offer => offer.Id == first || offer.Id == second).OrderBy(offer => offer.FollowUpSequence).ToList();
        copies.Select(offer => offer.Number).Should().Equal("ZH2026-1001-1", "ZH2026-1001-2");
        copies.Should().AllSatisfy(copy =>
        {
            copy.FollowUpOfOfferId.Should().Be(source.Id);
            copy.StatusNumber.Should().Be(OfferStatus.FollowedUp);
            copy.OfferDate.Should().Be(OfferSamples.Today.AddDays(-14));
        });
        source.StatusNumber.Should().Be(OfferStatus.FollowedUp);
        source.FollowedUpAt.Should().Be(Clock.UtcNow);
        Numbers.Calls.Should().BeEmpty();
        Participant.Copies.Select(context => context.Mode).Should().Equal(OfferCopyMode.FollowUp, OfferCopyMode.FollowUp);
    }
}
