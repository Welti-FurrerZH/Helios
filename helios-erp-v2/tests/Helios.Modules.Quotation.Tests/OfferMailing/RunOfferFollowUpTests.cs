using FluentAssertions;
using Helios.Modules.Quotation.Application.OfferMailing;
using Helios.Modules.Quotation.Domain.OfferMailing;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Modules.Quotation.Tests.Offers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Tests.OfferMailing;

/// <summary>Lauf des automatischen Nachfassens (<see cref="RunOfferFollowUp"/>; Entwurf «Offerte» 5.9, F-21 bis F-28).</summary>
public sealed class RunOfferFollowUpTests
{
    private static readonly DateOnly Wednesday = new(2026, 11, 25);

    private readonly MailingWorld _world = new();

    private Task<FluentResults.Result<OfferFollowUpRunDto>> RunAsync(bool dryRun = false, DateOnly? today = null) =>
        _world.RunHandler().Handle(new RunOfferFollowUp(today ?? Wednesday, dryRun), CancellationToken.None);

    [Fact]
    public void Ohne_Stichtag_lehnt_die_Pruefung_ab() =>
        new RunOfferFollowUpValidator().Validate(new RunOfferFollowUp(default, false)).IsValid.Should().BeFalse();

    [Fact]
    public async Task Ohne_Administrator_oder_Recht_des_Dienstes_ist_der_Lauf_verweigert()
    {
        var result = await _world.RunHandler(OfferTestUser.Editor()).Handle(new RunOfferFollowUp(Wednesday, true), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors[0].Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Ein_Administrator_darf_von_Hand_laufen_lassen()
    {
        var result = await _world.RunHandler(OfferTestUser.Administrator()).Handle(new RunOfferFollowUp(Wednesday, true), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Eine_faellige_Offerte_wird_kopiert_rabattiert_gespeichert_und_dann_gemailt()
    {
        var offer = _world.AddOffer(discountPercent: 10m);
        _world.AddFollowUpGroup();

        var result = await RunAsync();

        result.IsSuccess.Should().BeTrue();
        var item = result.Value.Items.Should().ContainSingle().Subject;
        item.Outcome.Should().Be(OfferFollowUpOutcomes.FollowedUp);
        item.CopyNumber.Should().Be("ZH2026-1001-1");

        // Kopie mit Nummer + «-1», Datum bleibt, Gesamtrabatt 10 + 5; Original und Kopie auf Status 2.
        var copy = _world.CopiesOf(offer).Should().ContainSingle().Subject;
        copy.Number.Should().Be("ZH2026-1001-1");
        copy.OfferDate.Should().Be(offer.OfferDate);
        copy.DiscountPercent.Should().Be(15m);
        copy.StatusNumber.Should().Be(OfferStatus.FollowedUp);
        offer.StatusNumber.Should().Be(OfferStatus.FollowedUp);
        _world.Recalculator.Calls.Should().Contain(copy.Id);

        // Ausgang: gesendet; zuerst gespeichert, dann gesendet, dann der Versuch gespeichert (F-22).
        var entry = _world.FollowUps.Items.Should().ContainSingle().Subject;
        entry.Status.Should().Be(OfferFollowUpStatus.Sent);
        entry.SourceOfferId.Should().Be(offer.Id);
        entry.CopyOfferId.Should().Be(copy.Id);
        entry.DiscountPercent.Should().Be(5m);
        _world.Steps.Should().ContainInOrder("save", "send", "save");

        var mail = _world.MailSender.Sent.Should().ContainSingle().Subject;
        mail.To.Should().Equal("anna@example.ch");
        mail.Subject.Should().Be("Ihre Offerte mit 5 % Rabatt, Offerte ZH2026-1001-1");
        mail.From.Should().BeEmpty();
        mail.ReplyTo.Should().Be("beat@firma.ch");
        mail.Attachments.Should().BeEmpty("C-043 vorläufig: ohne Anhang");
        mail.HtmlBody.Should().Contain("Sehr geehrte Frau Muster").And.Contain("zusätzlich 5 %").And.Contain("30 Tage netto").And.Contain("044 111 22 33");

        // Journal an beiden.
        _world.Events.Entries.Where(entry => entry.Kind == OfferEventKind.FollowedUp).Select(entry => entry.OfferId)
            .Should().BeEquivalentTo([offer.Id, copy.Id]);
        _world.Events.Entries.Single(entry => entry.Kind == OfferEventKind.FollowedUp && entry.OfferId == offer.Id).UserId.Should().BeNull();
    }

    [Fact]
    public async Task Der_Probelauf_listet_und_aendert_nichts()
    {
        var offer = _world.AddOffer();
        _world.AddFollowUpGroup();

        var result = await RunAsync(dryRun: true);

        var item = result.Value.Items.Should().ContainSingle().Subject;
        item.Outcome.Should().Be(OfferFollowUpOutcomes.Planned);
        item.CopyNumber.Should().Be("ZH2026-1001-1");
        item.Recipient.Should().Be("anna@example.ch");
        item.DiscountPercent.Should().Be(5m);
        _world.CopiesOf(offer).Should().BeEmpty();
        offer.StatusNumber.Should().Be(OfferStatus.Captured);
        _world.FollowUps.Items.Should().BeEmpty();
        _world.MailSender.Sent.Should().BeEmpty();
        _world.Transaction.Saves.Should().Be(0);
    }

    [Fact]
    public async Task Ohne_Email_beim_Empfaenger_wird_vor_der_Kopie_uebergangen_F22()
    {
        var offer = _world.AddOffer(addressId: MailingWorld.AddressWithoutEmailId);
        _world.AddFollowUpGroup();

        var result = await RunAsync();

        var item = result.Value.Items.Should().ContainSingle().Subject;
        item.Outcome.Should().Be(OfferFollowUpOutcomes.Skipped);
        item.Reason.Should().Be("noRecipientEmail");
        _world.CopiesOf(offer).Should().BeEmpty();
        offer.StatusNumber.Should().Be(OfferStatus.Captured);
    }

    [Fact]
    public async Task Noch_nicht_faellige_Offerten_werden_nur_gezaehlt()
    {
        _world.AddOffer(offerDate: Wednesday.AddDays(-13));
        _world.AddFollowUpGroup(daysBack: 14);

        var result = await RunAsync();

        result.Value.Items.Should().BeEmpty();
        // Der Kandidat liegt innerhalb der kürzesten Frist aller Bereiche nicht: Er wird gar nicht geprüft.
        result.Value.CandidateCount.Should().Be(0);
    }

    [Fact]
    public async Task Die_Frist_gilt_je_Bereich()
    {
        _world.AddOffer(number: "ZH2026-1001", offerDate: Wednesday.AddDays(-10));
        _world.AddOffer(number: "BS2026-1001", offerDate: Wednesday.AddDays(-10), departmentId: TestDepartmentDirectory.BaselId);
        _world.AddFollowUpGroup(daysBack: 14);
        _world.AddFollowUpGroup(daysBack: 7, departmentId: TestDepartmentDirectory.BaselId);

        var result = await RunAsync();

        result.Value.CandidateCount.Should().Be(2);
        result.Value.NotYetDueCount.Should().Be(1);
        result.Value.Items.Should().ContainSingle().Which.Number.Should().Be("BS2026-1001");
    }

    [Fact]
    public async Task Am_Wochenende_wird_nicht_nachgefasst()
    {
        var offer = _world.AddOffer();
        _world.AddFollowUpGroup();

        var result = await RunAsync(today: new DateOnly(2026, 11, 28));

        result.Value.IsWorkday.Should().BeFalse();
        result.Value.Items.Should().BeEmpty();
        _world.CopiesOf(offer).Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_Nachfass_Gruppe_im_Bereich_wird_uebergangen()
    {
        _world.AddOffer(departmentId: TestDepartmentDirectory.BaselId);
        _world.AddFollowUpGroup();

        var result = await RunAsync();

        result.Value.Items.Should().ContainSingle().Which.Reason.Should().Be("noMailText");
    }

    [Fact]
    public async Task Scheitert_der_Versand_bleibt_die_Mail_offen_und_der_naechste_Lauf_sendet_sie_ohne_neue_Kopie()
    {
        var offer = _world.AddOffer();
        _world.AddFollowUpGroup();
        _world.MailSender.Fails = true;

        var first = await RunAsync();

        first.Value.Items.Should().ContainSingle().Which.Outcome.Should().Be(OfferFollowUpOutcomes.SendFailed);
        var entry = _world.FollowUps.Items.Should().ContainSingle().Subject;
        entry.Status.Should().Be(OfferFollowUpStatus.Pending);
        entry.Attempts.Should().Be(1);
        entry.LastError.Should().Contain("nicht erreichbar");
        _world.CopiesOf(offer).Should().ContainSingle("Kopie und Statuswechsel sind gespeichert, auch wenn der Versand scheitert");

        _world.MailSender.Fails = false;
        var second = await RunAsync();

        second.Value.Items.Should().ContainSingle().Which.Outcome.Should().Be(OfferFollowUpOutcomes.Retried);
        entry.Status.Should().Be(OfferFollowUpStatus.Sent);
        _world.CopiesOf(offer).Should().ContainSingle();
        _world.MailSender.Sent.Should().ContainSingle();
    }

    [Fact]
    public async Task Nach_der_Hoechstzahl_von_Versuchen_wird_die_Mail_aufgegeben()
    {
        _world.Settings = _world.Settings with { MaxAttempts = 2 };
        _world.AddOffer();
        _world.AddFollowUpGroup();
        _world.MailSender.Fails = true;

        await RunAsync();
        await RunAsync();
        var third = await RunAsync();

        var entry = _world.FollowUps.Items.Should().ContainSingle().Subject;
        entry.Status.Should().Be(OfferFollowUpStatus.Failed);
        entry.Attempts.Should().Be(2);
        third.Value.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_Gesamtrabatt_steigt_der_Rabatt_der_berechtigten_Zeilen_der_Kopie()
    {
        var offer = _world.AddOffer();
        var service = _world.AddPosition(offer, PriceLineKind.Service, 10m);
        var fee = _world.AddPosition(offer, PriceLineKind.Fee, 0m);
        _world.AddFollowUpGroup(discountPercent: 2.5m);

        await RunAsync();

        var copy = _world.CopiesOf(offer).Single();
        var copied = _world.Positions.All.Where(position => position.OfferId == copy.Id.Value).ToList();
        copied.Single(position => position.Kind == PriceLineKind.Service).DiscountPercent.Should().Be(12.5m);
        copied.Single(position => position.Kind == PriceLineKind.Fee).DiscountPercent.Should().Be(0m);
        service.DiscountPercent.Should().Be(10m, "das Original bleibt unverändert");
        fee.DiscountPercent.Should().Be(0m);
        copy.DiscountPercent.Should().Be(0m);
    }

    [Fact]
    public async Task Pauschalofferten_erhalten_den_Rabatt_auf_den_Pauschalbetrag_F23()
    {
        var offer = _world.AddOffer(isFlatRate: true, flatTotal: 1234.55m);
        _world.AddFollowUpGroup(discountPercent: 2.5m);

        await RunAsync();

        var copy = _world.CopiesOf(offer).Single();
        copy.IsFlatRate.Should().BeTrue();
        copy.FlatTotal.Should().Be(1203.70m);
        copy.FlatTotalForeign.Should().Be(1203.70m);
        offer.FlatTotal.Should().Be(1234.55m);
    }

    [Fact]
    public async Task Pauschalofferten_lassen_sich_per_Einstellung_ausnehmen()
    {
        _world.Settings = _world.Settings with { IncludeFlatRateOffers = false };
        _world.AddOffer(isFlatRate: true, flatTotal: 500m);
        _world.AddFollowUpGroup();

        var result = await RunAsync();

        result.Value.Items.Should().ContainSingle().Which.Reason.Should().Be("flatRateExcluded");
        _world.FollowUps.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Offerten_mit_Total_0_werden_uebergangen()
    {
        _world.Total = 0m;
        _world.AddOffer();
        _world.AddFollowUpGroup();

        var result = await RunAsync();

        result.Value.Items.Should().ContainSingle().Which.Reason.Should().Be("zeroTotal");
    }

    [Fact]
    public async Task Ein_Textblock_mit_unbekanntem_Platzhalter_wird_nicht_gesendet_A034()
    {
        var offer = _world.AddOffer();
        _world.AddFollowUpGroup(body: "<p>[[BriefAnrede]] [[Offertnummer]]</p>");

        var result = await RunAsync();

        var item = result.Value.Items.Should().ContainSingle().Subject;
        item.Reason.Should().Be("mailTextInvalid");
        item.Message.Should().Contain("[[Offertnummer]]");
        _world.CopiesOf(offer).Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_Kontaktangaben_des_Sachbearbeiters_werden_Telefon_und_EMail_leer_ersetzt_und_vermerkt()
    {
        _world.People.HasContactDetails = false;
        _world.AddOffer();
        _world.AddFollowUpGroup();

        await RunAsync();

        var entry = _world.FollowUps.Items.Single();
        entry.Warnings.Should().Contain("[[EMail]]").And.Contain("[[TelDirekt]]");
        entry.ReplyTo.Should().BeNull();
        _world.MailSender.Sent.Single().HtmlBody.Should().NotContain("[[");
    }

    [Fact]
    public async Task Ein_Konflikt_beim_Speichern_verwirft_die_Kopie_und_sendet_nichts()
    {
        _world.AddOffer();
        _world.AddFollowUpGroup();
        _world.Transaction.FailNextSave = true;

        var result = await RunAsync();

        var item = result.Value.Items.Should().ContainSingle().Subject;
        item.Outcome.Should().Be(OfferFollowUpOutcomes.Failed);
        item.Message.Should().Contain("gleichzeitig");
        _world.Steps.Should().ContainInOrder("save-failed", "discard");
        _world.MailSender.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task Per_Einstellung_liegt_die_neue_Offerte_als_PDF_bei()
    {
        _world.Settings = _world.Settings with { AttachPdf = true };
        var offer = _world.AddOffer();
        _world.AddFollowUpGroup();

        await RunAsync();

        var entry = _world.FollowUps.Items.Single();
        entry.AttachmentTemplateId.Should().Be(TestTemplates.TemplateId);
        _world.PdfBuilder.Calls.Should().ContainSingle().Which.Offer.Should().Be(_world.CopiesOf(offer).Single().Id);
        _world.MailSender.Sent.Single().Attachments.Should().ContainSingle().Which.ContentType.Should().Be("application/pdf");
    }

    [Fact]
    public async Task Per_Einstellung_sendet_der_Sachbearbeiter_selbst()
    {
        _world.MailSettings = new OfferMailSettings(SendAsClerk: true);
        _world.AddOffer();
        _world.AddFollowUpGroup();

        await RunAsync();

        var mail = _world.MailSender.Sent.Single();
        mail.From.Should().Be("beat@firma.ch");
        mail.ReplyTo.Should().BeNull();
    }

    [Fact]
    public async Task Eine_zweite_Nachfass_Kopie_erhaelt_die_naechste_Folge_F28()
    {
        var offer = _world.AddOffer();
        _world.AddFollowUpGroup();
        await RunAsync();
        offer.ChangeStatus(OfferStatus.Captured, null, null);

        await RunAsync();

        _world.CopiesOf(offer).Select(copy => copy.Number).Should().BeEquivalentTo(["ZH2026-1001-1", "ZH2026-1001-2"]);
    }
}
