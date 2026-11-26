using FluentAssertions;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Quotation.Tests.Offers;

public sealed class OfferNumbersTests
{
    [Theory]
    [InlineData("ZH", 2026, "ZH2026")]
    [InlineData(" 300 ", 2026, "3002026")]
    [InlineData(null, 2026, "2026")]
    [InlineData("", 999, "0999")]
    public void Zaehlername_ist_Abkuerzung_und_vierstelliges_Jahr(string? abbreviation, int year, string expected)
    {
        OfferNumbers.CounterName(abbreviation, year).Should().Be(expected);
    }

    [Fact]
    public void Zaehlername_kuerzt_die_Abkuerzung_auf_46_Zeichen_wie_das_Original()
    {
        OfferNumbers.CounterName(new string('A', 60), 2026).Should().Be(new string('A', 46) + "2026");
    }

    [Fact]
    public void Nummer_und_Nummer_der_Nachfass_Kopie()
    {
        OfferNumbers.Format("3002026", 1878).Should().Be("3002026-1878");
        OfferNumbers.FollowUp("3002026-1878", 2).Should().Be("3002026-1878-2");
    }

    [Theory]
    [InlineData("ZH2026-1001", 1001)]
    [InlineData("ZH2026-1001-1", null)]
    [InlineData("ZH2025-1001", null)]
    [InlineData("ZH2026-", null)]
    [InlineData("ZH2026-12a", null)]
    [InlineData("ZH2026-1234567890", null)]
    public void Laufende_Nummer_nur_bei_genau_Zaehlername_und_Ziffern(string number, int? expected)
    {
        OfferNumbers.RunningNumberOf(number, "ZH2026").Should().Be(expected);
    }

    [Theory]
    [InlineData(null, null, 1001)]
    [InlineData(5, null, 1001)]
    [InlineData(999, null, 1001)]
    [InlineData(1500, null, 1501)]
    [InlineData(1500, 1877, 1878)]
    [InlineData(null, 2000, 2001)]
    public void Naechster_Stand_ist_das_Groesste_aus_Zaehler_hoechster_Nummer_und_1001(int? counter, int? highest, int expected)
    {
        OfferNumbers.Next(counter, highest).Should().Be(expected);
    }
}

public sealed class OfferStatusRulesTests
{
    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    [InlineData(10, false)]
    [InlineData(11, true)]
    [InlineData(14, true)]
    [InlineData(15, true)]
    [InlineData(30, false)]
    public void Von_Hand_waehlbar_sind_1_3_11_14_15(int status, bool expected)
    {
        OfferStatusRules.IsManual(status).Should().Be(expected);
    }

    [Fact]
    public void Offen_heisst_unter_11()
    {
        OfferStatusRules.IsOpen(10).Should().BeTrue();
        OfferStatusRules.IsOpen(11).Should().BeFalse();
    }

    [Fact]
    public void Ein_alter_Status_darf_stehen_bleiben_aber_nicht_neu_gewaehlt_werden()
    {
        OfferStatusRules.CanChangeManually(30, 30).Should().BeTrue();
        OfferStatusRules.CanChangeManually(1, 2).Should().BeFalse();
        OfferStatusRules.CanChangeManually(1, 10).Should().BeFalse();
        OfferStatusRules.CanChangeManually(2, 3).Should().BeTrue();
    }
}

public sealed class OfferTests
{
    [Fact]
    public void Neue_Offerte_hat_Status_1_ohne_Ablehnung()
    {
        var offer = Offer.Create(
            OfferSamples.Data(statusNumber: OfferStatus.Declined) with { DeclineReasonNumber = 4, DeclineText = "zu teuer" },
            "ZH2026-1001",
            OfferId.New());

        offer.StatusNumber.Should().Be(OfferStatus.Captured);
        offer.DeclineReasonNumber.Should().BeNull();
        offer.DeclineText.Should().BeEmpty();
        offer.ExchangeRate.Should().Be(1m);
        offer.IsLocked.Should().BeFalse();
        offer.Stages.Should().BeEmpty();
    }

