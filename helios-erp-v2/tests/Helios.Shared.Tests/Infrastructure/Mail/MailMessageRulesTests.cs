using FluentAssertions;
using FluentResults;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Application.Errors;
using Helios.Shared.Infrastructure.Mail;

namespace Helios.Shared.Tests.Infrastructure.Mail;

public sealed class MailMessageRulesTests
{
    private static Result<MailMessage> Prepare(MailMessage message, MailOptions? options = null) =>
        MailMessageRules.Prepare(message, options ?? TestMails.Options());

    private static ValidationError SingleValidationError(Result<MailMessage> result) =>
        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>().Which;

    [Fact]
    public void Eine_gueltige_Mail_kommt_bereinigt_zurueck()
    {
        var result = Prepare(TestMails.Valid(
            from: "  ",
            replyTo: " anna.muster@firma.example ",
            to: [" kunde@kunde.example ", "Beat Beispiel <beat@kunde.example>"],
            attachments: [TestMails.Pdf("C:\\Ablage\\Offerte 4711.pdf")]));

        result.IsSuccess.Should().BeTrue();
        var mail = result.Value;
        mail.From.Should().Be(TestMails.Sender);
        mail.ReplyTo.Should().Be("anna.muster@firma.example");
        mail.To.Should().Equal("kunde@kunde.example", "Beat Beispiel <beat@kunde.example>");
        mail.Subject.Should().Be(TestMails.Subject);
        mail.HtmlBody.Should().Be(TestMails.Body);
        mail.Attachments.Should().ContainSingle().Which.FileName.Should().Be("Offerte 4711.pdf");
    }

    [Fact]
    public void Ohne_Empfaenger_wird_nicht_gesendet()
    {
        var error = SingleValidationError(Prepare(TestMails.Valid(to: [])));

        error.PropertyName.Should().Be("To");
        error.Code.Should().Be(ErrorCodes.Validation.Required);
    }

    [Theory]
    [InlineData("kein-at-zeichen")]
    [InlineData("kunde@kunde.example, zweiter@kunde.example")]
    [InlineData("kunde@kunde.example; zweiter@kunde.example")]
    [InlineData("<kunde@kunde.example>, <zweiter@kunde.example>")]
    [InlineData("Muster, Anna <kunde@kunde.example>")]
    [InlineData("kunde@kunde.example <zweiter@kunde.example>")]
    [InlineData("Anna <kunde@kunde.example> x")]
    [InlineData("kunde@kunde.example\r\nBcc: fremd@boese.example")]
    [InlineData("kunde@kunde.example\nBcc: fremd@boese.example")]
    [InlineData("Kunde\r\nBcc: fremd@boese.example <kunde@kunde.example>")]
    [InlineData("kunde@kunde.example\x2028Bcc: fremd@boese.example")]
    [InlineData("kunde@kunde.example\0")]
    [InlineData("   ")]
    public void Ungueltige_Empfaenger_werden_abgelehnt_ohne_die_Adresse_zu_nennen(string recipient)
    {
        var result = Prepare(TestMails.Valid(to: [TestMails.Recipient, recipient]));

        var error = SingleValidationError(result);
        error.PropertyName.Should().Be("To[1]");
        error.Code.Should().Be(ErrorCodes.Validation.InvalidFormat);
        error.Message.Should().Be("Der 2. Empfänger ist keine gültige Mailadresse.");
        error.Metadata.Should().NotContainKey(ValidationError.AttemptedValueMetadataKey);
    }

    [Theory]
    [InlineData("kunde@kunde.example")]
    [InlineData("<kunde@kunde.example>")]
    [InlineData("Anna Muster <kunde@kunde.example>")]
    [InlineData("\"Muster, Anna\" <kunde@kunde.example>")]
    [InlineData("Jürg Müller <juerg@kunde.example>")]
    public void Eine_Adresse_darf_einen_Namen_tragen(string recipient)
    {
        Prepare(TestMails.Valid(to: [recipient])).IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData("Offerte\r\nBcc: fremd@boese.example")]
    [InlineData("Offerte\nX-Kopf: wert")]
    [InlineData("Offerte\rX-Kopf: wert")]
    [InlineData("Offerte\x2029Absatz")]
    [InlineData("Offerte\tmit Tabulator")]
    public void Ein_Betreff_mit_Zeilenumbruch_oder_Steuerzeichen_wird_abgelehnt(string subject)
    {
        var error = SingleValidationError(Prepare(TestMails.Valid(subject: subject)));

        error.PropertyName.Should().Be("Subject");
        error.Code.Should().Be(ErrorCodes.Validation.InvalidFormat);
        error.Message.Should().NotContain("Offerte");
    }

