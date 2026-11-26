using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Mailing;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Tests.Printing;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using NSubstitute;

namespace Helios.Modules.Invoice.Tests.Mailing;

/// <summary>Mailvorschlag und Versand der Rechnung (Entwurf 5.8): nur über <see cref="IMailSender"/>.</summary>
public sealed class InvoiceMailerTests
{
    private static readonly Guid _templateId = Guid.NewGuid();
    private static readonly Guid _mailTextId = Guid.NewGuid();

    private readonly IInvoiceRepository _invoices = Substitute.For<IInvoiceRepository>();
    private readonly IInvoicePrintModelLoader _loader = Substitute.For<IInvoicePrintModelLoader>();
    private readonly IInvoiceTemplateSource _templates = Substitute.For<IInvoiceTemplateSource>();
    private readonly IInvoiceMailTexts _mailTexts = Substitute.For<IInvoiceMailTexts>();
    private readonly IInvoicePdfArchive _pdfs = Substitute.For<IInvoicePdfArchive>();
    private readonly IInvoiceOrganisation _organisation = Substitute.For<IInvoiceOrganisation>();
    private readonly IMailSender _mailSender = Substitute.For<IMailSender>();
    private readonly ICurrentUser _user = Substitute.For<ICurrentUser>();
    private readonly IDateTimeProvider _clock = Substitute.For<IDateTimeProvider>();
    private readonly InvoiceDocument _final = InvoicePrintTestData.Final();
    private readonly InvoiceDocument _draft = InvoicePrintTestData.Draft();
    private MailMessage? _sent;

    public InvoiceMailerTests()
    {
        _user.HasPermission(InvoicePermissions.Edit).Returns(true);
        _user.Id.Returns(new UserId(InvoicePrintTestData.UserId));
        _clock.UtcNow.Returns(new DateTimeOffset(2026, 11, 26, 10, 0, 0, TimeSpan.Zero));
        _invoices.GetByIdAsync(_final.Id, Arg.Any<CancellationToken>()).Returns(_final);
        _invoices.GetByIdAsync(_draft.Id, Arg.Any<CancellationToken>()).Returns(_draft);
        _loader.LoadAsync(_final.Id.Value, false, Arg.Any<CancellationToken>())
            .Returns(Result.Ok(Source(InvoicePrintTestData.Model() with { InvoiceId = _final.Id.Value }, isFinal: true)));
        _loader.LoadAsync(_draft.Id.Value, false, Arg.Any<CancellationToken>())
            .Returns(Result.Ok(Source(InvoicePrintTestData.Model() with { InvoiceId = _draft.Id.Value, IsDraft = true, Number = null }, isFinal: false)));
        _templates.GetContentAsync(_templateId, "de", Arg.Any<CancellationToken>()).Returns(Result.Ok(Content("invoice", _mailTextId)));
        _templates.ListAsync(Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(Result.Ok<IReadOnlyList<InvoiceTemplateOption>>([]));
        _mailTexts.IsAvailable.Returns(true);
        _mailTexts.GetAsync(_mailTextId, "de", Arg.Any<CancellationToken>())
            .Returns(new InvoiceMailText(_mailTextId, "Betreff des Mailtexts", "<p>[[BriefAnrede]]</p><p>Anbei die Rechnung [[RechnungNr]].</p><p>[[Sachbearbeiter]]</p>"));
        _pdfs.GetAsync(_final.Id.Value, Arg.Any<Guid?>(), false, Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new InvoicePdf([0x25, 0x50, 0x44, 0x46], "Rechnung-1256965.pdf", 2, ["Hinweis der Ablage"])));
        _organisation.GetUserContactsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(
        [
            new InvoiceUserContact(InvoicePrintTestData.ClerkId, "Petra Beispiel", "", "+41 00 000 00 01", "petra.beispiel@example.ch", false),
        ]);
        _mailSender.SendAsync(Arg.Do<MailMessage>(message => _sent = message), Arg.Any<CancellationToken>()).Returns(Result.Ok());
    }

    private static InvoicePrintSource Source(InvoicePrintModel model, bool isFinal) =>
        new(model, InvoicePrintTestData.DepartmentId, isFinal, InvoicePrintTestData.ClerkId, ["Hinweis vom Laden"]);

    private static InvoiceTemplateContent Content(string usage, Guid? mailTextId) =>
        new(_templateId, "Rechnung PU", usage, "de", "", "", "", "", mailTextId);