    [Fact]
    public void Nummer_Sprache_und_Bereich_sind_Pflicht()
    {
        var withoutNumber = () => Offer.Create(OfferSamples.Data(), " ", OfferId.New());
        var badLanguage = () => Offer.Create(OfferSamples.Data(language: "es"), "ZH2026-1001", OfferId.New());
        var noDepartment = () => Offer.Create(OfferSamples.Data() with { DepartmentId = Guid.Empty }, "ZH2026-1001", OfferId.New());

        withoutNumber.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.offer.number_required");
        badLanguage.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.offer.language_invalid");
        noDepartment.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.offer.department_required");
    }

    [Fact]
    public void Sprache_wird_normalisiert()
    {
        Offer.Create(OfferSamples.Data(language: " FR "), "ZH2026-1001", OfferId.New()).Language.Should().Be("fr");
    }

    [Fact]
    public void Formatierte_Texte_laufen_durch_die_Pruefung()
    {
        var offer = OfferSamples.NewOffer();

        offer.Change(OfferSamples.Data() with
        {
            IntroText = "<b>Sehr geehrte</b><script>alert(1)</script> Damen",
            InternalNotes = "<b>bleibt</b> reiner Text",
        });

        offer.IntroText.Should().Be("<p><strong>Sehr geehrte</strong> Damen</p>");
        offer.InternalNotes.Should().Be("<b>bleibt</b> reiner Text");
    }

    [Fact]
    public void Besichtigungsdatum_gilt_nur_mit_Kennzeichen()
    {
        var offer = OfferSamples.NewOffer();

        offer.Change(OfferSamples.Data() with { IsSurveyRequired = false, SurveyDate = OfferSamples.Today });
        offer.SurveyDate.Should().BeNull();

        offer.Change(OfferSamples.Data() with { IsSurveyRequired = true, SurveyDate = OfferSamples.Today });
        offer.SurveyDate.Should().Be(OfferSamples.Today);
    }

    [Fact]
    public void Kontaktperson_ohne_Adresse_entfaellt()
    {
        var offer = OfferSamples.NewOffer();

        offer.Change(OfferSamples.Data() with { AddressId = null, ContactId = Guid.NewGuid() });

        offer.ContactId.Should().BeNull();
    }

    [Fact]
    public void Ablehnung_gilt_nur_bei_Status_11_und_wird_beim_Verlassen_geleert()
    {
        var offer = OfferSamples.NewOffer();

        offer.ChangeStatus(OfferStatus.Declined, 4, " zu teuer ");
        offer.DeclineReasonNumber.Should().Be(4);
        offer.DeclineText.Should().Be("zu teuer");

        offer.ChangeStatus(OfferStatus.Negotiating, 4, "zu teuer");
        offer.StatusNumber.Should().Be(OfferStatus.Negotiating);
        offer.DeclineReasonNumber.Should().BeNull();
        offer.DeclineText.Should().BeEmpty();
    }

    [Theory]
    [InlineData(OfferStatus.FollowedUp)]
    [InlineData(OfferStatus.DossierOpened)]
    [InlineData(25)]
    public void Status_die_nur_das_System_setzt_sind_nicht_waehlbar(int status)
    {
        var offer = OfferSamples.NewOffer();

        var change = () => offer.ChangeStatus(status, null, null);
        var save = () => offer.Change(OfferSamples.Data(statusNumber: status));

        change.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.offer.status_not_selectable");
        save.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.offer.status_not_selectable");
        offer.StatusNumber.Should().Be(OfferStatus.Captured);
    }

