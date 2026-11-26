using FluentAssertions;
using Helios.Modules.Quotation.Application.OfferMailing;
using Helios.Modules.Quotation.Application.OfferPrinting;
using Helios.Modules.Quotation.Domain.OfferMailing;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Modules.Quotation.Tests.Offers;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Quotation.Tests.OfferMailing;

/// <summary>Offert-Mail aus dem Dialog «Mailen» und die Abfragen des Reiters «Nachfassen» (Entwurf «Offerte» 5.8, 8.5).</summary>
public sealed class OfferMailHandlerTests
{
    private readonly MailingWorld _world = new();

    private SendOfferMail Command(Offer offer, string body = "<p>Sehr geehrte Frau Muster</p>", string subject = "Offerte ZH2026-1001", params string[] to) =>
        new(offer.Id.Value, TestTemplates.TemplateId, to.Length > 0 ? to : ["anna@example.ch"], subject, body);

    [Fact]
    public async Task Der_Entwurf_nennt_Empfaenger_Betreff_Text_der_Vorlage_Absender_und_Anhang()
    {
        var offer = _world.AddOffer();
        _world.AddQuotationMailText("<p>[[BriefAnrede]]</p><p>Beiliegend unsere Offerte. [[Sachbearbeiter]], [[TelDirekt]], [[Zahlungskondition]] [[Rabatt]]</p>");

        var result = await _world.PrepareHandler(OfferTestUser.Reader()).Handle(new PrepareOfferMail(offer.Id.Value, TestTemplates.TemplateId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var draft = result.Value;
        draft.To.Should().Equal("anna@example.ch");
        draft.Subject.Should().Be("Offerte ZH2026-1001");
        draft.Body.Should().Be("<p>Sehr geehrte Frau Muster</p><p>Beiliegend unsere Offerte. Beat Berater, 044 111 22 33, 30 Tage netto [[Rabatt]]</p>");
        draft.Unresolved.Should().Equal("Rabatt");
        draft.SenderMode.Should().Be("shared");
        draft.From.Should().BeEmpty();
        draft.ReplyTo.Should().Be("beat@firma.ch");
        draft.TemplateName.Should().Be("Offerte Umzug");
        draft.CanAttachContract.Should().BeFalse("die Vorlage nennt keinen Vertrag");
        draft.ContractFileName.Should().BeNull();
        draft.Warnings.Should().Contain("Die Benutzer sind noch nicht angeschlossen.");
    }

    [Fact]
    public async Task Nennt_die_Vorlage_einen_Vertrag_kann_er_beiliegen()
    {
        var offer = _world.AddOffer();
        _world.Templates.ContractBlockId = Guid.NewGuid();

        var result = await _world.PrepareHandler(OfferTestUser.Reader()).Handle(new PrepareOfferMail(offer.Id.Value, TestTemplates.TemplateId), CancellationToken.None);

        result.Value.CanAttachContract.Should().BeTrue();
        result.Value.ContractFileName.Should().Be("Muster Anna ZH2026-1001-Vertrag.pdf");
        result.Value.AttachmentFileName.Should().Be("Muster Anna ZH2026-1001.pdf");
    }

    [Fact]
    public async Task Nennt_die_Vorlage_keinen_Mailtext_bleibt_der_Text_leer_mit_Hinweis()
    {
        var offer = _world.AddOffer();

        var result = await _world.PrepareHandler(OfferTestUser.Reader()).Handle(new PrepareOfferMail(offer.Id.Value, TestTemplates.TemplateId), CancellationToken.None);

        result.Value.Body.Should().BeEmpty();
        result.Value.Warnings.Should().Contain(warning => warning.Contains("nennt keinen Mailtext"));
    }

    [Fact]
    public async Task Ohne_Email_der_Kundenadresse_ist_der_Empfaenger_leer_mit_Hinweis()
    {
        var offer = _world.AddOffer();
        _world.PrintModels.RecipientEmail = "";

        var result = await _world.PrepareHandler(OfferTestUser.Reader()).Handle(new PrepareOfferMail(offer.Id.Value, TestTemplates.TemplateId), CancellationToken.None);

        result.Value.To.Should().BeEmpty();
        result.Value.Warnings.Should().Contain(warning => warning.Contains("keine E-Mail"));
    }

    [Fact]
    public async Task Eine_Vorlage_eines_anderen_Dokuments_wird_abgelehnt()
    {
        var offer = _world.AddOffer();
        _world.Templates.Usage = "invoice";

        var result = await _world.PrepareHandler(OfferTestUser.Reader()).Handle(new PrepareOfferMail(offer.Id.Value, TestTemplates.TemplateId), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
    }

    [Fact]
    public async Task Ohne_Leserecht_gibt_es_keinen_Entwurf()
    {
        var offer = _world.AddOffer();

        var result = await _world.PrepareHandler(OfferTestUser.SignedInOnly()).Handle(new PrepareOfferMail(offer.Id.Value, TestTemplates.TemplateId), CancellationToken.None);

        result.Errors[0].Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Senden_erzeugt_das_PDF_sendet_mit_Anhang_und_schreibt_das_Journal()
    {
        var offer = _world.AddOffer();

        var result = await _world.SendHandler(OfferTestUser.Editor()).Handle(Command(offer, to: [" anna@example.ch ", "ANNA@example.ch", "buero@example.ch"]), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.RecipientCount.Should().Be(2);
        result.Value.Unresolved.Should().Equal("Unbekannt");
        var mail = _world.MailSender.Sent.Should().ContainSingle().Subject;
        mail.To.Should().Equal("anna@example.ch", "buero@example.ch");
        mail.From.Should().BeEmpty("C-042 vorsichtig: Vorgabe-Absender des Servers");
        mail.ReplyTo.Should().Be("beat@firma.ch");
        mail.Subject.Should().Be("Offerte ZH2026-1001");
        mail.HtmlBody.Should().Contain("<p>Sehr geehrte Frau Muster</p>");
        var attachment = mail.Attachments.Should().ContainSingle().Subject;
        attachment.FileName.Should().Be("Muster Anna ZH2026-1001.pdf");
        attachment.ContentType.Should().Be("application/pdf");
        _world.PdfBuilder.Calls.Should().ContainSingle().Which.Should().Be((offer.Id, TestTemplates.TemplateId));
        var journal = _world.Events.Entries.Should().ContainSingle(entry => entry.Kind == OfferEventKind.Mailed).Subject;
        journal.OfferId.Should().Be(offer.Id);
        journal.Details.Should().Contain("anna@example.ch").And.Contain("Muster Anna ZH2026-1001.pdf");
        result.Value.ContractFileName.Should().BeNull();
        _world.ContractPdfBuilder.Calls.Should().BeEmpty("ohne «Vertrag beilegen» entsteht kein Vertrag");
    }

    [Fact]
    public async Task Auch_eine_umgewandelte_Offerte_laesst_sich_mailen()
    {
        var offer = _world.AddOffer();
        offer.MarkOrdered(new DateTimeOffset(2026, 11, 20, 8, 0, 0, TimeSpan.Zero));

        var result = await _world.SendHandler(OfferTestUser.Editor()).Handle(Command(offer), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Verbliebene_Platzhalter_verhindern_den_Versand_A034()
    {
        var offer = _world.AddOffer();

        var result = await _world.SendHandler(OfferTestUser.Editor()).Handle(Command(offer, body: "<p>[[BriefAnrede]]</p>"), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        MailingWorld.RuleOf(result.Errors).Should().Be(OfferMailErrors.PlaceholdersRemainRule);
        result.Errors[0].Message.Should().Contain("[[BriefAnrede]]");
        _world.MailSender.Sent.Should().BeEmpty();
        _world.PdfBuilder.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Ein_leerer_Text_wird_abgelehnt()
    {
        var offer = _world.AddOffer();

        var result = await _world.SendHandler(OfferTestUser.Editor()).Handle(Command(offer, body: "<p> </p>"), CancellationToken.None);

        result.Errors[0].Should().BeOfType<ValidationError>();
    }

    [Fact]
    public async Task Ohne_Aenderungsrecht_wird_nicht_gesendet()
    {
        var offer = _world.AddOffer();

        var result = await _world.SendHandler(OfferTestUser.Reader()).Handle(Command(offer), CancellationToken.None);

        result.Errors[0].Should().BeOfType<ForbiddenError>();
        _world.MailSender.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task Scheitert_der_Versand_meldet_der_Befehl_den_Fehler_ohne_Journal()
    {
        var offer = _world.AddOffer();
        _world.MailSender.Fails = true;

        var result = await _world.SendHandler(OfferTestUser.Editor()).Handle(Command(offer), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        _world.Events.Entries.Should().NotContain(entry => entry.Kind == OfferEventKind.Mailed);
    }

    [Fact]
    public async Task Scheitert_das_PDF_wird_nicht_gesendet()
    {
        var offer = _world.AddOffer();
        _world.PdfBuilder.Fails = true;

        var result = await _world.SendHandler(OfferTestUser.Editor()).Handle(Command(offer), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        _world.MailSender.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task Der_Vertrag_liegt_als_zweites_PDF_bei()
    {
        var offer = _world.AddOffer();

        var result = await _world.SendHandler(OfferTestUser.Editor()).Handle(Command(offer) with { AttachContract = true }, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.AttachmentFileName.Should().Be("Muster Anna ZH2026-1001.pdf");
        result.Value.ContractFileName.Should().Be("Muster Anna ZH2026-1001-Vertrag.pdf");
        result.Value.Unresolved.Should().Equal("Unbekannt", "SachbearbeiterInitialen");
        result.Value.Warnings.Should().Equal("Hinweis des Vertrags");
        var mail = _world.MailSender.Sent.Should().ContainSingle().Subject;
        mail.Attachments.Select(attachment => attachment.FileName).Should().Equal("Muster Anna ZH2026-1001.pdf", "Muster Anna ZH2026-1001-Vertrag.pdf");
        mail.Attachments.Should().OnlyContain(attachment => attachment.ContentType == "application/pdf");
        mail.Attachments[1].Content.Should().HaveCount(5, "der Inhalt kommt vom Vertrag, nicht vom Offert-PDF");
        _world.ContractPdfBuilder.Calls.Should().ContainSingle().Which.Should().Be((offer.Id, TestTemplates.TemplateId));
        var journal = _world.Events.Entries.Should().ContainSingle(entry => entry.Kind == OfferEventKind.Mailed).Subject;
        journal.Details.Should().Contain("Anhänge «Muster Anna ZH2026-1001.pdf», «Muster Anna ZH2026-1001-Vertrag.pdf»");
    }

    [Fact]
    public async Task Ohne_Vertrag_der_Vorlage_wird_nicht_gesendet()
    {
        var offer = _world.AddOffer();
        _world.ContractPdfBuilder.HasContract = false;

        var result = await _world.SendHandler(OfferTestUser.Editor()).Handle(Command(offer) with { AttachContract = true }, CancellationToken.None);

        MailingWorld.RuleOf(result.Errors).Should().Be(OfferPrintErrors.NoContractRule);
        _world.MailSender.Sent.Should().BeEmpty();
        _world.Events.Entries.Should().NotContain(entry => entry.Kind == OfferEventKind.Mailed);
    }

    [Fact]
    public async Task Scheitert_der_Vertrag_wird_nicht_gesendet()
    {
        var offer = _world.AddOffer();
        _world.ContractPdfBuilder.Fails = true;

        var result = await _world.SendHandler(OfferTestUser.Editor()).Handle(Command(offer) with { AttachContract = true }, CancellationToken.None);

        MailingWorld.RuleOf(result.Errors).Should().Be(OfferPrintErrors.ContractUnavailableRule);
        _world.MailSender.Sent.Should().BeEmpty();
    }

    [Fact]
    public void Ohne_Empfaenger_und_Betreff_lehnt_die_Pruefung_ab()
    {
        var validation = new SendOfferMailValidator().Validate(new SendOfferMail(Guid.NewGuid(), Guid.NewGuid(), [" "], "", "<p>x</p>"));

        validation.IsValid.Should().BeFalse();
        validation.Errors.Select(error => error.PropertyName).Should().Contain(["To", "Subject"]);
    }

    [Fact]
    public async Task Erneut_senden_sendet_eine_offene_Nachfass_Mail_sofort()
    {
        _world.AddOffer();
        _world.AddFollowUpGroup();
        _world.MailSender.Fails = true;
        await _world.RunHandler().Handle(new RunOfferFollowUp(new DateOnly(2026, 11, 25), false), CancellationToken.None);
        var entry = _world.FollowUps.Items.Single();
        _world.MailSender.Fails = false;

        var result = await _world.RetryHandler(OfferTestUser.Editor()).Handle(new RetryOfferFollowUp(entry.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Status.Should().Be("sent");
        result.Value.Attempts.Should().Be(2);
        result.Value.CanRetry.Should().BeFalse();
    }

    [Fact]
    public async Task Eine_gesendete_Nachfass_Mail_wird_nicht_erneut_gesendet()
    {
        _world.AddOffer();
        _world.AddFollowUpGroup();
        await _world.RunHandler().Handle(new RunOfferFollowUp(new DateOnly(2026, 11, 25), false), CancellationToken.None);
        var entry = _world.FollowUps.Items.Single();

        var result = await _world.RetryHandler(OfferTestUser.Editor()).Handle(new RetryOfferFollowUp(entry.Id.Value), CancellationToken.None);

        MailingWorld.RuleOf(result.Errors).Should().Be(OfferMailErrors.AlreadySentRule);
        _world.MailSender.Sent.Should().ContainSingle();
    }

    [Fact]
    public async Task Ist_die_Kopie_geloescht_wird_die_Mail_aufgegeben()
    {
        var offer = _world.AddOffer();
        _world.AddFollowUpGroup();
        _world.MailSender.Fails = true;
        await _world.RunHandler().Handle(new RunOfferFollowUp(new DateOnly(2026, 11, 25), false), CancellationToken.None);
        _world.Offers.Remove(_world.CopiesOf(offer).Single());
        _world.MailSender.Fails = false;

        var result = await _world.RetryHandler(OfferTestUser.Editor()).Handle(new RetryOfferFollowUp(_world.FollowUps.Items.Single().Id.Value), CancellationToken.None);

        result.Value.Status.Should().Be("failed");
        result.Value.LastError.Should().Contain("gelöscht");
        _world.MailSender.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task Das_Protokoll_zeigt_Original_und_Kopie_mit_den_Einstellungen()
    {
        var offer = _world.AddOffer();
        _world.AddFollowUpGroup();
        await _world.RunHandler().Handle(new RunOfferFollowUp(new DateOnly(2026, 11, 25), false), CancellationToken.None);
        var copy = _world.CopiesOf(offer).Single();

        var forOriginal = await _world.ListHandler(OfferTestUser.Reader()).Handle(new ListOfferFollowUps(offer.Id.Value), CancellationToken.None);
        var forCopy = await _world.ListHandler(OfferTestUser.Administrator()).Handle(new ListOfferFollowUps(copy.Id.Value), CancellationToken.None);

        forOriginal.Value.Items.Should().ContainSingle().Which.CopyNumber.Should().Be("ZH2026-1001-1");
        forCopy.Value.Items.Should().ContainSingle().Which.SourceNumber.Should().Be("ZH2026-1001");
        forOriginal.Value.Settings.CanRun.Should().BeFalse();
        forCopy.Value.Settings.CanRun.Should().BeTrue();
        forOriginal.Value.Settings.WindowFrom.Should().Be("08:00");
        forOriginal.Value.Settings.WindowTo.Should().Be("17:00");
        forOriginal.Value.Settings.AttachPdf.Should().BeFalse();
        forOriginal.Value.Settings.IncludeFlatRateOffers.Should().BeTrue();
        forOriginal.Value.Settings.SenderMode.Should().Be("shared");
    }

    [Fact]
    public async Task Ohne_Leserecht_gibt_es_kein_Protokoll()
    {
        var result = await _world.ListHandler(OfferTestUser.SignedInOnly()).Handle(new ListOfferFollowUps(Guid.NewGuid()), CancellationToken.None);

        result.Errors[0].Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Das_Protokoll_aller_Offerten_sieht_nur_ein_Administrator()
    {
        var reader = await _world.ListHandler(OfferTestUser.Reader()).Handle(new ListOfferFollowUps(null), CancellationToken.None);
        var administrator = await _world.ListHandler(OfferTestUser.Administrator()).Handle(new ListOfferFollowUps(null), CancellationToken.None);

        reader.Errors[0].Should().BeOfType<ForbiddenError>();
        administrator.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Die_Status_haben_feste_Schluessel()
    {
        OfferFollowUpDto.StatusCode(OfferFollowUpStatus.Pending).Should().Be("pending");
        OfferFollowUpDto.StatusCode(OfferFollowUpStatus.Sent).Should().Be("sent");
        OfferFollowUpDto.StatusCode(OfferFollowUpStatus.Failed).Should().Be("failed");
        OfferFollowUpOutcomes.ReasonCode(OfferFollowUpSkipReason.NoRecipientEmail).Should().Be("noRecipientEmail");
    }
}