    private InvoiceMailer Mailer(InvoiceMailSettings? settings = null) =>
        new(_invoices, _loader, _templates, _mailTexts, _pdfs, _organisation, _mailSender, settings ?? new InvoiceMailSettings(), _user, _clock);

    private const string Body = "<p>Guten Tag</p><p>Anbei die Rechnung 1256965.</p>";

    // ---- Vorschlag -------------------------------------------------------------------------

    [Fact]
    public async Task Vorschlag_nennt_Empfänger_Betreff_gefüllten_Text_Absender_und_Anhang()
    {
        var result = await Mailer().ProposeAsync(_final.Id.Value, _templateId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var proposal = result.Value;
        proposal.InvoiceId.Should().Be(_final.Id.Value);
        proposal.TemplateId.Should().Be(_templateId);
        proposal.TemplateName.Should().Be("Rechnung PU");
        proposal.To.Should().Equal("hans.muster@example.ch");
        proposal.Subject.Should().Be("Rechnung 1256965", "der Betreff ist fest, nicht der des Mailtexts");
        proposal.Body.Should().Be("<p>Sehr geehrter Herr Muster</p><p>Anbei die Rechnung 1256965.</p><p>Petra Beispiel</p>");
        proposal.SenderMode.Should().Be("shared");
        proposal.From.Should().BeEmpty();
        proposal.ReplyTo.Should().Be("petra.beispiel@example.ch");
        proposal.AttachmentFileName.Should().Be("Rechnung-1256965.pdf");
        proposal.Unresolved.Should().BeEmpty();
        proposal.Warnings.Should().Equal("Hinweis vom Laden");
        await _mailSender.DidNotReceiveWithAnyArgs().SendAsync(default!, default);
    }

    [Fact]
    public async Task Vorschlag_meldet_Marken_ohne_Wert_und_fehlende_E_Mail()
    {
        _loader.LoadAsync(_final.Id.Value, false, Arg.Any<CancellationToken>())
            .Returns(Result.Ok(Source(InvoicePrintTestData.Model() with { LetterSalutation = "", RecipientEmail = "", Clerk = null }, isFinal: true)));

        var proposal = (await Mailer().ProposeAsync(_final.Id.Value, _templateId, CancellationToken.None)).Value;

        proposal.To.Should().BeEmpty();
        proposal.Unresolved.Should().Equal("BriefAnrede", "Sachbearbeiter");
        proposal.Body.Should().Contain("[[BriefAnrede]]");
        proposal.ReplyTo.Should().BeNull();
        proposal.Warnings.Should().Contain(warning => warning.Contains("keine E-Mail hinterlegt"))
            .And.Contain(warning => warning.Contains("Für den Sachbearbeiter ist keine E-Mail bekannt"));
    }

    [Fact]
    public async Task Ohne_gewählte_Vorlage_gilt_die_erste_Vorlage_Rechnung_des_Bereichs()
    {
        // So ruft die Sammelmail der Serie (Paket R5): ohne Vorlage, gesendet wird mit der genannten.
        _templates.ListAsync(InvoicePrintTestData.DepartmentId, Arg.Any<CancellationToken>()).Returns(Result.Ok<IReadOnlyList<InvoiceTemplateOption>>(
        [
            new InvoiceTemplateOption(Guid.NewGuid(), "Brief allgemein", InvoicePrintTestData.DepartmentId, "general"),
            new InvoiceTemplateOption(Guid.NewGuid(), "Rechnung alle Bereiche", null, "invoice"),
            new InvoiceTemplateOption(_templateId, "Rechnung PU", InvoicePrintTestData.DepartmentId, "invoice"),
        ]));

        var proposal = (await Mailer().ProposeAsync(_final.Id.Value, null, CancellationToken.None)).Value;

        proposal.TemplateId.Should().Be(_templateId);
        proposal.TemplateName.Should().Be("Rechnung PU");
        proposal.Body.Should().StartWith("<p>Sehr geehrter Herr Muster</p>");
    }

    [Fact]
    public async Task Vorschlag_ohne_Vorlage_oder_ohne_Mailtext_hat_einen_leeren_Text_mit_Hinweis()
    {
        var without = (await Mailer().ProposeAsync(_final.Id.Value, null, CancellationToken.None)).Value;
        without.Body.Should().BeEmpty();
        without.TemplateId.Should().BeNull();
        without.Warnings.Should().Contain(warning => warning.StartsWith("Für den Bereich gibt es keine Druckvorlage «Rechnung»", StringComparison.Ordinal));

        _templates.GetContentAsync(_templateId, "de", Arg.Any<CancellationToken>()).Returns(Result.Ok(Content("general", null)));
        var noMailText = (await Mailer().ProposeAsync(_final.Id.Value, _templateId, CancellationToken.None)).Value;
        noMailText.Body.Should().BeEmpty();
        noMailText.Warnings.Should().Contain("Die Druckvorlage «Rechnung PU» nennt keinen Mailtext; der Text ist leer.");
    }

    [Fact]
    public async Task Vorschlag_gibt_es_nur_für_definitive_Rechnungen_und_passende_Vorlagen()
    {
        var draft = await Mailer().ProposeAsync(_draft.Id.Value, _templateId, CancellationToken.None);
        draft.Errors[0].Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(InvoicePrintErrors.NotFinalRule);

        _templates.GetContentAsync(_templateId, "de", Arg.Any<CancellationToken>()).Returns(Result.Ok(Content("order", _mailTextId)));
        var wrongTemplate = await Mailer().ProposeAsync(_final.Id.Value, _templateId, CancellationToken.None);
        wrongTemplate.Errors[0].Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(InvoicePrintErrors.TemplateUsageRule);
    }

    // ---- Versand ---------------------------------------------------------------------------

    [Fact]
    public async Task Versand_hängt_den_Beleg_an_sendet_über_den_Mailversand_und_schreibt_das_Journal()
    {
        var result = await Mailer().SendAsync(
            _final.Id.Value, _templateId, [" hans.muster@example.ch ", "buchhaltung@example.ch", "HANS.MUSTER@example.ch"], " Rechnung\r\n1256965 ", Body, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEquivalentTo(new InvoiceMailSentDto(2, "Rechnung-1256965.pdf", ["Hinweis der Ablage"]));

        _sent.Should().NotBeNull();
        _sent!.To.Should().Equal("hans.muster@example.ch", "buchhaltung@example.ch");
        _sent.Subject.Should().Be("Rechnung 1256965");
        _sent.From.Should().BeEmpty("Vorgabe: Absender des Servers");
        _sent.ReplyTo.Should().Be("petra.beispiel@example.ch");
        _sent.HtmlBody.Should().Contain(Body).And.StartWith("<!DOCTYPE html><html lang=\"de\">");
        _sent.Attachments.Should().ContainSingle();
        _sent.Attachments[0].FileName.Should().Be("Rechnung-1256965.pdf");
        _sent.Attachments[0].ContentType.Should().Be("application/pdf");
        _sent.Attachments[0].Content.Should().Equal(0x25, 0x50, 0x44, 0x46);
        await _pdfs.Received(1).GetAsync(_final.Id.Value, _templateId, false, Arg.Any<CancellationToken>());

        var mailed = _final.Journal.Where(entry => entry.Kind == InvoiceJournalKind.Mailed).ToList();
        mailed.Should().ContainSingle();
        mailed[0].Text.Should().Be("Gemailt an hans.muster@example.ch, buchhaltung@example.ch, Anhang «Rechnung-1256965.pdf»");
        mailed[0].UserId.Should().Be(InvoicePrintTestData.UserId);
    }

    [Fact]
    public async Task Mit_der_Einstellung_ist_der_Sachbearbeiter_der_Absender()
    {
        await Mailer(new InvoiceMailSettings(SendAsClerk: true)).SendAsync(_final.Id.Value, null, ["a@example.ch"], "Rechnung", Body, CancellationToken.None);

        _sent!.From.Should().Be("petra.beispiel@example.ch");
        _sent.ReplyTo.Should().BeNull();
    }

    [Fact]
    public async Task Eine_Mail_mit_verbliebenen_Marken_geht_nicht_hinaus()
    {
        var result = await Mailer().SendAsync(
            _final.Id.Value, null, ["a@example.ch"], "Rechnung [[RechnungNr]]", "<p>[[Brief<em>Anrede</em>]]</p>", CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors[0].Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(InvoiceMailErrors.PlaceholdersRemainRule);
        result.Errors[0].Message.Should().Contain("[[RechnungNr]], [[BriefAnrede]]");
        await _mailSender.DidNotReceiveWithAnyArgs().SendAsync(default!, default);
        _final.Journal.Should().NotContain(entry => entry.Kind == InvoiceJournalKind.Mailed);
    }

    [Fact]
    public async Task Entwurf_wird_nicht_gemailt()
    {
        var result = await Mailer().SendAsync(_draft.Id.Value, null, ["a@example.ch"], "Rechnung", Body, CancellationToken.None);

        result.Errors[0].Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(InvoicePrintErrors.NotFinalRule);
        await _pdfs.DidNotReceiveWithAnyArgs().GetAsync(default, default, default, default);
        await _mailSender.DidNotReceiveWithAnyArgs().SendAsync(default!, default);
    }

    [Fact]
    public async Task Übernommene_Rechnung_wird_nicht_gemailt()
    {
        // Ihr Beleg liegt im Altsystem; ein PDF aus dem neuen System wäre nur eine Kopie aus heutigen Stammdaten.
        var legacy = InvoiceDocument.ImportLegacy(new InvoiceLegacyData
        {
            Id = InvoiceDocumentId.New(),
            LegacyId = 4711,
            Number = 1_100_001,
            Status = InvoiceStatus.Final,
            Header = InvoicePrintTestData.Header(),
            NetAmount = 100m,
            VatAmount = 8.1m,
            GrossAmount = 108.1m,
        });
        _invoices.GetByIdAsync(legacy.Id, Arg.Any<CancellationToken>()).Returns(legacy);

        var result = await Mailer().SendAsync(legacy.Id.Value, null, ["a@example.ch"], "Rechnung", Body, CancellationToken.None);

        result.Errors[0].Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(InvoicePrintErrors.NotFinalRule);
        await _mailSender.DidNotReceiveWithAnyArgs().SendAsync(default!, default);
        legacy.Journal.Should().NotContain(entry => entry.Kind == InvoiceJournalKind.Mailed);
    }

    [Fact]
    public void Vorschlag_ohne_Rechnung_wird_abgelehnt()
    {
        var validator = new GetInvoiceMailProposalValidator();

        validator.Validate(new GetInvoiceMailProposal(Guid.Empty, null)).IsValid.Should().BeFalse();
        validator.Validate(new GetInvoiceMailProposal(Guid.NewGuid(), Guid.NewGuid())).IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Ohne_Empfänger_Betreff_oder_Text_wird_nicht_gesendet()
    {
        (await Mailer().SendAsync(_final.Id.Value, null, [" "], "Rechnung", Body, CancellationToken.None)).Errors[0].Should().BeOfType<ValidationError>();
        (await Mailer().SendAsync(_final.Id.Value, null, ["a@example.ch"], " \r\n ", Body, CancellationToken.None)).Errors[0].Should().BeOfType<ValidationError>();
        (await Mailer().SendAsync(_final.Id.Value, null, ["a@example.ch"], "Rechnung", "<p> </p>", CancellationToken.None)).Errors[0].Should().BeOfType<ValidationError>();
        (await Mailer().SendAsync(Guid.NewGuid(), null, ["a@example.ch"], "Rechnung", Body, CancellationToken.None)).Errors[0].Should().BeOfType<NotFoundError>();
        await _mailSender.DidNotReceiveWithAnyArgs().SendAsync(default!, default);
    }

    [Fact]
    public async Task Scheitert_das_PDF_oder_der_Versand_gibt_es_keinen_Journaleintrag()
    {
        _mailSender.SendAsync(Arg.Any<MailMessage>(), Arg.Any<CancellationToken>()).Returns(Result.Fail("Der Mailserver hat die Mail abgelehnt."));
        var rejected = await Mailer().SendAsync(_final.Id.Value, null, ["a@example.ch"], "Rechnung", Body, CancellationToken.None);
        rejected.IsFailed.Should().BeTrue();

        _pdfs.GetAsync(_final.Id.Value, Arg.Any<Guid?>(), false, Arg.Any<CancellationToken>())
            .Returns(Result.Fail<InvoicePdf>(InvoicePrintErrors.NotPrintable("kaputt")));
        var unprintable = await Mailer().SendAsync(_final.Id.Value, null, ["a@example.ch"], "Rechnung", Body, CancellationToken.None);
        unprintable.IsFailed.Should().BeTrue();

        _final.Journal.Should().NotContain(entry => entry.Kind == InvoiceJournalKind.Mailed);
    }

    [Fact]
    public async Task Nachzug_Ein_PDF_ohne_Briefkopf_wird_nicht_gemailt_und_nennt_den_Grund()
    {
        _pdfs.GetAsync(_final.Id.Value, Arg.Any<Guid?>(), false, Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new InvoicePdf([0x25, 0x50, 0x44, 0x46], "Rechnung-1256965.pdf", 2, []) { IsWithoutLayout = true }));

        var result = await Mailer().SendAsync(_final.Id.Value, null, ["a@example.ch"], "Rechnung", Body, CancellationToken.None);

        result.IsFailed.Should().BeTrue("ohne Drucklayout ist das PDF kein vollständiger Beleg");
        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Subject;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(InvoiceMailErrors.WithoutLayoutRule);
        error.Message.Should().Contain("keinen Briefkopf").And.Contain("später erneut senden");
        await _mailSender.DidNotReceiveWithAnyArgs().SendAsync(default!, default);
        _final.Journal.Should().NotContain(entry => entry.Kind == InvoiceJournalKind.Mailed);
    }

    // ---- Befehle: Rechte -------------------------------------------------------------------

    [Fact]
    public async Task Vorschlag_und_Versand_verlangen_das_Änderungsrecht()
    {
        var mailer = Substitute.For<IInvoiceMailer>();
        _user.HasPermission(InvoicePermissions.Edit).Returns(false);

        var proposal = await new GetInvoiceMailProposalHandler(mailer, _user).Handle(new GetInvoiceMailProposal(_final.Id.Value, null), CancellationToken.None);
        var sent = await new SendInvoiceMailHandler(mailer, _user).Handle(
            new SendInvoiceMail(_final.Id.Value, null, ["a@example.ch"], "Rechnung", Body), CancellationToken.None);

        proposal.Errors[0].Should().BeOfType<ForbiddenError>();
        sent.Errors[0].Should().BeOfType<ForbiddenError>();
        mailer.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Mit_Recht_reichen_die_Befehle_an_den_Mailversand_der_Rechnung_weiter()
    {
        var mailer = Substitute.For<IInvoiceMailer>();
        var expected = new InvoiceMailSentDto(1, "Rechnung-1256965.pdf", []);
        mailer.SendAsync(_final.Id.Value, _templateId, Arg.Any<IReadOnlyList<string>>(), "Rechnung", Body, Arg.Any<CancellationToken>())
            .Returns(Result.Ok(expected));

        var sent = await new SendInvoiceMailHandler(mailer, _user).Handle(
            new SendInvoiceMail(_final.Id.Value, _templateId, ["a@example.ch"], "Rechnung", Body), CancellationToken.None);

        sent.Value.Should().BeSameAs(expected);
    }

    [Fact]
    public void Prüfung_des_Befehls()
    {
        var validator = new SendInvoiceMailValidator();

        validator.Validate(new SendInvoiceMail(Guid.NewGuid(), null, ["a@example.ch"], "Rechnung", Body)).IsValid.Should().BeTrue();
        validator.Validate(new SendInvoiceMail(Guid.Empty, null, ["a@example.ch"], "Rechnung", Body)).IsValid.Should().BeFalse();
        validator.Validate(new SendInvoiceMail(Guid.NewGuid(), null, [], "Rechnung", Body)).IsValid.Should().BeFalse();
        validator.Validate(new SendInvoiceMail(Guid.NewGuid(), null, ["a@example.ch"], "", Body)).IsValid.Should().BeFalse();
        validator.Validate(new SendInvoiceMail(Guid.NewGuid(), null, ["a@example.ch"], new string('x', 256), Body)).IsValid.Should().BeFalse();
        validator.Validate(new SendInvoiceMail(
            Guid.NewGuid(), null, [.. Enumerable.Range(0, 21).Select(index => $"a{index}@example.ch")], "Rechnung", Body)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Befehl_und_Vorschlag_nennen_im_Protokoll_keine_Adressen()
    {
        var command = new SendInvoiceMail(Guid.NewGuid(), null, ["hans.muster@example.ch"], "Betreff geheim", Body);

        command.ToString().Should().NotContain("hans.muster").And.NotContain("geheim").And.Contain("Empfänger = 1");
    }
}