    [Fact]
    public void Umgewandelte_Offerte_ist_gesperrt_der_Status_bleibt_waehlbar()
    {
        var offer = OfferSamples.NewOffer();
        var at = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

        offer.MarkOrdered(at);
        offer.MarkOrdered(at.AddDays(1));

        offer.StatusNumber.Should().Be(OfferStatus.Ordered);
        offer.OrderedAt.Should().Be(at);
        offer.IsLocked.Should().BeTrue();
        offer.Invoking(candidate => candidate.Change(OfferSamples.Data()))
            .Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.offer.locked");
        offer.Invoking(candidate => candidate.AddStage(OfferSamples.Stage()))
            .Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.offer.locked");

        offer.ChangeStatus(OfferStatus.Negotiating, null, null);
        offer.StatusNumber.Should().Be(OfferStatus.Negotiating);

        offer.ReleaseOrdered();
        offer.IsLocked.Should().BeFalse();
    }

    [Fact]
    public void Preisrechnung_ohne_Fremdwaehrung_hat_Kurs_1()
    {
        var offer = OfferSamples.NewOffer();

        offer.ChangePricing(new OfferPricingData(null, null, 0.9345m, false, 0m, 0m, 5m));

        offer.ExchangeRate.Should().Be(1m);
        offer.DiscountPercent.Should().Be(5m);
    }

    [Fact]
    public void Preisrechnung_prueft_Kurs_Pauschal_und_Rabatt()
    {
        var offer = OfferSamples.NewOffer();
        var currency = Guid.NewGuid();

        offer.Invoking(candidate => candidate.ChangePricing(new OfferPricingData(null, currency, 0.93456m, false, 0m, 0m, 0m)))
            .Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.offer.exchange_rate_invalid");
        offer.Invoking(candidate => candidate.ChangePricing(new OfferPricingData(null, null, 1m, true, 0m, 0m, 0m)))
            .Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.offer.flat_total_required");
        offer.Invoking(candidate => candidate.ChangePricing(new OfferPricingData(null, null, 1m, false, 0m, 0m, 100.5m)))
            .Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.offer.discount_invalid");

        offer.ChangePricing(new OfferPricingData(null, currency, 0.9345m, true, 1250.55m, 1338.21m, 0m));
        offer.CurrencyId.Should().Be(currency);
        offer.ExchangeRate.Should().Be(0.9345m);
        offer.FlatTotal.Should().Be(1250.55m);
    }

