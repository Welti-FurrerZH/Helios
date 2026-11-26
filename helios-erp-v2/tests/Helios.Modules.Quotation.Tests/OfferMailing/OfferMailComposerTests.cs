using FluentAssertions;
using Helios.Modules.Quotation.Application.OfferMailing;

namespace Helios.Modules.Quotation.Tests.OfferMailing;

/// <summary>Zusammensetzen der Mails der Offerte: Platzhalter, Betreff, Absender, HTML (Entwurf 5.8, 5.9; A-034, F-25, C-042).</summary>
public sealed class OfferMailComposerTests
{
    private static readonly OfferMailValues Values = new("Sehr geehrte Frau Muster", "Beat Berater", "044 111 22 33", "beat@firma.ch", "30 Tage netto", null);

    [Fact]
    public void Die_Offert_Mail_ersetzt_die_fuenf_Platzhalter_und_laesst_Rabatt_stehen()
    {
        var mail = OfferMailComposer.Fill(
            title: null,
            "<p>[[BriefAnrede]]</p><p>[[Sachbearbeiter]], [[TelDirekt]], [[EMail]], [[Zahlungskondition]], [[Rabatt]]</p>",
            Values,
            blankMissing: false);

        mail.Body.Should().Be("<p>Sehr geehrte Frau Muster</p><p>Beat Berater, 044 111 22 33, beat@firma.ch, 30 Tage netto, [[Rabatt]]</p>");
        mail.Unresolved.Should().Equal("Rabatt");
        mail.EmptyValues.Should().BeEmpty();
    }

    [Fact]
    public void In_der_Offert_Mail_bleibt_ein_Platzhalter_ohne_Wert_stehen_und_wird_gemeldet()
    {
        var mail = OfferMailComposer.Fill(null, "<p>[[BriefAnrede]] [[TelDirekt]]</p>", Values with { ClerkPhone = " " }, blankMissing: false);

        mail.Body.Should().Be("<p>Sehr geehrte Frau Muster [[TelDirekt]]</p>");
        mail.Unresolved.Should().Equal("TelDirekt");
    }

    [Fact]
    public void In_der_Nachfass_Mail_wird_ein_Platzhalter_ohne_Wert_durch_nichts_ersetzt_und_als_Hinweis_gemeldet()
    {
        var mail = OfferMailComposer.Fill(
            "Ihre Offerte mit [[Rabatt]] %",
            "<p>[[BriefAnrede]]</p><p>[[TelDirekt]] [[EMail]] [[Rabatt]] %</p>",
            Values with { ClerkPhone = "", ClerkEmail = "", DiscountPercent = 2.5m },
            blankMissing: true);

        mail.Subject.Should().Be("Ihre Offerte mit 2.5 %");
        mail.Body.Should().Be("<p>Sehr geehrte Frau Muster</p><p>  2.5 %</p>");
        mail.Unresolved.Should().BeEmpty();
        mail.EmptyValues.Should().Equal("EMail", "TelDirekt");
    }

    [Fact]
    public void Werte_werden_im_Text_maskiert_A034()
    {
        var mail = OfferMailComposer.Fill(null, "<p>[[BriefAnrede]]</p>", Values with { LetterSalutation = "<b>Muster</b> & Co." }, blankMissing: false);

        mail.Body.Should().Be("<p>&lt;b&gt;Muster&lt;/b&gt; &amp; Co.</p>");
    }

    [Fact]
    public void Unbekannte_Platzhalter_bleiben_stehen_und_werden_gemeldet()
    {
        var mail = OfferMailComposer.Fill("[[Gibtsnicht]]", "<p>[[Unbekannt]]</p>", Values with { DiscountPercent = 5m }, blankMissing: true);

        mail.Unresolved.Should().Equal("Gibtsnicht", "Unbekannt");
    }

    [Theory]
    [InlineData("de", "Offerte ZH2026-1001")]
    [InlineData("fr", "Offre ZH2026-1001")]
    public void Der_Betreff_der_Offert_Mail_steht_in_der_Sprache_der_Offerte(string language, string expected) =>
        OfferMailComposer.QuotationSubject("ZH2026-1001", language).Should().Be(expected);

    [Fact]
    public void Der_Betreff_der_Nachfass_Mail_ist_Titel_Komma_Offerte_Nummer()
    {
        OfferMailComposer.FollowUpSubject("Ihre Offerte mit 5 % Rabatt", "ZH2026-1001-1", "de").Should().Be("Ihre Offerte mit 5 % Rabatt, Offerte ZH2026-1001-1");
        OfferMailComposer.FollowUpSubject(" ", "ZH2026-1001-1", "de").Should().Be("Offerte ZH2026-1001-1");
    }

    [Fact]
    public void Ein_zu_langer_Titel_wird_gekuerzt_die_Nummer_bleibt()
    {
        var subject = OfferMailComposer.FollowUpSubject(new string('T', 300), "ZH2026-1001-1", "de");

        subject.Length.Should().BeLessThanOrEqualTo(OfferMailComposer.SubjectMaxLength);
        subject.Should().EndWith(", Offerte ZH2026-1001-1");
    }

    [Fact]
    public void Vorsichtige_Vorgabe_C042_Server_sendet_mit_Antwort_an_den_Sachbearbeiter()
    {
        var sender = OfferMailComposer.Sender(OfferMailSettings.Default, " beat@firma.ch ");

        sender.From.Should().BeEmpty("leer heisst: Vorgabe-Absender des Servers");
        sender.ReplyTo.Should().Be("beat@firma.ch");
    }

    [Fact]
    public void Per_Einstellung_sendet_der_Sachbearbeiter_selbst_ohne_Email_gilt_die_Vorgabe()
    {
        var settings = new OfferMailSettings(SendAsClerk: true);

        OfferMailComposer.Sender(settings, "beat@firma.ch").Should().Be(new OfferMailSender("beat@firma.ch", null));
        OfferMailComposer.Sender(settings, null).Should().Be(new OfferMailSender("", null));
    }

    [Fact]
    public void Verbliebene_Platzhalter_in_Betreff_und_Text_werden_gefunden()
    {
        OfferMailComposer.RemainingPlaceholders("Offerte [[Nummer]]", "<p>[[Brief<strong>Anrede</strong>]] [[Nummer]]</p>")
            .Should().Equal("Nummer", "BriefAnrede");
        OfferMailComposer.RemainingPlaceholders("Offerte 1", "<p>Text</p>").Should().BeEmpty();
    }

    [Fact]
    public void Das_HTML_ist_ein_schlichtes_Dokument_mit_dem_Text_und_der_Sprache()
    {
        var html = OfferMailComposer.HtmlDocument("<p>Guten Tag</p>", "fr");

        html.Should().StartWith("<!DOCTYPE html><html lang=\"fr\">");
        html.Should().Contain("<p>Guten Tag</p>");
        html.Should().Contain("white-space:pre-wrap");
        html.Should().EndWith("</body></html>");
    }
}