    [Fact]
    public void Ein_zu_langer_Betreff_wird_abgelehnt()
    {
        var error = SingleValidationError(Prepare(TestMails.Valid(subject: new string('x', MailMessageRules.MaxSubjectLength + 1))));

        error.Code.Should().Be(ErrorCodes.Validation.TooLong);
    }

    [Theory]
    [InlineData("fremd@boese.example")]
    [InlineData("offerten@firma.example.boese.example")]
    [InlineData("anna@unterfirma.example")]
    public void Ein_nicht_freigegebener_Absender_wird_abgelehnt(string from)
    {
        var result = Prepare(TestMails.Valid(from: from), TestMails.Options("@firma.example", "einzeln@partner.example"));

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Which;
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(MailErrors.SenderNotAllowedRule);
        error.Message.Should().NotContain("@");
    }

    [Theory]
    [InlineData("offerten@firma.example")]
    [InlineData("OFFERTEN@Firma.Example")]
    [InlineData("Anna Muster <anna.muster@FIRMA.example>")]
    [InlineData("einzeln@partner.example")]
    public void Vorgabe_Absender_erlaubte_Adressen_und_Domains_sind_erlaubt(string from)
    {
        var result = Prepare(TestMails.Valid(from: from), TestMails.Options("@firma.example", "einzeln@partner.example"));

        result.IsSuccess.Should().BeTrue();
        result.Value.From.Should().Be(from);
    }