    [Fact]
    public void Etappen_erhalten_die_hoechste_Nummer_plus_eins()
    {
        var offer = OfferSamples.NewOffer();
        var second = offer.AddStage(OfferSamples.Stage("Packen"));
        var third = offer.AddStage(OfferSamples.Stage("Reinigung"));

        offer.RemoveStage(second.Id, DateTimeOffset.UnixEpoch, "anna");
        var fourth = offer.AddStage(OfferSamples.Stage("Entsorgung"));

        third.Number.Should().Be(3);
        fourth.Number.Should().Be(4);
        offer.Stages.Select(stage => stage.Name).Should().Equal("Umzug", "Reinigung", "Entsorgung");
        second.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public void Die_letzte_Etappe_laesst_sich_nicht_loeschen()
    {
        var offer = OfferSamples.NewOffer();

        offer.Invoking(candidate => candidate.RemoveStage(candidate.Stages[0].Id, DateTimeOffset.UnixEpoch, "anna"))
            .Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.offer.last_stage");
    }

    [Fact]
    public void Datum_bis_darf_nicht_vor_Datum_von_liegen()
    {
        var offer = OfferSamples.NewOffer();
        var stage = offer.Stages[0];

        offer.Invoking(candidate => candidate.ChangeStage(stage.Id, OfferSamples.Stage(from: OfferSamples.Today, to: OfferSamples.Today.AddDays(-1))))
            .Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("quotation.offer.stage_date_order");
    }

    [Fact]
    public void Adressen_erhalten_die_hoechste_Nr_plus_eins_und_werden_weich_geloescht()
    {
        var offer = OfferSamples.NewOffer();
        var stage = offer.Stages[0];
        var first = offer.AddStageAddress(stage.Id, OfferSamples.Address(name: "Erste"));
        var second = offer.AddStageAddress(stage.Id, OfferSamples.Address(OfferStageAddress.UnloadingType, "Zweite"));

        offer.RemoveStageAddress(first.Id, DateTimeOffset.UnixEpoch, "anna");
        var third = offer.AddStageAddress(stage.Id, OfferSamples.Address(name: "Dritte"));

        second.SortOrder.Should().Be(2);
        third.SortOrder.Should().Be(3);
        offer.Stages[0].Addresses.Select(address => address.Name).Should().Equal("Zweite", "Dritte");
    }

    [Fact]
    public void Etappe_kopieren_nimmt_die_Adressen_mit()
    {
        var offer = OfferSamples.NewOffer();
        var source = offer.Stages[0];
        offer.AddStageAddress(source.Id, OfferSamples.Address(name: "Lade"));
        offer.AddStageAddress(source.Id, OfferSamples.Address(OfferStageAddress.UnloadingType, "Ablade"));

        var copy = offer.CopyStage(source.Id);

        copy.Number.Should().Be(2);
        copy.Name.Should().Be(source.Name);
        copy.Addresses.Select(address => (address.SortOrder, address.Name)).Should().Equal((1, "Lade"), (2, "Ablade"));
        copy.Addresses.Select(address => address.Id).Should().NotIntersectWith(source.Addresses.Select(address => address.Id));
    }

    [Fact]
    public void Etappen_einer_anderen_Offerte_werden_mit_Nummern_uebernommen()
    {
        var source = OfferSamples.NewOffer();
        source.AddStage(OfferSamples.Stage("Zwei"));
        source.AddStage(OfferSamples.Stage("Drei"));
        source.RemoveStage(source.Stages[1].Id, DateTimeOffset.UnixEpoch, "anna");
        var target = Offer.Create(OfferSamples.Data(), "ZH2026-1002", OfferId.New());

        var map = target.CopyStagesFrom(source);

        target.Stages.Select(stage => (stage.Number, stage.Name)).Should().Equal((1, "Umzug"), (3, "Drei"));
        map.Should().HaveCount(2);
        map[source.Stages[1].Id].Should().Be(target.Stages[1].Id);
    }

    [Fact]
    public void Kunde_wird_nur_gesetzt_wenn_keiner_da_ist()
    {
        var offer = OfferSamples.NewOffer();
        var first = Guid.NewGuid();

        offer.AssignCustomer(first).Should().BeTrue();
        offer.AssignCustomer(Guid.NewGuid()).Should().BeFalse();
        offer.CustomerId.Should().Be(first);
    }

    [Fact]
    public void Uebernahme_behaelt_Status_Nummern_und_Schluessel()
    {
        var offer = Offer.FromLegacy(new OfferLegacyData
        {
            LegacyId = 4711,
            Number = "ZH2008-1001",
            Data = OfferSamples.Data() with { EditionNumber = 0 },
            StatusNumber = 30,
            Stages =
            [
                new OfferLegacyStage(81, 5, OfferSamples.Stage(from: OfferSamples.Today, to: OfferSamples.Today.AddDays(-3)), [new OfferLegacyStageAddress(91, 4, OfferSamples.Address())]),
            ],
        });

        offer.LegacyId.Should().Be(4711);
        offer.StatusNumber.Should().Be(30);
        offer.EditionNumber.Should().Be(0);
        offer.Stages.Should().ContainSingle().Which.Number.Should().Be(5);
        offer.Stages[0].LegacyId.Should().Be(81);
        offer.Stages[0].Addresses.Should().ContainSingle().Which.SortOrder.Should().Be(4);
    }

    [Fact]
    public void Nachfassen_setzt_Status_2()
    {
        var offer = OfferSamples.NewOffer();
        var at = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

        offer.MarkFollowedUp(at);

        offer.StatusNumber.Should().Be(OfferStatus.FollowedUp);
        offer.FollowedUpAt.Should().Be(at);
    }
}
