using FluentAssertions;
using Helios.Modules.Quotation.Application.OfferHandover;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.OfferHandover;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Modules.Quotation.Tests.Offers;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Quotation.Tests.OfferHandover;

public sealed class MarkOfferOrderedHandlerTests : OfferHandlerTestBase
{
    internal InMemoryOfferOrderLinkRepository Links { get; } = new();

    private MarkOfferOrderedHandler Handler(OfferTestUser? user = null)
    {
        var current = user ?? OfferTestUser.SignedInOnly();
        return new MarkOfferOrderedHandler(Offers, Links, Journal(current), current, Clock);
    }

    [Fact]
    public async Task Setzt_Status_15_OrderedAt_Verknuepfung_und_Journal()
    {
        var offer = await SeedAsync();
        var order = Guid.NewGuid();

        var result = await Handler().Handle(new MarkOfferOrdered(offer.Id.Value, order), default);

        result.IsSuccess.Should().BeTrue();
        offer.StatusNumber.Should().Be(OfferStatus.Ordered);
        offer.OrderedAt.Should().Be(Clock.UtcNow);
        offer.IsLocked.Should().BeTrue();
        Offers.Updates.Should().Be(1);
        var link = Links.Visible.Should().ContainSingle().Subject;
        link.OfferId.Should().Be(offer.Id);
        link.OrderId.Should().Be(order);
        link.LinkedAt.Should().Be(Clock.UtcNow);
        var entry = Events.Entries.Should().ContainSingle().Subject;
        entry.Kind.Should().Be(OfferEventKind.Ordered);
        entry.Details.Should().Be($"Auftrag erfasst: Status 1 → 15 (Auftrag {order})");
    }