    [Fact]
    public void Ohne_eingetragene_Absender_gilt_jeder_gueltige_Absender()
    {
        var result = Prepare(TestMails.Valid(from: "irgendwer@irgendwo.example"), new MailOptions());

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Ohne_Absender_und_ohne_Vorgabe_wird_nicht_gesendet()
    {
        var error = SingleValidationError(Prepare(TestMails.Valid(from: string.Empty), new MailOptions()));

        error.PropertyName.Should().Be("From");
        error.Code.Should().Be(ErrorCodes.Validation.Required);
    }

    [Fact]
    public void Ein_Absender_mit_Zeilenumbruch_wird_abgelehnt()
    {
        var error = SingleValidationError(Prepare(TestMails.Valid(from: "offerten@firma.example\r\nBcc: fremd@boese.example")));

        error.PropertyName.Should().Be("From");
        error.Code.Should().Be(ErrorCodes.Validation.InvalidFormat);
    }

    [Fact]
    public void Eine_ungueltige_Antwortadresse_wird_abgelehnt_eine_leere_entfaellt()
    {
        SingleValidationError(Prepare(TestMails.Valid(replyTo: "anna\r\n@firma.example"))).PropertyName.Should().Be("ReplyTo");

        Prepare(TestMails.Valid(replyTo: " ")).Value.ReplyTo.Should().BeNull();
    }

    [Fact]
    public void Die_Anhaenge_sind_zusammen_begrenzt()
    {
        var options = new MailOptions { DefaultFrom = TestMails.Sender, MaxAttachmentBytes = 100 };

        Prepare(TestMails.Valid(attachments: [TestMails.Pdf("a.pdf", 60), TestMails.Pdf("b.pdf", 40)]), options)
            .IsSuccess.Should().BeTrue();

        var error = SingleValidationError(Prepare(TestMails.Valid(attachments: [TestMails.Pdf("a.pdf", 60), TestMails.Pdf("b.pdf", 41)]), options));
        error.PropertyName.Should().Be("Attachments");
        error.Code.Should().Be(ErrorCodes.Validation.OutOfRange);
    }

    [Fact]
    public void Empfaenger_und_Anhaenge_sind_in_der_Anzahl_begrenzt()
    {
        var options = new MailOptions { DefaultFrom = TestMails.Sender, MaxRecipients = 2, MaxAttachments = 1 };

        var result = Prepare(
            TestMails.Valid(to: ["a@kunde.example", "b@kunde.example", "c@kunde.example"], attachments: [TestMails.Pdf(), TestMails.Pdf()]),
            options);

        result.Errors.OfType<ValidationError>().Select(error => (error.PropertyName, error.Code)).Should().Equal(
            ("To", ErrorCodes.Validation.OutOfRange),
            ("Attachments", ErrorCodes.Validation.OutOfRange));
    }

    [Fact]
    public void Ein_Anhang_ohne_Inhalt_oder_mit_ungueltigem_MIME_Typ_wird_abgelehnt()
    {
        var result = Prepare(TestMails.Valid(attachments:
        [
            new MailAttachment("leer.pdf", "application/pdf", null!),
            new MailAttachment("a.pdf", "kein typ", [1]),
            new MailAttachment("b.pdf", "application/pdf\r\nX-Kopf: wert", [1]),
        ]));

        result.Errors.OfType<ValidationError>().Select(error => error.PropertyName).Should().Equal(
            "Attachments[0]",
            "Attachments[1].ContentType",
            "Attachments[2].ContentType");
    }

    [Fact]
    public void Ein_fehlender_MIME_Typ_wird_ergaenzt()
    {
        var result = Prepare(TestMails.Valid(attachments: [new MailAttachment("daten.bin", " ", [1, 2, 3])]));

        result.Value.Attachments.Should().ContainSingle().Which.ContentType.Should().Be(MailMessageRules.DefaultContentType);
    }

    [Fact]
    public void Alle_Fehler_werden_gesammelt_und_nennen_keine_Inhalte()
    {
        var result = Prepare(new MailMessage(
            "fremd@boese.example",
            "antwort\n@boese.example",
            ["geheim@kunde.example\r\nBcc: x@boese.example"],
            "Geheimer Betreff\r\n",
            null!,
            [new MailAttachment("Geheim.pdf", "kaputt", [1])]));

        result.Errors.Should().HaveCount(6);
        foreach (var error in result.Errors)
        {
            error.Message.Should().NotContainAny("geheim", "Geheim", "boese", "antwort");
            error.Metadata.Values.OfType<string>().Should().NotContain(value => value.Contains('@'));
        }
    }

    [Theory]
    [InlineData("Offerte 4711.pdf", "Offerte 4711.pdf")]
    [InlineData("Offerte Müller & Söhne.pdf", "Offerte Müller & Söhne.pdf")]
    [InlineData("../../etc/passwd", "passwd")]
    [InlineData("C:\\Users\\Anna\\Offerte.pdf", "Offerte.pdf")]
    [InlineData("\\\\server\\ablage\\Vertrag.pdf", "Vertrag.pdf")]
    [InlineData("Of<fer>te:\"x\"|?*.pdf", "Of_fer_te__x____.pdf")]
    [InlineData("Zeile\r\nBcc: x.pdf", "Zeile__Bcc_ x.pdf")]
    [InlineData("  ..versteckt.pdf. . ", "versteckt.pdf")]
    [InlineData("CON.pdf", "_CON.pdf")]
    [InlineData("lpt1", "_lpt1")]
    [InlineData("Console.pdf", "Console.pdf")]
    [InlineData("", "Anhang-3")]
    [InlineData(" . . ", "Anhang-3")]
    [InlineData("ordner/", "Anhang-3")]
    public void Dateinamen_werden_bereinigt(string fileName, string expected)
    {
        MailMessageRules.SanitizeFileName(fileName, 2).Should().Be(expected);
    }

    [Fact]
    public void Ein_zu_langer_Dateiname_wird_gekuerzt_und_behaelt_die_Endung()
    {
        var sanitized = MailMessageRules.SanitizeFileName(new string('a', 300) + ".pdf", 0);

        sanitized.Should().HaveLength(MailMessageRules.MaxFileNameLength);
        sanitized.Should().EndWith("a.pdf");
    }

    [Fact]
    public void Die_Beschreibung_einer_Mail_nennt_nur_Anzahlen()
    {
        var mail = TestMails.Valid(attachments: [TestMails.Pdf("Geheim.pdf")]);

        mail.ToString().Should().Be("MailMessage { Empfänger = 1, Anhänge = 1 }");
        mail.Attachments[0].ToString().Should().Be("MailAttachment { Bytes = 16 }");
    }
}