    [Fact]
    public async Task Genuegt_eine_Anmeldung_ohne_Recht_der_Offerte()
    {
        var offer = await SeedAsync();

        var result = await Handler(OfferTestUser.SignedInOnly()).Handle(new MarkOfferOrdered(offer.Id.Value, Guid.NewGuid()), default);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Ohne_Anmeldung_wird_abgelehnt()
    {
        var offer = await SeedAsync();
        var anonymous = new OfferTestUser { IsAuthenticated = false, Id = null };

        var result = await Handler(anonymous).Handle(new MarkOfferOrdered(offer.Id.Value, Guid.NewGuid()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        offer.StatusNumber.Should().Be(OfferStatus.Captured);
        Links.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Derselbe_Auftrag_ein_zweites_Mal_aendert_nichts()
    {
        var offer = await SeedAsync();
        var order = Guid.NewGuid();
        await Handler().Handle(new MarkOfferOrdered(offer.Id.Value, order), default);

        // Der Benutzer setzt den Status danach von Hand zurück; der Abgleich meldet denselben Auftrag erneut.
        offer.ChangeStatus(OfferStatus.Negotiating, null, null);
        Clock.UtcNow = Clock.UtcNow.AddDays(1);
        var result = await Handler().Handle(new MarkOfferOrdered(offer.Id.Value, order), default);

        result.IsSuccess.Should().BeTrue();
        offer.StatusNumber.Should().Be(OfferStatus.Negotiating);
        Links.All.Should().ContainSingle();
        Events.Entries.Should().ContainSingle();
        Offers.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Weiterer_Auftrag_ergibt_weitere_Verknuepfung_und_behaelt_den_ersten_Zeitpunkt()
    {
        var offer = await SeedAsync();
        var first = Clock.UtcNow;
        await Handler().Handle(new MarkOfferOrdered(offer.Id.Value, Guid.NewGuid()), default);
        Clock.UtcNow = first.AddHours(3);
        var second = Guid.NewGuid();

        var result = await Handler().Handle(new MarkOfferOrdered(offer.Id.Value, second), default);

        result.IsSuccess.Should().BeTrue();
        offer.OrderedAt.Should().Be(first);
        Links.Visible.Should().HaveCount(2);
        Events.Entries.Should().HaveCount(2);
        Events.Entries[1].Details.Should().Be($"Weiterer Auftrag erfasst (Auftrag {second})");
    }

    [Fact]
    public async Task Setzt_auch_einen_abgelehnten_Status_und_leert_die_Ablehnung()
    {
        var offer = await SeedAsync();
        offer.ChangeStatus(OfferStatus.Declined, 2, "zu teuer");

        await Handler().Handle(new MarkOfferOrdered(offer.Id.Value, Guid.NewGuid()), default);

        offer.StatusNumber.Should().Be(OfferStatus.Ordered);
        offer.DeclineReasonNumber.Should().BeNull();
        offer.DeclineText.Should().BeEmpty();
    }

    [Fact]
    public async Task Unbekannte_oder_geloeschte_Offerte_ist_nicht_gefunden()
    {
        var offer = await SeedAsync();
        Offers.Remove(offer);

        var deleted = await Handler().Handle(new MarkOfferOrdered(offer.Id.Value, Guid.NewGuid()), default);
        var unknown = await Handler().Handle(new MarkOfferOrdered(Guid.NewGuid(), Guid.NewGuid()), default);

        deleted.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        Links.All.Should().BeEmpty();
    }

    [Fact]
    public void Leere_Ids_sind_ungueltig()
    {
        var validator = new MarkOfferOrderedValidator();

        validator.Validate(new MarkOfferOrdered(Guid.Empty, Guid.NewGuid())).IsValid.Should().BeFalse();
        validator.Validate(new MarkOfferOrdered(Guid.NewGuid(), Guid.Empty)).IsValid.Should().BeFalse();
        validator.Validate(new MarkOfferOrdered(Guid.NewGuid(), Guid.NewGuid())).IsValid.Should().BeTrue();
    }
}

public sealed class ReleaseOfferOrderHandlerTests : OfferHandlerTestBase
{
    internal InMemoryOfferOrderLinkRepository Links { get; } = new();

    private MarkOfferOrderedHandler Mark() => new(Offers, Links, Journal(OfferTestUser.SignedInOnly()), OfferTestUser.SignedInOnly(), Clock);

    private ReleaseOfferOrderHandler Handler(OfferTestUser? user = null) => new(Offers, Links, user ?? OfferTestUser.SignedInOnly());

    [Fact]
    public async Task Letzter_Auftrag_geloescht_beendet_den_Schreibschutz_und_laesst_den_Status()
    {
        var offer = await SeedAsync();
        var order = Guid.NewGuid();
        await Mark().Handle(new MarkOfferOrdered(offer.Id.Value, order), default);

        var result = await Handler().Handle(new ReleaseOfferOrder(offer.Id.Value, order), default);

        result.IsSuccess.Should().BeTrue();
        offer.OrderedAt.Should().BeNull();
        offer.IsLocked.Should().BeFalse();
        offer.StatusNumber.Should().Be(OfferStatus.Ordered);
        Links.Visible.Should().BeEmpty();
        Links.All.Should().ContainSingle().Which.IsDeleted.Should().BeTrue();
        OfferGuard.EnsureEditable(offer).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Solange_ein_weiterer_Auftrag_besteht_bleibt_der_Schreibschutz()
    {
        var offer = await SeedAsync();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        await Mark().Handle(new MarkOfferOrdered(offer.Id.Value, first), default);
        await Mark().Handle(new MarkOfferOrdered(offer.Id.Value, second), default);

        await Handler().Handle(new ReleaseOfferOrder(offer.Id.Value, first), default);

        offer.IsLocked.Should().BeTrue();
        Links.Visible.Should().ContainSingle().Which.OrderId.Should().Be(second);
    }

    [Fact]
    public async Task Ohne_Verknuepfung_und_wiederholt_geschieht_nichts()
    {
        var offer = await SeedAsync();
        var order = Guid.NewGuid();
        await Mark().Handle(new MarkOfferOrdered(offer.Id.Value, order), default);
        await Handler().Handle(new ReleaseOfferOrder(offer.Id.Value, order), default);
        var updates = Offers.Updates;

        var again = await Handler().Handle(new ReleaseOfferOrder(offer.Id.Value, order), default);
        var other = await Handler().Handle(new ReleaseOfferOrder(offer.Id.Value, Guid.NewGuid()), default);

        again.IsSuccess.Should().BeTrue();
        other.IsSuccess.Should().BeTrue();
        Offers.Updates.Should().Be(updates);
    }

    [Fact]
    public async Task Unbekannte_Offerte_meldet_Erfolg()
    {
        var result = await Handler().Handle(new ReleaseOfferOrder(Guid.NewGuid(), Guid.NewGuid()), default);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Ohne_Anmeldung_wird_abgelehnt()
    {
        var anonymous = new OfferTestUser { IsAuthenticated = false, Id = null };

        var result = await Handler(anonymous).Handle(new ReleaseOfferOrder(Guid.NewGuid(), Guid.NewGuid()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }
}

public sealed class AssignOfferCustomerHandlerTests : OfferHandlerTestBase
{
    private AssignOfferCustomerHandler Handler(OfferTestUser? user = null) => new(Offers, user ?? OfferTestUser.SignedInOnly());

    [Fact]
    public async Task Setzt_den_Kunden_einer_Offerte_ohne_Kunden_auch_bei_Schreibschutz()
    {
        var offer = await SeedAsync();
        offer.MarkOrdered(Clock.UtcNow);
        var customer = Guid.NewGuid();

        var result = await Handler().Handle(new AssignOfferCustomer(offer.Id.Value, customer), default);

        result.IsSuccess.Should().BeTrue();
        offer.CustomerId.Should().Be(customer);
        Offers.Updates.Should().Be(1);
    }

    [Fact]
    public async Task Ueberschreibt_keinen_vorhandenen_Kunden()
    {
        var existing = Guid.NewGuid();
        var offer = await SeedAsync(data: OfferSamples.Data() with { CustomerId = existing });

        var result = await Handler().Handle(new AssignOfferCustomer(offer.Id.Value, Guid.NewGuid()), default);

        result.IsSuccess.Should().BeTrue();
        offer.CustomerId.Should().Be(existing);
        Offers.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Geloeschte_Offerte_bleibt_unberuehrt()
    {
        var offer = await SeedAsync();
        Offers.Remove(offer);

        var result = await Handler().Handle(new AssignOfferCustomer(offer.Id.Value, Guid.NewGuid()), default);

        result.IsSuccess.Should().BeTrue();
        offer.CustomerId.Should().BeNull();
    }

    [Fact]
    public async Task Ohne_Anmeldung_wird_abgelehnt()
    {
        var offer = await SeedAsync();
        var anonymous = new OfferTestUser { IsAuthenticated = false, Id = null };

        var result = await Handler(anonymous).Handle(new AssignOfferCustomer(offer.Id.Value, Guid.NewGuid()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        offer.CustomerId.Should().BeNull();
    }
}

public sealed class OfferHandoverDeletionGuardTests : OfferHandlerTestBase
{
    internal InMemoryOfferOrderLinkRepository Links { get; } = new();

    internal TestDossierDirectory Dossiers { get; } = new();

    [Fact]
    public async Task Ohne_Auftrag_und_Dossier_darf_geloescht_werden()
    {
        var offer = await SeedAsync();

        var result = await new OfferHandoverDeletionGuard(Links, Dossiers).CanDeleteAsync(offer.Id, default);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Ein_verknuepfter_Auftrag_sperrt_das_Loeschen()
    {
        var offer = await SeedAsync();
        await Links.AddAsync(OfferOrderLink.Create(offer.Id, Guid.NewGuid(), Clock.UtcNow), default);

        var result = await new OfferHandoverDeletionGuard(Links, Dossiers).CanDeleteAsync(offer.Id, default);

        RuleOf(result).Should().Be(OfferHandoverDeletionGuard.OrderedRule);
    }

    [Fact]
    public async Task Ein_Dossier_sperrt_das_Loeschen_und_die_Meldung_nennt_seine_Nummer()
    {
        var offer = await SeedAsync();
        Dossiers.Dossiers[offer.Id.Value] = [new(Guid.NewGuid(), 260012, false), new(Guid.NewGuid(), null, true)];

        var result = await new OfferHandoverDeletionGuard(Links, Dossiers).CanDeleteAsync(offer.Id, default);

        RuleOf(result).Should().Be(OfferHandoverDeletionGuard.InDossierRule);
        result.Errors.Should().ContainSingle().Which.Message.Should().Be("Die Offerte steht in den Dossiers 260012, ohne Nummer; sie lässt sich nicht löschen.");
    }

    [Fact]
    public async Task Ohne_angeschlossenes_Dossier_ruht_die_Sperre()
    {
        var offer = await SeedAsync();
        var unavailable = new TestDossierDirectory { IsAvailable = false };
        unavailable.Dossiers[offer.Id.Value] = [new(Guid.NewGuid(), 1, false)];

        var result = await new OfferHandoverDeletionGuard(Links, unavailable).CanDeleteAsync(offer.Id, default);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task DeleteOffer_fragt_die_Sperre_und_loescht_nicht()
    {
        var offer = await SeedAsync();
        Dossiers.Dossiers[offer.Id.Value] = [new(Guid.NewGuid(), 260012, false)];
        var guard = new OfferHandoverDeletionGuard(Links, Dossiers);
        var handler = new DeleteOfferHandler(Offers, [guard], OfferTestUser.Editor());

        var result = await handler.Handle(new DeleteOffer(offer.Id.Value, offer.Version), default);

        RuleOf(result).Should().Be(OfferHandoverDeletionGuard.InDossierRule);
        offer.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Die_Ersatz_Umsetzung_kennt_kein_Dossier()
    {
        var directory = new Helios.Modules.Quotation.Application.Common.Ports.UnavailableOfferDossierDirectory();

        directory.IsAvailable.Should().BeFalse();
        (await directory.FindDossiersAsync(Guid.NewGuid(), default)).Should().BeEmpty();
    }
}
